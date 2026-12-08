using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ProjectDependencies;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Milestones.DTOs;
using ActionTracker.Application.Features.Milestones.Interfaces;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Notifications.DTOs;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ActionTracker.Application.Features.Milestones.Services;

public class MilestoneService : IMilestoneService
{
    private readonly IAppDbContext _db;
    private readonly ILogger<MilestoneService> _logger;
    private readonly IEmailSender _emailSender;
    private readonly INotificationService _notificationService;
    private readonly AppSettings _appSettings;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IWorkCalendarService _calendars;
    private readonly IProjectAccessService _access;   // WO-2026-11 P-2

    public MilestoneService(
        IAppDbContext db,
        ILogger<MilestoneService> logger,
        IEmailSender emailSender,
        INotificationService notificationService,
        IOptions<AppSettings> appSettings,
        IServiceScopeFactory scopeFactory,
        IWorkCalendarService calendars)
    {
        _db                  = db;
        _logger              = logger;
        _emailSender         = emailSender;
        _notificationService = notificationService;
        _appSettings         = appSettings.Value;
        _scopeFactory        = scopeFactory;
        _calendars           = calendars;
        _access              = new ProjectAccessService(db);
    }

    public async Task<List<MilestoneResponseDto>> GetByProjectAsync(Guid projectId, CancellationToken ct)
    {
        var milestones = await _db.Milestones
            .Where(m => m.ProjectId == projectId)
            .Include(m => m.Approver)
            .OrderBy(m => m.SequenceOrder)
            .ThenBy(m => m.PlannedStartDate)
            .ToListAsync(ct);

        var dtos = milestones.Select(MapToDto).ToList();
        await FillMyAccessAsync(projectId, dtos, ct);
        return dtos;
    }

    public async Task<MilestoneResponseDto?> GetByIdAsync(Guid milestoneId, CancellationToken ct)
    {
        var milestone = await _db.Milestones
            .Include(m => m.Approver)
            .FirstOrDefaultAsync(m => m.Id == milestoneId, ct);

        if (milestone is null) return null;
        var dto = MapToDto(milestone);
        await FillMyAccessAsync(milestone.ProjectId, new[] { dto }, ct);
        return dto;
    }

    /// <summary>
    /// WO-2026-11 P-4: <c>canDelete</c> on each milestone — the same rule as
    /// <see cref="DeleteAsync"/>: the caller may change the project's milestones and
    /// items now (<see cref="ProjectAccess.CanManageItems"/>) and it holds no live item.
    /// </summary>
    private async Task FillMyAccessAsync(Guid projectId, IReadOnlyCollection<MilestoneResponseDto> dtos, CancellationToken ct)
    {
        if (dtos.Count == 0) return;

        // WO-2026-11 P-4b (rule 7): a milestone without a baseline in a baselined project
        // was added after approval.
        var projectHasBaseline = await _db.Projects.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(p => p.Id == projectId && p.BaselinePlannedEndDate != null, ct);
        foreach (var d in dtos)
            d.AddedAfterBaseline = projectHasBaseline && d.BaselinePlannedDueDate == null;

        var access = await _access.GetAsync(projectId);
        if (access?.CanManageItems != true) return;   // CanDelete stays false

        var ids = dtos.Select(d => d.Id).ToList();
        var withItems = (await _db.ActionItems
            .Where(a => a.MilestoneId != null && ids.Contains(a.MilestoneId.Value))
            .Select(a => a.MilestoneId!.Value)
            .Distinct()
            .ToListAsync(ct)).ToHashSet();
        foreach (var d in dtos)
            d.CanDelete = !withItems.Contains(d.Id);
    }

    /// <summary>A phase must be one of the five (P-4: or none); before P-4 an unknown value was stored.</summary>
    private static void EnsureKnownPhase(ProjectPhase? phase)
    {
        if (phase is { } p && !Enum.IsDefined(p))
            throw new ProjectRuleViolationException($"Unknown phase {(int)p}. Leave the phase empty or choose one of the five project phases.");
    }

    public async Task<MilestoneResponseDto> CreateAsync(Guid projectId, MilestoneCreateDto dto, CancellationToken ct)
    {
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct)
            ?? throw new KeyNotFoundException($"Project {projectId} not found.");

        // WO-2026-11 P-2: the workspace rule as today, or a project manager.
        await _access.EnsureCanManageAsync(projectId);

        // WO-2026-11 P-4 (AM-3): Draft, Active and On Hold accept new milestones (409 otherwise).
        ProjectContentRules.EnsureOpen(project.Status);

        EnsureKnownPhase(dto.Phase);

        if (dto.PlannedDueDate < dto.PlannedStartDate)
            throw new ArgumentException("Planned due date must be on or after the planned start date.");

        // ── Working-day rule (WO-2026-11 C-3) ─────────────────────────────────
        await _calendars.EnsureWorkingDaysAsync(project.WorkspaceId, new[]
        {
            WorkingDateCheck.New("Planned start date", dto.PlannedStartDate),
            WorkingDateCheck.New("Planned due date",   dto.PlannedDueDate),
        }, ct);

        // ── Planned dates nest (P-4, rule 5): within the project's planned dates ──
        if (PlannedDateRules.MilestoneProblem(dto.PlannedStartDate, dto.PlannedDueDate,
                project.PlannedStartDate, project.PlannedEndDate) is { } outside)
            throw new PlannedDatesOutsideException(outside);

        var milestoneCode = await MilestoneCodes.NextAsync(_db, ct);

        var milestone = new Milestone
        {
            Id = Guid.NewGuid(),
            MilestoneCode = milestoneCode,
            Name = dto.Name.Trim(),
            Description = dto.Description?.Trim(),
            ProjectId = projectId,
            SequenceOrder = dto.SequenceOrder,
            Phase = dto.Phase,
            PlannedStartDate = dto.PlannedStartDate,
            PlannedDueDate = dto.PlannedDueDate,
            IsDeadlineFixed = dto.IsDeadlineFixed,
            IsGate = dto.IsGate,                 // WO-2026-12 F-1 (a new milestone is never General)
            IsKeyMilestone = dto.IsKeyMilestone,
            Status = MilestoneStatus.NotStarted,
            CompletionPercentage = dto.CompletionPercentage,
            ApproverUserId = dto.ApproverUserId,
            CreatedAt = DateTime.UtcNow,
        };

        _db.Milestones.Add(milestone);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Milestone {Code} created for project {ProjectId}", milestoneCode, projectId);

        // Fire-and-forget email notification
        var capturedMilestone = milestone;
        var capturedProject = project;
        _ = Task.Run(async () =>
        {
            using var scope = _scopeFactory.CreateScope();
            var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
            var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

            try
            {
                var placeholders = BuildMilestonePlaceholders(capturedMilestone, capturedProject);
                var pmEmail = await GetUserEmailAsync(db, capturedProject.ProjectManagerUserId);
                if (pmEmail is not null)
                {
                    await emailSender.SendEmailAsync("Milestone.Created", placeholders,
                        [pmEmail], "Milestone", capturedMilestone.Id);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending email for Milestone.Created {Code}", capturedMilestone.MilestoneCode);
            }

            // In-app notification — notify PM (no actor exclusion needed, milestone create has no userId context)
            try
            {
                var url = $"{_appSettings.FrontendBaseUrl}/projects/{capturedProject.Id}/milestones/{capturedMilestone.Id}";
                await notifService.CreateAsync(new CreateNotificationDto
                {
                    UserId               = capturedProject.ProjectManagerUserId,
                    Title                = "New Milestone",
                    Message              = $"{capturedMilestone.Name} added to {capturedProject.Name}",
                    Type                 = "Milestone",
                    ActionType           = "Created",
                    RelatedEntityType    = "Milestone",
                    RelatedEntityId      = capturedMilestone.Id,
                    RelatedEntityCode    = capturedMilestone.MilestoneCode,
                    Url                  = url,
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating notification for Milestone.Created {Code}", capturedMilestone.MilestoneCode);
            }
        });

        // Re-fetch with includes
        return (await GetByIdAsync(milestone.Id, ct))!;
    }

    public async Task<MilestoneResponseDto> UpdateAsync(Guid projectId, Guid milestoneId, MilestoneUpdateDto dto, CancellationToken ct)
    {
        var milestone = await _db.Milestones
            .FirstOrDefaultAsync(m => m.Id == milestoneId && m.ProjectId == projectId, ct)
            ?? throw new KeyNotFoundException($"Milestone {milestoneId} not found.");

        await _access.EnsureCanManageAsync(projectId);   // WO-2026-11 P-2

        var previousStatus = milestone.Status;

        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct);

        // WO-2026-11 P-4 (AM-3): changes need a Draft, Active or On Hold project (409 otherwise).
        if (project != null)
            ProjectContentRules.EnsureOpen(project.Status);

        EnsureKnownPhase(dto.Phase);

        // WO-2026-12 F-1: gate / key-milestone flags — missing keeps, never on the General milestone.
        // Who and when are this update's own rule (manage right and open project, checked above).
        var (isGate, isKeyMilestone) = MilestoneFlagRules.Resolve(milestone.IsGate, milestone.IsKeyMilestone, dto.IsGate, dto.IsKeyMilestone);
        if (MilestoneFlagRules.Problem(milestone.IsGeneral, isGate, isKeyMilestone) is { } flagProblem)
            throw new ProjectRuleViolationException(flagProblem);

        // WO-2026-11 P-4b (AM-6, rule 2): the freeze is gone — whoever manages the project
        // (checked above) changes the planned dates of its milestones on a Draft, Active or
        // On Hold project (a closed one was refused above). After the baseline each change is
        // recorded. Compared by calendar day.
        var plannedStartChanges = PlannedDateRules.Day(dto.PlannedStartDate) != PlannedDateRules.Day(milestone.PlannedStartDate);
        var plannedDueChanges   = PlannedDateRules.Day(dto.PlannedDueDate)   != PlannedDateRules.Day(milestone.PlannedDueDate);
        var scheduleReason      = ScheduleChangeLog.CleanReason(dto.ScheduleChangeReason);

        if (dto.PlannedDueDate < dto.PlannedStartDate)
            throw new ArgumentException("Planned due date must be on or after the planned start date.");

        // ── Working-day rule (WO-2026-11 C-3) ─────────────────────────────────
        // Only planned dates whose day changes (Q8). The actual completion date
        // records when the work finished and is not checked.
        await _calendars.EnsureWorkingDaysAsync(project?.WorkspaceId, new[]
        {
            WorkingDateCheck.Changed("Planned start date", dto.PlannedStartDate, milestone.PlannedStartDate),
            WorkingDateCheck.Changed("Planned due date",   dto.PlannedDueDate,   milestone.PlannedDueDate),
        }, ct);

        // ── Planned dates nest (P-4, rule 5) — only when the dates change ──────
        // WO-2026-11 P-3 (item 7): with MoveActionItems the items move with the milestone,
        // so nesting is checked at their new dates (PlanItemMoveAsync); without it, as before.
        ItemMovePlan? itemMove = null;
        if (project != null)
        {
            if (dto.MoveActionItems)
                itemMove = await PlanItemMoveAsync(milestone, project, dto.PlannedStartDate, dto.PlannedDueDate, ct);
            else
                await EnsureDateChangeNestsAsync(milestone, project, dto.PlannedStartDate, dto.PlannedDueDate, ct);
        }

        milestone.Name = dto.Name.Trim();
        milestone.Description = dto.Description?.Trim();
        milestone.SequenceOrder = dto.SequenceOrder;
        milestone.Phase = dto.Phase;
        var (oldPlannedStart, oldPlannedDue) = (milestone.PlannedStartDate, milestone.PlannedDueDate);
        if (plannedStartChanges) milestone.PlannedStartDate = dto.PlannedStartDate;
        if (plannedDueChanges)   milestone.PlannedDueDate   = dto.PlannedDueDate;
        if (project != null)
            ScheduleChangeLog.Record(_db, ProjectBaseline.Has(project), project.Id,
                ScheduleChangeRecordType.Milestone, milestone.Id, milestone.MilestoneCode, milestone.Name,
                oldPlannedStart, oldPlannedDue, milestone.PlannedStartDate, milestone.PlannedDueDate,
                ScheduleChangeCause.Direct, scheduleReason);
        if (itemMove != null && project != null)
            ApplyItemMove(itemMove, project, scheduleReason);
        milestone.ActualCompletionDate = dto.ActualCompletionDate;
        milestone.IsDeadlineFixed = dto.IsDeadlineFixed;
        milestone.IsGate = isGate;                 // F-1: not recorded, not baselined
        milestone.IsKeyMilestone = isKeyMilestone;
        milestone.Status = dto.Status;
        milestone.CompletionPercentage = dto.CompletionPercentage;
        milestone.ApproverUserId = dto.ApproverUserId;

        // Auto-set ActualCompletionDate when marked Completed
        if (dto.Status == MilestoneStatus.Completed && milestone.ActualCompletionDate is null)
            milestone.ActualCompletionDate = DateTime.UtcNow;

        await _db.SaveChangesAsync(ct);

        // Fire-and-forget email when status changes to Completed
        if (dto.Status == MilestoneStatus.Completed && previousStatus != MilestoneStatus.Completed)
        {
            var capturedMilestone = milestone;
            _ = Task.Run(async () =>
            {
                using var scope = _scopeFactory.CreateScope();
                var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();
                var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

                try
                {
                    var proj = await db.Projects.FirstOrDefaultAsync(p => p.Id == projectId);
                    if (proj is null) return;

                    var placeholders = BuildMilestonePlaceholders(capturedMilestone, proj);
                    var recipients = new List<string>();

                    var pmEmail = await GetUserEmailAsync(db, proj.ProjectManagerUserId);
                    if (pmEmail is not null) recipients.Add(pmEmail);

                    if (!string.IsNullOrWhiteSpace(capturedMilestone.ApproverUserId))
                    {
                        var approverEmail = await GetUserEmailAsync(db, capturedMilestone.ApproverUserId);
                        if (approverEmail is not null) recipients.Add(approverEmail);
                    }

                    recipients = recipients.Distinct().ToList();
                    if (recipients.Count > 0)
                    {
                        await emailSender.SendEmailAsync("Milestone.Completed", placeholders,
                            recipients, "Milestone", capturedMilestone.Id);
                    }
                    // In-app notifications
                    var notifRecipients = new HashSet<string> { proj.ProjectManagerUserId };
                    if (!string.IsNullOrWhiteSpace(capturedMilestone.ApproverUserId))
                        notifRecipients.Add(capturedMilestone.ApproverUserId);

                    var url = $"{_appSettings.FrontendBaseUrl}/projects/{proj.Id}/milestones/{capturedMilestone.Id}";
                    var notifications = notifRecipients.Select(uid => new CreateNotificationDto
                    {
                        UserId               = uid,
                        Title                = "Milestone Completed",
                        Message              = $"{capturedMilestone.Name} ({capturedMilestone.MilestoneCode}) has been completed",
                        Type                 = "Milestone",
                        ActionType           = "Completed",
                        RelatedEntityType    = "Milestone",
                        RelatedEntityId      = capturedMilestone.Id,
                        RelatedEntityCode    = capturedMilestone.MilestoneCode,
                        Url                  = url,
                    }).ToList();
                    if (notifications.Count > 0)
                        await notifService.CreateBulkAsync(notifications);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error sending notifications for Milestone.Completed {Id}", capturedMilestone.Id);
                }
            });
        }

        return (await GetByIdAsync(milestoneId, ct))!;
    }

    public async Task DeleteAsync(Guid projectId, Guid milestoneId, CancellationToken ct)
    {
        var milestone = await _db.Milestones
            .FirstOrDefaultAsync(m => m.Id == milestoneId && m.ProjectId == projectId, ct)
            ?? throw new KeyNotFoundException($"Milestone {milestoneId} not found.");

        await _access.EnsureCanManageAsync(projectId);   // WO-2026-11 P-2

        // WO-2026-11 P-4 (AM-3): Draft, Active and On Hold (409 otherwise) …
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == projectId, ct);
        if (project != null)
            ProjectContentRules.EnsureOpen(project.Status);

        // … and never while it holds live action items (D7 — before P-4 a Draft delete
        // left them pointing at a deleted milestone, invisible on the project page).
        var items = await _db.ActionItems.AsNoTracking()
            .Where(a => a.MilestoneId == milestoneId)
            .OrderBy(a => a.ActionId)
            .Select(a => new { a.ActionId, a.Title })
            .ToListAsync(ct);
        if (items.Count > 0)
        {
            var names = string.Join(", ", items.Take(PlannedDateRules.MaxNamed).Select(i => $"{i.ActionId} \"{i.Title}\""));
            if (items.Count > PlannedDateRules.MaxNamed) names += $" and {items.Count - PlannedDateRules.MaxNamed} more";
            throw new MilestoneHasItemsException(
                $"Milestone {milestone.MilestoneCode} \"{milestone.Name}\" still holds {(items.Count == 1 ? "1 action item" : $"{items.Count} action items")}: " +
                $"{names}. Move or delete them first.");
        }

        milestone.IsDeleted = true;
        // WO-2026-12 F-4: its dependencies go with it, in the same save.
        await ProjectDependencyCascade.DeleteWithMilestoneAsync(_db, milestoneId, _db.CurrentUserId, ct);
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// WO-2026-11 P-4, rule 5, on a milestone update: each planned date that changes must
    /// lie within the project's planned dates (an unchanged legacy date is not checked —
    /// the C-3 convention), and no live action item that the old dates held may fall
    /// outside the new ones (refused, naming them; existing conflicts are reported by the
    /// date-conflicts report, not refused).
    /// </summary>
    private async Task EnsureDateChangeNestsAsync(
        Milestone milestone, Project project, DateTime newStart, DateTime newDue, CancellationToken ct)
    {
        var startChanges = PlannedDateRules.Day(newStart) != PlannedDateRules.Day(milestone.PlannedStartDate);
        var dueChanges   = PlannedDateRules.Day(newDue)   != PlannedDateRules.Day(milestone.PlannedDueDate);
        if (!startChanges && !dueChanges) return;

        EnsureChangedDatesInsideProject(milestone, project, newStart, newDue);

        var items = await _db.ActionItems.AsNoTracking()
            .Where(a => a.MilestoneId == milestone.Id)
            .OrderBy(a => a.ActionId)
            .Select(a => new PlannedDateRules.ItemRef(a.ActionId, a.Title, a.StartDate, a.DueDate))
            .ToListAsync(ct);
        var leftOutside = items
            .Where(i => !PlannedDateRules.IsItemOutside(i.Start, i.Due, milestone.PlannedStartDate, milestone.PlannedDueDate)
                     && PlannedDateRules.IsItemOutside(i.Start, i.Due, newStart, newDue))
            .ToList();
        if (leftOutside.Count > 0)
            throw new PlannedDatesOutsideException(PlannedDateRules.ItemsLeftOutsideMessage(
                new PlannedDateRules.MilestoneRef(milestone.MilestoneCode, milestone.Name, newStart, newDue), leftOutside));
    }

    /// <summary>P-4 rule 5: each changed planned date of a milestone lies within the project's (the unchanged one passes as it is).</summary>
    private static void EnsureChangedDatesInsideProject(Milestone milestone, Project project, DateTime newStart, DateTime newDue)
    {
        var startChanges = PlannedDateRules.Day(newStart) != PlannedDateRules.Day(milestone.PlannedStartDate);
        var dueChanges   = PlannedDateRules.Day(newDue)   != PlannedDateRules.Day(milestone.PlannedDueDate);
        var problem = PlannedDateRules.MilestoneProblem(
            startChanges ? newStart : project.PlannedStartDate,
            dueChanges   ? newDue   : project.PlannedEndDate,
            project.PlannedStartDate, project.PlannedEndDate);
        if (problem != null)
            throw new PlannedDatesOutsideException(problem);
    }

    // ── Moving a milestone with its action items (WO-2026-11 P-3, item 7) ─────

    public const string MoveNotAShift =
        "To move the milestone's action items with it, both of its planned dates must move by the same number of working days. " +
        "To change the milestone's length, save without moving its action items.";

    public static string MoveHiddenItems(Milestone m) =>
        $"Milestone {m.MilestoneCode} \"{m.Name}\" holds action items you cannot see, so its action items cannot be moved with it.";

    /// <summary>One item that moves: its new planned dates and the live sub-items that move with it.</summary>
    private sealed record ItemMove(ActionItem Item, DateTime? NewStart, DateTime NewDue, IReadOnlyList<ActionItemSubItem> SubItems);

    private sealed record ItemMovePlan(int WorkingDays, ResolvedWorkCalendar Calendar, IReadOnlyList<ItemMove> Moves);

    /// <summary>
    /// Works out, and checks, the move of a milestone's action items with it — before anything
    /// is changed, so a refusal leaves nothing behind (the whole update is one save):
    /// the milestone's changed dates lie within the project; both dates move by the same number
    /// N of working days of the workspace calendar (400 otherwise); the caller sees every live item
    /// of the milestone (409 otherwise). Every item whose planned dates this caller could change
    /// with a PUT now (<c>!PlannedDatesFrozen</c> — for a manager: all but Done items) moves N working
    /// days, through the same guards as a PUT (<see cref="IProjectAccessService.EnsureCanChangeItemPlannedDatesAsync"/>,
    /// the working-day rule); the others stay. Items that lay inside the old dates must lie inside the
    /// new ones at their final dates (400 naming them — a Done item the move would leave outside);
    /// items already outside are moved and not refused. Sub-items of moved items move N working days,
    /// except under a Cancelled parent (locked, A-2). Null when the dates do not change.
    /// </summary>
    private async Task<ItemMovePlan?> PlanItemMoveAsync(
        Milestone milestone, Project project, DateTime newStart, DateTime newDue, CancellationToken ct)
    {
        var oldStartDay = DateOnly.FromDateTime(milestone.PlannedStartDate);
        var oldDueDay   = DateOnly.FromDateTime(milestone.PlannedDueDate);
        var newStartDay = DateOnly.FromDateTime(newStart);
        var newDueDay   = DateOnly.FromDateTime(newDue);
        if (oldStartDay == newStartDay && oldDueDay == newDueDay) return null;

        EnsureChangedDatesInsideProject(milestone, project, newStart, newDue);

        var calendar = await _calendars.GetForWorkspaceAsync(project.WorkspaceId, ct);
        var n = SignedWorkingDays(calendar, oldStartDay, newStartDay);
        if (n is null || n == 0 || SignedWorkingDays(calendar, oldDueDay, newDueDay) != n
            || calendar.AddWorkingDays(oldStartDay, n.Value) != newStartDay
            || calendar.AddWorkingDays(oldDueDay, n.Value) != newDueDay)
            throw new ProjectRuleViolationException(MoveNotAShift);

        var items = await _db.ActionItems
            .Include(a => a.Assignees)
            .Where(a => a.MilestoneId == milestone.Id)
            .OrderBy(a => a.ActionId)
            .ToListAsync(ct);
        var liveCount = await _db.ActionItems.IgnoreQueryFilters()
            .CountAsync(a => a.MilestoneId == milestone.Id && !a.IsDeleted, ct);
        if (liveCount != items.Count)
            throw new ProjectRuleConflictException(MoveHiddenItems(milestone));
        if (items.Count == 0) return new ItemMovePlan(n.Value, calendar, Array.Empty<ItemMove>());

        var rights = await _access.GetItemRightsAsync(items
            .Select(i => new ItemFacts(i.Id, i.WorkspaceId, i.ProjectId, i.Assignees.Select(x => x.UserId).ToList(), i.IsDeleted, i.Status))
            .ToList());
        var movable = items.Where(i => !rights[i.Id].PlannedDatesFrozen).ToList();
        if (movable.Count > 0)
            await _access.EnsureCanChangeItemPlannedDatesAsync(project.Id);

        var movableIds = movable.Select(i => i.Id).ToList();
        var subItems = (await _db.ActionItemSubItems
                .Where(s => movableIds.Contains(s.ActionItemId))
                .ToListAsync(ct))
            .ToLookup(s => s.ActionItemId);

        var moves = movable.Select(i => new ItemMove(
                i,
                i.StartDate is { } s ? MoveByWorkingDays(calendar, s, n.Value) : null,
                MoveByWorkingDays(calendar, i.DueDate, n.Value),
                i.Status == ActionStatus.Cancelled ? Array.Empty<ActionItemSubItem>() : subItems[i.Id].ToList()))
            .ToList();

        // The working-day rule on every moved date (by construction they are working days).
        await _calendars.EnsureWorkingDaysAsync(project.WorkspaceId, moves.SelectMany(m => new[]
        {
            WorkingDateCheck.Changed($"Planned start of {m.Item.ActionId}", m.NewStart, m.Item.StartDate),
            WorkingDateCheck.Changed($"Planned end of {m.Item.ActionId}",   m.NewDue,   m.Item.DueDate),
        }).ToArray(), ct);

        // Rule 5 at the final dates: what lay inside stays inside (a Done item that does not move may not be left out).
        var moved = moves.ToDictionary(m => m.Item.Id);
        var leftOutside = items
            .Where(i => !PlannedDateRules.IsItemOutside(i.StartDate, i.DueDate, milestone.PlannedStartDate, milestone.PlannedDueDate))
            .Select(i => moved.TryGetValue(i.Id, out var m)
                ? new PlannedDateRules.ItemRef(i.ActionId, i.Title, m.NewStart, m.NewDue)
                : new PlannedDateRules.ItemRef(i.ActionId, i.Title, i.StartDate, i.DueDate))
            .Where(r => PlannedDateRules.IsItemOutside(r.Start, r.Due, newStart, newDue))
            .ToList();
        if (leftOutside.Count > 0)
            throw new PlannedDatesOutsideException(PlannedDateRules.ItemsLeftOutsideMessage(
                new PlannedDateRules.MilestoneRef(milestone.MilestoneCode, milestone.Name, newStart, newDue), leftOutside));

        return new ItemMovePlan(n.Value, calendar, moves);
    }

    /// <summary>Applies a checked plan: the items' new dates (recorded after the baseline as FollowsMilestone) and their sub-items'.</summary>
    private void ApplyItemMove(ItemMovePlan plan, Project project, string? reason)
    {
        var hasBaseline = ProjectBaseline.Has(project);
        foreach (var move in plan.Moves)
        {
            var item = move.Item;
            var (oldStart, oldDue) = (item.StartDate, item.DueDate);
            item.StartDate = move.NewStart;
            item.DueDate = move.NewDue;
            ScheduleChangeLog.Record(_db, hasBaseline, project.Id,
                ScheduleChangeRecordType.ActionItem, item.Id, item.ActionId, item.Title,
                oldStart, oldDue, item.StartDate, item.DueDate,
                ScheduleChangeCause.FollowsMilestone, reason);

            foreach (var sub in move.SubItems)
            {
                if (sub.StartDate is { } subStart) sub.StartDate = MoveByWorkingDays(plan.Calendar, subStart, plan.WorkingDays);
                sub.EndDate = MoveByWorkingDays(plan.Calendar, sub.EndDate, plan.WorkingDays);
            }
        }
    }

    private static DateTime MoveByWorkingDays(ResolvedWorkCalendar calendar, DateTime value, int workingDays) =>
        calendar.AddWorkingDays(DateOnly.FromDateTime(value), workingDays)
            .ToDateTime(TimeOnly.FromTimeSpan(value.TimeOfDay), value.Kind);

    /// <summary>
    /// The number of working days that takes <paramref name="from"/> to <paramref name="to"/>
    /// (negative backwards, 0 for the same day); null when <paramref name="to"/> is not a working day.
    /// </summary>
    private static int? SignedWorkingDays(ResolvedWorkCalendar calendar, DateOnly from, DateOnly to)
    {
        if (from == to) return 0;
        if (!calendar.IsWorkingDay(to)) return null;
        return to > from
            ? calendar.WorkingDaysBetween(from.AddDays(1), to)
            : -calendar.WorkingDaysBetween(to, from.AddDays(-1));
    }

    // WO-2026-11 P-4b (D6): BaselineMilestonesAsync (POST /baseline, re-baselining) was removed —
    // the baseline is taken once, by ProjectBaseline.CaptureAsync on approval / operational submit.

    public async Task<MilestoneStatsDto> GetMilestoneStatsAsync(Guid milestoneId, CancellationToken ct)
    {
        var actionItems = await _db.ActionItems
            .Where(a => a.MilestoneId == milestoneId)
            .Select(a => new
            {
                a.Status,
                a.IsEscalated,
                a.DueDate,
                a.UpdatedAt,
            })
            .ToListAsync(ct);

        var total = actionItems.Count;
        var doneCount = actionItems.Count(a => a.Status == ActionStatus.Done);
        var completionRate = total > 0
            ? Math.Round((decimal)doneCount / total * 100, 1)
            : 0m;

        var doneOnTime = actionItems.Count(a =>
            a.Status == ActionStatus.Done &&
            a.UpdatedAt <= a.DueDate);
        var onTimeRate = doneCount > 0
            ? Math.Round((decimal)doneOnTime / doneCount * 100, 1)
            : 0m;

        var escalated = actionItems.Count(a => a.IsEscalated);

        return new MilestoneStatsDto
        {
            TotalActionItems = total,
            CompletionRate = completionRate,
            OnTimeDeliveryRate = onTimeRate,
            EscalatedActionItems = escalated,
        };
    }

    // ── Email helpers ──────────────────────────────────────────

    private Dictionary<string, string> BuildMilestonePlaceholders(Milestone m, Project p) =>
        BuildMilestonePlaceholders(m, p, _appSettings.FrontendBaseUrl);

    /// <summary>
    /// Placeholders of Milestone.Created / Milestone.Completed. WO-2026-11 P-2b (B7):
    /// every value is HTML-encoded (EmailSender puts them into the body as they are).
    /// </summary>
    public static Dictionary<string, string> BuildMilestonePlaceholders(Milestone m, Project p, string frontendBaseUrl) =>
        EmailPlaceholders.Encode(new Dictionary<string, string>
        {
            ["MilestoneCode"]        = m.MilestoneCode,
            ["MilestoneName"]        = m.Name,
            ["ProjectName"]          = p.Name,
            ["ProjectCode"]          = p.ProjectCode,
            ["Status"]               = m.Status.ToString(),
            ["PlannedDueDate"]       = m.PlannedDueDate.ToString("yyyy-MM-dd"),
            ["CompletionPercentage"] = m.CompletionPercentage.ToString(),
            ["ItemUrl"]              = $"{frontendBaseUrl}/projects/{p.Id}/milestones/{m.Id}",
        });

    private async Task<string?> GetUserEmailAsync(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await _db.Users
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => u.Email)
            .FirstOrDefaultAsync();
    }

    private static async Task<string?> GetUserEmailAsync(IAppDbContext db, string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await db.Users
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => u.Email)
            .FirstOrDefaultAsync();
    }

    private static MilestoneResponseDto MapToDto(Milestone m)
    {
        int? varianceDays = null;
        if (m.BaselinePlannedDueDate.HasValue)
        {
            var compareDate = m.ActualCompletionDate ?? m.PlannedDueDate;
            varianceDays = (int)(compareDate - m.BaselinePlannedDueDate.Value).TotalDays;
        }

        return new MilestoneResponseDto
        {
            Id = m.Id,
            MilestoneCode = m.MilestoneCode,
            Name = m.Name,
            Description = m.Description,
            ProjectId = m.ProjectId,
            SequenceOrder = m.SequenceOrder,
            Phase = m.Phase,
            IsGeneral = m.IsGeneral,
            IsGate = m.IsGate,
            IsKeyMilestone = m.IsKeyMilestone,
            PlannedStartDate = m.PlannedStartDate,
            PlannedDueDate = m.PlannedDueDate,
            ActualCompletionDate = m.ActualCompletionDate,
            IsDeadlineFixed = m.IsDeadlineFixed,
            Status = m.Status,
            CompletionPercentage = m.CompletionPercentage,
            ApproverUserId = m.ApproverUserId,
            ApproverName = m.Approver != null
                ? $"{m.Approver.FirstName} {m.Approver.LastName}".Trim()
                : null,
            BaselinePlannedStartDate = m.BaselinePlannedStartDate,
            BaselinePlannedDueDate = m.BaselinePlannedDueDate,
            ScheduleVarianceDays = varianceDays,
            CreatedAt = m.CreatedAt,
            UpdatedAt = m.UpdatedAt,
        };
    }
}
