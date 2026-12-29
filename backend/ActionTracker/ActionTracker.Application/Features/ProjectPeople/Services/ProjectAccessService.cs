using ActionTracker.Application.Features.Workspaces;
using ActionTracker.Application.Features.Workspaces.Services;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.ProjectPeople.Services;

/// <inheritdoc />
public class ProjectAccessService : IProjectAccessService
{
    /// <summary>System roles that manage every project they see (P-2b).</summary>
    private static readonly string[] ManageRoles = { AppRoles.Admin, AppRoles.PmoHead };

    /// <summary>System roles that may create in every workspace they see (P-2b, B2).</summary>
    private static readonly string[] CreateRoles = { AppRoles.Admin, AppRoles.PmoHead, AppRoles.PmoAnalyst };

    /// <summary>System roles that create a workspace without a parent (WO-2026-16 SW-2b).</summary>
    private static readonly string[] TopLevelWorkspaceRoles = { AppRoles.Admin, AppRoles.PmoHead };

    private readonly IAppDbContext _db;

    /// <summary>
    /// Needs only the db context: like the query filters, it works from the request
    /// user and the data, so services can create it next to their db context.
    /// </summary>
    public ProjectAccessService(IAppDbContext db)
    {
        _db = db;
    }

    // ── Projects ─────────────────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<ProjectAccess?> GetAsync(Guid projectId, bool includeDeleted = false)
    {
        var userId = _db.CurrentUserId;

        // Through the query filters (or, for a deleted project, the same private-
        // workspace rule re-applied): a project the caller cannot see is null.
        var projects = includeDeleted
            ? _db.Projects.IgnoreQueryFilters().WhereWorkspaceVisibleTo(_db)
            : _db.Projects;
        var row = await projects.AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => new
            {
                p.Id,
                p.WorkspaceId,
                p.Status,
                IsLead    = userId != null && p.ProjectManagerUserId == userId,
                IsSponsor = userId != null && p.Sponsors.Any(s => s.UserId == userId),
                Roles     = p.People.Where(m => m.UserId == userId).Select(m => m.Role).ToList(),
            })
            .FirstOrDefaultAsync();
        if (row == null) return null;

        if (userId == null)
            return new ProjectAccess(row.Id, row.WorkspaceId, row.Status, true, false, false, false, false, false, IsSystem: true);

        var workspaceLevel = await WorkspaceLevelAsync(userId, row.WorkspaceId);
        return new ProjectAccess(
            row.Id,
            row.WorkspaceId,
            row.Status,
            workspaceLevel,
            row.IsLead,
            row.Roles.Contains(ProjectMemberRole.ProjectManager),
            row.IsSponsor,
            row.Roles.Contains(ProjectMemberRole.Viewer),
            row.Roles.Contains(ProjectMemberRole.TeamMember),
            IsWorkspaceAdmin: workspaceLevel && await IsWorkspaceAdminAsync(userId, row.WorkspaceId),
            HasManageRole: HasRole(ManageRoles),
            HasAdminRole: HasRole(AppRoles.Admin));
    }

    /// <inheritdoc />
    public async Task<ProjectAccess> EnsureCanManageAsync(Guid projectId, bool includeDeleted = false)
    {
        var access = await GetAsync(projectId, includeDeleted)
            ?? throw new KeyNotFoundException($"Project {projectId} not found.");
        if (!access.CanManage)
            throw new ProjectAccessDeniedException(access.WorkspaceLevel || access.IsTeamMember
                ? ProjectAccessDeniedException.ManagersOnly
                : ProjectAccessDeniedException.ReadOnly);
        return access;
    }

    /// <inheritdoc />
    public async Task<ProjectAccess> EnsureCanManageDependencyAsync(Guid successorProjectId)
    {
        var access = await EnsureCanManageAsync(successorProjectId);   // 404 hidden, 403 not a manager
        ActionTracker.Application.Features.ProjectDependencies.ProjectDependencyRules.EnsureOpen(access.Status);   // 409 closed
        return access;
    }

    /// <inheritdoc />
    public async Task<ProjectAccess> EnsureCanRequestStatusUpdateAsync(Guid projectId)
    {
        var access = await GetAsync(projectId)
            ?? throw new KeyNotFoundException($"Project {projectId} not found.");
        if (!(access.IsSystem || access.IsSponsor || access.IsViewer || access.CanManage))
            throw new ProjectAccessDeniedException(ProjectAccessDeniedException.StatusUpdateRequestOnly);
        if (!access.CanRequestStatusUpdate)
            throw new ActionTracker.Application.Features.ProjectStatusUpdates.ProjectStatusUpdateConflictException(
                ActionTracker.Application.Features.ProjectStatusUpdates.ProjectStatusUpdateConflictException.NotWatched(
                    ActionTracker.Application.Common.Extensions.EnumExtensions.GetDescription(access.Status).ToLowerInvariant()));
        return access;
    }

    /// <inheritdoc />
    public async Task<ProjectAccess> EnsureCanDecideAsync(Guid projectId, string decisionOwnerUserId)
    {
        var access = await GetAsync(projectId)
            ?? throw new KeyNotFoundException($"Project {projectId} not found.");
        if (!Decides(access, _db.CurrentUserId, decisionOwnerUserId))
            throw new ProjectAccessDeniedException(ProjectAccessDeniedException.DecidersOnly);
        return access;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, DecisionRights>> GetDecisionRightsAsync(IReadOnlyCollection<DecisionFacts> decisions)
    {
        var result = new Dictionary<Guid, DecisionRights>();
        if (decisions.Count == 0) return result;
        var projects = decisions.Select(d => d.Project).GroupBy(p => p.ProjectId).Select(g => g.First()).ToList();
        var access = await GetManyAsync(projects);
        var userId = _db.CurrentUserId;
        foreach (var d in decisions)
        {
            var a = access[d.Project.ProjectId];
            result[d.DecisionId] = ActionTracker.Application.Features.ProjectDecisions.ProjectDecisionRules
                .RightsOf(a, Decides(a, userId, d.DecisionOwnerUserId), d.Status, d.IsDeleted);
        }
        return result;
    }

    /// <summary>
    /// WO-2026-12 F-3: who decides — the decision owner, a sponsor of the project, the Admin role
    /// where the caller sees the project at workspace level (the P-2 ceiling: never through a
    /// project role alone), and the system context.
    /// </summary>
    private static bool Decides(ProjectAccess access, string? userId, string decisionOwnerUserId) =>
        access.IsSystem
        || access.IsSponsor
        || (access.WorkspaceLevel && access.HasAdminRole)
        || Same(decisionOwnerUserId, userId);

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, ProjectAccess>> GetManyAsync(IReadOnlyCollection<ProjectFacts> projects)
    {
        var result = new Dictionary<Guid, ProjectAccess>();
        if (projects.Count == 0) return result;
        var userId = _db.CurrentUserId;
        if (userId == null)
        {
            foreach (var p in projects)
                result[p.ProjectId] = new ProjectAccess(p.ProjectId, p.WorkspaceId, p.Status, true, false, false, false, false, false, IsSystem: true);
            return result;
        }

        var projectIds = projects.Select(p => p.ProjectId).Distinct().ToList();
        var workspaceIds = projects.Select(p => p.WorkspaceId).Distinct().ToList();
        var workspaceLevel = await WorkspaceLevelSetAsync(userId, workspaceIds);
        var workspaceAdmin = await WorkspaceAdminSetAsync(userId, workspaceIds);
        var sponsorOf = (await _db.ProjectSponsors.AsNoTracking()
            .Where(s => s.UserId == userId && projectIds.Contains(s.ProjectId))
            .Select(s => s.ProjectId).ToListAsync()).ToHashSet();
        var memberRoles = (await _db.ProjectMembers.AsNoTracking()
            .Where(m => m.UserId == userId && projectIds.Contains(m.ProjectId))
            .Select(m => new { m.ProjectId, m.Role }).ToListAsync())
            .Select(m => (m.ProjectId, m.Role)).ToHashSet();
        var hasManageRole = HasRole(ManageRoles);
        var hasAdminRole = HasRole(AppRoles.Admin);

        foreach (var p in projects)
        {
            var level = workspaceLevel.Contains(p.WorkspaceId);
            result[p.ProjectId] = new ProjectAccess(
                p.ProjectId,
                p.WorkspaceId,
                p.Status,
                level,
                Same(p.LeadProjectManagerUserId, userId),
                memberRoles.Contains((p.ProjectId, ProjectMemberRole.ProjectManager)),
                sponsorOf.Contains(p.ProjectId),
                memberRoles.Contains((p.ProjectId, ProjectMemberRole.Viewer)),
                memberRoles.Contains((p.ProjectId, ProjectMemberRole.TeamMember)),
                IsWorkspaceAdmin: level && workspaceAdmin.Contains(p.WorkspaceId),
                HasManageRole: hasManageRole,
                HasAdminRole: hasAdminRole);
        }
        return result;
    }

    // ── Action items ─────────────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<bool> CanWorkOnItemAsync(Guid actionItemId, Guid? subItemId = null)
        => await DecideItemAsync(actionItemId, subItemId) == ItemDecision.Allowed;

    /// <inheritdoc />
    public async Task EnsureCanWorkOnItemAsync(Guid actionItemId, Guid? subItemId = null)
    {
        switch (await DecideItemAsync(actionItemId, subItemId))
        {
            case ItemDecision.Allowed:
                return;
            case ItemDecision.Hidden:
                throw new KeyNotFoundException($"ActionItem {actionItemId} not found.");
            case ItemDecision.TeamMemberNotAssigned:
                throw new ProjectAccessDeniedException(ProjectAccessDeniedException.OwnItemsOnly);
            case ItemDecision.NotLinkedProjectItem:
                throw new ProjectAccessDeniedException(ProjectAccessDeniedException.ItemWorkersOnly);
            case ItemDecision.NotLinkedStandalone:
                throw new ProjectAccessDeniedException(ProjectAccessDeniedException.StandaloneWorkersOnly);
            default:
                throw new ProjectAccessDeniedException(ProjectAccessDeniedException.ReadOnly);
        }
    }

    /// <inheritdoc />
    public async Task EnsureCanChangeItemPlannedDatesAsync(Guid projectId)
    {
        var access = await GetAsync(projectId)
            ?? throw new KeyNotFoundException($"Project {projectId} not found.");
        if (ProjectContentRules.ClosedReason(access.Status) is { } closed)
            throw new ProjectClosedForChangesException(closed);
        if (!ProjectContentRules.PlannedDatesEditable(access.Status, access.CanManage))
            throw new ProjectAccessDeniedException(ProjectAccessDeniedException.PlannedDatesManagersOnly);
    }

    /// <inheritdoc />
    public async Task EnsureCanDeleteItemAsync(Guid workspaceId, Guid? projectId, string? createdByUserId)
    {
        var userId = _db.CurrentUserId;
        if (userId == null) return;

        if (projectId is { } pid)
        {
            await EnsureCanManageAsync(pid);
            return;
        }

        // A standalone item is seen only at workspace level (it has no project to reach it through).
        if (!await WorkspaceLevelAsync(userId, workspaceId))
            throw new KeyNotFoundException($"Workspace {workspaceId} not found.");
        if (Same(createdByUserId, userId)
            || HasRole(AppRoles.Admin)
            || await IsWorkspaceAdminAsync(userId, workspaceId))
            return;
        throw new ProjectAccessDeniedException(ProjectAccessDeniedException.StandaloneDeleteOnly);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, ItemRights>> GetItemRightsAsync(IReadOnlyCollection<ItemFacts> items)
    {
        var result = new Dictionary<Guid, ItemRights>();
        if (items.Count == 0) return result;
        var userId = _db.CurrentUserId;

        var projectIds = items.Where(i => i.ProjectId != null).Select(i => i.ProjectId!.Value).Distinct().ToList();
        var projects = projectIds.Count == 0
            ? new Dictionary<Guid, (Guid WorkspaceId, string LeadPm, ProjectStatus Status, bool IsDeleted)>()
            : (await _db.Projects.IgnoreQueryFilters().AsNoTracking()
                .Where(p => projectIds.Contains(p.Id))
                .Select(p => new { p.Id, p.WorkspaceId, p.ProjectManagerUserId, p.Status, p.IsDeleted })
                .ToListAsync())
                .ToDictionary(p => p.Id, p => (WorkspaceId: p.WorkspaceId, LeadPm: p.ProjectManagerUserId, Status: p.Status, IsDeleted: p.IsDeleted));

        // WO-2026-11 P-4: the project's state decides for every caller — the services
        // apply ProjectContentRules in system context too. A live project is what the
        // services load (a deleted one is skipped there, as here).
        (bool Found, ProjectStatus Status) LiveProject(ItemFacts i) =>
            i.ProjectId is { } pid && projects.TryGetValue(pid, out var p) && !p.IsDeleted
                ? (true, p.Status) : (false, default);
        bool StatusAllowsDelete(ItemFacts i) =>
            LiveProject(i) is var (found, status) && found && ProjectContentRules.IsOpen(status);
        bool StatusAllowsEdit(ItemFacts i) =>
            LiveProject(i) is var (found, status) && (!found || ProjectContentRules.AllowsItemEdit(status, i.Status));
        // P-4b: per caller — a PUT changing this project item's planned dates would pass
        // the access, state and planned-date guards of ActionItemService.UpdateAsync.
        bool DatesFrozen(ItemFacts i, bool canEdit, bool managesProject) =>
            LiveProject(i) is var (found, status) && found
            && !(canEdit && i.Status != ActionStatus.Done
                 && ProjectContentRules.PlannedDatesEditable(status, managesProject));

        // P-4b: the date-change request guard of ActionItemWorkflowService.CreateDateChangeRequestAsync.
        var itemIdList = items.Select(i => i.ItemId).Distinct().ToList();
        var pendingDateRequests = (await _db.ActionItemWorkflowRequests.AsNoTracking()
            .Where(r => itemIdList.Contains(r.ActionItemId)
                     && r.RequestType == WorkflowRequestType.DateChangeRequest
                     && r.Status == WorkflowRequestStatus.Pending)
            .Select(r => r.ActionItemId)
            .ToListAsync()).ToHashSet();
        bool RequestAllowed(ItemFacts i, bool canWork) =>
            canWork && !i.IsDeleted
            && DateChangeRequestRules.ItemStatusAccepts(i.Status)
            && (LiveProject(i) is var (found, status) && (!found || ProjectContentRules.IsOpen(status)))
            && !pendingDateRequests.Contains(i.ItemId);

        if (userId == null)
        {
            foreach (var i in items)
            {
                var canEdit = StatusAllowsEdit(i);
                result[i.ItemId] = new ItemRights(
                    CanWork: true,
                    CanDelete: i.ProjectId == null || StatusAllowsDelete(i),
                    ViaProjectRole: false,
                    CanEdit: canEdit,
                    PlannedDatesFrozen: DatesFrozen(i, canEdit, managesProject: true),
                    CanRequestDateChange: RequestAllowed(i, canWork: true));
            }
            return result;
        }

        // Ids of items the caller already has in the response: only the creator is read.
        var itemIds = items.Select(i => i.ItemId).Distinct().ToList();
        var creators = await _db.ActionItems.IgnoreQueryFilters().AsNoTracking()
            .Where(a => itemIds.Contains(a.Id))
            .Select(a => new { a.Id, a.CreatedByUserId })
            .ToDictionaryAsync(a => a.Id, a => a.CreatedByUserId);

        var projectAccess = await GetManyAsync(projects
            .Select(p => new ProjectFacts(p.Key, p.Value.WorkspaceId, p.Value.LeadPm, p.Value.Status)).ToList());

        var workspaceIds = items.Select(i => i.WorkspaceId).Distinct().ToList();
        var workspaceLevel = await WorkspaceLevelSetAsync(userId, workspaceIds);
        var workspaceAdmin = await WorkspaceAdminSetAsync(userId, workspaceIds);
        var isAdmin = HasRole(AppRoles.Admin);

        foreach (var i in items)
        {
            var level = workspaceLevel.Contains(i.WorkspaceId);
            var assigned = i.AssigneeUserIds.Any(a => Same(a, userId));
            var creator = Same(creators.GetValueOrDefault(i.ItemId), userId);

            ProjectAccess? pa = null;
            (Guid WorkspaceId, string LeadPm, ProjectStatus Status, bool IsDeleted) project = default;
            if (i.ProjectId is { } pid && projects.TryGetValue(pid, out project))
                pa = projectAccess.GetValueOrDefault(pid);
            // GetAsync goes through the filters: a deleted project grants nothing.
            var liveProjectAccess = project.IsDeleted ? null : pa;

            bool canWork, canDelete;
            var managesProject = liveProjectAccess?.CanManage == true;
            if (!level)
            {
                // P-2, unchanged: only through the project role.
                canWork = liveProjectAccess != null
                    && (liveProjectAccess.IsProjectManager || (liveProjectAccess.IsTeamMember && assigned));
                canDelete = liveProjectAccess?.CanManage == true && StatusAllowsDelete(i);
            }
            else if (i.ProjectId != null)
            {
                canWork = creator || assigned || liveProjectAccess?.CanManage == true;
                // Delete and restore (P-4): the manage right on a project that is Draft, Active or
                // On Hold; restore is also refused while the project is deleted (no live access).
                canDelete = liveProjectAccess?.CanManage == true && StatusAllowsDelete(i);
            }
            else
            {
                // Standalone items: B3, unchanged by P-4.
                var standaloneManager = isAdmin || workspaceAdmin.Contains(i.WorkspaceId);
                canWork = creator || assigned || standaloneManager;
                canDelete = creator || standaloneManager;
            }

            var canEditItem = canWork && StatusAllowsEdit(i);
            result[i.ItemId] = new ItemRights(
                canWork, canDelete, !level, canEditItem,
                DatesFrozen(i, canEditItem, managesProject),
                RequestAllowed(i, canWork));
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<bool> CanGiveDirectionAsync(Guid actionItemId)
        => await DecideDirectionAsync(actionItemId) == DirectionDecision.Allowed;

    /// <inheritdoc />
    public async Task EnsureCanGiveDirectionAsync(Guid actionItemId)
    {
        switch (await DecideDirectionAsync(actionItemId))
        {
            case DirectionDecision.Allowed:
                return;
            case DirectionDecision.Hidden:
                throw new KeyNotFoundException($"ActionItem {actionItemId} not found.");
            case DirectionDecision.DeniedStandalone:
                throw new ProjectAccessDeniedException(ProjectAccessDeniedException.StandaloneDirectionOnly);
            default:
                throw new ProjectAccessDeniedException(ProjectAccessDeniedException.DirectionOnly);
        }
    }

    // ── Workspaces ───────────────────────────────────────────────────────────

    /// <inheritdoc />
    public Task<bool> IsWorkspaceLevelAsync(Guid workspaceId)
        => _db.CurrentUserId == null
            ? Task.FromResult(true)
            : WorkspaceLevelAsync(_db.CurrentUserId, workspaceId);

    /// <inheritdoc />
    public async Task EnsureCanCreateInWorkspaceAsync(Guid workspaceId, bool project)
    {
        switch (await DecideCreateAsync(workspaceId, project))
        {
            case null:
                // P-2 (D12): never into a private workspace reached only through a project role.
                throw new KeyNotFoundException($"Workspace {workspaceId} not found.");
            case false:
                throw new ProjectAccessDeniedException(project
                    ? ProjectAccessDeniedException.CreateProjectMembersOnly
                    : ProjectAccessDeniedException.CreateItemMembersOnly);
        }
    }

    /// <inheritdoc />
    public async Task<bool> CanCreateInWorkspaceAsync(Guid workspaceId, bool project)
        => await DecideCreateAsync(workspaceId, project) == true;

    /// <inheritdoc />
    public async Task<IReadOnlySet<Guid>> GetCreatableWorkspaceIdsAsync(IReadOnlyCollection<Guid> workspaceIds, bool project)
    {
        var decisions = await DecideCreateManyAsync(workspaceIds, project);
        return decisions.Where(d => d.Value == true).Select(d => d.Key).ToHashSet();
    }

    /// <summary>null = not seen at workspace level; otherwise whether the caller may create there (B2).</summary>
    private async Task<bool?> DecideCreateAsync(Guid workspaceId, bool project)
        => (await DecideCreateManyAsync(new[] { workspaceId }, project))[workspaceId];

    /// <summary>
    /// The create rule (P-2b, B2) for several workspaces at once — the only copy of it: per id,
    /// null = not seen at workspace level (404); otherwise whether the caller is an admin (also through
    /// its division, SW-2) or a direct member of the workspace — someone who only inherits membership
    /// reads —, holds the Admin / PMO Head / PMO Analyst role, or — for a project — is on
    /// its Project Managers list. System context: every id allowed.
    /// </summary>
    private async Task<Dictionary<Guid, bool?>> DecideCreateManyAsync(IReadOnlyCollection<Guid> workspaceIds, bool project)
    {
        var ids = workspaceIds.Distinct().ToList();
        var result = new Dictionary<Guid, bool?>();
        if (ids.Count == 0) return result;
        var userId = _db.CurrentUserId;
        if (userId == null)
        {
            foreach (var id in ids) result[id] = true;
            return result;
        }

        var level = await WorkspaceLevelSetAsync(userId, ids);
        var byRole = HasRole(CreateRoles);
        var linked = byRole ? new HashSet<Guid>() : await WorkspaceAdminSetAsync(userId, ids);
        if (!byRole)
        {
            linked.UnionWith(await _db.WorkspaceMembers.AsNoTracking()
                .Where(m => m.UserId == userId && ids.Contains(m.WorkspaceId))
                .Select(m => m.WorkspaceId).ToListAsync());
            if (project)
                linked.UnionWith(await _db.WorkspaceProjectManagers.AsNoTracking()
                    .Where(m => m.UserId == userId && ids.Contains(m.WorkspaceId))
                    .Select(m => m.WorkspaceId).ToListAsync());
        }

        foreach (var id in ids)
            result[id] = level.Contains(id) ? byRole || linked.Contains(id) : null;
        return result;
    }

    /// <inheritdoc />
    public async Task<bool> CanManageWorkspaceAsync(Guid workspaceId)
        => await DecideWorkspaceAsync(workspaceId) == true;

    /// <inheritdoc />
    public async Task EnsureCanManageWorkspaceAsync(Guid workspaceId)
    {
        switch (await DecideWorkspaceAsync(workspaceId))
        {
            case null:
                throw new KeyNotFoundException($"Workspace {workspaceId} not found.");
            case false:
                throw new ProjectAccessDeniedException(ProjectAccessDeniedException.WorkspaceAdminsOnly);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlySet<Guid>> GetManageableWorkspaceIdsAsync(IReadOnlyCollection<Guid> workspaceIds)
    {
        var ids = workspaceIds.Distinct().ToList();
        var userId = _db.CurrentUserId;
        if (ids.Count == 0) return new HashSet<Guid>();
        if (userId == null) return ids.ToHashSet();

        var level = await WorkspaceLevelSetAsync(userId, ids);
        if (HasRole(AppRoles.Admin)) return level;
        var admin = await WorkspaceAdminSetAsync(userId, ids);
        return level.Where(admin.Contains).ToHashSet();
    }

    // ── The parent link (WO-2026-16 SW-1) ────────────────────────────────────

    /// <inheritdoc />
    public async Task EnsureCanAddSubWorkspaceAsync(Guid parentWorkspaceId)
    {
        switch (await DecideWorkspaceAsync(parentWorkspaceId))
        {
            case null:
                throw new ParentWorkspaceNotFoundException();
            case false:
                throw new ProjectAccessDeniedException(ProjectAccessDeniedException.SubWorkspaceAdminsOnly);
        }
        var links = new WorkspaceHierarchyLinks(_db);
        var parent = await links.NodeAsync(parentWorkspaceId) ?? throw new ParentWorkspaceNotFoundException();
        if (WorkspaceHierarchyRules.ParentRefusal(parent, await links.LiveUnitsAsync()) is { } reason)
            throw new WorkspaceHierarchyConflictException(reason);
    }

    /// <inheritdoc />
    public async Task EnsureCanChangeParentAsync(Guid workspaceId, bool clearing = false)
    {
        if (await DecideWorkspaceAsync(workspaceId) is null)
            throw new KeyNotFoundException($"Workspace {workspaceId} not found.");
        if (_db.CurrentUserId != null && !HasRole(AppRoles.Admin))
            throw new ProjectAccessDeniedException(ProjectAccessDeniedException.WorkspaceParentAdminOnly);
        if (clearing) return;
        var links = new WorkspaceHierarchyLinks(_db);
        var workspace = await links.NodeAsync(workspaceId) ?? throw new KeyNotFoundException($"Workspace {workspaceId} not found.");
        if (WorkspaceHierarchyRules.PlacingRefusal(workspace, await links.LiveUnitsAsync()) is { } reason)
            throw new WorkspaceHierarchyConflictException(reason);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, WorkspaceParentRights>> GetWorkspaceParentRightsAsync(IReadOnlyCollection<Guid> workspaceIds)
    {
        var manageable = await GetManageableWorkspaceIdsAsync(workspaceIds);
        var mayMove = _db.CurrentUserId == null || HasRole(AppRoles.Admin);
        var links = new WorkspaceHierarchyLinks(_db);
        // An Admin manages every workspace they see, so nobody else can do either.
        var nodes = await links.NodesAsync(manageable);
        var units = nodes.Count == 0 ? new Dictionary<Guid, Guid?>() : await links.LiveUnitsAsync();
        return nodes.Values.ToDictionary(n => n.Id, n => new WorkspaceParentRights(
            CanAddSubWorkspace: WorkspaceHierarchyRules.ParentRefusal(n, units) is null,
            CanChangeParent: mayMove && (n.ParentWorkspaceId is not null || WorkspaceHierarchyRules.PlacingRefusal(n, units) is null)));
    }

    // ── The workspace list and top-level workspaces (WO-2026-16 SW-2b) ────────

    /// <inheritdoc />
    public void EnsureCanCreateTopLevelWorkspace()
    {
        if (!CanCreateTopLevelWorkspace())
            throw new ProjectAccessDeniedException(ProjectAccessDeniedException.TopLevelWorkspaceRolesOnly);
    }

    /// <inheritdoc />
    public bool CanCreateTopLevelWorkspace()
        => _db.CurrentUserId == null || HasRole(TopLevelWorkspaceRoles);

    /// <inheritdoc />
    public async Task<IReadOnlySet<Guid>> GetListedWorkspaceIdsAsync(IReadOnlyCollection<Guid> workspaceIds)
    {
        var ids = workspaceIds.Distinct().ToList();
        if (ids.Count == 0) return new HashSet<Guid>();
        var userId = _db.CurrentUserId;
        if (userId == null) return ids.ToHashSet();

        var level = await WorkspaceLevelSetAsync(userId, ids);
        if (WorkspaceListAccess.SeesEvery(_db.CurrentUserRoles)) return level;
        level.IntersectWith(await WorkspaceListAccess.LinkedAsync(_db, userId));
        return level;
    }

    // ── Rules ────────────────────────────────────────────────────────────────

    private enum ItemDecision { Allowed, Hidden, ReadOnly, TeamMemberNotAssigned, NotLinkedProjectItem, NotLinkedStandalone }

    private async Task<ItemDecision> DecideItemAsync(Guid actionItemId, Guid? subItemId)
    {
        var userId = _db.CurrentUserId;

        var item = await _db.ActionItems.AsNoTracking()
            .Where(a => a.Id == actionItemId)
            .Select(a => new
            {
                a.WorkspaceId,
                a.ProjectId,
                a.CreatedByUserId,
                Assigned = userId != null && a.Assignees.Any(x => x.UserId == userId),
            })
            .FirstOrDefaultAsync();
        if (item == null) return ItemDecision.Hidden;
        if (userId == null) return ItemDecision.Allowed;

        // Tick, updates and files of one sub-item: also its assignees.
        var subItemAssigned = subItemId != null
            && await _db.ActionItemSubItemAssignees.AnyAsync(x =>
                x.SubItemId == subItemId.Value
                && x.UserId == userId
                && x.SubItem.ActionItemId == actionItemId);

        if (!await WorkspaceLevelAsync(userId, item.WorkspaceId))
        {
            // Reached only through the project role: P-2 unchanged (the ceiling).
            if (item.ProjectId == null) return ItemDecision.ReadOnly;
            var role = await GetAsync(item.ProjectId.Value);
            if (role == null) return ItemDecision.Hidden;
            if (role.IsProjectManager) return ItemDecision.Allowed;
            if (!role.IsTeamMember) return ItemDecision.ReadOnly;
            return item.Assigned || subItemAssigned ? ItemDecision.Allowed : ItemDecision.TeamMemberNotAssigned;
        }

        // P-2b ownership rule.
        if (Same(item.CreatedByUserId, userId) || item.Assigned || subItemAssigned)
            return ItemDecision.Allowed;

        if (item.ProjectId is { } projectId)
            return (await GetAsync(projectId))?.CanManage == true
                ? ItemDecision.Allowed
                : ItemDecision.NotLinkedProjectItem;

        return HasRole(AppRoles.Admin) || await IsWorkspaceAdminAsync(userId, item.WorkspaceId)
            ? ItemDecision.Allowed
            : ItemDecision.NotLinkedStandalone;
    }

    private enum DirectionDecision { Allowed, Hidden, Denied, DeniedStandalone }

    private async Task<DirectionDecision> DecideDirectionAsync(Guid actionItemId)
    {
        var userId = _db.CurrentUserId;

        var item = await _db.ActionItems.AsNoTracking()
            .Where(a => a.Id == actionItemId)
            .Select(a => new
            {
                a.WorkspaceId,
                a.ProjectId,
                a.CreatedByUserId,
                AssigneeIds = a.Assignees.Select(x => x.UserId).ToList(),
            })
            .FirstOrDefaultAsync();
        if (item == null) return DirectionDecision.Hidden;
        if (userId == null) return DirectionDecision.Allowed;

        var denied = item.ProjectId == null ? DirectionDecision.DeniedStandalone : DirectionDecision.Denied;

        // Through a project role only, the P-2 ceiling also applies: they must be able to work on it.
        if (!await WorkspaceLevelAsync(userId, item.WorkspaceId)
            && await DecideItemAsync(actionItemId, null) != ItemDecision.Allowed)
            return denied;

        if (Same(item.CreatedByUserId, userId))
            return DirectionDecision.Allowed;

        if (item.ProjectId is { } projectId)
        {
            if ((await GetAsync(projectId))?.CanManage == true) return DirectionDecision.Allowed;
        }
        else if (HasRole(AppRoles.Admin) || await IsWorkspaceAdminAsync(userId, item.WorkspaceId))
        {
            return DirectionDecision.Allowed;
        }

        return await IsLineManagerOfAnyAsync(userId, item.AssigneeIds) ? DirectionDecision.Allowed : denied;
    }

    /// <summary>null = hidden or missing; otherwise whether the caller may change the settings.</summary>
    private async Task<bool?> DecideWorkspaceAsync(Guid workspaceId)
    {
        var userId = _db.CurrentUserId;
        var workspace = _db.Workspaces.IgnoreQueryFilters().Where(w => w.Id == workspaceId);
        if (userId == null) return await workspace.AnyAsync() ? true : null;
        if (!await workspace.WhereWorkspaceLevelVisibleTo(userId).AnyAsync()) return null;
        return HasRole(AppRoles.Admin) || await IsWorkspaceAdminAsync(userId, workspaceId);
    }

    /// <summary>
    /// The caller is the HR supervisor (KuEmployeeInfo) of one of the assignees —
    /// the line-manager part of the date / status request reviewer rule
    /// (<c>ActionItemWorkflowService.CanUserReviewAsync</c>, unchanged).
    /// </summary>
    private async Task<bool> IsLineManagerOfAnyAsync(string userId, IReadOnlyCollection<string> assigneeIds)
    {
        if (assigneeIds.Count == 0) return false;
        var myEmail = await _db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.Email).FirstOrDefaultAsync();
        if (string.IsNullOrWhiteSpace(myEmail)) return false;

        var assigneeEmails = await _db.Users.AsNoTracking()
            .Where(u => assigneeIds.Contains(u.Id) && u.Email != null)
            .Select(u => u.Email!.ToLower())
            .ToListAsync();
        if (assigneeEmails.Count == 0) return false;

        var supervisorNumbers = await _db.KuEmployeeInfo.AsNoTracking()
            .Where(e => e.EmailAddress != null && assigneeEmails.Contains(e.EmailAddress.ToLower()) && e.SupervisorNumber != null)
            .Select(e => e.SupervisorNumber!)
            .ToListAsync();
        if (supervisorNumbers.Count == 0) return false;

        var me = myEmail.ToLower();
        return await _db.KuEmployeeInfo.AsNoTracking()
            .AnyAsync(e => supervisorNumbers.Contains(e.EmpNo!) && e.EmailAddress != null && e.EmailAddress.ToLower() == me);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>The workspace-level rule (the private-workspace filter as before P-2).</summary>
    private Task<bool> WorkspaceLevelAsync(string userId, Guid workspaceId)
        => _db.Workspaces.IgnoreQueryFilters()
            .Where(w => w.Id == workspaceId)
            .WhereWorkspaceLevelVisibleTo(userId)
            .AnyAsync();

    private async Task<HashSet<Guid>> WorkspaceLevelSetAsync(string userId, List<Guid> workspaceIds)
        => (await _db.Workspaces.IgnoreQueryFilters()
            .Where(w => workspaceIds.Contains(w.Id))
            .WhereWorkspaceLevelVisibleTo(userId)
            .Select(w => w.Id)
            .ToListAsync()).ToHashSet();

    /// <summary>An admin of the workspace: a direct one, or an admin of its division (WO-2026-16 SW-2) — the same rights.</summary>
    private async Task<bool> IsWorkspaceAdminAsync(string userId, Guid workspaceId)
        => (await WorkspaceAdminSetAsync(userId, new List<Guid> { workspaceId })).Contains(workspaceId);

    private async Task<HashSet<Guid>> WorkspaceAdminSetAsync(string userId, List<Guid> workspaceIds)
    {
        var admin = (await _db.WorkspaceAdmins.IgnoreQueryFilters()
            .Where(a => a.AdminUserId == userId && workspaceIds.Contains(a.WorkspaceId))
            .Select(a => a.WorkspaceId)
            .ToListAsync()).ToHashSet();
        admin.UnionWith(workspaceIds.Where(_db.InheritedWorkspacesOf(userId).AdminOf.Contains));
        return admin;
    }

    private bool HasRole(params string[] roles)
        => roles.Any(r => _db.CurrentUserRoles.Contains(r, StringComparer.OrdinalIgnoreCase));

    private static bool Same(string? a, string? b)
        => a != null && b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
