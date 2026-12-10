using System.Text.Json;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.ProjectDecisions.Services;
using ActionTracker.Application.Features.ProjectMeetings.DTOs;
using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Application.Features.ProjectMeetings.Services;

/// <summary>
/// The meetings of a project and the import of their minutes (WO-2026-14 MM-2). Reads go through the
/// meeting query filter (it follows the project's); every write is guarded by
/// <see cref="IProjectAccessService"/> and <see cref="ProjectContentRules"/> — this feature adds no
/// right. The upload stores the file and queues the extraction; it never waits for the document
/// service. Logs carry ids, counts and kinds only — nothing of a document.
/// </summary>
public sealed class ProjectMeetingService : IProjectMeetingService
{
    private readonly IAppDbContext _db;
    private readonly IDocumentAiConfigService _documentAi;
    private readonly IProjectMeetingImportLock _importLock;
    private readonly IMeetingExtractionQueue _queue;
    private readonly ILogger<ProjectMeetingService> _logger;
    private readonly TimeProvider _clock;
    private readonly IProjectAccessService _access;

    public ProjectMeetingService(
        IAppDbContext db,
        IDocumentAiConfigService documentAi,
        IProjectMeetingImportLock importLock,
        IMeetingExtractionQueue queue,
        ILogger<ProjectMeetingService> logger,
        TimeProvider? clock = null)
    {
        _db         = db;
        _documentAi = documentAi;
        _importLock = importLock;
        _queue      = queue;
        _logger     = logger;
        _clock      = clock ?? TimeProvider.System;
        _access     = new ProjectAccessService(db);
    }

    private DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;

    // ── Read ─────────────────────────────────────────────────────────────────

    public async Task<ProjectMeetingListDto> GetListAsync(Guid projectId, string userId, CancellationToken ct = default)
    {
        var access = await VisibleAsync(projectId);
        await SweepStaleAsync(projectId, ct);

        var rows = await _db.ProjectMeetings.AsNoTracking()
            .Where(m => m.ProjectId == projectId)
            .Select(SummaryRow)
            .ToListAsync(ct);
        var files = await FilesAsync(rows.Select(r => r.Id).ToList(), ct);

        return new ProjectMeetingListDto
        {
            Items = rows
                .OrderByDescending(r => r.MeetingDate ?? DateOnly.FromDateTime(r.CreatedAt))
                .ThenByDescending(r => r.CreatedAt)
                .ThenBy(r => r.Id)
                .Select(r => ToSummary(new ProjectMeetingSummaryDto(), r, access, userId, files))
                .ToList(),
            CanImport = ProjectMeetingRules.CanImport(access),
            ClosedReason = access.CanManage ? ProjectContentRules.ClosedReason(access.Status) : null,
        };
    }

    public async Task<ProjectMeetingDetailDto> GetAsync(Guid projectId, Guid meetingId, string userId, CancellationToken ct = default)
    {
        var access = await VisibleAsync(projectId);
        await SweepStaleAsync(projectId, ct);
        return await LoadDetailAsync(access, meetingId, userId, ct);
    }

    // ── Upload, retry, delete ────────────────────────────────────────────────

    public async Task<ProjectMeetingDetailDto> UploadAsync(
        Guid projectId, IFormFile? file, ProjectMeetingUploadDto form, string userId, CancellationToken ct = default)
    {
        var settings = await _documentAi.EnsureAvailableAsync(ct);          // 503
        var access = await VisibleAsync(projectId);                          // 404
        await _access.EnsureCanManageAsync(projectId);                       // 403
        ProjectContentRules.EnsureOpen(access.Status);                       // 409

        var now = UtcNow;
        Guid meetingId;
        await using (var claim = await _importLock.AcquireAsync(projectId, userId, ct))
        {
            await SweepStaleAsync(projectId, ct);
            await EnsureNoImportInProgressAsync(projectId, exceptMeetingId: null, now, ct);                     // 409
            await EnsureWithinLimitAsync(userId, settings.ImportsPerUserPerHour, exceptMeetingId: null, now, ct); // 429

            var content = await ReadFileAsync(file, ct);                                                          // 400
            var sha = ProjectMeetingRules.Sha256Hex(content);
            if (!form.ConfirmDuplicate)
                await EnsureNotDuplicateAsync(projectId, sha, ct);                                                // 409

            var fileName = StoredFileName(file!.FileName);
            var uploadTitle = ProjectMeetingRules.Line(form.Title, ProjectMeetingRules.TitleMax);
            var meeting = new ProjectMeeting
            {
                Id               = Guid.NewGuid(),
                ProjectId        = projectId,
                UploadTitle      = uploadTitle,
                Title            = uploadTitle ?? FileTitle(fileName),
                FileSha256       = sha,
                UploadedByUserId = userId,
                CreatedAt        = now,
                AttemptCount     = 1,
            };
            ProjectMeetingRules.ResetForAttempt(meeting, now);

            _db.ProjectMeetings.Add(meeting);
            _db.Documents.Add(new Document
            {
                Id                = Guid.NewGuid(),
                Name              = meeting.Title,
                FileName          = fileName,
                ContentType       = file.ContentType,
                FileSize          = content.LongLength,
                Content           = content,
                RelatedEntityType = DocumentEntityTypes.ProjectMeeting,
                RelatedEntityId   = meeting.Id,
                UploadedByUserId  = userId,
                CreatedAt         = now,
            });
            await _db.SaveChangesAsync(ct);
            await claim.CommitAsync(ct);
            meetingId = meeting.Id;
        }

        _logger.LogInformation(
            "Meeting {MeetingId} of project {ProjectId}: minutes stored ({Bytes} bytes), extraction attempt 1 queued",
            meetingId, projectId, file.Length);
        await QueueAsync(meetingId, attempt: 1, ct);
        return await LoadDetailAsync(access, meetingId, userId, ct);
    }

    public async Task<ProjectMeetingDetailDto> RetryAsync(Guid projectId, Guid meetingId, string userId, CancellationToken ct = default)
    {
        var settings = await _documentAi.EnsureAvailableAsync(ct);          // 503
        var access = await VisibleAsync(projectId);                          // 404
        _ = await FindAsync(projectId, meetingId, ct);                       // 404
        await _access.EnsureCanManageAsync(projectId);                       // 403
        ProjectContentRules.EnsureOpen(access.Status);                       // 409

        var now = UtcNow;
        int attempt;
        await using (var claim = await _importLock.AcquireAsync(projectId, userId, ct))
        {
            await SweepStaleAsync(projectId, ct);
            var meeting = await FindAsync(projectId, meetingId, ct);
            if (!string.Equals(meeting.UploadedByUserId, userId, StringComparison.OrdinalIgnoreCase))
                throw new ProjectAccessDeniedException(ProjectMeetingRules.RetryUploaderOnlyMessage);           // 403
            if (meeting.Status != ProjectMeetingStatus.Failed)
                throw new ProjectMeetingConflictException(ProjectMeetingRules.RetryNotFailedMessage);           // 409

            await EnsureNoImportInProgressAsync(projectId, meetingId, now, ct);                                 // 409
            await EnsureWithinLimitAsync(userId, settings.ImportsPerUserPerHour, meetingId, now, ct);           // 429

            ProjectMeetingRules.ResetForAttempt(meeting, now);
            meeting.AttemptCount++;
            attempt = meeting.AttemptCount;
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ProjectMeetingConflictException(ProjectMeetingRules.ChangedMeanwhileMessage);
            }
            await claim.CommitAsync(ct);
        }

        _logger.LogInformation("Meeting {MeetingId} of project {ProjectId}: extraction attempt {Attempt} queued (retry)",
            meetingId, projectId, attempt);
        await QueueAsync(meetingId, attempt, ct);
        return await LoadDetailAsync(access, meetingId, userId, ct);
    }

    public async Task DeleteAsync(Guid projectId, Guid meetingId, string userId, CancellationToken ct = default)
    {
        await VisibleAsync(projectId);                                       // 404
        var meeting = await FindAsync(projectId, meetingId, ct);             // 404
        await _access.EnsureCanManageAsync(projectId);                       // 403

        meeting.IsDeleted = true;
        meeting.DeletedAt = UtcNow;
        meeting.DeletedByUserId = userId;
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ProjectMeetingConflictException(ProjectMeetingRules.ChangedMeanwhileMessage);
        }
        _logger.LogInformation("Meeting {MeetingId} of project {ProjectId} removed", meetingId, projectId);
    }

    // ── Checks ───────────────────────────────────────────────────────────────

    private async Task<ProjectAccess> VisibleAsync(Guid projectId) =>
        await _access.GetAsync(projectId) ?? throw new KeyNotFoundException($"Project {projectId} not found.");

    /// <summary>A live meeting of the project, tracked — through the query filter (404 otherwise).</summary>
    private async Task<ProjectMeeting> FindAsync(Guid projectId, Guid meetingId, CancellationToken ct) =>
        await _db.ProjectMeetings.FirstOrDefaultAsync(m => m.Id == meetingId && m.ProjectId == projectId, ct)
        ?? throw new KeyNotFoundException($"Meeting {meetingId} not found.");

    private async Task EnsureNoImportInProgressAsync(Guid projectId, Guid? exceptMeetingId, DateTime now, CancellationToken ct)
    {
        var staleBefore = now - ProjectMeetingRules.StaleAfter;
        var running = await _db.ProjectMeetings.AnyAsync(m =>
            m.ProjectId == projectId
            && m.Status == ProjectMeetingStatus.Processing
            && m.AttemptStartedAt > staleBefore
            && (exceptMeetingId == null || m.Id != exceptMeetingId), ct);
        if (running) throw new ProjectMeetingConflictException(ProjectMeetingRules.InProgressMessage);
    }

    /// <summary>
    /// Q13: the caller's imports whose attempt started in the last hour — on every project, removed
    /// meetings included (removing one does not give an import back). Only the caller's own rows are
    /// counted, so the filter's visibility is not needed; nothing of them is returned.
    /// </summary>
    private async Task EnsureWithinLimitAsync(string userId, int limit, Guid? exceptMeetingId, DateTime now, CancellationToken ct)
    {
        var since = now - ProjectMeetingRules.LimitWindow;
        var starts = await _db.ProjectMeetings.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.UploadedByUserId == userId && m.AttemptStartedAt > since
                        && (exceptMeetingId == null || m.Id != exceptMeetingId))
            .Select(m => m.AttemptStartedAt)
            .ToListAsync(ct);
        if (starts.Count >= limit)
            throw new ProjectMeetingLimitException(limit, ProjectMeetingRules.LimitFreesAt(starts.Min()));
    }

    private static async Task<byte[]> ReadFileAsync(IFormFile? file, CancellationToken ct)
    {
        if (file is null)
            throw new ProjectMeetingFileException(ProjectMeetingRules.FileMissingMessage);
        if (file.Length > Documents.Services.DocumentService.MaxFileSizeBytes)
            throw new ProjectMeetingFileException(ProjectMeetingRules.FileSizeMessage);

        using var copy = new MemoryStream((int)Math.Max(0, file.Length));
        await file.CopyToAsync(copy, ct);
        var content = copy.ToArray();

        var problem = ProjectMeetingRules.FileProblem(file.FileName, file.ContentType, content.LongLength,
            content.AsSpan(0, Math.Min(8, content.Length)));
        if (problem is not null) throw new ProjectMeetingFileException(problem);
        return content;
    }

    private async Task EnsureNotDuplicateAsync(Guid projectId, string sha, CancellationToken ct)
    {
        var earlier = await _db.ProjectMeetings.AsNoTracking()
            .Where(m => m.ProjectId == projectId && m.FileSha256 == sha)
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => new
            {
                m.Id, m.CreatedAt,
                m.UploadedBy.DisplayName, m.UploadedBy.FirstName, m.UploadedBy.LastName, m.UploadedBy.Email,
            })
            .FirstOrDefaultAsync(ct);
        if (earlier is not null)
            throw new ProjectMeetingDuplicateFileException(earlier.Id,
                ProjectDecisionService.PersonName(earlier.DisplayName, earlier.FirstName, earlier.LastName, earlier.Email),
                earlier.CreatedAt);
    }

    /// <summary>
    /// A meeting still Processing long after its attempt started (<see cref="ProjectMeetingRules.StaleAfter"/>)
    /// had its job stop without an outcome: it becomes Failed (time-out) so Retry is offered. A
    /// change made by the job at the same moment wins.
    /// </summary>
    private async Task SweepStaleAsync(Guid projectId, CancellationToken ct)
    {
        var staleBefore = UtcNow - ProjectMeetingRules.StaleAfter;
        var stale = await _db.ProjectMeetings
            .Where(m => m.ProjectId == projectId && m.Status == ProjectMeetingStatus.Processing && m.AttemptStartedAt <= staleBefore)
            .ToListAsync(ct);
        foreach (var meeting in stale)
        {
            ProjectMeetingRules.MarkFailed(meeting, ProjectMeetingRules.Kinds.WaitExceeded);
            try
            {
                await _db.SaveChangesAsync(ct);
                _logger.LogWarning("Meeting {MeetingId}: the import stopped without an outcome, marked failed", meeting.Id);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                // The job changed it at the same moment: its change stands; this one is dropped.
                foreach (var entry in ex.Entries) entry.State = EntityState.Detached;
            }
        }
    }

    private async Task QueueAsync(Guid meetingId, int attempt, CancellationToken ct)
    {
        try
        {
            _queue.Enqueue(meetingId, attempt);
        }
        catch (Exception ex)
        {
            _logger.LogError("Meeting {MeetingId}: extraction attempt {Attempt} could not be queued ({Error})",
                meetingId, attempt, ex.GetType().Name);
            var meeting = await _db.ProjectMeetings.FirstOrDefaultAsync(m => m.Id == meetingId, ct);
            if (meeting is { Status: ProjectMeetingStatus.Processing } && meeting.AttemptCount == attempt)
            {
                ProjectMeetingRules.MarkFailed(meeting, ProjectMeetingRules.Kinds.NotQueued);
                await _db.SaveChangesAsync(ct);
            }
        }
    }

    /// <summary>The stored file name: the name without its path, cut to the column (500).</summary>
    private static string StoredFileName(string fileName)
    {
        var name = Path.GetFileName(fileName.Replace('\\', '/'));
        var ext = ProjectMeetingRules.Extension(name) ?? string.Empty;
        return name.Length <= 500 ? name : ProjectMeetingRules.Cut(name, 500 - ext.Length) + ext;
    }

    /// <summary>The title from a file name: without its extension, on one line.</summary>
    private static string FileTitle(string fileName) =>
        ProjectMeetingRules.Line(Path.GetFileNameWithoutExtension(fileName), ProjectMeetingRules.TitleMax) ?? "Minutes";

    // ── Mapping ──────────────────────────────────────────────────────────────

    private sealed record Row(
        Guid Id, Guid ProjectId, string Title, string? MeetingNumber, DateOnly? MeetingDate, ProjectMeetingStatus Status,
        string? FailureMessage, string UploadedByUserId, string? UploaderDisplayName, string? UploaderFirstName,
        string? UploaderLastName, string? UploaderEmail, DateTime CreatedAt, DateTime? ReadyAt, DateTime? CompletedAt,
        int? PagesDone, int? PagesTotal, List<ProjectMeetingActionState> States);

    private static readonly System.Linq.Expressions.Expression<Func<ProjectMeeting, Row>> SummaryRow = m => new Row(
        m.Id, m.ProjectId, m.Title, m.MeetingNumber, m.MeetingDate, m.Status, m.FailureMessage, m.UploadedByUserId,
        m.UploadedBy.DisplayName, m.UploadedBy.FirstName, m.UploadedBy.LastName, m.UploadedBy.Email,
        m.CreatedAt, m.ReadyAt, m.CompletedAt, m.PagesDone, m.PagesTotal,
        m.Actions.Select(a => a.State).ToList());

    private async Task<Dictionary<Guid, (Guid Id, string FileName)>> FilesAsync(List<Guid> meetingIds, CancellationToken ct)
    {
        if (meetingIds.Count == 0) return new();
        var docs = await _db.Documents.AsNoTracking()
            .Where(d => d.RelatedEntityType == DocumentEntityTypes.ProjectMeeting && meetingIds.Contains(d.RelatedEntityId))
            .Select(d => new { d.Id, d.RelatedEntityId, d.FileName, d.CreatedAt })   // never the content
            .ToListAsync(ct);
        return docs.GroupBy(d => d.RelatedEntityId)
            .ToDictionary(g => g.Key, g => g.OrderBy(d => d.CreatedAt).Select(d => (d.Id, d.FileName)).First());
    }

    private static T ToSummary<T>(T dto, Row r, ProjectAccess access, string userId,
        IReadOnlyDictionary<Guid, (Guid Id, string FileName)> files) where T : ProjectMeetingSummaryDto
    {
        var (proposed, created, skipped) = ProjectMeetingRules.CountStates(r.States);
        dto.Id = r.Id;
        dto.ProjectId = r.ProjectId;
        dto.Title = r.Title;
        dto.MeetingNumber = r.MeetingNumber;
        dto.MeetingDate = r.MeetingDate;
        dto.Status = r.Status;
        dto.FailureMessage = r.Status == ProjectMeetingStatus.Failed ? r.FailureMessage : null;
        dto.UploadedByUserId = r.UploadedByUserId;
        dto.UploadedByName = ProjectDecisionService.PersonName(r.UploaderDisplayName, r.UploaderFirstName, r.UploaderLastName, r.UploaderEmail);
        dto.CreatedAt = r.CreatedAt;
        dto.ReadyAt = r.ReadyAt;
        dto.CompletedAt = r.CompletedAt;
        dto.PagesDone = r.PagesDone;
        dto.PagesTotal = r.PagesTotal;
        dto.ProposedCount = proposed;
        dto.CreatedCount = created;
        dto.SkippedCount = skipped;
        if (files.TryGetValue(r.Id, out var file))
        {
            dto.DocumentId = file.Id;
            dto.FileName = file.FileName;
        }
        dto.CanRetry = ProjectMeetingRules.CanRetry(access, r.Status, r.UploadedByUserId, userId);
        dto.CanDelete = ProjectMeetingRules.CanDelete(access);
        return dto;
    }

    private async Task<ProjectMeetingDetailDto> LoadDetailAsync(ProjectAccess access, Guid meetingId, string userId, CancellationToken ct)
    {
        var row = await _db.ProjectMeetings.AsNoTracking()
            .Where(m => m.Id == meetingId && m.ProjectId == access.ProjectId)
            .Select(SummaryRow)
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException($"Meeting {meetingId} not found.");
        var extra = await _db.ProjectMeetings.AsNoTracking()
            .Where(m => m.Id == meetingId)
            .Select(m => new
            {
                m.MeetingTime, m.Location, m.Duration, m.NextMeetingDate, m.Summary, m.IsConfidentialInDocument,
                m.Warning, m.PromptVersion, m.ExtractionJson,
            })
            .FirstAsync(ct);
        var actions = await _db.ProjectMeetingActions.AsNoTracking()
            .Where(a => a.MeetingId == meetingId)
            .OrderBy(a => a.SortOrder)
            .ToListAsync(ct);
        var files = await FilesAsync(new List<Guid> { meetingId }, ct);

        var dto = ToSummary(new ProjectMeetingDetailDto(), row, access, userId, files);
        dto.MeetingTime = extra.MeetingTime;
        dto.Location = extra.Location;
        dto.Duration = extra.Duration;
        dto.NextMeetingDate = extra.NextMeetingDate;
        dto.Summary = extra.Summary;
        dto.IsConfidentialInDocument = extra.IsConfidentialInDocument;
        dto.Warning = extra.Warning;
        dto.PromptVersion = extra.PromptVersion;

        var minutes = CheckedMinutes.FromJson(extra.ExtractionJson);
        if (minutes is not null)
        {
            dto.Attendees = minutes.Attendees.Select(a => new MeetingAttendeeDto
            {
                EmployeeNumber = a.EmployeeNumber, Name = a.Name, Title = a.Title, Department = a.Department,
                Role = a.Role, VotingStatus = a.VotingStatus, IsGuest = a.IsGuest, IsPresent = a.IsPresent,
            }).ToList();
            dto.AgendaItems = minutes.AgendaItems.Select(a => new MeetingAgendaItemDto
            {
                ItemNumber = a.ItemNumber, Title = a.Title, Presenter = a.Presenter, ItemType = a.ItemType,
                Description = a.Description, WasDiscussed = a.WasDiscussed,
            }).ToList();
            dto.DiscussionItems = minutes.DiscussionItems.Select(d => new MeetingDiscussionItemDto
            {
                ItemNumber = d.ItemNumber, AgendaItemNumber = d.AgendaItemNumber, Title = d.Title, Category = d.Category,
                Presenter = d.Presenter, DiscussionSummary = d.DiscussionSummary, Decision = d.Decision,
                DecisionLabel = MeetingLabels.Decision(d.Decision), DecisionDetails = d.DecisionDetails,
            }).ToList();
            dto.Statistics = MeetingLabels.Statistics(minutes);
        }

        dto.Actions = actions.Select(a => new ProjectMeetingActionDto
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
        }).ToList();
        return dto;
    }

    private static List<string> AssigneeIds(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize<List<string>>(json) ?? new(); }
        catch (JsonException) { return new(); }
    }
}

/// <summary>The words of the minutes' codes and the statistics (counted from the stored lists, never from the answer).</summary>
public static class MeetingLabels
{
    public static string Decision(int code) => code switch
    {
        1 => "Approved",
        2 => "Pending",
        3 => "Returned",
        4 => "Rejected",
        _ => "None",
    };

    public static string ActionStatus(int code) => code switch
    {
        2 => "In Progress",
        3 => "Completed",
        4 => "Overdue",
        _ => "Open",
    };

    public static MeetingStatisticsDto Statistics(CheckedMinutes minutes) => new()
    {
        Attendees            = minutes.Attendees.Count,
        Present              = minutes.Attendees.Count(a => a.IsPresent),
        Absent               = minutes.Attendees.Count(a => !a.IsPresent),
        Guests               = minutes.Attendees.Count(a => a.IsGuest),
        AgendaItems          = minutes.AgendaItems.Count,
        AgendaItemsDiscussed = minutes.AgendaItems.Count(a => a.WasDiscussed),
        DiscussionItems      = minutes.DiscussionItems.Count,
        Decisions            = minutes.DiscussionItems.Count(d => d.Decision is >= 1 and <= 4),
        ActionItems          = minutes.ActionItems.Count,
    };
}
