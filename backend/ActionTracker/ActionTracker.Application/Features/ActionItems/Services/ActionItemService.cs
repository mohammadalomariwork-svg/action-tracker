using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItemSubItems;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.ActionItems.Mappers;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Milestones;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Notifications.DTOs;
using ActionTracker.Application.Features.Tags;
using ActionTracker.Application.Features.Tags.Interfaces;
using ActionTracker.Application.Features.Workflow.DTOs;
using ActionTracker.Application.Features.Workflow.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Linq.Expressions;

namespace ActionTracker.Application.Features.ActionItems.Services;

public class ActionItemService : IActionItemService
{
    private readonly IAppDbContext _dbContext;
    private readonly ILogger<ActionItemService> _logger;
    private readonly IEmailSender _emailSender;
    private readonly INotificationService _notificationService;
    private readonly AppSettings _appSettings;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IWorkCalendarService _calendars;
    private readonly IActionItemTagService _tags;
    private readonly IProjectAccessService _access;   // WO-2026-11 P-2
    private readonly IOfficeScopeService _officeScopes; // WO-2026-12 F-5

    public ActionItemService(
        IAppDbContext dbContext,
        ILogger<ActionItemService> logger,
        IEmailSender emailSender,
        INotificationService notificationService,
        IOptions<AppSettings> appSettings,
        IServiceScopeFactory scopeFactory,
        IWorkCalendarService calendars,
        IActionItemTagService tags,
        IOfficeScopeService officeScopes)
    {
        _dbContext            = dbContext;
        _logger               = logger;
        _emailSender          = emailSender;
        _notificationService  = notificationService;
        _appSettings          = appSettings.Value;
        _scopeFactory         = scopeFactory;
        _calendars            = calendars;
        _tags                 = tags;
        _officeScopes         = officeScopes;
        _access               = new ProjectAccessService(dbContext);
    }

    // -------------------------------------------------------------------------
    // Query
    // -------------------------------------------------------------------------

    public Task<PagedResult<ActionItemResponseDto>> GetAllAsync(
        ActionItemFilterDto filter, CancellationToken ct)
        => QueryAsync(filter, subItemOnlyAssigneeId: null, also: null, ct);

    /// <inheritdoc />
    public Task<PagedResult<ActionItemResponseDto>> GetAllAsync(
        ActionItemFilterDto filter, Expression<Func<ActionItem, bool>>? also, CancellationToken ct)
        => QueryAsync(filter, subItemOnlyAssigneeId: null, also, ct);

    /// <inheritdoc />
    public async Task<Dictionary<ActionStatus, int>> CountByStatusAsync(
        ActionItemFilterDto filter, Expression<Func<ActionItem, bool>>? also, CancellationToken ct)
    {
        var query = await FilterAsync(_dbContext.ActionItems.AsNoTracking(), filter, subItemOnlyAssigneeId: null, also, ct);
        return (await query.GroupBy(a => a.Status).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct))
            .ToDictionary(g => g.Key, g => g.Count);
    }

    /// <inheritdoc />
    public async Task<Dictionary<Guid, int>> CountByMilestoneAsync(ActionItemFilterDto filter, CancellationToken ct)
    {
        var query = await FilterAsync(_dbContext.ActionItems.AsNoTracking(), filter, subItemOnlyAssigneeId: null, also: null, ct);
        return (await query.Where(a => a.MilestoneId != null)
                .GroupBy(a => a.MilestoneId!.Value)
                .Select(g => new { g.Key, Count = g.Count() })
                .ToListAsync(ct))
            .ToDictionary(g => g.Key, g => g.Count);
    }

    /// <inheritdoc />
    public Task<PagedResult<ActionItemResponseDto>> GetAssignedViaSubItemsAsync(
        string userId, ActionItemFilterDto filter, CancellationToken ct)
    {
        // Fixed server-side: the caller's own sub-item assignments, live items
        // only, in every workspace (like /my-actions; the private-workspace
        // query filters still apply).
        filter.AssigneeId          = string.Empty;
        filter.CreatedById         = string.Empty;
        filter.IncludeDeleted      = false;
        filter.VisibleOrgUnitIds   = null;
        filter.VisibleWorkspaceIds = null;
        return QueryAsync(filter, subItemOnlyAssigneeId: userId, also: null, ct);
    }

    /// <summary>
    /// The action-item list query. <paramref name="subItemOnlyAssigneeId"/>
    /// (WO-2026-11 A-2, set only by <see cref="GetAssignedViaSubItemsAsync"/>)
    /// keeps the items where that user is assigned to a live sub-item and is
    /// not an assignee of the item itself. <paramref name="also"/> (WO-2026-11 D-5)
    /// is a server-built condition on top — never one from a request.
    /// </summary>
    private async Task<PagedResult<ActionItemResponseDto>> QueryAsync(
        ActionItemFilterDto filter, string? subItemOnlyAssigneeId,
        Expression<Func<ActionItem, bool>>? also, CancellationToken ct)
    {
        var query = await FilterAsync(_dbContext.ActionItems
            .Include(a => a.Workspace)
            .Include(a => a.Project)
            .Include(a => a.Milestone)
            .Include(a => a.Assignees).ThenInclude(aa => aa.User)
            .Include(a => a.Escalations).ThenInclude(e => e.EscalatedByUser)
            .AsQueryable(), filter, subItemOnlyAssigneeId, also, ct);

        // Dynamic sorting
        query = (filter.SortBy.Trim().ToLower(), filter.SortDescending) switch
        {
            ("title",     false) => query.OrderBy(a => a.Title),
            ("title",     true)  => query.OrderByDescending(a => a.Title),
            ("priority",  false) => query.OrderBy(a => a.Priority),
            ("priority",  true)  => query.OrderByDescending(a => a.Priority),
            ("status",    false) => query.OrderBy(a => a.Status),
            ("status",    true)  => query.OrderByDescending(a => a.Status),
            // WO-2026-11 D-5: grouped by status, stable across pages (the drill-down's "by status" lists).
            ("statusdue", false) => query.OrderBy(a => a.Status).ThenBy(a => a.DueDate).ThenBy(a => a.Id),
            ("statusdue", true)  => query.OrderByDescending(a => a.Status).ThenBy(a => a.DueDate).ThenBy(a => a.Id),
            // WO-2026-12 W-4: by planned end, stable across pages (the office action tracker's pages).
            ("due",       false) => query.OrderBy(a => a.DueDate).ThenBy(a => a.Id),
            ("due",       true)  => query.OrderByDescending(a => a.DueDate).ThenBy(a => a.Id),
            ("createdat", false) => query.OrderBy(a => a.CreatedAt),
            ("createdat", true)  => query.OrderByDescending(a => a.CreatedAt),
            ("progress",  false) => query.OrderBy(a => a.Progress),
            ("progress",  true)  => query.OrderByDescending(a => a.Progress),
            (_,           false) => query.OrderBy(a => a.DueDate),      // default
            (_,           true)  => query.OrderByDescending(a => a.DueDate),
        };

        // Paginate at the entity level, then map to DTOs in memory
        var paged = await PagedResult<ActionItem>.CreateAsync(query, filter.PageNumber, filter.PageSize, ct);

        _logger.LogInformation(
            "GetAllAsync returned {Count}/{Total} action items (page {Page})",
            paged.Items.Count, paged.TotalCount, paged.PageNumber);

        var items = paged.Items.Select(ActionItemMapper.ToDto).ToList();
        await FillSubItemCountsAsync(items, subItemOnlyAssigneeId, ct);
        await _tags.FillTagsAsync(items, ct);
        await FillMyAccessAsync(items);

        return new PagedResult<ActionItemResponseDto>
        {
            Items      = items,
            TotalCount = paged.TotalCount,
            PageNumber = paged.PageNumber,
            PageSize   = paged.PageSize,
        };
    }

    /// <summary>
    /// Every filter of the action-item list — shared by the list and its counts
    /// (WO-2026-11 D-5), so a count always equals the rows of the same list.
    /// </summary>
    private async Task<IQueryable<ActionItem>> FilterAsync(
        IQueryable<ActionItem> query, ActionItemFilterDto filter, string? subItemOnlyAssigneeId,
        Expression<Func<ActionItem, bool>>? also, CancellationToken ct)
    {
        if (filter.IncludeDeleted)
            query = query.IgnoreQueryFilters()
                .WhereWorkspaceVisibleTo(_dbContext);

        // Enum filters
        if (filter.Status.HasValue)
            query = query.Where(a => a.Status == filter.Status.Value);

        if (filter.Priority.HasValue)
            query = query.Where(a => a.Priority == filter.Priority.Value);

        if (filter.WorkspaceId.HasValue)
            query = query.Where(a => a.WorkspaceId == filter.WorkspaceId.Value);

        if (filter.ProjectId.HasValue)
            query = query.Where(a => a.ProjectId == filter.ProjectId.Value);

        if (filter.MilestoneId.HasValue)
            query = query.Where(a => a.MilestoneId == filter.MilestoneId.Value);

        if (filter.IsStandalone.HasValue)
            query = query.Where(a => a.IsStandalone == filter.IsStandalone.Value);

        if (!string.IsNullOrWhiteSpace(filter.AssigneeId))
            query = query.Where(a => a.Assignees.Any(aa => aa.UserId == filter.AssigneeId));

        if (!string.IsNullOrWhiteSpace(filter.CreatedById))
            query = query.Where(a => a.CreatedByUserId == filter.CreatedById);

        if (!string.IsNullOrWhiteSpace(subItemOnlyAssigneeId))
        {
            var uid = subItemOnlyAssigneeId;
            query = query.Where(a =>
                a.SubItems.Any(s => !s.IsDeleted && s.Assignees.Any(x => x.UserId == uid))
                && !a.Assignees.Any(x => x.UserId == uid));
        }

        // Tag filter (WO-2026-11 A-5): any of the chosen tags, by id. Only
        // narrows the list the caller can already see; refused with 503 while
        // the tag tables are missing.
        if (filter.TagIds is { Count: > 0 })
        {
            await _tags.EnsureAvailableAsync(ct);
            var tagIds = filter.TagIds.Distinct().ToList();
            query = query.Where(a => a.Tags.Any(t => tagIds.Contains(t.TagId)));
        }

        // WO-2026-12 F-5: the item's source.
        if (filter.Source.HasValue)
            query = query.Where(a => a.Source == filter.Source.Value);

        // WO-2026-12 F-5 (AM-2): office actions of an office workspace. Only narrows; an office
        // workspace the caller cannot see as a workspace (or none) matches nothing.
        if (filter.CreatedByOfficeOf is { } officeWorkspaceId)
        {
            var office = await _officeScopes.ResolveAsync(officeWorkspaceId, ct);
            query = office is null || office.OfficeCreatorIds.Count == 0
                ? query.Where(a => false)
                : query.Where(OfficeActionRules.Predicate(office));
        }

        // Dashboard drill-down filters — same rules the dashboards count by
        var today = DateTime.UtcNow.Date;

        if (filter.OpenOnly == true)
            query = query.Where(ActionItemRules.OpenPredicate());

        if (filter.OverdueOnly == true)
            query = query.Where(ActionItemRules.OverduePredicate(today));

        if (filter.IsEscalated.HasValue)
            query = query.Where(a => a.IsEscalated == filter.IsEscalated.Value);

        var duePredicate = ActionItemRules.DueBucketPredicate(filter.DueBucket, today);
        if (duePredicate != null)
            query = query.Where(duePredicate);

        var agePredicate = ActionItemRules.AgeBucketPredicate(filter.AgeBucket, today);
        if (agePredicate != null)
            query = query.Where(agePredicate);

        // WO-2026-12 W-1: the office ageing windows (0–7, 8–30, 31–60, 60+) of office.actions-by-department.
        var officeAgePredicate = ActionItemRules.OfficeAgeBucketPredicate(filter.OfficeAgeBucket, today);
        if (officeAgePredicate != null)
            query = query.Where(officeAgePredicate);

        // WO-2026-12 W-4: an actual-end window (whole days, both inclusive) — one week of office.actions-closed-per-week.
        if (filter.ActualEndFrom is { } endFrom)
        {
            var fromDay = endFrom.Date;
            query = query.Where(a => a.ActualEndDate != null && a.ActualEndDate >= fromDay);
        }
        if (filter.ActualEndTo is { } endTo)
        {
            var beforeDay = endTo.Date.AddDays(1);
            query = query.Where(a => a.ActualEndDate != null && a.ActualEndDate < beforeDay);
        }

        // Workspace-membership scoping: regular users only see action items in
        // workspaces they're a member/admin of. Privileged roles pass null.
        // WO-2026-11 P-2: plus the action items of projects where they hold a project role.
        if (filter.VisibleWorkspaceIds != null)
        {
            var wsIds = filter.VisibleWorkspaceIds;
            var roleProjectIds = filter.RoleProjectIds ?? new List<Guid>();
            if (wsIds.Count == 0 && roleProjectIds.Count == 0)
                query = query.Where(a => false);
            else
                query = query.Where(a => wsIds.Contains(a.WorkspaceId)
                    || (a.ProjectId != null && roleProjectIds.Contains(a.ProjectId.Value)));
        }

        // Full-text search across title, description, and assignee identity
        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var term = filter.SearchTerm.Trim().ToLower();
            query = query.Where(a =>
                a.Title.ToLower().Contains(term) ||
                a.Description.ToLower().Contains(term) ||
                a.Assignees.Any(aa =>
                    aa.User.FirstName.ToLower().Contains(term) ||
                    aa.User.LastName.ToLower().Contains(term) ||
                    aa.User.Email!.ToLower().Contains(term)));
        }

        if (also is not null)
            query = query.Where(also);

        return query;
    }

    public async Task<ActionItemResponseDto?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var item = await _dbContext.ActionItems
            .Include(a => a.Workspace)
            .Include(a => a.Project)
            .Include(a => a.Milestone)
            .Include(a => a.Assignees).ThenInclude(aa => aa.User)
            .Include(a => a.Escalations).ThenInclude(e => e.EscalatedByUser)
            .FirstOrDefaultAsync(a => a.Id == id, ct);

        if (item is null) return null;
        var dto = ActionItemMapper.ToDto(item);
        await FillSubItemCountsAsync(new[] { dto }, null, ct);
        await _tags.FillTagsAsync(new[] { dto }, ct);
        await FillMyAccessAsync(new[] { dto });
        // P-2b (B4): only on an escalated item, the same rule as give-direction.
        dto.CanGiveDirection = item.IsEscalated && await _access.CanGiveDirectionAsync(id);
        return dto;
    }

    /// <summary>
    /// "x of y done" (WO-2026-11 A-2): one grouped query for the given items,
    /// through the sub-item query filters (live, visible sub-items only). With
    /// <paramref name="myUserId"/> also counts that user's sub-items.
    /// </summary>
    /// <summary>
    /// WO-2026-11 P-2 / P-2b: <c>CanWork</c>, <c>CanDelete</c> and <c>ViaProjectRole</c>
    /// on each response, the same rules as the guards (<see cref="IProjectAccessService"/>),
    /// worked out for a whole page with a few id queries.
    /// </summary>
    private async Task FillMyAccessAsync(IReadOnlyCollection<ActionItemResponseDto> items)
    {
        if (items.Count == 0) return;
        var rights = await _access.GetItemRightsAsync(items
            .Select(i => new ItemFacts(i.Id, i.WorkspaceId, i.ProjectId, i.Assignees.Select(a => a.UserId).ToList(), i.IsDeleted, i.Status))
            .ToList());
        var listed = await _access.GetListedWorkspaceIdsAsync(items.Select(i => i.WorkspaceId).ToList());   // WO-2026-16 SW-2b
        foreach (var i in items)
        {
            var r = rights[i.Id];
            i.CanWork = r.CanWork;
            i.CanDelete = r.CanDelete;
            i.ViaProjectRole = r.ViaProjectRole;
            i.InWorkspaceList = listed.Contains(i.WorkspaceId) ? null : false;
            i.CanEdit = r.CanEdit;                       // WO-2026-11 P-4
            i.PlannedDatesFrozen = r.PlannedDatesFrozen; // P-4, per caller since P-4b
            i.CanRequestDateChange = r.CanRequestDateChange; // P-4b
        }
    }

    private async Task FillSubItemCountsAsync(
        IReadOnlyCollection<ActionItemResponseDto> items, string? myUserId, CancellationToken ct)
    {
        if (items.Count == 0) return;
        var ids = items.Select(i => i.Id).ToList();

        var counts = await _dbContext.ActionItemSubItems
            .Where(s => ids.Contains(s.ActionItemId))
            .GroupBy(s => s.ActionItemId)
            .Select(g => new
            {
                ActionItemId = g.Key,
                Total        = g.Count(),
                Done         = g.Count(s => s.IsDone),
            })
            .ToDictionaryAsync(c => c.ActionItemId, ct);

        Dictionary<Guid, int>? mine = null;
        if (!string.IsNullOrWhiteSpace(myUserId))
        {
            mine = await _dbContext.ActionItemSubItemAssignees
                .Where(a => a.UserId == myUserId && ids.Contains(a.SubItem.ActionItemId))
                .GroupBy(a => a.SubItem.ActionItemId)
                .Select(g => new { ActionItemId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(c => c.ActionItemId, c => c.Count, ct);
        }

        foreach (var dto in items)
        {
            if (counts.TryGetValue(dto.Id, out var c))
            {
                dto.SubItemCount     = c.Total;
                dto.SubItemDoneCount = c.Done;
            }
            if (mine != null)
                dto.MySubItemCount = mine.TryGetValue(dto.Id, out var m) ? m : 0;
        }
    }

    // -------------------------------------------------------------------------
    // Write
    // -------------------------------------------------------------------------

    public async Task<ActionItemResponseDto> CreateAsync(
        ActionItemCreateDto dto, string createdByUserId, CancellationToken ct)
    {
        // ── Where the item goes (WO-2026-11 P-2, decision D12) ─────────────────
        // A project item: the project must be one the caller sees, they must be
        // allowed to manage it (the workspace rule as today, or a project manager),
        // and the item sits in the project's own workspace. Any other item: a
        // workspace the caller sees at workspace level. Before P-2 a hidden project
        // was skipped and the item saved into it.
        // P-2b (B2): a standalone item only by the workspace's admins and members
        // or the Admin / PMO roles (403); a project item by whoever manages the project.
        var callerHasWorkspaceLevel = await _access.IsWorkspaceLevelAsync(dto.WorkspaceId);
        if (dto.ProjectId.HasValue && dto.ProjectId.Value != Guid.Empty)
        {
            var access = await _access.EnsureCanManageAsync(dto.ProjectId.Value);
            if (access.WorkspaceId != dto.WorkspaceId)
                throw new ArgumentException("A project's action items must be in the project's workspace.");
        }
        else
        {
            await _access.EnsureCanCreateInWorkspaceAsync(dto.WorkspaceId, project: false);
        }
        if (!callerHasWorkspaceLevel && dto.Tags is { Count: > 0 })
            throw new ProjectAccessDeniedException(ProjectAccessDeniedException.TagsReadOnly);

        // ── Project rules (WO-2026-11 P-4) ────────────────────────────────────
        // AM-3: a project item may be added while the project is Draft, Active or
        // On Hold (409 otherwise; before P-4 only in Draft). A milestone belongs to a
        // project, so an item without one has none.
        GeneralMilestone.ProjectDates? project = null;
        if (dto.ProjectId.HasValue && dto.ProjectId.Value != Guid.Empty)
        {
            // The create rule above already needs the manage right on the project (P-4b:
            // General may widen for them on an Active or On Hold project).
            project = await LoadProjectAsync(dto.ProjectId.Value, ct, callerManages: true);
            if (project != null)
                ProjectContentRules.EnsureOpen(project.Status);
        }
        else if (dto.MilestoneId is { } orphanMilestone && orphanMilestone != Guid.Empty)
        {
            throw new ProjectRuleViolationException(MilestoneWithoutProject);
        }

        // ── Working-day rule (WO-2026-11 C-3) ─────────────────────────────────
        await _calendars.EnsureWorkingDaysAsync(dto.WorkspaceId, new[]
        {
            WorkingDateCheck.New("Planned start", dto.StartDate),
            WorkingDateCheck.New("Planned end",   dto.DueDate),
        }, ct);

        // ── Milestone (P-4, AM-2 and rule 5) ──────────────────────────────────
        // The named milestone must be a live one of the project and hold the item's
        // planned dates; with none named the item goes into the project's General
        // milestone (created on demand, saved with the item).
        GeneralMilestone.Placement? placement = project is null
            ? null
            : await PlaceInProjectAsync(project, dto.MilestoneId, dto.StartDate, dto.DueDate, ct);

        // ── Tags (WO-2026-11 A-5) ─────────────────────────────────────────────
        // Looked up in (or added to) the item's workspace before the item is
        // tracked: new tags are saved on their own. A save without tags never
        // touches the tag tables, so it works while their migration is pending.
        // ── Source (WO-2026-12 F-5) — checked before anything is saved ────────
        var source = ActionItemSourceRules.ForCreate(
            dto.Source, dto.SourceReference, dto.SourceDate,
            dto.SourceDate is null ? DateTime.UtcNow.Date
                : await ActionItemActualDates.TodayForWorkspaceAsync(_calendars, dto.WorkspaceId, ct));

        var tags = dto.Tags is { Count: > 0 }
            ? await _tags.ResolveAsync(dto.WorkspaceId, TagRules.CleanAll(dto.Tags), createdByUserId, ct)
            : Array.Empty<Tag>();

        // Determine next ActionId sequence across all rows including soft-deleted ones
        var maxSeq = await _dbContext.ActionItems
            .IgnoreQueryFilters()
            .CountAsync(ct);

        var item = new ActionItem
        {
            Id          = Guid.NewGuid(),
            ActionId    = $"ACT-{maxSeq + 1:000}",
            Title       = dto.Title,
            Description = dto.Description,
            WorkspaceId  = dto.WorkspaceId,
            ProjectId    = dto.ProjectId,
            MilestoneId  = placement?.Milestone.Id,   // P-4: always one for a project item
            // Follows the project link; dto.IsStandalone is ignored (WO-2026-11 A-1b).
            IsStandalone = ActionItemStandalone.ForProject(dto.ProjectId),
            Priority     = dto.Priority,
            Status      = dto.Status,
            StartDate   = dto.StartDate,
            DueDate     = dto.DueDate,
            Progress    = dto.Progress,
            IsEscalated      = dto.IsEscalated,
            Source           = source.Source,        // WO-2026-12 F-5
            SourceReference  = source.Reference,
            SourceDate       = source.Date,
            CreatedByUserId  = createdByUserId,
            CreatedAt        = DateTime.UtcNow,
        };

        // Auto-set progress to 100 when status is Done
        if (dto.Status == ActionStatus.Done)
            item.Progress = 100;

        // ── Actual dates (WO-2026-11 A-1) ─────────────────────────────────────
        // Created as In Progress = started today; created as Done = finished today.
        if (dto.Status is ActionStatus.InProgress or ActionStatus.Done)
        {
            var today = await ActionItemActualDates.TodayForWorkspaceAsync(_calendars, dto.WorkspaceId, ct);
            (item.ActualStartDate, item.ActualEndDate) = ActionItemActualDates.Resolve(
                previousStatus: null, dto.Status, dto.Status,
                currentStart: null, currentEnd: null,
                suppliedStart: null, clearStart: false, suppliedEnd: null,
                today);
        }

        // Add assignees
        foreach (var userId in dto.AssigneeIds.Distinct())
        {
            item.Assignees.Add(new ActionItemAssignee
            {
                ActionItemId = item.Id,
                UserId       = userId,
            });
        }

        foreach (var tag in tags)
            item.Tags.Add(new ActionItemTag { ActionItemId = item.Id, TagId = tag.Id });

        // Add escalation entry when escalated
        if (dto.IsEscalated && !string.IsNullOrWhiteSpace(dto.EscalationExplanation))
        {
            item.Escalations.Add(new ActionItemEscalation
            {
                Id              = Guid.NewGuid(),
                ActionItemId    = item.Id,
                Explanation     = dto.EscalationExplanation.Trim(),
                EscalatedByUserId = createdByUserId,
                CreatedAt       = DateTime.UtcNow,
            });
        }

        _dbContext.ActionItems.Add(item);
        await SaveWithGeneralAsync(item, placement, project, ct);

        // Re-fetch with navigations populated
        var created = await _dbContext.ActionItems
            .Include(a => a.Workspace)
            .Include(a => a.Project)
            .Include(a => a.Milestone)
            .Include(a => a.Assignees).ThenInclude(aa => aa.User)
            .Include(a => a.Escalations).ThenInclude(e => e.EscalatedByUser)
            .FirstAsync(a => a.Id == item.Id, ct);

        _logger.LogInformation(
            "ActionItem {ActionId} created by user {UserId}", created.ActionId, createdByUserId);

        // Fire-and-forget email notifications (new scope to avoid disposed DbContext)
        var capturedCreated = created;
        _ = Task.Run(async () =>
        {
            using var scope = _scopeFactory.CreateScope();
            var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
            var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

            try
            {
                var placeholders = BuildActionItemPlaceholders(capturedCreated);
                var creatorEmail = await GetUserEmailFromDbAsync(db, createdByUserId);

                // Send Created notification to creator
                if (creatorEmail is not null)
                {
                    await emailSender.SendEmailAsync("ActionItem.Created", placeholders,
                        [creatorEmail], "ActionItem", capturedCreated.Id, createdByUserId);
                }

                // Send Assigned notification to each assignee
                var assigneeEmails = await GetActiveUserEmailsFromDbAsync(db,
                    capturedCreated.Assignees.Select(a => a.UserId));
                if (assigneeEmails.Count > 0)
                {
                    await emailSender.SendEmailAsync("ActionItem.Assigned", placeholders,
                        assigneeEmails, "ActionItem", capturedCreated.Id, createdByUserId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending email for ActionItem.Created {ActionId}", capturedCreated.ActionId);
            }

            // In-app notifications — notify assignees (exclude actor)
            try
            {
                var actorName = await GetUserDisplayNameFromDbAsync(db, createdByUserId);
                var url = $"{_appSettings.FrontendBaseUrl}/actions/{capturedCreated.Id}/view";
                var notifications = capturedCreated.Assignees
                    .Where(a => a.UserId != createdByUserId)
                    .Select(a => a.UserId)
                    .Distinct()
                    .Select(uid => new CreateNotificationDto
                    {
                        UserId              = uid,
                        Title               = "New Action Item Assigned",
                        Message             = $"You've been assigned to {capturedCreated.Title} ({capturedCreated.ActionId})",
                        Type                = "ActionItem",
                        ActionType          = "Assigned",
                        RelatedEntityType   = "ActionItem",
                        RelatedEntityId     = capturedCreated.Id,
                        RelatedEntityCode   = capturedCreated.ActionId,
                        Url                 = url,
                        CreatedByUserId     = createdByUserId,
                        CreatedByDisplayName = actorName,
                    }).ToList();

                if (notifications.Count > 0)
                    await notifService.CreateBulkAsync(notifications);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating notifications for ActionItem.Created {ActionId}", capturedCreated.ActionId);
            }
        });

        var createdDto = ActionItemMapper.ToDto(created);
        await _tags.FillTagsAsync(new[] { createdDto }, ct);
        await FillMyAccessAsync(new[] { createdDto });
        return createdDto;
    }

    public async Task<ActionItemResponseDto> UpdateAsync(
        Guid id, ActionItemUpdateDto dto, string updatedByUserId, CancellationToken ct)
    {
        // Load without User navigations to avoid tracking ApplicationUser entities
        // (IdentityUser.ConcurrencyStamp is an IsConcurrencyToken column — tracking
        //  users here can cause DbUpdateConcurrencyException during SaveChanges).
        var item = await _dbContext.ActionItems
            .Include(a => a.Workspace)
            .Include(a => a.Assignees)
            .Include(a => a.Escalations)
            .FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new KeyNotFoundException($"ActionItem {id} not found.");

        // ── Access (WO-2026-11 P-2) ───────────────────────────────────────────
        // The workspace rule as today, a project manager, or a team member assigned
        // to the item. Through a project role an item stays where it is and its tags
        // are read-only (decision D5). A move by anyone lands in a workspace they see
        // at workspace level, and in a project they may manage, of that workspace
        // (decision D12).
        await _access.EnsureCanWorkOnItemAsync(id);
        var movedWorkspaceId = dto.WorkspaceId ?? item.WorkspaceId;
        Guid? movedProjectId = dto.ProjectId is null
            ? item.ProjectId
            : dto.ProjectId.Value == Guid.Empty ? null : dto.ProjectId.Value;
        var moves = movedWorkspaceId != item.WorkspaceId || movedProjectId != item.ProjectId;
        if (!await _access.IsWorkspaceLevelAsync(item.WorkspaceId))
        {
            if (moves) throw new ProjectAccessDeniedException(ProjectAccessDeniedException.NoMove);
            if (dto.Tags is not null) throw new ProjectAccessDeniedException(ProjectAccessDeniedException.TagsReadOnly);
        }
        else if (moves)
        {
            // P-2b: taking an item out of a project needs the manage right on that
            // project, another workspace the right to add items there (B2), and a
            // target project the manage right on it.
            if (item.ProjectId is { } sourceProjectId && movedProjectId != sourceProjectId)
                await _access.EnsureCanManageAsync(sourceProjectId);
            if (movedWorkspaceId != item.WorkspaceId)
                await _access.EnsureCanCreateInWorkspaceAsync(movedWorkspaceId, project: false);
            if (movedProjectId is { } targetProjectId)
            {
                var target = await _access.EnsureCanManageAsync(targetProjectId);
                if (target.WorkspaceId != movedWorkspaceId)
                    throw new ArgumentException("A project's action items must be in the project's workspace.");
            }
        }

        // ── Block edits on completed items ────────────────────────────────────
        // The one exception (WO-2026-11 A-1): a payload that only sets the
        // actual dates, so the recorded start / completion day can be corrected.
        if (item.Status == ActionStatus.Done && !(dto.ChangesOnlyActualDates() && dto.HasActualDates()))
            throw new InvalidOperationException("Completed action items cannot be edited.");

        // ── Project rules (WO-2026-11 P-4, rule 3) ────────────────────────────
        // An item of a closed project (Pending Approval, Completed, Cancelled) takes
        // only its actual dates (A-1) or, on a Cancelled project, its closing (status
        // → Done / Cancelled / Deferred) — 409 otherwise. A move needs both projects
        // open: out of one is a removal, into one an addition.
        var sourceProject = item.ProjectId is { } sourceId ? await LoadProjectAsync(sourceId, ct) : null;
        var targetProject = movedProjectId is { } targetId
            ? (targetId == item.ProjectId ? sourceProject : await LoadProjectAsync(targetId, ct))
            : null;
        if (targetProject != null)
            targetProject = targetProject with { CallerManages = (await _access.GetAsync(targetProject.Id))?.CanManage == true };
        if (sourceProject != null && !ProjectContentRules.IsOpen(sourceProject.Status)
            && !ActionItemEditScope.AllowedOnClosedProject(
                item, item.Assignees.Select(a => a.UserId).ToList(), dto, sourceProject.Status))
            throw new ProjectClosedForChangesException(ProjectContentRules.ClosedReason(sourceProject.Status)!);
        if (targetProject != null && targetProject.Id != item.ProjectId)
            ProjectContentRules.EnsureOpen(targetProject.Status);
        if (moves)
        {
            // An approval would otherwise write dates or a status onto an item that has
            // changed project since the request was raised.
            if (await _dbContext.ActionItemWorkflowRequests.AnyAsync(
                    r => r.ActionItemId == id && r.Status == WorkflowRequestStatus.Pending, ct))
                throw new ProjectRuleConflictException(MoveWithPendingRequest);
            // A standalone item's date change becomes a request (below); moving it into a
            // project in the same save would let that request land on a project item.
            var redates = (dto.StartDate is not null && !ActionItemSubItemRules.SameDay(dto.StartDate, item.StartDate))
                          || (dto.DueDate is not null && dto.DueDate.Value.Date != item.DueDate.Date);
            if (item.IsStandalone && movedProjectId != null && redates)
                throw new ProjectRuleViolationException(MoveAndRedate);
        }

        // ── Planned dates (WO-2026-11 P-4b, AM-6 rules 2–4) ───────────────────
        // Replaces the freeze of every project item's planned dates once the project left
        // Draft. A change (by calendar day) of a project item's planned dates: Draft — whoever
        // may work on it (unchanged); Active / On Hold — only someone who manages the project
        // (403: the others raise a date-change request); Pending Approval, Completed,
        // Cancelled — refused (409). Checked against the project the item will be in.
        var plannedStartChanges = dto.StartDate is not null && !ActionItemSubItemRules.SameDay(dto.StartDate, item.StartDate);
        var plannedDueChanges   = dto.DueDate is not null && dto.DueDate.Value.Date != item.DueDate.Date;
        var datesProject = movedProjectId is null ? null : targetProject ?? sourceProject;
        if (datesProject != null && (plannedStartChanges || plannedDueChanges))
            await _access.EnsureCanChangeItemPlannedDatesAsync(datesProject.Id);
        var scheduleChangeReason = ScheduleChangeLog.CleanReason(dto.ScheduleChangeReason);

        // ── Working-day rule (WO-2026-11 C-3) ─────────────────────────────────
        // Runs before the standalone branch below. That branch turns a date
        // change into an approval request and only logs a failure, so a refused
        // date has to stop the save here or it would be dropped silently.
        // Only dates whose day changes are checked (Q8). A standalone item is
        // checked against its current workspace, as its request will be.
        var calendarWorkspaceId = item.IsStandalone ? item.WorkspaceId : dto.WorkspaceId ?? item.WorkspaceId;
        await _calendars.EnsureWorkingDaysAsync(calendarWorkspaceId, new[]
        {
            WorkingDateCheck.Changed("Planned start", dto.StartDate, item.StartDate),
            WorkingDateCheck.Changed("Planned end",   dto.DueDate,   item.DueDate),
        }, ct);

        // ── Actual dates (WO-2026-11 A-1) ─────────────────────────────────────
        // Worked out (and validated) before the standalone branch, so a refused
        // value stops the save before any approval request is created. A status
        // the standalone branch sends for approval does not change in this save.
        // The planned-date freeze, the date-change workflow and the working-day
        // rule do not apply to actual dates.
        var statusSentForApproval = item.IsStandalone
                                    && dto.Status is not null
                                    && RequiresStatusApproval(item.Status, dto.Status.Value);
        var targetStatus = statusSentForApproval ? item.Status : dto.Status ?? item.Status;
        var actualStart  = item.ActualStartDate;
        var actualEnd    = item.ActualEndDate;
        if (dto.HasActualDates() || targetStatus != item.Status)
        {
            var today = await ActionItemActualDates.TodayForWorkspaceAsync(_calendars, calendarWorkspaceId, ct);
            (actualStart, actualEnd) = ActionItemActualDates.Resolve(
                item.Status, targetStatus, targetStatus,
                item.ActualStartDate, item.ActualEndDate,
                dto.ActualStartDate, dto.ClearActualStartDate == true, dto.ActualEndDate,
                today);
        }

        // ── Source (WO-2026-12 F-5) ───────────────────────────────────────────
        // Checked before the standalone branch raises requests, so a refused value
        // leaves nothing behind. The Done-item and closed-project rules above already
        // treat the source fields like any other field.
        var sourceAfter = (item.Source, Reference: item.SourceReference, Date: item.SourceDate);
        if (dto.HasSourceFields())
        {
            var today = dto.SourceDate is null ? DateTime.UtcNow.Date
                : await ActionItemActualDates.TodayForWorkspaceAsync(_calendars, calendarWorkspaceId, ct);
            var resolved = ActionItemSourceRules.AfterUpdate(item, dto, today);
            sourceAfter = (resolved.Source, resolved.Reference, resolved.Date);
        }

        // ── Milestone (WO-2026-11 P-4, AM-2 and rule 5) ───────────────────────
        // Worked out before tags are resolved and before the standalone branch raises
        // requests, so a refusal leaves nothing behind. An item outside a project has no
        // milestone. In a project, a new milestone (named, cleared, or the old project's
        // dropped on a move) is the named live one of that project or its General
        // milestone, and must hold the item's planned dates; with the milestone unchanged,
        // a changed planned date must stay inside it (unchanged legacy dates are not checked).
        var newMilestoneId = item.MilestoneId;
        GeneralMilestone.Placement? placement = null;
        if (movedProjectId is null)
        {
            if (dto.MilestoneId is { } orphanMilestone && orphanMilestone != Guid.Empty)
                throw new ProjectRuleViolationException(MilestoneWithoutProject);
            newMilestoneId = null;
        }
        else if (targetProject != null)
        {
            var finalStart = dto.StartDate ?? item.StartDate;
            var finalDue   = dto.DueDate   ?? item.DueDate;
            var requested  = dto.MilestoneId;
            if (movedProjectId != item.ProjectId
                || requested == Guid.Empty
                || (requested is { } named && named != item.MilestoneId))
            {
                placement = await PlaceInProjectAsync(
                    targetProject, requested is { } r && r != Guid.Empty ? r : null, finalStart, finalDue, ct);
                newMilestoneId = placement.Milestone.Id;
            }
            else if (item.MilestoneId is { } currentMilestoneId)
            {
                var startChanges = dto.StartDate is not null && !ActionItemSubItemRules.SameDay(dto.StartDate, item.StartDate);
                var dueChanges   = dto.DueDate is not null && dto.DueDate.Value.Date != item.DueDate.Date;
                if (startChanges || dueChanges)
                {
                    var current = await _dbContext.Milestones
                        .FirstOrDefaultAsync(m => m.Id == currentMilestoneId && m.ProjectId == targetProject.Id, ct);
                    if (current is { IsGeneral: true })
                        EnsureItemFits(_dbContext, targetProject, current, finalStart, finalDue);
                    else if (current != null
                             && PlannedDateRules.ItemProblem(
                                    startChanges ? finalStart : null,
                                    dueChanges ? finalDue : current.PlannedStartDate,   // an unchanged end is not checked
                                    GeneralMilestone.Ref(current)) is { } problem)
                        throw new PlannedDatesOutsideException(problem);
                }
            }
        }

        // ── Tags (WO-2026-11 A-5) ─────────────────────────────────────────────
        // Resolved before the standalone branch (which creates approval
        // requests) so a refused tag stops the save first. Tags always belong
        // to the item's workspace: when the save moves the item, the names it
        // carries (or the ones sent) are looked up in — or added to — the new
        // workspace (D2). New tags are saved here, before any other change is
        // tracked. While the tag tables are missing there are no tags to keep:
        // a save without tags (or with an empty list) goes through, one with
        // tags gets 503.
        var tagWorkspaceId   = dto.WorkspaceId ?? item.WorkspaceId;
        var workspaceChanges = tagWorkspaceId != item.WorkspaceId;
        IReadOnlyList<Tag>? newTags = null;
        if (dto.Tags is not null || workspaceChanges)
        {
            var sentNames = dto.Tags is null ? null : TagRules.CleanAll(dto.Tags);
            if (await _tags.IsAvailableAsync(ct))
            {
                var names = sentNames ?? await _tags.GetItemTagNamesAsync(item.Id, ct);
                newTags = await _tags.ResolveAsync(tagWorkspaceId, names, updatedByUserId, ct);
            }
            else if (sentNames is { Count: > 0 })
            {
                throw new TagsUnavailableException();
            }
        }

        // ── Workflow auto-request for standalone items ─────────────────────────
        if (item.IsStandalone)
        {
            var workflowService = _scopeFactory.CreateScope().ServiceProvider
                .GetRequiredService<IActionItemWorkflowService>();

            // Date freeze: auto-create a date change request instead of applying directly
            var dateChanged = (dto.StartDate is not null && dto.StartDate.Value != item.StartDate) ||
                              (dto.DueDate   is not null && dto.DueDate.Value   != item.DueDate);
            if (dateChanged)
            {
                try
                {
                    await workflowService.CreateDateChangeRequestAsync(
                        new CreateDateChangeRequestDto
                        {
                            ActionItemId = item.Id,
                            NewStartDate = dto.StartDate ?? item.StartDate,
                            NewDueDate   = dto.DueDate   ?? item.DueDate,
                            Reason       = "Date change requested via action item edit."
                        }, updatedByUserId);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not auto-create date change request for {Id}", item.Id);
                }

                // Strip the date fields so the update proceeds without changing dates
                dto.StartDate = null;
                dto.DueDate   = null;
            }

            // Status approval: auto-create a status change request for terminal transitions
            if (dto.Status is not null && dto.Status.Value != item.Status)
            {
                if (statusSentForApproval)
                {
                    try
                    {
                        await workflowService.CreateStatusChangeRequestAsync(
                            new CreateStatusChangeRequestDto
                            {
                                ActionItemId = item.Id,
                                NewStatus    = dto.Status.Value,
                                Reason       = "Status change requested via action item edit."
                            }, updatedByUserId);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Could not auto-create status change request for {Id}", item.Id);
                    }

                    // Strip the status field so the update proceeds without changing status
                    dto.Status = null;
                }
            }
        }

        // Patch only the fields that were supplied
        var previousProjectId = item.ProjectId;
        if (dto.Title       is not null) item.Title       = dto.Title;
        if (dto.Description is not null) item.Description = dto.Description;
        if (dto.WorkspaceId is not null) item.WorkspaceId = dto.WorkspaceId.Value;
        if (dto.ProjectId   is not null) item.ProjectId   = dto.ProjectId.Value == Guid.Empty ? null : dto.ProjectId.Value;
        item.MilestoneId = newMilestoneId;   // WO-2026-11 P-4: worked out above
        // The standalone flag follows the project link and changes only when this
        // save changes the link; dto.IsStandalone is ignored (WO-2026-11 A-1b).
        item.IsStandalone = ActionItemStandalone.AfterUpdate(item.IsStandalone, previousProjectId, item.ProjectId);
        if (dto.Priority    is not null) item.Priority    = dto.Priority.Value;
        if (dto.Status      is not null) item.Status      = dto.Status.Value;
        // Planned dates: only a change of calendar day is applied (a standalone item's
        // change was turned into a request above and its dates stripped).
        var oldPlannedStart = item.StartDate;
        var oldPlannedDue   = item.DueDate;
        if (dto.StartDate is not null && !ActionItemSubItemRules.SameDay(dto.StartDate, item.StartDate))
            item.StartDate = dto.StartDate.Value;
        if (dto.DueDate is not null && dto.DueDate.Value.Date != item.DueDate.Date)
            item.DueDate = dto.DueDate.Value;
        // D8: moved into another project, or out of one — its baseline belonged to the old
        // project; in the new one it was added after approval.
        if (item.ProjectId != previousProjectId)
        {
            item.BaselineStartDate = null;
            item.BaselineDueDate   = null;
        }
        // Rule 6: a change after the project's baseline is recorded.
        if (item.ProjectId is { } finalProjectId && targetProject is { HasBaseline: true })
            ScheduleChangeLog.Record(_dbContext, projectHasBaseline: true, finalProjectId,
                ScheduleChangeRecordType.ActionItem, item.Id, item.ActionId, item.Title,
                oldPlannedStart, oldPlannedDue, item.StartDate, item.DueDate,
                ScheduleChangeCause.Direct, scheduleChangeReason);
        if (dto.Progress    is not null) item.Progress    = dto.Progress.Value;
        if (dto.IsEscalated is not null) item.IsEscalated = dto.IsEscalated.Value;
        item.ActualStartDate = actualStart;
        item.ActualEndDate   = actualEnd;
        (item.Source, item.SourceReference, item.SourceDate) = sourceAfter;   // WO-2026-12 F-5

        // Auto-set progress to 100 when status is Done
        if (dto.Status == ActionStatus.Done)
            item.Progress = 100;

        // Add escalation entry when escalated with explanation
        if (dto.IsEscalated == true && !string.IsNullOrWhiteSpace(dto.EscalationExplanation))
        {
            _dbContext.ActionItemEscalations.Add(new ActionItemEscalation
            {
                Id                = Guid.NewGuid(),
                ActionItemId      = item.Id,
                Explanation       = dto.EscalationExplanation.Trim(),
                EscalatedByUserId = updatedByUserId,
                CreatedAt         = DateTime.UtcNow,
            });
        }

        // Tags (WO-2026-11 A-5) — replaced, or carried over to the new workspace
        if (newTags is not null)
            await _tags.ReplaceItemTagsAsync(item, newTags, ct);

        // Replace assignees when a new list is supplied
        if (dto.AssigneeIds is not null)
        {
            // Remove existing
            _dbContext.ActionItemAssignees.RemoveRange(item.Assignees);

            // Add new
            item.Assignees.Clear();
            foreach (var userId in dto.AssigneeIds.Distinct())
            {
                item.Assignees.Add(new ActionItemAssignee
                {
                    ActionItemId = item.Id,
                    UserId       = userId,
                });
            }
        }

        await SaveWithGeneralAsync(item, placement, targetProject, ct);

        // Re-fetch so navigations reflect changes
        var updated = await _dbContext.ActionItems
            .Include(a => a.Workspace)
            .Include(a => a.Project)
            .Include(a => a.Milestone)
            .Include(a => a.Assignees).ThenInclude(aa => aa.User)
            .Include(a => a.Escalations).ThenInclude(e => e.EscalatedByUser)
            .FirstAsync(a => a.Id == id, ct);

        _logger.LogInformation("ActionItem {Id} updated", id);

        // Fire-and-forget email for escalation
        if (dto.IsEscalated == true)
        {
            var capturedUpdated = updated;
            _ = Task.Run(async () =>
            {
                using var scope = _scopeFactory.CreateScope();
                var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();
                var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

                try
                {
                    var placeholders = BuildActionItemPlaceholders(capturedUpdated);
                    var recipients = await GetActionItemRecipientEmailsFromDbAsync(db, capturedUpdated);
                    await emailSender.SendEmailAsync("ActionItem.Escalated", placeholders,
                        recipients, "ActionItem", capturedUpdated.Id, updatedByUserId);

                    // In-app notifications
                    var actorName = await GetUserDisplayNameFromDbAsync(db, updatedByUserId);
                    var recipientIds = GetActionItemRecipientUserIds(capturedUpdated, updatedByUserId);
                    var notifications = recipientIds.Select(uid => new CreateNotificationDto
                    {
                        UserId               = uid,
                        Title                = "Action Item Escalated",
                        Message              = $"{capturedUpdated.ActionId} has been escalated",
                        Type                 = "ActionItem",
                        ActionType           = "Escalated",
                        RelatedEntityType    = "ActionItem",
                        RelatedEntityId      = capturedUpdated.Id,
                        RelatedEntityCode    = capturedUpdated.ActionId,
                        Url                  = $"{_appSettings.FrontendBaseUrl}/actions/{capturedUpdated.Id}/view",
                        CreatedByUserId      = updatedByUserId,
                        CreatedByDisplayName = actorName,
                    }).ToList();
                    if (notifications.Count > 0)
                        await notifService.CreateBulkAsync(notifications);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error sending escalation notifications for ActionItem {Id}", capturedUpdated.Id);
                }
            });
        }

        var updatedDto = ActionItemMapper.ToDto(updated);
        await FillSubItemCountsAsync(new[] { updatedDto }, null, ct);
        await _tags.FillTagsAsync(new[] { updatedDto }, ct);
        await FillMyAccessAsync(new[] { updatedDto });
        return updatedDto;
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var item = await _dbContext.ActionItems
            .FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new KeyNotFoundException($"ActionItem {id} not found.");

        // WO-2026-11 P-2 / P-2b (B3): a project item needs the manage right on its
        // project; a standalone item its creator, the workspace's admins or an Admin.
        await _access.EnsureCanDeleteItemAsync(item.WorkspaceId, item.ProjectId, item.CreatedByUserId);

        // WO-2026-11 P-4 (AM-3): a project item may be removed while the project is
        // Draft, Active or On Hold (409 otherwise; before P-4 only in Draft).
        if (item.ProjectId.HasValue && await LoadProjectAsync(item.ProjectId.Value, ct) is { } parentProject)
            ProjectContentRules.EnsureOpen(parentProject.Status);

        item.IsDeleted = true;
        // Sub-items go with their parent and come back with it (WO-2026-11 A-2, D2).
        var subItemCount = await ActionItemSubItemCascade.DeleteWithParentsAsync(_dbContext, new[] { id }, ct);
        await _dbContext.SaveChangesAsync(ct);

        _logger.LogInformation("ActionItem {Id} soft-deleted with {SubItemCount} sub-items", id, subItemCount);
    }

    public async Task RestoreAsync(Guid id, CancellationToken ct)
    {
        var item = await _dbContext.ActionItems
            .IgnoreQueryFilters()
            .WhereWorkspaceVisibleTo(_dbContext)
            .Include(a => a.Project)
            .FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new KeyNotFoundException($"ActionItem {id} not found.");

        if (!item.IsDeleted)
            throw new InvalidOperationException("Action item is not deleted.");

        if (item.ProjectId != null && item.Project != null && item.Project.IsDeleted)
            throw new InvalidOperationException("Cannot restore this action item because its parent project is deleted. Restore the project first.");

        // WO-2026-11 P-2 / P-2b (B3): the same right as deleting it.
        await _access.EnsureCanDeleteItemAsync(item.WorkspaceId, item.ProjectId, item.CreatedByUserId);

        // WO-2026-11 P-4: back into a project only while it is Draft, Active or On Hold
        // (409). An item whose milestone is gone (deleted, or of another project) comes
        // back in the project's General milestone (D6). Its dates do not change, so rule 5
        // is not applied: a conflict shows in the date-conflicts report instead.
        GeneralMilestone.ProjectDates? project = null;
        GeneralMilestone.Placement? placement = null;
        if (item.ProjectId is { } projectId && item.Project != null)
        {
            ProjectContentRules.EnsureOpen(item.Project.Status);
            project = new GeneralMilestone.ProjectDates(
                item.Project.Id, item.Project.WorkspaceId, item.Project.Status,
                item.Project.PlannedStartDate, item.Project.PlannedEndDate,
                HasBaseline: item.Project.BaselinePlannedEndDate != null, CallerManages: true);
            if (item.MilestoneId is { } milestoneId
                && !await _dbContext.Milestones.AnyAsync(m => m.Id == milestoneId && m.ProjectId == projectId, ct))
            {
                placement = await GeneralMilestone.PlaceAsync(
                    _dbContext, _calendars, project, item.StartDate, item.DueDate, checkDates: false, ct);
                item.MilestoneId = placement.Milestone.Id;
            }
        }

        item.IsDeleted = false;
        // Only the sub-items deleted together with this item (WO-2026-11 A-2, D2).
        var subItemCount = await ActionItemSubItemCascade.RestoreWithParentsAsync(_dbContext, new[] { id }, ct);
        await SaveWithGeneralAsync(item, placement, project, ct, checkDates: false);

        _logger.LogInformation("ActionItem {Id} restored with {SubItemCount} sub-items", id, subItemCount);
    }

    public async Task UpdateStatusAsync(Guid id, ActionStatus newStatus, CancellationToken ct)
    {
        var item = await _dbContext.ActionItems
            .FirstOrDefaultAsync(a => a.Id == id, ct)
            ?? throw new KeyNotFoundException($"ActionItem {id} not found.");

        await _access.EnsureCanWorkOnItemAsync(id);   // WO-2026-11 P-2

        // WO-2026-11 P-4 (rule 3): on a closed project only closing an open item of a
        // Cancelled project (carve-out b) — 409 otherwise.
        if (item.ProjectId is { } projectId
            && await LoadProjectAsync(projectId, ct) is { } project
            && !ProjectContentRules.IsOpen(project.Status)
            && !ProjectContentRules.AllowsClosing(project.Status, item.Status, newStatus))
            throw new ProjectClosedForChangesException(ProjectContentRules.ClosedReason(project.Status)!);

        // ── Workflow auto-request for standalone items ─────────────────────────
        if (item.IsStandalone && newStatus != item.Status)
        {
            if (RequiresStatusApproval(item.Status, newStatus))
            {
                // Auto-create a workflow request instead of blocking
                var workflowService = _scopeFactory.CreateScope().ServiceProvider
                    .GetRequiredService<IActionItemWorkflowService>();
                await workflowService.CreateStatusChangeRequestAsync(
                    new CreateStatusChangeRequestDto
                    {
                        ActionItemId = item.Id,
                        NewStatus    = newStatus,
                        Reason       = "Status change requested."
                    }, "system");
                return; // Don't apply the status change — wait for approval
            }
        }

        var previousStatus = item.Status;
        item.Status = newStatus;

        // Completing an item auto-sets progress to 100
        if (newStatus == ActionStatus.Done)
        {
            item.Progress = 100;
        }
        // An open status asked for on an item past its planned end is stored as Overdue — the
        // dashboards' rule (ActionItemRules.IsOverdue): by date, so not on the due day, and
        // never for Deferred or Cancelled, which are kept as asked.
        else if (ActionItemRules.IsOverdue(newStatus, item.DueDate, DateTime.UtcNow.Date))
        {
            item.Status = ActionStatus.Overdue;
        }

        // ── Actual dates (WO-2026-11 A-1) ─────────────────────────────────────
        // The asked-for status counts for the actual start: In Progress on a
        // past-due item is stored as Overdue, but the work did start.
        if (newStatus != previousStatus || item.Status != previousStatus)
        {
            var today = await ActionItemActualDates.TodayForWorkspaceAsync(_calendars, item.WorkspaceId, ct);
            ActionItemActualDates.ApplyStatusChange(item, previousStatus, newStatus, today);
        }

        await _dbContext.SaveChangesAsync(ct);

        _logger.LogInformation("ActionItem {Id} status set to {Status}", id, item.Status);

        // Fire-and-forget email notifications for status change
        var capturedItem = item;
        var capturedStatus = item.Status;
        _ = Task.Run(async () =>
        {
            using var scope = _scopeFactory.CreateScope();
            var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
            var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

            try
            {
                // Re-fetch with navigations for placeholder resolution
                var full = await db.ActionItems
                    .IgnoreQueryFilters()
                    .Include(a => a.Workspace)
                    .Include(a => a.Project)
                    .Include(a => a.Assignees).ThenInclude(aa => aa.User)
                    .FirstOrDefaultAsync(a => a.Id == capturedItem.Id);
                if (full is null) return;

                var placeholders = BuildActionItemPlaceholders(full);
                var recipients = await GetActionItemRecipientEmailsFromDbAsync(db, full);

                await emailSender.SendEmailAsync("ActionItem.StatusChanged", placeholders,
                    recipients, "ActionItem", full.Id, full.CreatedByUserId);

                if (capturedStatus == ActionStatus.Done)
                {
                    var allRecipients = new List<string>(recipients);
                    if (full.Project != null)
                    {
                        var pmEmail = await GetUserEmailFromDbAsync(db, full.Project.ProjectManagerUserId);
                        if (pmEmail is not null) allRecipients.Add(pmEmail);
                    }
                    await emailSender.SendEmailAsync("ActionItem.Completed", placeholders,
                        allRecipients.Distinct().ToList(), "ActionItem", full.Id, full.CreatedByUserId);
                }
                else if (capturedStatus == ActionStatus.Overdue)
                {
                    await emailSender.SendEmailAsync("ActionItem.Overdue", placeholders,
                        recipients, "ActionItem", full.Id, full.CreatedByUserId);
                }

                // In-app notifications for status change
                var actorName = await GetUserDisplayNameFromDbAsync(db, full.CreatedByUserId);
                var recipientIds = GetActionItemRecipientUserIds(full, null);
                var url = $"{_appSettings.FrontendBaseUrl}/actions/{full.Id}/view";

                string title, actionType;
                if (capturedStatus == ActionStatus.Done)
                {
                    title = "Action Item Completed";
                    actionType = "Completed";
                    if (full.Project != null && !string.IsNullOrWhiteSpace(full.Project.ProjectManagerUserId))
                        recipientIds.Add(full.Project.ProjectManagerUserId);
                    recipientIds = recipientIds.Distinct().ToList();
                }
                else if (capturedStatus == ActionStatus.Overdue)
                {
                    title = "Action Item Overdue";
                    actionType = "Overdue";
                }
                else
                {
                    title = "Status Updated";
                    actionType = "StatusChanged";
                }

                var notifications = recipientIds.Select(uid => new CreateNotificationDto
                {
                    UserId               = uid,
                    Title                = title,
                    Message              = $"{full.ActionId} status changed to {capturedStatus}",
                    Type                 = "ActionItem",
                    ActionType           = actionType,
                    RelatedEntityType    = "ActionItem",
                    RelatedEntityId      = full.Id,
                    RelatedEntityCode    = full.ActionId,
                    Url                  = url,
                    CreatedByUserId      = full.CreatedByUserId,
                    CreatedByDisplayName = actorName,
                }).ToList();
                if (notifications.Count > 0)
                    await notifService.CreateBulkAsync(notifications);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending status change notifications for ActionItem {Id}", capturedItem.Id);
            }
        });
    }

    /// <summary>
    /// Flags Overdue the items the dashboards count as overdue (ActionItemRules.OverduePredicate)
    /// that are not flagged yet: To Do, In Progress and In Review items whose planned end is
    /// before today. Done, Deferred and Cancelled items, and items on their due day, are left alone.
    /// </summary>
    public async Task<int> ProcessOverdueItemsAsync(CancellationToken ct)
    {
        var overdueItems = await _dbContext.ActionItems
            .Where(ActionItemRules.OverduePredicate(DateTime.UtcNow.Date))
            .Where(a => a.Status != ActionStatus.Overdue)
            .ToListAsync(ct);

        foreach (var item in overdueItems)
            item.Status = ActionStatus.Overdue;

        if (overdueItems.Count > 0)
            await _dbContext.SaveChangesAsync(ct);

        _logger.LogInformation("Marked {Count} action items as Overdue", overdueItems.Count);

        return overdueItems.Count;
    }

    // -------------------------------------------------------------------------
    // Project rules (WO-2026-11 P-4)
    // -------------------------------------------------------------------------

    public const string MilestoneOfAnotherProject = "The milestone is not one of this project's milestones.";
    public const string MilestoneWithoutProject   = "An action item without a project cannot have a milestone.";
    public const string MoveWithPendingRequest =
        "This action item has a pending date or status change request. It can be moved once the request has been reviewed.";
    public const string MoveAndRedate =
        "Move the action item into the project first, then change its planned dates.";

    /// <summary>
    /// The project as the placement and the project rules need it; null when hidden or deleted.
    /// <paramref name="callerManages"/> (P-4b): the caller may widen General on an Active / On Hold project.
    /// </summary>
    private async Task<GeneralMilestone.ProjectDates?> LoadProjectAsync(Guid projectId, CancellationToken ct, bool callerManages = false) =>
        await _dbContext.Projects.AsNoTracking()
            .Where(p => p.Id == projectId && !p.IsDeleted)
            .Select(p => new GeneralMilestone.ProjectDates(
                p.Id, p.WorkspaceId, p.Status, p.PlannedStartDate, p.PlannedEndDate,
                p.BaselinePlannedEndDate != null, callerManages))
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// The milestone a project item goes into (P-4, AM-2 and rule 5): the named one — a
    /// live milestone of this project, whose planned dates must hold the item's — or, when
    /// none is named, the project's General milestone (created on demand; widened in
    /// Draft, never once the project has left Draft).
    /// </summary>
    private async Task<GeneralMilestone.Placement> PlaceInProjectAsync(
        GeneralMilestone.ProjectDates project, Guid? requestedMilestoneId, DateTime? start, DateTime due, CancellationToken ct)
    {
        if (requestedMilestoneId is not { } milestoneId || milestoneId == Guid.Empty)
            return await GeneralMilestone.PlaceAsync(_dbContext, _calendars, project, start, due, checkDates: true, ct);

        var milestone = await _dbContext.Milestones
            .FirstOrDefaultAsync(m => m.Id == milestoneId && m.ProjectId == project.Id, ct)
            ?? throw new ProjectRuleViolationException(MilestoneOfAnotherProject);
        EnsureItemFits(_dbContext, project, milestone, start, due);
        return new GeneralMilestone.Placement(milestone, Created: false);
    }

    /// <summary>
    /// Rule 5 for an item in <paramref name="milestone"/> (the General one is widened in Draft
    /// and — P-4b — for a manager on an Active / On Hold project, within the project's dates).
    /// </summary>
    private static void EnsureItemFits(
        IAppDbContext db, GeneralMilestone.ProjectDates project, Milestone milestone, DateTime? start, DateTime due)
    {
        if (milestone.IsGeneral)
        {
            if (PlannedDateRules.ItemOutsideProjectProblem(start, due, project.Start, project.End) is { } outside)
                throw new PlannedDatesOutsideException(outside);
            GeneralMilestone.Hold(db, milestone, project, start, due);
        }
        else if (PlannedDateRules.ItemProblem(start, due, GeneralMilestone.Ref(milestone)) is { } problem)
        {
            throw new PlannedDatesOutsideException(problem);
        }
    }

    /// <summary>
    /// Saves. When this save adds a General milestone and another request created the
    /// project's General milestone at the same moment (the filtered unique index refuses
    /// the second), the item joins that one instead — re-checked against its dates — and
    /// the save runs once more.
    /// </summary>
    private async Task SaveWithGeneralAsync(
        ActionItem item, GeneralMilestone.Placement? placement, GeneralMilestone.ProjectDates? project,
        CancellationToken ct, bool checkDates = true)
    {
        try
        {
            await _dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (placement is { Created: true } && project != null)
        {
            _dbContext.Milestones.Remove(placement.Milestone);   // still Added: this detaches it
            var existing = await GeneralMilestone.FindAsync(_dbContext, project.Id, ct);
            if (existing is null) throw;
            if (checkDates)
                GeneralMilestone.Hold(_dbContext, existing, project, item.StartDate, item.DueDate);
            item.MilestoneId = existing.Id;
            await _dbContext.SaveChangesAsync(ct);
            _logger.LogInformation("ActionItem {Id} joined the General milestone created by another request", item.Id);
        }
    }

    // -------------------------------------------------------------------------
    // Workflow bypass (called after approval — skips standalone guards)
    // -------------------------------------------------------------------------

    public async Task ApplyApprovedDateChangeAsync(Guid actionItemId, DateTime? newStartDate, DateTime? newDueDate)
    {
        var item = await _dbContext.ActionItems
            .Include(a => a.Project)
            .FirstOrDefaultAsync(a => a.Id == actionItemId)
            ?? throw new KeyNotFoundException($"ActionItem {actionItemId} not found.");

        var (oldStart, oldDue) = (item.StartDate, item.DueDate);
        if (newStartDate.HasValue)
            item.StartDate = newStartDate.Value;
        if (newDueDate.HasValue)
            item.DueDate = newDueDate.Value;
        // WO-2026-11 P-4b (rule 6): after the project's baseline the change is recorded.
        if (item.Project is { } project)
            ScheduleChangeLog.Record(_dbContext, project.BaselinePlannedEndDate != null, project.Id,
                ScheduleChangeRecordType.ActionItem, item.Id, item.ActionId, item.Title,
                oldStart, oldDue, item.StartDate, item.DueDate, ScheduleChangeCause.ApprovedRequest, reason: null);

        item.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync(default);

        _logger.LogInformation(
            "Approved date change applied to ActionItem {Id}: StartDate={StartDate}, DueDate={DueDate}",
            actionItemId, newStartDate, newDueDate);
    }

    public async Task ApplyApprovedStatusChangeAsync(Guid actionItemId, ActionStatus newStatus)
    {
        var item = await _dbContext.ActionItems
            .FirstOrDefaultAsync(a => a.Id == actionItemId)
            ?? throw new KeyNotFoundException($"ActionItem {actionItemId} not found.");

        var previousStatus = item.Status;
        item.Status = newStatus;

        if (newStatus == ActionStatus.Done)
            item.Progress = 100;

        // Actual dates (WO-2026-11 A-1): same rule as every other status path.
        if (newStatus != previousStatus)
        {
            var today = await ActionItemActualDates.TodayForWorkspaceAsync(_calendars, item.WorkspaceId);
            ActionItemActualDates.ApplyStatusChange(item, previousStatus, newStatus, today);
        }

        item.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync(default);

        _logger.LogInformation(
            "Approved status change applied to ActionItem {Id}: Status={Status}",
            actionItemId, newStatus);
    }

    // -------------------------------------------------------------------------
    // My Stats
    // -------------------------------------------------------------------------

    public async Task<ActionItemMyStatsDto> GetMyStatsAsync(string userId, CancellationToken ct)
    {
        var baseQuery = _dbContext.ActionItems
            .Where(a => !a.IsDeleted && a.Assignees.Any(aa => aa.UserId == userId));

        var total      = await baseQuery.CountAsync(ct);
        var critical   = await baseQuery.CountAsync(a => a.Priority == ActionPriority.Critical, ct);
        var inProgress = await baseQuery.CountAsync(a => a.Status == ActionStatus.InProgress, ct);
        var completed  = await baseQuery.CountAsync(a => a.Status == ActionStatus.Done, ct);
        // The dashboards' rule, as on the red rows (isOverdue): open and flagged Overdue or past its planned end.
        var overdue    = await baseQuery.CountAsync(ActionItemRules.OverduePredicate(DateTime.UtcNow.Date), ct);

        decimal completionRate = total > 0
            ? Math.Round((decimal)completed / total * 100, 1) : 0;

        var completedOnTime = await baseQuery
            .CountAsync(a => a.Status == ActionStatus.Done && a.UpdatedAt <= a.DueDate, ct);
        decimal onTimeRate = completed > 0
            ? Math.Round((decimal)completedOnTime / completed * 100, 1) : 0;

        return new ActionItemMyStatsDto
        {
            TotalCount          = total,
            CriticalCount       = critical,
            InProgressCount     = inProgress,
            CompletedCount      = completed,
            OverdueCount        = overdue,
            CompletionRate      = completionRate,
            OnTimeCompletionRate = onTimeRate,
        };
    }

    // -------------------------------------------------------------------------
    // Status approval
    // -------------------------------------------------------------------------

    /// <summary>
    /// True when moving a standalone item from <paramref name="current"/> to
    /// <paramref name="target"/> needs an approved status-change request:
    /// a terminal target (Done / Deferred / Cancelled) from an open status.
    /// Used by both PUT and PATCH /status so the two cannot drift.
    /// </summary>
    private static bool RequiresStatusApproval(ActionStatus current, ActionStatus target) =>
        target != current
        && target is ActionStatus.Done or ActionStatus.Deferred or ActionStatus.Cancelled
        && current is ActionStatus.ToDo or ActionStatus.InProgress or ActionStatus.InReview or ActionStatus.Overdue;

    // -------------------------------------------------------------------------
    // Email helpers
    // -------------------------------------------------------------------------

    private Dictionary<string, string> BuildActionItemPlaceholders(ActionItem item)
    {
        var assigneeNames = item.Assignees?
            .Where(a => a.User != null)
            .Select(a => $"{a.User.FirstName} {a.User.LastName}".Trim())
            .ToList() ?? [];

        return new Dictionary<string, string>
        {
            ["ActionId"]      = item.ActionId,
            ["Title"]         = item.Title,
            ["Description"]   = item.Description,
            ["Status"]        = item.Status.ToString(),
            ["Priority"]      = item.Priority.ToString(),
            ["DueDate"]       = item.DueDate.ToString("yyyy-MM-dd"),
            ["Progress"]      = item.Progress.ToString(),
            ["AssignedTo"]    = assigneeNames.Count > 0 ? string.Join(", ", assigneeNames) : "Unassigned",
            ["CreatedBy"]     = item.CreatedByUserId ?? "System",
            ["WorkspaceName"] = item.Workspace?.Title ?? string.Empty,
            ["ProjectName"]   = item.Project?.Name ?? string.Empty,
            ["ItemUrl"]       = $"{_appSettings.FrontendBaseUrl}/actions/{item.Id}/view",
        };
    }

    private async Task<List<string>> GetActionItemRecipientEmailsAsync(ActionItem item)
    {
        var userIds = new HashSet<string>();
        if (!string.IsNullOrWhiteSpace(item.CreatedByUserId))
            userIds.Add(item.CreatedByUserId);
        foreach (var a in item.Assignees)
            userIds.Add(a.UserId);

        return await GetActiveUserEmailsAsync(userIds);
    }

    private async Task<string?> GetUserEmailAsync(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await _dbContext.Users
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => u.Email)
            .FirstOrDefaultAsync();
    }

    private async Task<List<string>> GetActiveUserEmailsAsync(IEnumerable<string> userIds)
    {
        var ids = userIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        if (ids.Count == 0) return [];

        return await _dbContext.Users
            .Where(u => ids.Contains(u.Id) && u.IsActive && u.Email != null)
            .Select(u => u.Email!)
            .Distinct()
            .ToListAsync();
    }

    private static List<string> GetActionItemRecipientUserIds(ActionItem item, string? excludeUserId)
    {
        var userIds = new HashSet<string>();
        if (!string.IsNullOrWhiteSpace(item.CreatedByUserId))
            userIds.Add(item.CreatedByUserId);
        foreach (var a in item.Assignees)
            userIds.Add(a.UserId);
        if (!string.IsNullOrWhiteSpace(excludeUserId))
            userIds.Remove(excludeUserId);
        return userIds.ToList();
    }

    private async Task<string?> GetUserDisplayNameAsync(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await _dbContext.Users
            .Where(u => u.Id == userId)
            .Select(u => u.FirstName + " " + u.LastName)
            .FirstOrDefaultAsync();
    }

    // ── Scoped variants for use inside Task.Run (fresh DbContext) ────────────

    private static async Task<string?> GetUserEmailFromDbAsync(IAppDbContext db, string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await db.Users
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => u.Email)
            .FirstOrDefaultAsync();
    }

    private static async Task<List<string>> GetActiveUserEmailsFromDbAsync(IAppDbContext db, IEnumerable<string> userIds)
    {
        var ids = userIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        if (ids.Count == 0) return [];
        return await db.Users
            .Where(u => ids.Contains(u.Id) && u.IsActive && u.Email != null)
            .Select(u => u.Email!)
            .Distinct()
            .ToListAsync();
    }

    private static async Task<string?> GetUserDisplayNameFromDbAsync(IAppDbContext db, string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await db.Users
            .Where(u => u.Id == userId)
            .Select(u => u.FirstName + " " + u.LastName)
            .FirstOrDefaultAsync();
    }

    private static async Task<List<string>> GetActionItemRecipientEmailsFromDbAsync(IAppDbContext db, ActionItem item)
    {
        var userIds = new HashSet<string>();
        if (!string.IsNullOrWhiteSpace(item.CreatedByUserId))
            userIds.Add(item.CreatedByUserId);
        foreach (var a in item.Assignees)
            userIds.Add(a.UserId);
        return await GetActiveUserEmailsFromDbAsync(db, userIds);
    }
}
