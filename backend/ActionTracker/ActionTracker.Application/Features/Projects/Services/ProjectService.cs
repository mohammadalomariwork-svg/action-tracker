using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Extensions;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Workflow.Interfaces;
using ActionTracker.Application.Features.ActionItemSubItems;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Milestones;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Notifications.DTOs;
using ActionTracker.Application.Features.ProjectClassifications.Interfaces;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectPeople.DTOs;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ProjectDependencies;
using ActionTracker.Application.Features.ProjectRisks;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Features.Projects.Interfaces;
using ActionTracker.Application.Features.Workspaces;
using ActionTracker.Application.Features.Workspaces.Services;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ActionTracker.Application.Features.Projects.Services;

public class ProjectService : IProjectService
{
    private readonly IAppDbContext _db;
    private readonly ILogger<ProjectService> _logger;
    private readonly IEmailSender _emailSender;
    private readonly INotificationService _notificationService;
    private readonly AppSettings _appSettings;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IWorkCalendarService _calendars;
    private readonly IProjectClassificationService _classifications;
    private readonly IProjectPeopleService _people;     // WO-2026-11 P-2
    private readonly IProjectAccessService _access;     // WO-2026-11 P-2
    private readonly int _staleAfterDays;               // WO-2026-12 F-2
    private readonly TimeProvider _clock;               // WO-2026-12 F-2

    public ProjectService(
        IAppDbContext db,
        ILogger<ProjectService> logger,
        IEmailSender emailSender,
        INotificationService notificationService,
        IOptions<AppSettings> appSettings,
        IServiceScopeFactory scopeFactory,
        IWorkCalendarService calendars,
        IProjectClassificationService classifications,
        IProjectPeopleService people,
        IOptions<ActionTracker.Application.Features.Dashboards.Widgets.PortfolioOptions>? portfolioOptions = null,
        TimeProvider? clock = null)
    {
        _staleAfterDays      = (portfolioOptions?.Value ?? new()).EffectiveStaleAfterDays;
        _clock               = clock ?? TimeProvider.System;
        _db                  = db;
        _logger              = logger;
        _emailSender         = emailSender;
        _notificationService = notificationService;
        _appSettings         = appSettings.Value;
        _scopeFactory        = scopeFactory;
        _calendars           = calendars;
        _classifications     = classifications;
        _people              = people;
        _access              = new ProjectAccessService(db);
    }

    public async Task<PagedResult<ProjectResponseDto>> GetAllAsync(ProjectFilterDto filter, CancellationToken ct)
    {
        var query = _db.Projects
            .Include(p => p.Workspace)
            .Include(p => p.ProjectManager)
            .Include(p => p.StrategicObjective)
            .Include(p => p.OwnerOrgUnit)
            .Include(p => p.Sponsors).ThenInclude(s => s.User)
            .AsQueryable();

        if (filter.IncludeDeleted)
            query = query.IgnoreQueryFilters()
                .WhereWorkspaceVisibleTo(_db);

        if (filter.WorkspaceId.HasValue)
            query = query.Where(p => p.WorkspaceId == filter.WorkspaceId.Value);

        if (filter.Status.HasValue)
            query = query.Where(p => p.Status == filter.Status.Value);

        if (filter.ProjectType.HasValue)
            query = query.Where(p => p.ProjectType == filter.ProjectType.Value);

        if (filter.Priority.HasValue)
            query = query.Where(p => p.Priority == filter.Priority.Value);

        // Internal classification (WO-2026-11 P-1): by id only, on top of the
        // project filters, so a name never crosses workspaces.
        if (filter.InternalClassificationId.HasValue)
        {
            var classificationId = filter.InternalClassificationId.Value;
            query = query.Where(p => p.InternalClassificationId == classificationId);
        }

        if (filter.Unclassified)
            query = query.Where(p => p.InternalClassificationId == null);

        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var term = filter.SearchTerm.Trim().ToLower();
            query = query.Where(p =>
                p.Name.ToLower().Contains(term) ||
                p.ProjectCode.ToLower().Contains(term) ||
                (p.Description != null && p.Description.ToLower().Contains(term)));
        }

        if (filter.StrategicObjectiveIds != null && filter.StrategicObjectiveIds.Count > 0)
        {
            var objIds = filter.StrategicObjectiveIds;
            query = query.Where(p =>
                p.StrategicObjectiveId.HasValue &&
                objIds.Contains(p.StrategicObjectiveId.Value));
        }

        // Workspace-membership scoping: regular users only see projects in workspaces
        // they're a member/admin of. Privileged roles pass null (no restriction).
        // WO-2026-11 P-2: plus the projects where they hold a project role.
        var roleProjectIds = filter.RoleProjectIds ?? new List<Guid>();
        if (filter.VisibleWorkspaceIds != null)
        {
            var wsIds = filter.VisibleWorkspaceIds;
            if (wsIds.Count == 0 && roleProjectIds.Count == 0)
                query = query.Where(p => false);
            else
                query = query.Where(p => wsIds.Contains(p.WorkspaceId) || roleProjectIds.Contains(p.Id));
        }

        // My Projects (P-2): only projects where the caller holds a project role.
        if (filter.Mine)
            query = roleProjectIds.Count == 0
                ? query.Where(p => false)
                : query.Where(p => roleProjectIds.Contains(p.Id));

        // Sorting
        query = filter.SortBy?.ToLower() switch
        {
            "name"             => filter.SortDescending ? query.OrderByDescending(p => p.Name) : query.OrderBy(p => p.Name),
            "projectcode"      => filter.SortDescending ? query.OrderByDescending(p => p.ProjectCode) : query.OrderBy(p => p.ProjectCode),
            "status"           => filter.SortDescending ? query.OrderByDescending(p => p.Status) : query.OrderBy(p => p.Status),
            "priority"         => filter.SortDescending ? query.OrderByDescending(p => p.Priority) : query.OrderBy(p => p.Priority),
            "plannedstartdate" => filter.SortDescending ? query.OrderByDescending(p => p.PlannedStartDate) : query.OrderBy(p => p.PlannedStartDate),
            "plannedenddate"   => filter.SortDescending ? query.OrderByDescending(p => p.PlannedEndDate) : query.OrderBy(p => p.PlannedEndDate),
            _                  => filter.SortDescending ? query.OrderByDescending(p => p.CreatedAt) : query.OrderBy(p => p.CreatedAt),
        };

        var projected = query.Select(p => new ProjectResponseDto
        {
            Id                          = p.Id,
            ProjectCode                 = p.ProjectCode,
            Name                        = p.Name,
            Description                 = p.Description,
            WorkspaceId                 = p.WorkspaceId,
            WorkspaceTitle              = p.Workspace != null ? p.Workspace.Title : string.Empty,
            ProjectType                 = p.ProjectType,
            Status                      = p.Status,
            Priority                    = p.Priority,
            // Only a live classification of the project's own workspace is shown
            // (the query filter also hides private ones; this guard covers the
            // include-deleted path, which ignores query filters).
            InternalClassificationId    = p.InternalClassification != null && !p.InternalClassification.IsDeleted
                                          && p.InternalClassification.WorkspaceId == p.WorkspaceId
                                              ? p.InternalClassificationId : null,
            InternalClassificationName  = p.InternalClassification != null && !p.InternalClassification.IsDeleted
                                          && p.InternalClassification.WorkspaceId == p.WorkspaceId
                                              ? p.InternalClassification.Name : null,
            InternalClassificationIsActive = p.InternalClassification != null && !p.InternalClassification.IsDeleted
                                          && p.InternalClassification.WorkspaceId == p.WorkspaceId
                                              ? p.InternalClassification.IsActive : (bool?)null,
            StrategicObjectiveId        = p.StrategicObjectiveId,
            StrategicObjectiveStatement = p.StrategicObjective != null ? p.StrategicObjective.Statement : null,
            ProjectManagerUserId        = p.ProjectManagerUserId,
            ProjectManagerName          = p.ProjectManager != null ? p.ProjectManager.FirstName + " " + p.ProjectManager.LastName : string.Empty,
            Sponsors                    = p.Sponsors.Select(s => new SponsorDto
            {
                UserId   = s.UserId,
                FullName = s.User != null ? s.User.FirstName + " " + s.User.LastName : string.Empty,
                Email    = s.User != null ? s.User.Email! : string.Empty,
            }).ToList(),
            OwnerOrgUnitId   = p.OwnerOrgUnitId,
            OwnerOrgUnitName = p.OwnerOrgUnit != null ? p.OwnerOrgUnit.Name : null,
            PlannedStartDate = p.PlannedStartDate,
            PlannedEndDate   = p.PlannedEndDate,
            ActualStartDate  = p.ActualStartDate,
            ActualEndDate    = p.ActualEndDate,
            ApprovedBudget   = p.ApprovedBudget,
            Currency         = p.Currency,
            IsBaselined      = p.IsBaselined,
            IsDeleted        = p.IsDeleted,
            BaselinePlannedStartDate = p.BaselinePlannedStartDate,   // WO-2026-11 P-4b
            BaselinePlannedEndDate   = p.BaselinePlannedEndDate,
            ActionItemCount  = _db.ActionItems.Count(a => a.ProjectId == p.Id),
            CreatedAt        = p.CreatedAt,
            UpdatedAt        = p.UpdatedAt,
        });

        var page = await PagedResult<ProjectResponseDto>.CreateAsync(projected, filter.PageNumber, filter.PageSize, ct);
        await FillMyAccessAsync(page.Items);
        await FillTimeCompletionAsync(page.Items, ct);   // WO-2026-15 PC-1
        await FillObjectivePlanAsync(page.Items, ct);    // WO-2026-15 ST-1
        return page;
    }

    /// <summary>
    /// WO-2026-11 P-2 / P-2b: the caller's roles and rights on each project of a
    /// response — the same rule as the guards (<see cref="IProjectAccessService"/>).
    /// </summary>
    private async Task FillMyAccessAsync(IReadOnlyCollection<ProjectResponseDto> items)
    {
        if (items.Count == 0) return;
        var access = await _access.GetManyAsync(items
            .Select(i => new ProjectFacts(i.Id, i.WorkspaceId, i.ProjectManagerUserId, i.Status)).ToList());
        var listed = await _access.GetListedWorkspaceIdsAsync(items.Select(i => i.WorkspaceId).ToList());   // WO-2026-16 SW-2b

        foreach (var item in items)
        {
            var a = access[item.Id];
            item.MyRoles = a.Roles.ToList();
            item.CanManage = a.CanManage;
            item.CanSubmit = a.CanSubmit;
            item.CanOpenWorkspace = a.WorkspaceLevel;
            item.InWorkspaceList = listed.Contains(item.WorkspaceId) ? null : false;
            item.AllowedStatuses = ProjectStatusRules.AllowedTargets(item.Status).ToList();
            // WO-2026-11 P-4
            item.CanManageItems = a.CanManageItems;
            item.ItemsLockedReason = a.CanManage ? ProjectContentRules.ClosedReason(item.Status) : null;
            item.PlannedDatesFrozen = !a.CanChangePlannedDates;   // per caller since P-4b
            item.CanRequestStatusUpdate = a.CanRequestStatusUpdate;   // WO-2026-12 F-2
        }

        await FillStatusUpdateStateAsync(items);
    }

    /// <summary>
    /// WO-2026-12 F-2: the stale rule on every project response — one grouped query for the last
    /// submitted update of each project, then <c>StatusUpdateRules</c>.
    /// </summary>
    private async Task FillStatusUpdateStateAsync(IReadOnlyCollection<ProjectResponseDto> items)
    {
        var ids = items.Select(i => i.Id).Distinct().ToList();
        var last = await _db.ProjectStatusUpdates.AsNoTracking()
            .Where(u => ids.Contains(u.ProjectId) && u.Status == ProjectStatusUpdateStatus.Submitted)
            .GroupBy(u => u.ProjectId)
            .Select(g => new { ProjectId = g.Key, LastSubmittedAt = g.Max(u => u.SubmittedAt) })
            .ToDictionaryAsync(x => x.ProjectId, x => x.LastSubmittedAt);

        var now = _clock.GetUtcNow().UtcDateTime;
        foreach (var item in items)
        {
            var lastSubmittedAt = last.GetValueOrDefault(item.Id);
            item.LastStatusUpdateAt    = lastSubmittedAt;
            item.DaysSinceStatusUpdate = lastSubmittedAt is { } at
                ? ActionTracker.Application.Features.Dashboard.StatusUpdateRules.DaysSince(at, now)
                : null;
            item.IsStale = ActionTracker.Application.Features.Dashboard.StatusUpdateRules.IsStale(
                item.Status, lastSubmittedAt, item.ActualStartDate, item.CreatedAt, now, _staleAfterDays);
        }
    }

    /// <summary>
    /// WO-2026-15 PC-1: Completion by working days on every project response (<see cref="ProjectTimeCompletion"/>) —
    /// each workspace's calendar resolved once for the whole list.
    /// </summary>
    private async Task FillTimeCompletionAsync(IReadOnlyCollection<ProjectResponseDto> items, CancellationToken ct)
    {
        if (items.Count == 0) return;
        var completion = await ProjectTimeCompletion.ForWorkspacesAsync(
            _calendars, items.Select(i => i.WorkspaceId), _clock.GetUtcNow().UtcDateTime, ct);
        foreach (var item in items)
            item.TimeCompletion = completion.Of(item.WorkspaceId, item.Status, item.PlannedStartDate, item.PlannedEndDate);
    }

    /// <summary>
    /// WO-2026-15 ST-1: the plan (strategy) of each project's objective, through the objective and plan
    /// filters (a deleted objective or plan shows none) — one query for the whole list.
    /// </summary>
    private async Task FillObjectivePlanAsync(IReadOnlyCollection<ProjectResponseDto> items, CancellationToken ct)
    {
        var objectiveIds = items.Where(i => i.StrategicObjectiveId.HasValue)
            .Select(i => i.StrategicObjectiveId!.Value).Distinct().ToList();
        if (objectiveIds.Count == 0) return;

        var plans = await (
                from o in _db.StrategicObjectives.AsNoTracking()
                where objectiveIds.Contains(o.Id) && o.StrategicPlanId != null
                join p in _db.StrategicPlans.AsNoTracking() on o.StrategicPlanId equals p.Id
                select new { ObjectiveId = o.Id, PlanId = p.Id, p.Name, p.Status })
            .ToDictionaryAsync(x => x.ObjectiveId, ct);

        foreach (var item in items)
        {
            if (item.StrategicObjectiveId is not { } objectiveId || !plans.TryGetValue(objectiveId, out var plan)) continue;
            item.StrategicObjectivePlanId       = plan.PlanId;
            item.StrategicObjectivePlanName     = plan.Name;
            item.StrategicObjectivePlanArchived = WorkspaceStrategyRules.IsArchived(plan.Status);
        }
    }

    public async Task<ProjectResponseDto?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        var project = await _db.Projects
            .Include(p => p.Workspace)
            .Include(p => p.ProjectManager)
            .Include(p => p.StrategicObjective)
            .Include(p => p.InternalClassification)
            .Include(p => p.OwnerOrgUnit)
            .Include(p => p.Sponsors).ThenInclude(s => s.User)
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (project is null) return null;
        var dto = MapToDto(project);
        dto.ActionItemCount = await _db.ActionItems.CountAsync(a => a.ProjectId == id, ct);
        await FillMyAccessAsync(new[] { dto });
        await FillTimeCompletionAsync(new[] { dto }, ct);   // WO-2026-15 PC-1
        await FillObjectivePlanAsync(new[] { dto }, ct);    // WO-2026-15 ST-1
        return dto;
    }

    public async Task<ProjectResponseDto?> GetByIdWithMeetingCountAsync(Guid id, CancellationToken ct)
    {
        var dto = await GetByIdAsync(id, ct);
        if (dto is null) return null;
        // WO-2026-14 MM-5: through the meeting's own query filter — its soft delete and the project's (deleted,
        // private workspace with the project-role clause) — never IgnoreQueryFilters().
        dto.MeetingCount = await _db.ProjectMeetings.CountAsync(m => m.ProjectId == id, ct);
        return dto;
    }

    public async Task<ProjectResponseDto> CreateAsync(ProjectCreateDto dto, string userId, CancellationToken ct)
    {
        // Validate strategic objective requirement
        if (dto.ProjectType == ProjectType.Strategic && !dto.StrategicObjectiveId.HasValue)
            throw new ArgumentException("Strategic objective is required for strategic projects.");

        if (dto.SponsorUserIds.Count == 0)
            throw new ArgumentException("At least one sponsor is required.");

        // WO-2026-11 P-2 (decision D12): a project is created in a workspace the
        // caller sees at workspace level — not in a private one they reach only
        // through a role on another project (they would gain the new project).
        // P-2b (B2): and only by its admins, members, people on its Project
        // Managers list, or the Admin / PMO roles (403 otherwise).
        await _access.EnsureCanCreateInWorkspaceAsync(dto.WorkspaceId, project: true);

        // WO-2026-15 ST-1: the objective must belong to a plan linked to this workspace that is not
        // archived (400) — the strategic-project precondition "the workspace has a linked plan".
        if (WorkspaceStrategyRules.ObjectiveNeedsCheck(dto.ProjectType, dto.StrategicObjectiveId, null))
            await new WorkspaceStrategyLinks(_db).EnsureObjectiveAllowedAsync(dto.WorkspaceId, dto.StrategicObjectiveId!.Value, ct);

        // Gate: PM must be on the workspace's project-manager list.
        if (string.IsNullOrWhiteSpace(dto.ProjectManagerUserId))
            throw new ArgumentException("Project manager is required.");

        var pmAllowed = await _db.WorkspaceProjectManagers
            .AnyAsync(p => p.WorkspaceId == dto.WorkspaceId
                        && p.UserId      == dto.ProjectManagerUserId, ct);
        if (!pmAllowed)
            throw new ArgumentException(
                "The selected user is not on this workspace's Project Managers list. " +
                "Add them on the workspace settings page first.");

        // ── Working-day rule (WO-2026-11 C-3) ─────────────────────────────────
        await _calendars.EnsureWorkingDaysAsync(dto.WorkspaceId, new[]
        {
            WorkingDateCheck.New("Planned start date", dto.PlannedStartDate),
            WorkingDateCheck.New("Planned end date",   dto.PlannedEndDate),
        }, ct);

        // ── Internal classification (WO-2026-11 P-1): optional, an active one of this workspace.
        Guid? internalClassificationId = dto.InternalClassificationId is { } requested && requested != Guid.Empty
            ? requested : null;
        if (internalClassificationId.HasValue)
            await _classifications.EnsureAssignableAsync(dto.WorkspaceId, internalClassificationId.Value, null, ct);

        // ── Owning org unit (WO-2026-12 F-6): optional, a live org unit (any in the tree — AM-1).
        Guid? ownerOrgUnitId = dto.OwnerOrgUnitId is { } owner && owner != Guid.Empty ? owner : null;
        if (ownerOrgUnitId.HasValue)
            await EnsureLiveOrgUnitAsync(ownerOrgUnitId.Value, ct);

        // Generate project code: PRJ-{year}-{sequence}
        var year = DateTime.UtcNow.Year;
        var count = await _db.Projects
            .IgnoreQueryFilters()
            .CountAsync(p => p.ProjectCode.StartsWith($"PRJ-{year}-"), ct);
        var projectCode = $"PRJ-{year}-{(count + 1):D3}";

        var project = new Project
        {
            Id                    = Guid.NewGuid(),
            ProjectCode           = projectCode,
            Name                  = dto.Name.Trim(),
            Description           = dto.Description?.Trim(),
            WorkspaceId           = dto.WorkspaceId,
            ProjectType           = dto.ProjectType,
            InternalClassificationId = internalClassificationId,
            Status                = ProjectStatus.Draft,
            StrategicObjectiveId  = dto.ProjectType == ProjectType.Strategic ? dto.StrategicObjectiveId : null,
            Priority              = dto.Priority,
            ProjectManagerUserId  = dto.ProjectManagerUserId,
            OwnerOrgUnitId        = ownerOrgUnitId,
            PlannedStartDate      = dto.PlannedStartDate,
            PlannedEndDate        = dto.PlannedEndDate,
            ApprovedBudget        = dto.ApprovedBudget,
            Currency              = "AED",
            IsBaselined           = false,
            CreatedBy             = userId,
            CreatedAt             = DateTime.UtcNow,
        };

        _db.Projects.Add(project);

        // Sponsors, additional PMs, viewers, team members (WO-2026-11 P-2): validated
        // and staged with the project, saved in the same SaveChanges.
        var addedPeople = await _people.StageForNewProjectAsync(project, dto.SponsorUserIds, new ProjectPeopleLists(
            dto.AdditionalManagerUserIds, dto.ViewerUserIds, dto.TeamMemberUserIds));

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Project {ProjectCode} created by user {UserId}", projectCode, userId);
        _people.NotifyInBackground(project.Id, addedPeople);

        // Fire-and-forget email notification
        var capturedProject = project;
        _ = Task.Run(async () =>
        {
            using var scope = _scopeFactory.CreateScope();
            var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
            var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();
            var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

            try
            {
                var full = await db.Projects
                    .Include(p => p.Workspace)
                    .Include(p => p.ProjectManager)
                    .FirstOrDefaultAsync(p => p.Id == capturedProject.Id);
                if (full is null) return;

                var placeholders = BuildProjectPlaceholders(full);
                var pmEmail = string.IsNullOrWhiteSpace(full.ProjectManagerUserId)
                    ? null
                    : await db.Users
                        .Where(u => u.Id == full.ProjectManagerUserId && u.IsActive)
                        .Select(u => u.Email)
                        .FirstOrDefaultAsync();
                if (pmEmail is not null)
                {
                    await emailSender.SendEmailAsync("Project.Created", placeholders,
                        [pmEmail], "Project", full.Id, userId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending email for Project.Created {ProjectCode}", capturedProject.ProjectCode);
            }

            // In-app notification — notify PM (exclude actor)
            try
            {
                if (capturedProject.ProjectManagerUserId != userId)
                {
                    var actorName = await db.Users
                        .Where(u => u.Id == userId)
                        .Select(u => u.FirstName + " " + u.LastName)
                        .FirstOrDefaultAsync();
                    await notifService.CreateAsync(new CreateNotificationDto
                    {
                        UserId               = capturedProject.ProjectManagerUserId,
                        Title                = "New Project",
                        Message              = $"Project {capturedProject.Name} ({capturedProject.ProjectCode}) has been created",
                        Type                 = "Project",
                        ActionType           = "Created",
                        RelatedEntityType    = "Project",
                        RelatedEntityId      = capturedProject.Id,
                        RelatedEntityCode    = capturedProject.ProjectCode,
                        Url                  = $"{_appSettings.FrontendBaseUrl}/projects/{capturedProject.Id}",
                        CreatedByUserId      = userId,
                        CreatedByDisplayName = actorName,
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating notification for Project.Created {ProjectCode}", capturedProject.ProjectCode);
            }
        });

        return (await GetByIdAsync(project.Id, ct))!;
    }

    public async Task<ProjectResponseDto> UpdateAsync(Guid id, ProjectUpdateDto dto, CancellationToken ct)
    {
        var project = await _db.Projects
            .Include(p => p.Sponsors)
            .FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Project {id} not found.");

        // WO-2026-11 P-2: the workspace rule as today, or a project manager of this
        // project; a sponsor, viewer or team member reaching it only through their
        // role gets 403.
        var access = await _access.EnsureCanManageAsync(id);
        var previousLeadPm = project.ProjectManagerUserId;
        // Before the PM-list check, so its answer cannot tell a project-only caller
        // who is on the workspace's list (decision D4).
        if (!access.WorkspaceLevel
            && !string.Equals(dto.ProjectManagerUserId, previousLeadPm, StringComparison.OrdinalIgnoreCase))
            throw new ProjectAccessDeniedException(
                "Through your project role you cannot change the lead project manager.");

        var previousStatus = project.Status;

        if (dto.ProjectType == ProjectType.Strategic && !dto.StrategicObjectiveId.HasValue)
            throw new ArgumentException("Strategic objective is required for strategic projects.");

        // WO-2026-15 ST-1: only a set or changed objective is checked — an unchanged one is kept even
        // when its plan was archived or unlinked since ("archived strategy").
        if (WorkspaceStrategyRules.ObjectiveNeedsCheck(dto.ProjectType, dto.StrategicObjectiveId, project.StrategicObjectiveId))
            await new WorkspaceStrategyLinks(_db).EnsureObjectiveAllowedAsync(project.WorkspaceId, dto.StrategicObjectiveId!.Value, ct);

        if (dto.SponsorUserIds.Count == 0)
            throw new ArgumentException("At least one sponsor is required.");

        // Gate: PM must be on the workspace's project-manager list (only when it changes).
        if (string.IsNullOrWhiteSpace(dto.ProjectManagerUserId))
            throw new ArgumentException("Project manager is required.");

        if (dto.ProjectManagerUserId != project.ProjectManagerUserId)
        {
            var pmAllowed = await _db.WorkspaceProjectManagers
                .AnyAsync(p => p.WorkspaceId == project.WorkspaceId
                            && p.UserId      == dto.ProjectManagerUserId, ct);
            if (!pmAllowed)
                throw new ArgumentException(
                    "The selected user is not on this workspace's Project Managers list. " +
                    "Add them on the workspace settings page first.");
        }

        // WO-2026-11 P-2b (fix 1, B5): a plain edit cannot take the approval
        // workflow's steps — leave Draft (other than to Cancelled), enter or leave
        // Pending Approval, reopen an approved or closed project.
        if (ProjectStatusRules.RefusalReason(project.Status, dto.Status) is { } statusRefusal)
            throw new ArgumentException(statusRefusal);

        // ── Planned dates (WO-2026-11 P-4b, AM-6 rules 2 and 4) ───────────────
        // Replaces the freeze once the project left Draft. Whoever manages the project
        // (checked above) changes them on a Draft, Active or On Hold project; a Pending
        // Approval, Completed or Cancelled project refuses (409). Compared by calendar day.
        var plannedStartChanges = PlannedDateRules.Day(dto.PlannedStartDate) != PlannedDateRules.Day(project.PlannedStartDate);
        var plannedEndChanges   = PlannedDateRules.Day(dto.PlannedEndDate)   != PlannedDateRules.Day(project.PlannedEndDate);
        if ((plannedStartChanges || plannedEndChanges)
            && ProjectContentRules.PlannedDatesClosedReason(project.Status) is { } datesClosed)
            throw new ProjectClosedForChangesException(datesClosed);
        var hasBaseline    = ProjectBaseline.Has(project);
        var scheduleReason = ScheduleChangeLog.CleanReason(dto.ScheduleChangeReason);
        // D3: after the baseline, moving the planned end later needs a reason.
        if (hasBaseline && plannedEndChanges
            && PlannedDateRules.Day(dto.PlannedEndDate) > PlannedDateRules.Day(project.PlannedEndDate)
            && scheduleReason is null)
            throw new ProjectRuleViolationException(ScheduleChangeLog.ReasonRequiredForLaterEnd);

        // ── Working-day rule (WO-2026-11 C-3) ─────────────────────────────────
        // Only planned dates whose day changes (Q8). The actual start date is
        // set to "now" on activation and is not checked.
        await _calendars.EnsureWorkingDaysAsync(project.WorkspaceId, new[]
        {
            WorkingDateCheck.Changed("Planned start date", dto.PlannedStartDate, project.PlannedStartDate),
            WorkingDateCheck.Changed("Planned end date",   dto.PlannedEndDate,   project.PlannedEndDate),
        }, ct);

        // ── Planned dates nest (WO-2026-11 P-4, rule 5) ───────────────────────
        // Only when the dates change (P-4b: Draft, Active and On Hold — see above).
        if (plannedStartChanges || plannedEndChanges)
            await ApplyProjectDateChangeAsync(project, dto.PlannedStartDate, dto.PlannedEndDate, hasBaseline, ct);

        // ── Internal classification (WO-2026-11 P-1) ──────────────────────────
        // A label, not part of what was approved: changeable in every status this
        // update accepts, outside the date freeze. Null / missing keeps it.
        if (dto.ClearInternalClassification && dto.InternalClassificationId is { } both && both != Guid.Empty)
            throw new ArgumentException(
                "Send either an internal classification or clearInternalClassification, not both.");

        var internalClassificationId = project.InternalClassificationId;
        if (dto.ClearInternalClassification)
            internalClassificationId = null;
        else if (dto.InternalClassificationId is { } requestedClassification && requestedClassification != Guid.Empty)
        {
            await _classifications.EnsureAssignableAsync(
                project.WorkspaceId, requestedClassification, project.InternalClassificationId, ct);
            internalClassificationId = requestedClassification;
        }

        // ── Owning org unit (WO-2026-12 F-6) ──────────────────────────────────
        // Like the classification: a label outside the date freeze and approvals; null / missing keeps it.
        if (dto.ClearOwnerOrgUnit && dto.OwnerOrgUnitId is { } bothOwners && bothOwners != Guid.Empty)
            throw new ArgumentException("Send either an owning org unit or clearOwnerOrgUnit, not both.");

        var ownerOrgUnitId = project.OwnerOrgUnitId;
        if (dto.ClearOwnerOrgUnit)
            ownerOrgUnitId = null;
        else if (dto.OwnerOrgUnitId is { } requestedOwner && requestedOwner != Guid.Empty && requestedOwner != project.OwnerOrgUnitId)
        {
            await EnsureLiveOrgUnitAsync(requestedOwner, ct);
            ownerOrgUnitId = requestedOwner;
        }

        // Completing needs every action item Done or Cancelled (P-4: no phase or
        // per-milestone check any more on entering Active or Completed).
        if ((dto.Status == ProjectStatus.Active || dto.Status == ProjectStatus.Completed)
            && project.Status != dto.Status)
        {
            await ValidateProjectMilestonesAndActionsAsync(id, dto.Status, ct);
        }

        // Set actual start date when transitioning to Active
        if (dto.Status == ProjectStatus.Active && project.Status == ProjectStatus.Draft && !dto.ActualStartDate.HasValue)
            dto.ActualStartDate = DateTime.UtcNow;

        // Actual end (2026-12-08): set on the move into Completed, editable while Completed,
        // missing keeps it. Worked out before anything changes, so a refusal changes nothing.
        var actualEnd = project.ActualEndDate;
        if (dto.Status == ProjectStatus.Completed || dto.ActualEndDate.HasValue)
        {
            var actualStartChanged = dto.ActualStartDate?.Date != project.ActualStartDate?.Date;
            actualEnd = ProjectActualDates.ResolveEnd(
                project.Status, dto.Status, project.ActualEndDate, dto.ActualEndDate,
                dto.ActualStartDate, actualStartChanged,
                await ActionItemActualDates.TodayForWorkspaceAsync(_calendars, project.WorkspaceId, ct));
        }

        project.Name                  = dto.Name.Trim();
        project.Description           = dto.Description?.Trim();
        project.ProjectType           = dto.ProjectType;
        project.InternalClassificationId = internalClassificationId;
        project.Status                = dto.Status;
        project.StrategicObjectiveId  = dto.ProjectType == ProjectType.Strategic ? dto.StrategicObjectiveId : null;
        project.Priority              = dto.Priority;
        project.ProjectManagerUserId  = dto.ProjectManagerUserId;
        project.OwnerOrgUnitId        = ownerOrgUnitId;   // WO-2026-12 F-6: missing keeps it
        // P-4b: only a change of calendar day is applied, and after the baseline it is recorded.
        var (oldPlannedStart, oldPlannedEnd) = (project.PlannedStartDate, project.PlannedEndDate);
        if (plannedStartChanges) project.PlannedStartDate = dto.PlannedStartDate;
        if (plannedEndChanges)   project.PlannedEndDate   = dto.PlannedEndDate;
        ScheduleChangeLog.Record(_db, hasBaseline, project.Id,
            ScheduleChangeRecordType.Project, project.Id, project.ProjectCode, project.Name,
            oldPlannedStart, oldPlannedEnd, project.PlannedStartDate, project.PlannedEndDate,
            ScheduleChangeCause.Direct, scheduleReason);
        project.ActualStartDate       = dto.ActualStartDate;
        project.ActualEndDate         = actualEnd;
        project.ApprovedBudget        = dto.ApprovedBudget;

        // Sponsors (full list, as before), additional PMs / viewers / team members
        // (missing keeps), a new lead PM (WO-2026-11 P-2).
        var addedPeople = await _people.StageForProjectUpdateAsync(
            project, previousLeadPm, dto.SponsorUserIds,
            new ProjectPeopleLists(dto.AdditionalManagerUserIds, dto.ViewerUserIds, dto.TeamMemberUserIds),
            access.WorkspaceLevel);

        await _db.SaveChangesAsync(ct);
        _people.NotifyInBackground(project.Id, addedPeople);
        // P-4b (rule 8, D4): after the baseline a new planned end is told to the lead PM, the
        // additional PMs and the sponsors — never to the person who changed it.
        if (hasBaseline && plannedEndChanges)
            NotifyPlannedEndChangedInBackground(project.Id, oldPlannedEnd, project.PlannedEndDate, scheduleReason);

        // Fire-and-forget email if status changed
        if (dto.Status != previousStatus)
        {
            var capturedId = project.Id;
            var capturedNewStatus = dto.Status;
            _ = Task.Run(async () =>
            {
                using var scope = _scopeFactory.CreateScope();
                var emailSender = scope.ServiceProvider.GetRequiredService<IEmailSender>();
                var notifService = scope.ServiceProvider.GetRequiredService<INotificationService>();
                var db = scope.ServiceProvider.GetRequiredService<IAppDbContext>();

                try
                {
                    var full = await db.Projects
                        .Include(p => p.Workspace)
                        .Include(p => p.ProjectManager)
                        .Include(p => p.Sponsors)
                        .FirstOrDefaultAsync(p => p.Id == capturedId);
                    if (full is null) return;

                    var placeholders = BuildProjectPlaceholders(full);

                    // Get recipient emails using scoped db
                    var recipientUserIds = new HashSet<string> { full.ProjectManagerUserId };
                    foreach (var s in full.Sponsors) recipientUserIds.Add(s.UserId);
                    var ids = recipientUserIds.Where(rid => !string.IsNullOrWhiteSpace(rid)).Distinct().ToList();
                    var recipients = ids.Count > 0
                        ? await db.Users
                            .Where(u => ids.Contains(u.Id) && u.IsActive && u.Email != null)
                            .Select(u => u.Email!)
                            .Distinct()
                            .ToListAsync()
                        : new List<string>();

                    await emailSender.SendEmailAsync("Project.StatusChanged", placeholders,
                        recipients, "Project", full.Id);

                    if (capturedNewStatus == ProjectStatus.Completed)
                    {
                        await emailSender.SendEmailAsync("Project.Completed", placeholders,
                            recipients, "Project", full.Id);
                    }

                    // In-app notifications
                    var actorName = await db.Users
                        .Where(u => u.Id == full.CreatedBy)
                        .Select(u => u.FirstName + " " + u.LastName)
                        .FirstOrDefaultAsync();

                    string notifTitle, notifActionType;
                    if (capturedNewStatus == ProjectStatus.Completed)
                    { notifTitle = "Project Completed"; notifActionType = "Completed"; }
                    else
                    { notifTitle = "Project Status Updated"; notifActionType = "StatusChanged"; }

                    var notifications = recipientUserIds
                        .Select(uid => new CreateNotificationDto
                        {
                            UserId               = uid,
                            Title                = notifTitle,
                            Message              = $"{full.ProjectCode} status changed to {capturedNewStatus}",
                            Type                 = "Project",
                            ActionType           = notifActionType,
                            RelatedEntityType    = "Project",
                            RelatedEntityId      = full.Id,
                            RelatedEntityCode    = full.ProjectCode,
                            Url                  = $"{_appSettings.FrontendBaseUrl}/projects/{full.Id}",
                            CreatedByUserId      = full.CreatedBy,
                            CreatedByDisplayName = actorName,
                        }).ToList();
                    if (notifications.Count > 0)
                        await notifService.CreateBulkAsync(notifications);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error sending status change notifications for Project {Id}", capturedId);
                }
            });
        }

        return (await GetByIdAsync(project.Id, ct))!;
    }

    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var project = await _db.Projects.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Project {id} not found.");

        // WO-2026-11 P-2: only the workspace rule as today or a project manager.
        await _access.EnsureCanManageAsync(id);

        project.IsDeleted = true;

        var milestones = await _db.Milestones
            .Where(m => m.ProjectId == id && !m.IsDeleted)
            .ToListAsync(ct);
        foreach (var m in milestones) m.IsDeleted = true;

        var actionItems = await _db.ActionItems
            .Where(a => a.ProjectId == id && !a.IsDeleted)
            .ToListAsync(ct);
        foreach (var a in actionItems) a.IsDeleted = true;

        // Their sub-items go with them (WO-2026-11 A-2, D2).
        await ActionItemSubItemCascade.DeleteWithParentsAsync(_db, actionItems.Select(a => a.Id).ToList(), ct);

        // WO-2026-12 F-4: and every dependency with an end in the project — same save, same stamp.
        await ProjectDependencyCascade.DeleteWithProjectAsync(_db, id, _db.CurrentUserId, ct);

        // WO-2026-12 AM-9: and its live risks — same save, same stamp.
        var risks = await ProjectRiskCascade.DeleteWithProjectAsync(_db, id, ct);

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Project {ProjectCode} soft-deleted with {MilestoneCount} milestones, {ActionCount} action items and {RiskCount} risks",
            project.ProjectCode, milestones.Count, actionItems.Count, risks);
    }

    public async Task RestoreAsync(Guid id, CancellationToken ct)
    {
        var project = await _db.Projects
            .IgnoreQueryFilters()
            .WhereWorkspaceVisibleTo(_db)
            .FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new KeyNotFoundException($"Project {id} not found.");

        // WO-2026-11 P-2b: restoring is a manage right, like deleting.
        await _access.EnsureCanManageAsync(id, includeDeleted: true);

        if (!project.IsDeleted)
            throw new InvalidOperationException("Project is not deleted.");

        // P-2b (fix 10): only what was deleted with the project. DeleteAsync marks the
        // project, its milestones and its items in one save, and AppDbContext stamps
        // every modified row of a save with the same UpdatedAt, so a milestone or
        // item deleted on its own earlier (another stamp) stays deleted. No migration.
        var deletedAt = project.UpdatedAt;
        project.IsDeleted = false;

        var milestones = deletedAt is null ? new List<Milestone>() : await _db.Milestones
            .IgnoreQueryFilters()
            .Where(m => m.ProjectId == id && m.IsDeleted && m.UpdatedAt == deletedAt)
            .ToListAsync(ct);
        foreach (var m in milestones) m.IsDeleted = false;

        var actionItems = deletedAt is null ? new List<ActionItem>() : await _db.ActionItems
            .IgnoreQueryFilters()
            .Where(a => a.ProjectId == id && a.IsDeleted && a.UpdatedAt == deletedAt.Value)
            .ToListAsync(ct);
        foreach (var a in actionItems) a.IsDeleted = false;

        // Only the sub-items deleted together with these items (WO-2026-11 A-2, D2).
        await ActionItemSubItemCascade.RestoreWithParentsAsync(_db, actionItems.Select(a => a.Id).ToList(), ct);

        // WO-2026-12 F-4: only the dependencies deleted with the project (its stamp).
        await ProjectDependencyCascade.RestoreWithProjectAsync(_db, id, deletedAt, ct);

        // WO-2026-12 AM-9: only the risks deleted with the project (its stamp).
        var risks = await ProjectRiskCascade.RestoreWithProjectAsync(_db, id, deletedAt, ct);

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Project {ProjectCode} restored with {MilestoneCount} milestones, {ActionCount} action items and {RiskCount} risks",
            project.ProjectCode, milestones.Count, actionItems.Count, risks);
    }

    /// <summary>WO-2026-12 F-6: a new owning org unit must be a live one (400 otherwise).</summary>
    private async Task EnsureLiveOrgUnitAsync(Guid orgUnitId, CancellationToken ct)
    {
        if (!await _db.OrgUnits.AsNoTracking().AnyAsync(o => o.Id == orgUnitId && !o.IsDeleted, ct))
            throw new ArgumentException("The owning org unit does not exist or has been deleted.");
    }

    public async Task<List<StrategicObjectiveOptionDto>> GetStrategicObjectivesForWorkspaceAsync(
        Guid workspaceId, CancellationToken ct)
    {
        // WO-2026-11 P-2: the workspace's linked plan is workspace-level data.
        var workspace = await _db.Workspaces.WhereWorkspaceLevelVisibleTo(_db.CurrentUserId).FirstOrDefaultAsync(w => w.Id == workspaceId, ct)
            ?? throw new KeyNotFoundException($"Workspace {workspaceId} not found.");

        // WO-2026-15 ST-1: the objectives of every linked plan that is not archived, grouped by plan.
        // A workspace with no such plan returns an empty list (no strategic project can be created).
        return await new WorkspaceStrategyLinks(_db).ObjectiveOptionsAsync(workspace.Id, ct);
    }

    /// <inheritdoc />
    public async Task<ProjectScheduleChangesDto?> GetScheduleChangesAsync(Guid projectId, CancellationToken ct)
    {
        // Through the query filters: a hidden project is null (404); the changes follow it.
        var project = await _db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => new { p.Id, p.BaselinePlannedStartDate, p.BaselinePlannedEndDate })
            .FirstOrDefaultAsync(ct);
        if (project is null) return null;

        var changes = await _db.ProjectScheduleChanges.AsNoTracking()
            .Where(c => c.ProjectId == projectId)
            .OrderByDescending(c => c.ChangedAt)
            .Select(c => new ProjectScheduleChangeDto
            {
                Id                = c.Id,
                RecordType        = c.RecordType,
                RecordId          = c.RecordId,
                RecordCode        = c.RecordCode,
                RecordName        = c.RecordName,
                OldStartDate      = c.OldStartDate,
                OldEndDate        = c.OldEndDate,
                NewStartDate      = c.NewStartDate,
                NewEndDate        = c.NewEndDate,
                ChangedByUserId   = c.ChangedByUserId,
                ChangedByName     = c.ChangedBy != null ? c.ChangedBy.FirstName + " " + c.ChangedBy.LastName : null,
                ChangedAt         = c.ChangedAt,
                Reason            = c.Reason,
                Cause             = c.Cause,
                WorkflowRequestId = c.WorkflowRequestId,
            })
            .ToListAsync(ct);

        // Links only to records that are still live and visible.
        var milestoneIds = (await _db.Milestones.AsNoTracking()
            .Where(m => m.ProjectId == projectId).Select(m => m.Id).ToListAsync(ct)).ToHashSet();
        var itemIds = (await _db.ActionItems.AsNoTracking()
            .Where(a => a.ProjectId == projectId).Select(a => a.Id).ToListAsync(ct)).ToHashSet();
        foreach (var c in changes)
            c.RecordAvailable = c.RecordType switch
            {
                ScheduleChangeRecordType.Project    => true,
                ScheduleChangeRecordType.Milestone  => milestoneIds.Contains(c.RecordId),
                ScheduleChangeRecordType.ActionItem => itemIds.Contains(c.RecordId),
                _                                   => false,
            };

        return new ProjectScheduleChangesDto
        {
            ProjectId                = project.Id,
            BaselinePlannedStartDate = project.BaselinePlannedStartDate,
            BaselinePlannedEndDate   = project.BaselinePlannedEndDate,
            Changes                  = changes,
        };
    }

    /// <inheritdoc />
    public async Task<ProjectDateConflictsDto?> GetDateConflictsAsync(Guid projectId, CancellationToken ct)
    {
        // Through the query filters: a project the caller cannot see is null (404), and
        // only live milestones and items the caller sees are reported. Read-only.
        var project = await _db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => new { p.Id, p.Status, p.PlannedStartDate, p.PlannedEndDate })
            .FirstOrDefaultAsync(ct);
        if (project is null) return null;

        var milestones = await _db.Milestones.AsNoTracking()
            .Where(m => m.ProjectId == projectId)
            .OrderBy(m => m.SequenceOrder).ThenBy(m => m.PlannedStartDate)
            .Select(m => new { m.Id, m.MilestoneCode, m.Name, m.PlannedStartDate, m.PlannedDueDate })
            .ToListAsync(ct);
        var byId = milestones.ToDictionary(m => m.Id);

        var items = await _db.ActionItems.AsNoTracking()
            .Where(a => a.ProjectId == projectId)
            .OrderBy(a => a.ActionId)
            .Select(a => new { a.Id, a.ActionId, a.Title, a.StartDate, a.DueDate, a.MilestoneId })
            .ToListAsync(ct);

        var result = new ProjectDateConflictsDto
        {
            ProjectId               = project.Id,
            ProjectPlannedStartDate = project.PlannedStartDate,
            ProjectPlannedEndDate   = project.PlannedEndDate,
            // Per caller since P-4b: a manager of an open project can fix the conflicts.
            PlannedDatesFrozen      = (await _access.GetAsync(projectId))?.CanChangePlannedDates != true,
        };

        foreach (var m in milestones.Where(m => PlannedDateRules.IsMilestoneOutside(
                     m.PlannedStartDate, m.PlannedDueDate, project.PlannedStartDate, project.PlannedEndDate)))
        {
            result.MilestonesOutsideProject.Add(new MilestoneDateConflictDto
            {
                MilestoneId         = m.Id,
                MilestoneCode       = m.MilestoneCode,
                Name                = m.Name,
                PlannedStartDate    = m.PlannedStartDate,
                PlannedDueDate      = m.PlannedDueDate,
                StartsBeforeProject = PlannedDateRules.Day(m.PlannedStartDate) < PlannedDateRules.Day(project.PlannedStartDate),
                EndsAfterProject    = PlannedDateRules.Day(m.PlannedDueDate) > PlannedDateRules.Day(project.PlannedEndDate),
            });
        }

        foreach (var a in items)
        {
            if (a.MilestoneId is not { } milestoneId || !byId.TryGetValue(milestoneId, out var m))
            {
                result.ItemsWithoutMilestone.Add(new ItemWithoutMilestoneDto
                {
                    ActionItemId = a.Id, ActionId = a.ActionId, Title = a.Title,
                    PlannedStartDate = a.StartDate, PlannedEndDate = a.DueDate,
                });
                continue;
            }

            var sides = PlannedDateRules.ItemAgainstMilestone(a.StartDate, a.DueDate, m.PlannedStartDate, m.PlannedDueDate);
            if (!sides.Any) continue;
            result.ItemsOutsideMilestone.Add(new ItemDateConflictDto
            {
                ActionItemId              = a.Id,
                ActionId                  = a.ActionId,
                Title                     = a.Title,
                PlannedStartDate          = a.StartDate,
                PlannedEndDate            = a.DueDate,
                MilestoneId               = m.Id,
                MilestoneCode             = m.MilestoneCode,
                MilestoneName             = m.Name,
                MilestonePlannedStartDate = m.PlannedStartDate,
                MilestonePlannedDueDate   = m.PlannedDueDate,
                StartBeforeMilestone      = sides.StartBeforeMilestone,
                StartAfterMilestone       = sides.StartAfterMilestone,
                EndBeforeMilestone        = sides.EndBeforeMilestone,
                EndAfterMilestone         = sides.EndAfterMilestone,
            });
        }

        return result;
    }

    public async Task<ProjectStatsDto> GetStatsAsync(Guid projectId, CancellationToken ct)
    {
        var milestoneCount = await _db.Milestones
            .CountAsync(m => m.ProjectId == projectId, ct);

        var items = await _db.ActionItems
            .Where(a => a.ProjectId == projectId)
            .Select(a => new { a.Status, a.IsEscalated, a.DueDate, a.UpdatedAt })
            .ToListAsync(ct);

        int total      = items.Count;
        int done       = items.Count(a => a.Status == ActionStatus.Done);
        int doneOnTime = items.Count(a =>
            a.Status == ActionStatus.Done && a.UpdatedAt <= a.DueDate);

        // WO-2026-15 PC-1 (owner, 2026-12-09): "Actions done" on the project page is the dashboards' figure —
        // ProjectRules.Progress over the same rows (live items; live, not Cancelled milestones). A project the
        // caller cannot see has no status here and reads 0, like the other figures.
        var status = await _db.Projects
            .Where(p => p.Id == projectId)
            .Select(p => (ProjectStatus?)p.Status)
            .FirstOrDefaultAsync(ct);
        var milestoneCompletion = await _db.Milestones
            .Where(m => m.ProjectId == projectId && m.Status != MilestoneStatus.Cancelled)
            .Select(m => m.CompletionPercentage)
            .ToListAsync(ct);

        return new ProjectStatsDto
        {
            MilestoneCount  = milestoneCount,
            ActionItemCount = total,
            CompletionRate  = total > 0 ? Math.Round((decimal)done / total * 100, 1) : 0,
            Progress        = status is { } s ? Dashboard.ProjectRules.Progress(s, total, done, milestoneCompletion) : 0m,
            OnTimeRate      = done  > 0 ? Math.Round((decimal)doneOnTime / done * 100, 1) : 0,
            EscalatedCount  = items.Count(a => a.IsEscalated),
        };
    }

    // ── Email helpers ──────────────────────────────────────────

    /// <summary>
    /// Placeholders of Project.Created / StatusChanged / Completed. WO-2026-11 P-2b
    /// (fix 7): every value is HTML-encoded. EmailSender puts them into the body as
    /// they are and decodes them only for the plain-text subject.
    /// </summary>
    public static Dictionary<string, string> BuildProjectPlaceholders(Project p, string frontendBaseUrl) =>
        EmailPlaceholders.Encode(new Dictionary<string, string>
        {
            ["ProjectCode"]     = p.ProjectCode,
            ["ProjectName"]     = p.Name,
            ["Description"]     = p.Description ?? string.Empty,
            ["Status"]          = p.Status.ToString(),
            ["Priority"]        = p.Priority.ToString(),
            ["ProjectManager"]  = p.ProjectManager != null ? $"{p.ProjectManager.FirstName} {p.ProjectManager.LastName}".Trim() : string.Empty,
            ["WorkspaceName"]   = p.Workspace?.Title ?? string.Empty,
            ["PlannedStartDate"]= p.PlannedStartDate.ToString("yyyy-MM-dd"),
            ["PlannedEndDate"]  = p.PlannedEndDate.ToString("yyyy-MM-dd"),
            ["Budget"]          = p.ApprovedBudget?.ToString("N2") ?? string.Empty,
            ["ItemUrl"]         = $"{frontendBaseUrl}/projects/{p.Id}",
        });

    private Dictionary<string, string> BuildProjectPlaceholders(Project p) =>
        BuildProjectPlaceholders(p, _appSettings.FrontendBaseUrl);

    private async Task<List<string>> GetProjectRecipientEmailsAsync(Project project)
    {
        var userIds = new HashSet<string> { project.ProjectManagerUserId };
        foreach (var s in project.Sponsors)
            userIds.Add(s.UserId);
        return await GetActiveUserEmailsAsync(userIds);
    }

    private async Task<string?> GetUserEmailAsync(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await _db.Users
            .Where(u => u.Id == userId && u.IsActive)
            .Select(u => u.Email)
            .FirstOrDefaultAsync();
    }

    private async Task<List<string>> GetActiveUserEmailsAsync(IEnumerable<string> userIds)
    {
        var ids = userIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToList();
        if (ids.Count == 0) return [];
        return await _db.Users
            .Where(u => ids.Contains(u.Id) && u.IsActive && u.Email != null)
            .Select(u => u.Email!)
            .Distinct()
            .ToListAsync();
    }

    private async Task<string?> GetUserDisplayNameAsync(string? userId)
    {
        if (string.IsNullOrWhiteSpace(userId)) return null;
        return await _db.Users
            .Where(u => u.Id == userId)
            .Select(u => u.FirstName + " " + u.LastName)
            .FirstOrDefaultAsync();
    }

    // ── Mapping helpers ─────────────────────────────────────
    /// <summary>
    /// WO-2026-11 P-4, rule 5, on a change of the project's planned dates: the General
    /// milestone follows (D5 — each bound that equalled the project's moves with it) as
    /// far as its action items allow; then no live milestone may be left outside the new
    /// dates. Only conflicts this change creates are refused, naming the records; ones
    /// that existed before (legacy) are reported by the date-conflicts report instead.
    /// The changes are tracked and saved with the project.
    /// </summary>
    /// <summary>P-4b (rule 8): <see cref="IWorkflowNotificationHelper.NotifyProjectPlannedEndChangedAsync"/> after the request.</summary>
    private void NotifyPlannedEndChangedInBackground(Guid projectId, DateTime oldEnd, DateTime newEnd, string? reason)
    {
        var actorUserId = _db.CurrentUserId;
        _ = Task.Run(async () =>
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var helper = scope.ServiceProvider.GetRequiredService<IWorkflowNotificationHelper>();
                await helper.NotifyProjectPlannedEndChangedAsync(projectId, oldEnd, newEnd, reason, actorUserId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to notify the planned-end change of project {ProjectId}", projectId);
            }
        });
    }

    private async Task ApplyProjectDateChangeAsync(
        Project project, DateTime newStart, DateTime newEnd, bool hasBaseline, CancellationToken ct)
    {
        var milestones = await _db.Milestones.Where(m => m.ProjectId == project.Id).ToListAsync(ct);
        var oldDates = milestones.ToDictionary(m => m.Id, m => (Start: m.PlannedStartDate, Due: m.PlannedDueDate));

        var general = milestones.FirstOrDefault(m => m.IsGeneral);
        if (general != null
            && GeneralMilestone.FollowProjectDates(general, project.PlannedStartDate, project.PlannedEndDate, newStart, newEnd))
        {
            var (oldStart, oldDue) = oldDates[general.Id];
            var items = await _db.ActionItems.AsNoTracking()
                .Where(a => a.MilestoneId == general.Id)
                .Select(a => new PlannedDateRules.ItemRef(a.ActionId, a.Title, a.StartDate, a.DueDate))
                .ToListAsync(ct);
            var itemsLeftOutside = items
                .Where(i => !PlannedDateRules.IsItemOutside(i.Start, i.Due, oldStart, oldDue)
                         && PlannedDateRules.IsItemOutside(i.Start, i.Due, general.PlannedStartDate, general.PlannedDueDate))
                .ToList();
            if (itemsLeftOutside.Count > 0)
                throw new PlannedDatesOutsideException(
                    PlannedDateRules.ItemsLeftOutsideMessage(GeneralMilestone.Ref(general), itemsLeftOutside, followsProject: true));
        }

        var milestonesLeftOutside = milestones
            .Where(m =>
            {
                var (oldStart, oldDue) = oldDates[m.Id];
                var wasInside = !PlannedDateRules.IsMilestoneOutside(oldStart, oldDue, project.PlannedStartDate, project.PlannedEndDate);
                return wasInside && PlannedDateRules.IsMilestoneOutside(m.PlannedStartDate, m.PlannedDueDate, newStart, newEnd);
            })
            .Select(GeneralMilestone.Ref)
            .ToList();
        if (milestonesLeftOutside.Count > 0)
            throw new PlannedDatesOutsideException(PlannedDateRules.MilestonesLeftOutsideMessage(milestonesLeftOutside));

        // P-4b (D7): General followed the project — after the baseline that is a schedule change too.
        if (general != null)
        {
            var (oldStart, oldDue) = oldDates[general.Id];
            ScheduleChangeLog.Record(_db, hasBaseline, project.Id,
                ScheduleChangeRecordType.Milestone, general.Id, general.MilestoneCode, general.Name,
                oldStart, oldDue, general.PlannedStartDate, general.PlannedDueDate,
                ScheduleChangeCause.FollowsProject, reason: null);
        }
    }

    /// <summary>
    /// Runs when a plain edit moves the project into Active (from On Hold) or Completed.
    /// WO-2026-11 P-4 (AM-1, D4): the five-phase check and the "every milestone has an
    /// action item" check are gone — a project submitted with any number of milestones
    /// and items must also be able to resume and complete. What stays: completing needs
    /// every action item Done or Cancelled.
    /// </summary>
    private async Task ValidateProjectMilestonesAndActionsAsync(Guid projectId, ProjectStatus targetStatus, CancellationToken ct)
    {
        // When completing a project, all action items must be Done or Cancelled
        if (targetStatus == ProjectStatus.Completed)
        {
            var incompleteActions = await _db.ActionItems
                .Where(a => a.ProjectId == projectId
                         && !a.IsDeleted
                         && a.Status != ActionStatus.Done
                         && a.Status != ActionStatus.Cancelled)
                .Select(a => a.Title)
                .ToListAsync(ct);

            if (incompleteActions.Count > 0)
            {
                var names = string.Join(", ", incompleteActions);
                throw new ArgumentException(
                    $"Cannot complete the project: all action items must be Done or Cancelled. " +
                    $"Incomplete action items: {names}.");
            }
        }
    }

    /// <summary>
    /// The project's internal classification when it may be shown: loaded
    /// through its query filter (live, not a private workspace the caller is
    /// outside of) and of the project's own workspace.
    /// </summary>
    private static WorkspaceProjectClassification? ShownClassification(Project p) =>
        p.InternalClassification is { IsDeleted: false } c && c.WorkspaceId == p.WorkspaceId ? c : null;

    private static ProjectResponseDto MapToDto(Project p)
    {
        return new ProjectResponseDto
        {
            Id                          = p.Id,
            ProjectCode                 = p.ProjectCode,
            Name                        = p.Name,
            Description                 = p.Description,
            WorkspaceId                 = p.WorkspaceId,
            WorkspaceTitle              = p.Workspace?.Title ?? string.Empty,
            ProjectType                 = p.ProjectType,
            Status                      = p.Status,
            Priority                    = p.Priority,
            InternalClassificationId    = ShownClassification(p)?.Id,
            InternalClassificationName  = ShownClassification(p)?.Name,
            InternalClassificationIsActive = ShownClassification(p)?.IsActive,
            StrategicObjectiveId        = p.StrategicObjectiveId,
            StrategicObjectiveStatement = p.StrategicObjective?.Statement,
            ProjectManagerUserId        = p.ProjectManagerUserId,
            ProjectManagerName          = p.ProjectManager?.FullName ?? string.Empty,
            Sponsors                    = p.Sponsors.Select(s => new SponsorDto
            {
                UserId   = s.UserId,
                FullName = s.User?.FullName ?? string.Empty,
                Email    = s.User?.Email ?? string.Empty,
            }).ToList(),
            OwnerOrgUnitId   = p.OwnerOrgUnitId,
            OwnerOrgUnitName = p.OwnerOrgUnit?.Name,
            PlannedStartDate = p.PlannedStartDate,
            PlannedEndDate   = p.PlannedEndDate,
            ActualStartDate  = p.ActualStartDate,
            ActualEndDate    = p.ActualEndDate,
            ApprovedBudget   = p.ApprovedBudget,
            Currency         = p.Currency,
            IsBaselined      = p.IsBaselined,
            IsDeleted        = p.IsDeleted,
            BaselinePlannedStartDate = p.BaselinePlannedStartDate,   // WO-2026-11 P-4b
            BaselinePlannedEndDate   = p.BaselinePlannedEndDate,
            CreatedAt        = p.CreatedAt,
            UpdatedAt        = p.UpdatedAt,
        };
    }

}
