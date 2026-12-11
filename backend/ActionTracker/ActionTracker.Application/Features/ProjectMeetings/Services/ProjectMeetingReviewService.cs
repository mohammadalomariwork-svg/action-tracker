using System.Data.Common;
using System.Text.Json;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.ActionItems.Services;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Milestones;
using ActionTracker.Application.Features.ProjectMeetings.DTOs;
using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;
using static ActionTracker.Application.Features.ProjectMeetings.MeetingReviewRules;

namespace ActionTracker.Application.Features.ProjectMeetings.Services;

/// <inheritdoc />
/// <remarks>
/// WO-2026-14 MM-3. The AI proposes, a person confirms: every action item is made by
/// <see cref="IActionItemService.CreateAsync"/> as the confirming user with the web create DTO — this
/// service adds no right and copies no rule. Its own checks are the meeting's state and the pool of
/// <see cref="IProjectPeopleService.GetAssignableUsersAsync"/> (the reviewer's people, as CM-1). The date
/// flags call the working-day rule and <see cref="PlannedDateRules"/>; they refuse nothing themselves.
/// </remarks>
public sealed class ProjectMeetingReviewService : IProjectMeetingReviewService
{
    /// <summary>404 of the item's meeting route: one text for every case that is not a visible meeting.</summary>
    public const string NoMeetingMessage = "No meeting record is available for this action item.";

    private readonly IAppDbContext _db;
    private readonly IActionItemService _actionItems;
    private readonly IWorkCalendarService _calendars;
    private readonly IProjectPeopleService _people;
    private readonly ILogger<ProjectMeetingReviewService> _logger;
    private readonly TimeProvider _clock;
    private readonly IProjectAccessService _access;

    public ProjectMeetingReviewService(
        IAppDbContext db,
        IActionItemService actionItems,
        IWorkCalendarService calendars,
        IProjectPeopleService people,
        ILogger<ProjectMeetingReviewService> logger,
        TimeProvider? clock = null)
    {
        _db          = db;
        _actionItems = actionItems;
        _calendars   = calendars;
        _people      = people;
        _logger      = logger;
        _clock       = clock ?? TimeProvider.System;
        _access      = new ProjectAccessService(db);
    }

    private DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;

    private string UserId => _db.CurrentUserId
        ?? throw new UnauthorizedAccessException("Reviewing meeting minutes needs a signed-in user.");

    // ── Review ───────────────────────────────────────────────────────────────

    public async Task<MeetingReviewDto> GetReviewAsync(Guid projectId, Guid meetingId, bool holdsActionItemsCreate, CancellationToken ct = default)
    {
        var access = await VisibleAsync(projectId);                                   // 404
        var meeting = await FindAsync(projectId, meetingId, tracked: false, ct);      // 404
        await _access.EnsureCanManageAsync(projectId);                                // 403
        if (!HasReview(meeting.Status))
            throw new ProjectMeetingConflictException(NotReadMessage);                // 409
        return await BuildReviewAsync(access, meetingId, holdsActionItemsCreate, ct);
    }

    // ── The reviewer's corrections ───────────────────────────────────────────

    public async Task<MeetingReviewDto> UpdateMeetingAsync(
        Guid projectId, Guid meetingId, MeetingReviewMeetingUpdateDto body, bool holdsActionItemsCreate, CancellationToken ct = default)
    {
        var (access, meeting) = await EditableAsync(projectId, meetingId, ct);

        var title = Field(body.Title, ProjectMeetingRules.TitleMax, "Title", multiline: false)
                    ?? throw new ProjectMeetingReviewException(TitleRequiredMessage);
        var number = Field(body.MeetingNumber, ProjectMeetingRules.MeetingNumberMax, "Meeting number", multiline: false);

        var (oldTitle, oldDate) = (meeting.Title, meeting.MeetingDate);
        meeting.Title = title;
        meeting.MeetingNumber = number;
        meeting.MeetingDate = body.MeetingDate;

        // The proposed actions whose description is still the one written from the minutes name the
        // meeting by its title and date: they follow the correction. A description the reviewer changed stays.
        if (title != oldTitle || body.MeetingDate != oldDate)
        {
            var minutes = CheckedMinutes.FromJson(meeting.ExtractionJson);
            var rows = await _db.ProjectMeetingActions
                .Where(a => a.MeetingId == meetingId && a.State != ProjectMeetingActionState.Created)
                .ToListAsync(ct);
            foreach (var row in rows)
            {
                var related = row.RelatedDiscussionItem is null
                    ? null
                    : minutes?.DiscussionItems.FirstOrDefault(d => d.ItemNumber == row.RelatedDiscussionItem)?.Title;
                var written = ProjectMeetingRules.ActionDescription(
                    row.ExtractedDescription, row.ExtractedNotes, oldTitle, oldDate, row.RelatedDiscussionItem, related);
                if (row.Description == written)
                    row.Description = ProjectMeetingRules.ActionDescription(
                        row.ExtractedDescription, row.ExtractedNotes, title, body.MeetingDate, row.RelatedDiscussionItem, related);
            }
        }

        await SaveAsync(ct);
        _logger.LogInformation("Meeting {MeetingId}: meeting fields corrected", meetingId);
        return await BuildReviewAsync(access, meetingId, holdsActionItemsCreate, ct);
    }

    public async Task<MeetingReviewDto> UpdateActionAsync(
        Guid projectId, Guid meetingId, Guid actionId, MeetingReviewActionUpdateDto body, bool holdsActionItemsCreate,
        CancellationToken ct = default)
    {
        var (access, _) = await EditableAsync(projectId, meetingId, ct);
        var row = await FindRowAsync(meetingId, actionId, ct);
        if (row.State == ProjectMeetingActionState.Created)
            throw new ProjectMeetingConflictException(RowCreatedMessage);

        // Only what the columns hold is checked here; the action item's own rules decide at Create.
        var title = Field(body.Title, ProjectMeetingRules.ActionTitleMax, "Title", multiline: false) ?? string.Empty;
        var description = Field(body.Description, ProjectMeetingRules.ActionDescriptionMax, "Description", multiline: true);
        if (body.Priority is not { } priority || !Enum.IsDefined(priority))
            throw new ProjectMeetingReviewException(PriorityMessage);

        var assignees = (body.AssigneeIds ?? new List<string>())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (assignees.Count > MaxAssignees)
            throw new ProjectMeetingReviewException(TooManyAssigneesMessage);
        if (assignees.Count > 0)
        {
            var pool = await PoolIdsAsync(projectId);
            if (assignees.Any(id => !pool.Contains(id)))
                throw new ProjectMeetingReviewException(AssigneeNotInPoolMessage);
        }

        if (body.MilestoneId is { } milestoneId && milestoneId != Guid.Empty
            && !await _db.Milestones.AnyAsync(m => m.Id == milestoneId && m.ProjectId == projectId, ct))
            throw new ProjectMeetingReviewException(ActionItemService.MilestoneOfAnotherProject);

        row.Title = title;
        row.Description = description;
        row.AssigneeIdsJson = JsonSerializer.Serialize(assignees);
        row.PlannedStart = body.PlannedStart;
        row.PlannedEnd = body.PlannedEnd;
        row.Priority = priority;
        row.MilestoneId = body.MilestoneId is { } m && m != Guid.Empty ? m : null;
        row.LastError = null;

        await SaveAsync(ct);
        _logger.LogInformation("Meeting {MeetingId}: proposed action {ActionId} changed", meetingId, actionId);
        return await BuildReviewAsync(access, meetingId, holdsActionItemsCreate, ct);
    }

    public async Task<MeetingReviewDto> SetSkippedAsync(
        Guid projectId, Guid meetingId, Guid actionId, bool skip, bool holdsActionItemsCreate, CancellationToken ct = default)
    {
        var (access, meeting) = await EditableAsync(projectId, meetingId, ct);
        var row = await FindRowAsync(meetingId, actionId, ct);
        if (row.State == ProjectMeetingActionState.Created)
            throw new ProjectMeetingConflictException(RowCreatedMessage);

        row.State = skip ? ProjectMeetingActionState.Skipped : ProjectMeetingActionState.Proposed;
        if (skip && !await _db.ProjectMeetingActions.AnyAsync(a =>
                a.MeetingId == meetingId && a.Id != actionId && a.State == ProjectMeetingActionState.Proposed, ct))
        {
            meeting.Status = ProjectMeetingStatus.Completed;     // nothing is left proposed
            meeting.CompletedAt = UtcNow;
        }

        await SaveAsync(ct);
        _logger.LogInformation("Meeting {MeetingId}: proposed action {ActionId} {Change}", meetingId, actionId, skip ? "skipped" : "restored");
        return await BuildReviewAsync(access, meetingId, holdsActionItemsCreate, ct);
    }

    public async Task<MeetingReviewDto> CompleteAsync(Guid projectId, Guid meetingId, bool holdsActionItemsCreate, CancellationToken ct = default)
    {
        var access = await VisibleAsync(projectId);                                   // 404
        var meeting = await FindAsync(projectId, meetingId, tracked: true, ct);       // 404
        await _access.EnsureCanManageAsync(projectId);                                // 403
        if (meeting.Status != ProjectMeetingStatus.ReadyForReview)
            throw new ProjectMeetingConflictException(
                meeting.Status == ProjectMeetingStatus.Completed ? FinishedMessage : NotReadMessage);   // 409

        var left = await _db.ProjectMeetingActions
            .Where(a => a.MeetingId == meetingId && a.State == ProjectMeetingActionState.Proposed)
            .ToListAsync(ct);
        foreach (var row in left) row.State = ProjectMeetingActionState.Skipped;
        meeting.Status = ProjectMeetingStatus.Completed;
        meeting.CompletedAt = UtcNow;

        await SaveAsync(ct);
        _logger.LogInformation("Meeting {MeetingId}: review finished, {Skipped} proposed action(s) skipped", meetingId, left.Count);
        return await BuildReviewAsync(access, meetingId, holdsActionItemsCreate, ct);
    }

    public async Task<MeetingReviewDto> ReopenAsync(Guid projectId, Guid meetingId, bool holdsActionItemsCreate, CancellationToken ct = default)
    {
        var access = await VisibleAsync(projectId);                                   // 404
        var meeting = await FindAsync(projectId, meetingId, tracked: true, ct);       // 404
        await _access.EnsureCanManageAsync(projectId);                                // 403
        ProjectContentRules.EnsureOpen(access.Status);                                // 409
        if (meeting.Status != ProjectMeetingStatus.Completed)
            throw new ProjectMeetingConflictException(
                HasReview(meeting.Status) ? NotFinishedMessage : NotReadMessage);    // 409

        meeting.Status = ProjectMeetingStatus.ReadyForReview;
        meeting.CompletedAt = null;
        await SaveAsync(ct);
        _logger.LogInformation("Meeting {MeetingId}: review re-opened", meetingId);
        return await BuildReviewAsync(access, meetingId, holdsActionItemsCreate, ct);
    }

    // ── Create the action items ──────────────────────────────────────────────

    private sealed record MeetingFacts(
        Guid Id, Guid ProjectId, Guid WorkspaceId, string Title, string? MeetingNumber, DateOnly MeetingDate);

    public async Task<MeetingConvertResultDto> ConvertAsync(
        Guid projectId, Guid meetingId, MeetingConvertRequestDto body, MeetingConvertHooks hooks, CancellationToken ct = default)
    {
        var userId = UserId;
        var (access, meeting) = await EditableAsync(projectId, meetingId, ct);       // 404, 403, 409, 409

        var chosen = (body.ActionIds ?? new List<Guid>()).Where(id => id != Guid.Empty).Distinct().ToList();
        if (chosen.Count == 0) throw new ProjectMeetingReviewException(NothingChosenMessage);
        if (chosen.Count > ProjectMeetingRules.MaxActionItems) throw new ProjectMeetingReviewException(TooManyChosenMessage);

        var today = await TodayAsync(access.WorkspaceId, ct);
        if (SourceDateProblem(meeting.MeetingDate, today) is { } dateProblem)
            throw new ProjectMeetingReviewException(dateProblem);                     // 400, the whole request

        var facts = new MeetingFacts(meeting.Id, projectId, access.WorkspaceId, meeting.Title, meeting.MeetingNumber, meeting.MeetingDate!.Value);
        var pool = await PoolIdsAsync(projectId);
        var ordered = await _db.ProjectMeetingActions.AsNoTracking()
            .Where(a => a.MeetingId == meetingId && chosen.Contains(a.Id))
            .OrderBy(a => a.SortOrder).ThenBy(a => a.Id)
            .Select(a => a.Id)
            .ToListAsync(ct);

        var results = new List<MeetingConvertRowDto>();
        foreach (var rowId in ordered)
            results.Add(await ConvertRowAsync(rowId, facts, pool, hooks, userId, ct));
        foreach (var unknown in chosen.Where(id => !ordered.Contains(id)))
            results.Add(Refused(unknown, new MeetingConvertRefusal(404, RowNotFoundMessage)));

        await CompleteIfNothingLeftAsync(meetingId, ct);

        var created = results.Count(r => r.Outcome == "created" && !r.AlreadyCreated);
        var refused = results.Count(r => r.Outcome == "refused");
        _logger.LogInformation(
            "Meeting {MeetingId}: {Created} action item(s) created, {Already} already created, {Refused} refused, by user {UserId}",
            meetingId, created, results.Count(r => r.AlreadyCreated), refused, userId);

        return new MeetingConvertResultDto
        {
            Results = results,
            Created = results.Count(r => r.Outcome == "created"),
            Refused = refused,
            Review = await BuildReviewAsync(access, meetingId, hooks.HoldsActionItemsCreate, ct),
        };
    }

    /// <summary>
    /// One row, in its own transaction with its state: claim it (Proposed → Created, its state a concurrency
    /// token — of two requests on one row exactly one gets past this, the other finds it created), create
    /// the item through the web create, link it, commit. A refusal rolls everything of the row back and
    /// leaves it Proposed with the reason.
    /// </summary>
    private async Task<MeetingConvertRowDto> ConvertRowAsync(
        Guid rowId, MeetingFacts meeting, HashSet<string> pool, MeetingConvertHooks hooks, string userId, CancellationToken ct)
    {
        Clear();
        var row = await _db.ProjectMeetingActions.FirstOrDefaultAsync(a => a.Id == rowId && a.MeetingId == meeting.Id, ct);
        if (row is null) return Refused(rowId, new MeetingConvertRefusal(404, RowNotFoundMessage));
        if (row.State == ProjectMeetingActionState.Created) return await AlreadyCreatedAsync(row, ct);
        if (row.State == ProjectMeetingActionState.Skipped) return Refused(rowId, new MeetingConvertRefusal(409, RowSkippedMessage));

        var assignees = AssigneeIds(row.AssigneeIdsJson);
        if (assignees.Any(id => !pool.Contains(id)))
            return await RecordRefusalAsync(rowId, new MeetingConvertRefusal(400, AssigneeNotInPoolMessage), ct);

        var dto = CreateDto(row, meeting, assignees);
        if (hooks.Validate(dto) is { } invalid)                                       // the web route's model validation
            return await RecordRefusalAsync(rowId, invalid, ct);

        await using var transaction = await BeginTransactionAsync(ct);
        row.State = ProjectMeetingActionState.Created;
        row.CreatedItemAt = UtcNow;
        row.LastError = null;
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            if (transaction is not null) await transaction.RollbackAsync(ct);
            Clear();
            var now = await _db.ProjectMeetingActions.AsNoTracking().FirstOrDefaultAsync(a => a.Id == rowId, ct);
            return now is { State: ProjectMeetingActionState.Created }
                ? await AlreadyCreatedAsync(now, ct)
                : Refused(rowId, new MeetingConvertRefusal(409, ProjectMeetingRules.ChangedMeanwhileMessage));
        }

        ActionItemResponseDto created;
        try
        {
            created = await _actionItems.CreateAsync(dto, userId, ct);
            row.CreatedActionItemId = created.Id;
            await _db.SaveChangesAsync(ct);
            if (transaction is not null) await transaction.CommitAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (transaction is not null) await transaction.RollbackAsync(ct);
            var refusal = hooks.RefusalOf(ex);
            if (refusal.Status >= 500)
                _logger.LogError("Meeting {MeetingId}: creating the action item of proposed action {ActionId} failed ({Kind}) {StackTrace}",
                    meeting.Id, rowId, ex.GetType().Name, ex.StackTrace);
            return await RecordRefusalAsync(rowId, refusal, ct, undoClaim: true);
        }

        return new MeetingConvertRowDto
        {
            ActionId = rowId, Outcome = "created", ActionItemId = created.Id, ActionItemCode = created.ActionId,
        };
    }

    /// <summary>The web create DTO of a row, as the web form would send it, plus the meeting as its source.</summary>
    private static ActionItemCreateDto CreateDto(ProjectMeetingAction row, MeetingFacts meeting, List<string> assignees) => new()
    {
        Title           = row.Title,
        Description     = row.Description ?? string.Empty,
        WorkspaceId     = meeting.WorkspaceId,
        ProjectId       = meeting.ProjectId,
        MilestoneId     = row.MilestoneId,                                            // none → the General milestone
        AssigneeIds     = assignees,
        Priority        = row.Priority,
        Status          = StatusFor(row.ExtractedStatus),                             // Q10
        StartDate       = row.PlannedStart is { } start ? Day(start) : null,
        DueDate         = row.PlannedEnd is { } end ? Day(end) : default,             // none → the web route's "required"
        Source          = ActionSource.Meeting,
        SourceReference = SourceReference(meeting.MeetingNumber, meeting.Title),
        SourceDate      = Day(meeting.MeetingDate),
    };

    /// <summary>
    /// Writes the reason on the row and answers the refusal. <paramref name="undoClaim"/>: without a database
    /// transaction (the tests' InMemory store) the claim was saved — it is put back here; on SQL Server the
    /// rollback already did, and a row another request created meanwhile is answered as created.
    /// </summary>
    private async Task<MeetingConvertRowDto> RecordRefusalAsync(
        Guid rowId, MeetingConvertRefusal refusal, CancellationToken ct, bool undoClaim = false)
    {
        Clear();
        var row = await _db.ProjectMeetingActions.FirstOrDefaultAsync(a => a.Id == rowId, ct);
        if (row is null) return Refused(rowId, refusal);
        if (row.State == ProjectMeetingActionState.Created)
        {
            if (!(undoClaim && row.CreatedActionItemId is null)) return await AlreadyCreatedAsync(row, ct);
            row.State = ProjectMeetingActionState.Proposed;
            row.CreatedItemAt = null;
        }

        row.LastError = ProjectMeetingRules.Cut(refusal.Message, ProjectMeetingRules.LastErrorMax);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            Clear();                                                                  // changed meanwhile: its change stands
        }
        _logger.LogInformation("Meeting proposed action {ActionId}: create refused ({Status})", rowId, refusal.Status);
        return Refused(rowId, refusal);
    }

    private async Task<MeetingConvertRowDto> AlreadyCreatedAsync(ProjectMeetingAction row, CancellationToken ct) => new()
    {
        ActionId = row.Id,
        Outcome = "created",
        AlreadyCreated = true,
        ActionItemId = row.CreatedActionItemId,
        ActionItemCode = row.CreatedActionItemId is { } id
            ? await _db.ActionItems.AsNoTracking().Where(i => i.Id == id).Select(i => i.ActionId).FirstOrDefaultAsync(ct)
            : null,
    };

    private static MeetingConvertRowDto Refused(Guid rowId, MeetingConvertRefusal refusal) => new()
    {
        ActionId = rowId,
        Outcome = "refused",
        Status = refusal.Status,
        Message = refusal.Message,
        Errors = refusal.Errors?.ToDictionary(kv => kv.Key, kv => kv.Value),
    };

    /// <summary>The meeting is finished once none of its proposed actions is left proposed.</summary>
    private async Task CompleteIfNothingLeftAsync(Guid meetingId, CancellationToken ct)
    {
        Clear();
        var meeting = await _db.ProjectMeetings.FirstOrDefaultAsync(m => m.Id == meetingId, ct);
        if (meeting is not { Status: ProjectMeetingStatus.ReadyForReview }) return;
        var states = await _db.ProjectMeetingActions.AsNoTracking()
            .Where(a => a.MeetingId == meetingId).Select(a => a.State).ToListAsync(ct);
        if (states.Count == 0 || states.Contains(ProjectMeetingActionState.Proposed)) return;

        meeting.Status = ProjectMeetingStatus.Completed;
        meeting.CompletedAt = UtcNow;
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            Clear();                                                                  // another request changed it first
        }
    }

    // ── Where an item came from ──────────────────────────────────────────────

    public async Task<ActionItemMeetingDto> GetItemMeetingAsync(Guid actionItemId, CancellationToken ct = default)
    {
        // The item through its own query filters, its row through the meeting's (which follow the project
        // and the meeting's removal): every case that is not a visible meeting gets the same 404.
        if (!await _db.ActionItems.AsNoTracking().AnyAsync(i => i.Id == actionItemId, ct))
            throw new KeyNotFoundException(NoMeetingMessage);

        var found = await _db.ProjectMeetingActions.AsNoTracking()
            .Where(a => a.CreatedActionItemId == actionItemId && a.State == ProjectMeetingActionState.Created)
            .OrderBy(a => a.CreatedItemAt).ThenBy(a => a.Id)
            .Select(a => new
            {
                a.MeetingId, a.ExtractedNumber, a.Meeting.ProjectId, a.Meeting.Title, a.Meeting.MeetingNumber,
                a.Meeting.MeetingDate, a.Meeting.Status,
            })
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException(NoMeetingMessage);
        var project = await _db.Projects.AsNoTracking()
            .Where(p => p.Id == found.ProjectId)
            .Select(p => new { p.ProjectCode, p.Name })
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException(NoMeetingMessage);

        return new ActionItemMeetingDto
        {
            ActionItemId = actionItemId,
            MeetingId = found.MeetingId,
            ProjectId = found.ProjectId,
            ProjectCode = project.ProjectCode,
            ProjectName = project.Name,
            Title = found.Title,
            MeetingNumber = found.MeetingNumber,
            MeetingDate = found.MeetingDate,
            Status = found.Status,
            ActionNumber = found.ExtractedNumber,
            Url = ProjectMeetingRules.MeetingUrl(found.ProjectId, found.MeetingId),
        };
    }

    // ── The review as it stands ──────────────────────────────────────────────

    private sealed record TrackedItem(Guid Id, string Code, string Title);

    private async Task<MeetingReviewDto> BuildReviewAsync(ProjectAccess access, Guid meetingId, bool holdsActionItemsCreate, CancellationToken ct)
    {
        Clear();
        var projectId = access.ProjectId;
        var meeting = await _db.ProjectMeetings.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == meetingId && m.ProjectId == projectId, ct)
            ?? throw new KeyNotFoundException($"Meeting {meetingId} not found.");
        var project = await _db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => new { p.PlannedStartDate, p.PlannedEndDate })
            .FirstAsync(ct);
        var rows = await _db.ProjectMeetingActions.AsNoTracking()
            .Where(a => a.MeetingId == meetingId)
            .OrderBy(a => a.SortOrder).ThenBy(a => a.Id)
            .ToListAsync(ct);
        var milestones = await _db.Milestones.AsNoTracking()
            .Where(m => m.ProjectId == projectId)
            .OrderBy(m => m.IsGeneral).ThenBy(m => m.SequenceOrder).ThenBy(m => m.PlannedStartDate).ThenBy(m => m.MilestoneCode)
            .ToListAsync(ct);

        var pool = await _people.GetAssignableUsersAsync(projectId);                 // called once
        var poolIds = pool.Select(u => u.UserId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var people = await PoolPeopleAsync(pool, ct);
        var attendees = (CheckedMinutes.FromJson(meeting.ExtractionJson)?.Attendees ?? Array.Empty<CheckedAttendee>())
            .Select(a => new OwnerAttendee(a.Name, a.EmployeeNumber))
            .ToList();
        var today = await TodayAsync(access.WorkspaceId, ct);
        var tracked = await TrackedAsync(projectId, meetingId, ct);
        var createdIds = rows.Where(r => r.CreatedActionItemId != null).Select(r => r.CreatedActionItemId!.Value).ToList();
        var createdCodes = createdIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await _db.ActionItems.AsNoTracking()
                .Where(i => createdIds.Contains(i.Id))
                .Select(i => new { i.Id, i.ActionId })
                .ToDictionaryAsync(i => i.Id, i => i.ActionId, ct);

        var (proposed, created, skipped) = ProjectMeetingRules.CountStates(rows.Select(r => r.State));
        var review = new MeetingReviewDto
        {
            MeetingId = meeting.Id,
            ProjectId = projectId,
            Status = meeting.Status,
            Title = meeting.Title,
            MeetingNumber = meeting.MeetingNumber,
            MeetingDate = meeting.MeetingDate,
            SourceReference = SourceReference(meeting.MeetingNumber, meeting.Title),
            SourceDateProblem = SourceDateProblem(meeting.MeetingDate, today),
            Today = today,
            CanEdit = CanEdit(access, meeting.Status),
            CanConvert = CanConvert(access, meeting.Status, holdsActionItemsCreate),
            CanComplete = CanComplete(access, meeting.Status),
            CanReopen = CanReopen(access, meeting.Status),
            ClosedReason = ProjectContentRules.ClosedReason(access.Status),
            ProposedCount = proposed,
            CreatedCount = created,
            SkippedCount = skipped,
            Milestones = milestones.Select(m => new MeetingReviewMilestoneDto
            {
                Id = m.Id, MilestoneCode = m.MilestoneCode, Name = m.Name, IsGeneral = m.IsGeneral,
                PlannedStart = DateOnly.FromDateTime(m.PlannedStartDate), PlannedDue = DateOnly.FromDateTime(m.PlannedDueDate),
            }).ToList(),
            AssignableUsers = pool,
        };

        foreach (var row in rows)
        {
            var dto = ActionDto(row);
            if (row.CreatedActionItemId is { } itemId && createdCodes.TryGetValue(itemId, out var code))
                dto.CreatedActionItemCode = code;

            if (row.State != ProjectMeetingActionState.Created)
            {
                var parts = MeetingOwnerMatcher.Match(row.ExtractedOwner, people, attendees);
                dto.OwnerSuggestions = parts.Select(p => new OwnerSuggestionDto
                {
                    Text = p.Text,
                    Kind = p.Kind switch
                    {
                        OwnerMatchKind.Match => "match",
                        OwnerMatchKind.Candidates => "candidates",
                        OwnerMatchKind.Department => "department",
                        _ => "none",
                    },
                    MatchedBy = p.MatchedBy,
                    Users = p.Users.Select(u => new OwnerCandidateDto { UserId = u.UserId, UserName = u.UserName, Email = u.Email }).ToList(),
                }).ToList();
                dto.SuggestedAssigneeIds = MeetingOwnerMatcher.PreSelected(parts).ToList();
                dto.Flags = await FlagsAsync(row, dto.AssigneeIds, poolIds, milestones, project.PlannedStartDate, project.PlannedEndDate,
                    access.WorkspaceId, today, tracked, ct);
                dto.StartsTicked = row.State == ProjectMeetingActionState.Proposed
                                   && !dto.Flags.Blocked && !dto.Flags.CompletedInMinutes && dto.Flags.PossiblyTracked is null;
            }
            review.Actions.Add(dto);
        }
        return review;
    }

    private async Task<MeetingActionFlagsDto> FlagsAsync(
        ProjectMeetingAction row, List<string> assignees, HashSet<string> poolIds, List<Milestone> milestones,
        DateTime projectStart, DateTime projectEnd, Guid workspaceId, DateOnly today,
        IReadOnlyDictionary<string, TrackedItem> tracked, CancellationToken ct)
    {
        var flags = new MeetingActionFlagsDto
        {
            NeedsDate = row.PlannedEnd is null,
            NeedsAssignee = assignees.Count == 0,
            AssigneeNotInPool = assignees.Any(id => !poolIds.Contains(id)),
            CompletedInMinutes = CompletedInMinutes(row.ExtractedStatus),
        };

        var milestone = row.MilestoneId is { } mid ? milestones.FirstOrDefault(m => m.Id == mid) : null;
        if (row.MilestoneId is not null && milestone is null)
            flags.MilestoneUnavailable = ActionItemService.MilestoneOfAnotherProject;   // the create's own message

        if (row.PlannedEnd is { } endDay)
        {
            DateTime? start = row.PlannedStart is { } s ? Day(s) : null;
            var end = Day(endDay);
            try
            {
                // The working-day rule itself, with the create's own field names.
                await _calendars.EnsureWorkingDaysAsync(workspaceId, new[]
                {
                    WorkingDateCheck.New("Planned start", start),
                    WorkingDateCheck.New("Planned end", end),
                }, ct);
            }
            catch (NonWorkingDateException ex)
            {
                flags.NonWorkingDate = ex.Message;
            }

            // The planned-date rule: inside the named milestone; without one (or in the General one) inside the project.
            if (flags.MilestoneUnavailable is null)
                flags.OutsideMilestone = milestone is { IsGeneral: false }
                    ? PlannedDateRules.ItemProblem(start, end, GeneralMilestone.Ref(milestone))
                    : PlannedDateRules.ItemOutsideProjectProblem(start, end, projectStart, projectEnd);

            flags.PastDate = endDay < today;
        }

        foreach (var key in new[] { TrackingKey(row.ExtractedDescription ?? row.Title), TrackingKey(row.Title) })
        {
            if (key.Length > 0 && tracked.TryGetValue(key, out var item))
            {
                flags.PossiblyTracked = new PossiblyTrackedDto { ActionItemId = item.Id, ActionItemCode = item.Code, Title = item.Title };
                break;
            }
        }

        flags.Blocked = flags.NeedsDate || flags.NeedsAssignee || flags.AssigneeNotInPool
                        || flags.NonWorkingDate is not null || flags.OutsideMilestone is not null
                        || flags.MilestoneUnavailable is not null;
        return flags;
    }

    /// <summary>
    /// Q12: the texts of the action items already created from other meetings of this project — removed
    /// meetings included, their items being still tracked. Only rows of this project, which the caller has
    /// been found to see, are read without the meeting filter; each item is read through its own filters, so
    /// a hidden or deleted item is never named.
    /// </summary>
    private async Task<IReadOnlyDictionary<string, TrackedItem>> TrackedAsync(Guid projectId, Guid meetingId, CancellationToken ct)
    {
        var others = await _db.ProjectMeetingActions.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.Meeting.ProjectId == projectId && a.MeetingId != meetingId
                        && a.State == ProjectMeetingActionState.Created && a.CreatedActionItemId != null)
            .Select(a => new { a.ExtractedDescription, a.Title, ItemId = a.CreatedActionItemId!.Value })
            .ToListAsync(ct);
        if (others.Count == 0) return new Dictionary<string, TrackedItem>();

        var ids = others.Select(o => o.ItemId).Distinct().ToList();
        var items = await _db.ActionItems.AsNoTracking()
            .Where(i => ids.Contains(i.Id))
            .Select(i => new TrackedItem(i.Id, i.ActionId, i.Title))
            .ToListAsync(ct);
        var byId = items.ToDictionary(i => i.Id);

        var keys = new Dictionary<string, TrackedItem>(StringComparer.Ordinal);
        foreach (var other in others.OrderBy(o => byId.TryGetValue(o.ItemId, out var i) ? i.Code : string.Empty, StringComparer.Ordinal))
        {
            if (!byId.TryGetValue(other.ItemId, out var item)) continue;
            foreach (var key in new[] { TrackingKey(other.ExtractedDescription ?? other.Title), TrackingKey(other.Title), TrackingKey(item.Title) })
                if (key.Length > 0) keys.TryAdd(key, item);
        }
        return keys;
    }

    /// <summary>
    /// The pool with every name the application knows for each person: the account's names and the HR record's
    /// English and Arabic names and employee numbers (by e-mail). Without the HR table the account's names only.
    /// </summary>
    private async Task<List<OwnerPoolPerson>> PoolPeopleAsync(List<AssignableUserDto> pool, CancellationToken ct)
    {
        if (pool.Count == 0) return new List<OwnerPoolPerson>();
        var ids = pool.Select(p => p.UserId).ToList();
        var accounts = await _db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName })
            .ToListAsync(ct);
        var accountById = accounts.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);

        var hr = await HrNamesAsync(pool.Select(p => p.Email).ToList(), ct);
        return pool.Select(p =>
        {
            var names = new List<string?> { p.UserName };
            if (accountById.TryGetValue(p.UserId, out var a))
                names.AddRange(new[] { a.DisplayName, $"{a.FirstName} {a.LastName}" });
            var email = Email(p.Email);
            var records = email is null ? new List<HrName>() : hr.Where(h => h.Email == email).ToList();
            names.AddRange(records.SelectMany(r => new[] { r.EnglishName, r.ArabicName, $"{r.FirstName} {r.LastName}" }));
            return new OwnerPoolPerson(
                p.UserId, p.UserName, p.Email,
                names.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).Distinct(StringComparer.Ordinal).ToList(),
                records.Select(r => r.EmployeeNumber).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).Distinct().ToList());
        }).ToList();
    }

    private sealed record HrName(string Email, string? EmployeeNumber, string? EnglishName, string? ArabicName, string? FirstName, string? LastName);

    private async Task<List<HrName>> HrNamesAsync(List<string> emails, CancellationToken ct)
    {
        var wanted = emails.Select(Email).Where(e => e is not null).Select(e => e!).Distinct().ToList();
        if (wanted.Count == 0) return new List<HrName>();
        try
        {
            var rows = await _db.KuEmployeeInfo.AsNoTracking()
                .Where(e => e.EmailAddress != null && wanted.Contains(e.EmailAddress.Trim().ToLower()))
                .Select(e => new { e.EmailAddress, e.EmpNo, e.EmployeeName, e.EmployeeArabicName, e.FirstName, e.LastName })
                .ToListAsync(ct);
            return rows.Select(r => new HrName(Email(r.EmailAddress)!, r.EmpNo, r.EmployeeName, r.EmployeeArabicName, r.FirstName, r.LastName)).ToList();
        }
        catch (DbException ex)
        {
            // The HR copy is missing on this database: the account's names still match.
            _logger.LogWarning("Owner matching without HR names ({Kind})", ex.GetType().Name);
            Clear();
            return new List<HrName>();
        }
    }

    private static string? Email(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    private static MeetingReviewActionDto ActionDto(ProjectMeetingAction a) => new()
    {
        Id = a.Id,
        SortOrder = a.SortOrder,
        ExtractedNumber = a.ExtractedNumber,
        ExtractedDescription = a.ExtractedDescription,
        ExtractedOwner = a.ExtractedOwner,
        ExtractedDueDate = a.ExtractedDueDate,
        ExtractedStatus = a.ExtractedStatus,
        ExtractedStatusLabel = MeetingLabels.ActionStatus(a.ExtractedStatus),
        ExtractedPriority = a.ExtractedPriority,
        ExtractedNotes = a.ExtractedNotes,
        RelatedDiscussionItem = a.RelatedDiscussionItem,
        Title = a.Title,
        Description = a.Description,
        AssigneeIds = AssigneeIds(a.AssigneeIdsJson),
        PlannedStart = a.PlannedStart,
        PlannedEnd = a.PlannedEnd,
        Priority = a.Priority,
        MilestoneId = a.MilestoneId,
        State = a.State,
        CreatedActionItemId = a.CreatedActionItemId,
        CreatedItemAt = a.CreatedItemAt,
        LastError = a.LastError,
    };

    // ── Checks and helpers ───────────────────────────────────────────────────

    private async Task<ProjectAccess> VisibleAsync(Guid projectId) =>
        await _access.GetAsync(projectId) ?? throw new KeyNotFoundException($"Project {projectId} not found.");

    /// <summary>A live meeting of the project, through the query filter (404 otherwise).</summary>
    private async Task<ProjectMeeting> FindAsync(Guid projectId, Guid meetingId, bool tracked, CancellationToken ct)
    {
        var query = tracked ? _db.ProjectMeetings : _db.ProjectMeetings.AsNoTracking();
        return await query.FirstOrDefaultAsync(m => m.Id == meetingId && m.ProjectId == projectId, ct)
               ?? throw new KeyNotFoundException($"Meeting {meetingId} not found.");
    }

    private async Task<ProjectMeetingAction> FindRowAsync(Guid meetingId, Guid actionId, CancellationToken ct) =>
        await _db.ProjectMeetingActions.FirstOrDefaultAsync(a => a.Id == actionId && a.MeetingId == meetingId, ct)
        ?? throw new KeyNotFoundException(RowNotFoundMessage);

    /// <summary>
    /// A review write: the project seen (404), the meeting one of its live ones (404), the manage right (403),
    /// the project accepting items (409, the project rules' reason), the meeting ready for review (409).
    /// </summary>
    private async Task<(ProjectAccess Access, ProjectMeeting Meeting)> EditableAsync(Guid projectId, Guid meetingId, CancellationToken ct)
    {
        var access = await VisibleAsync(projectId);
        var meeting = await FindAsync(projectId, meetingId, tracked: true, ct);
        await _access.EnsureCanManageAsync(projectId);
        ProjectContentRules.EnsureOpen(access.Status);
        if (meeting.Status != ProjectMeetingStatus.ReadyForReview)
            throw new ProjectMeetingConflictException(meeting.Status == ProjectMeetingStatus.Completed ? FinishedMessage : NotReadMessage);
        return (access, meeting);
    }

    /// <summary>The project's assignable pool (the reviewer's and the convert's check), by user id.</summary>
    private async Task<HashSet<string>> PoolIdsAsync(Guid projectId) =>
        (await _people.GetAssignableUsersAsync(projectId)).Select(u => u.UserId).ToHashSet(StringComparer.OrdinalIgnoreCase);

    private async Task<DateOnly> TodayAsync(Guid workspaceId, CancellationToken ct) =>
        DateOnly.FromDateTime(await ActionItemActualDates.TodayForWorkspaceAsync(_calendars, workspaceId, ct));

    /// <summary>A text field as plain text; over its column's length → 400 (never cut silently).</summary>
    private static string? Field(string? value, int max, string label, bool multiline)
    {
        var text = multiline ? ProjectMeetingRules.Text(value, int.MaxValue) : ProjectMeetingRules.Line(value, int.MaxValue);
        if (text is not null && text.Length > max) throw new ProjectMeetingReviewException(TooLongMessage(label, max));
        return text;
    }

    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            Clear();
            throw new ProjectMeetingConflictException(ProjectMeetingRules.ChangedMeanwhileMessage);
        }
    }

    private static List<string> AssigneeIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new List<string>();
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>(); }
        catch (JsonException) { return new List<string>(); }
    }

    /// <summary>Forgets every tracked entity: a refused row must leave nothing behind for the next save.</summary>
    private void Clear()
    {
        if (_db is DbContext context) context.ChangeTracker.Clear();
    }

    /// <summary>A database transaction on a real database (as CM-1 and O-2 open one); none on the tests' InMemory store.</summary>
    private async Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken ct) =>
        _db is DbContext context
        && context.Database.ProviderName != "Microsoft.EntityFrameworkCore.InMemory"
        && context.Database.CurrentTransaction is null
            ? await context.Database.BeginTransactionAsync(ct)
            : null;
}
