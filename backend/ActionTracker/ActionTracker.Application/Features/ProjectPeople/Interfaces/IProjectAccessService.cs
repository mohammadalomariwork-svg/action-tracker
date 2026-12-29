using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectPeople.Interfaces;

/// <summary>
/// The caller's link to one project (WO-2026-11 P-2, ownership rule P-2b).
/// <see cref="WorkspaceLevel"/> is the visibility rule as it was before P-2 — a
/// public workspace, or a private one the caller is an admin or member of. Seeing
/// a project gives read access only; the right to change it comes from a link:
/// lead or additional PM, admin of the project's workspace, or the Admin / PMO
/// Head role (P-2b). Where a project role is the only way in (private workspace),
/// the P-2 decision is the ceiling: only the project's PMs manage.
/// </summary>
public sealed record ProjectAccess(
    Guid ProjectId,
    Guid WorkspaceId,
    ProjectStatus Status,
    bool WorkspaceLevel,
    bool IsLeadProjectManager,
    bool IsAdditionalProjectManager,
    bool IsSponsor,
    bool IsViewer,
    bool IsTeamMember,
    bool IsWorkspaceAdmin = false,
    bool HasManageRole = false,
    bool IsSystem = false,
    bool HasAdminRole = false)
{
    public bool IsProjectManager => IsLeadProjectManager || IsAdditionalProjectManager;

    /// <summary>
    /// May change the project, its people, milestones, risks, files and comments, and
    /// add / delete / move its action items: a PM of the project, or — seen at
    /// workspace level — an admin of its workspace or an Admin / PMO Head (P-2b).
    /// </summary>
    public bool CanManage => IsSystem || IsProjectManager || (WorkspaceLevel && (IsWorkspaceAdmin || HasManageRole));

    /// <summary>
    /// May press Submit for Approval (whether the project is ready is checked on submit):
    /// a PM of the project (P-2, D3) or — seen at workspace level — the Admin role
    /// (P-2b, B5). Routing, reviewers and notifications do not depend on who submits.
    /// </summary>
    public bool CanSubmit => IsSystem || IsProjectManager || (WorkspaceLevel && HasAdminRole);

    /// <summary>
    /// WO-2026-11 P-4 (AM-3): may add, change and remove the project's milestones and
    /// action items now — <see cref="CanManage"/> on a project that is Draft, Active or
    /// On Hold (<see cref="ProjectContentRules.IsOpen"/>). The status part applies to
    /// every caller, system context included.
    /// </summary>
    public bool CanManageItems => CanManage && ProjectContentRules.IsOpen(Status);

    /// <summary>
    /// WO-2026-11 P-4b (AM-6, rule 2): may change the planned dates of the project and of
    /// its milestones now — <see cref="CanManage"/> on a Draft, Active or On Hold project
    /// (<see cref="ProjectContentRules.PlannedDatesEditable"/>). The project's
    /// <c>plannedDatesFrozen</c> flag is its negation.
    /// </summary>
    public bool CanChangePlannedDates => CanManage && ProjectContentRules.PlannedDatesEditable(Status, managesProject: true);

    /// <summary>
    /// WO-2026-12 F-2 (Q8): may press "Request status update" — a sponsor or viewer of the
    /// project, or whoever manages it (<see cref="CanManage"/>: its PMs, the workspace's
    /// admins, Admin, PMO Head) — on a project whose reporting is watched (Active, On Hold:
    /// <see cref="ActionTracker.Application.Features.Dashboard.StatusUpdateRules.IsWatched"/>).
    /// Whether a request was already made in the last 24 hours is not part of the right.
    /// </summary>
    public bool CanRequestStatusUpdate =>
        (IsSystem || IsSponsor || IsViewer || CanManage)
        && ActionTracker.Application.Features.Dashboard.StatusUpdateRules.IsWatched(Status);

    /// <summary>The caller's roles on the project, lead PM first (wire names).</summary>
    public IReadOnlyList<string> Roles
    {
        get
        {
            var roles = new List<string>();
            if (IsLeadProjectManager) roles.Add(ProjectAccessRoles.LeadProjectManager);
            if (IsAdditionalProjectManager) roles.Add(ProjectAccessRoles.ProjectManager);
            if (IsSponsor) roles.Add(ProjectAccessRoles.Sponsor);
            if (IsViewer) roles.Add(ProjectAccessRoles.Viewer);
            if (IsTeamMember) roles.Add(ProjectAccessRoles.TeamMember);
            return roles;
        }
    }
}

/// <summary>Wire names of the project roles (P-2), as on <c>myRoles</c> and the people endpoints.</summary>
public static class ProjectAccessRoles
{
    public const string LeadProjectManager = "leadProjectManager";
    public const string ProjectManager     = "projectManager";
    public const string Sponsor            = "sponsor";
    public const string Viewer             = "viewer";
    public const string TeamMember         = "teamMember";

    public static string For(ProjectMemberRole role) => role switch
    {
        ProjectMemberRole.ProjectManager => ProjectManager,
        ProjectMemberRole.Viewer         => Viewer,
        ProjectMemberRole.TeamMember     => TeamMember,
        _ => throw new ArgumentOutOfRangeException(nameof(role)),
    };
}

/// <summary>What the batch project decision needs to know about one project of a response.</summary>
public sealed record ProjectFacts(Guid ProjectId, Guid WorkspaceId, string? LeadProjectManagerUserId, ProjectStatus Status);

/// <summary>What the batch item decision needs to know about one action item of a response.</summary>
public sealed record ItemFacts(
    Guid ItemId,
    Guid WorkspaceId,
    Guid? ProjectId,
    IReadOnlyCollection<string> AssigneeUserIds,
    bool IsDeleted,
    ActionStatus Status);

/// <summary>
/// The caller's rights on one action item, as on the item response:
/// <see cref="CanWork"/> = <see cref="IProjectAccessService.EnsureCanWorkOnItemAsync"/> succeeds;
/// <see cref="CanDelete"/> = on a live item the delete succeeds, on a deleted one the restore;
/// <see cref="ViaProjectRole"/> = reached only through a role on its project (P-2);
/// <see cref="CanEdit"/> (P-4) = <see cref="CanWork"/> and the item's project accepts the edit
/// (open, or closing an open item on a Cancelled project — <see cref="ProjectContentRules.AllowsItemEdit"/>);
/// <see cref="PlannedDatesFrozen"/> (P-4, per caller since P-4b) = a project item whose planned dates
/// this caller cannot change with a PUT: not editable (<see cref="CanEdit"/>), Done, or not allowed by
/// <see cref="ProjectContentRules.PlannedDatesEditable"/> (Active / On Hold: managers only; closed: nobody).
/// Always false for a standalone item (its date edits become requests — unchanged);
/// <see cref="CanRequestDateChange"/> (P-4b) = a date-change request would be accepted: the caller
/// may work on the item, it is live and not Done / Deferred / Cancelled, its project (if any) is open,
/// and no date-change request is pending on it.
/// </summary>
public sealed record ItemRights(
    bool CanWork, bool CanDelete, bool ViaProjectRole, bool CanEdit, bool PlannedDatesFrozen,
    bool CanRequestDateChange = false);

/// <summary>What the batch decision rights need to know about one project decision (WO-2026-12 F-3).</summary>
public sealed record DecisionFacts(
    Guid DecisionId, ProjectFacts Project, string DecisionOwnerUserId, ProjectDecisionStatus Status, bool IsDeleted = false);

/// <summary>
/// The caller's rights on one project decision (WO-2026-12 F-3), as on the decision response —
/// each equals the outcome of its write (<c>OwnershipRuleTests</c>):
/// <see cref="CanManage"/> = edit and delete succeed (manages the project, the decision is pending,
/// the project open); <see cref="CanWithdraw"/> = manages, pending, any project status;
/// <see cref="CanDecide"/> = the decision owner, a sponsor of the project or the Admin role seen at
/// workspace level, pending, any project status; <see cref="CanRestore"/> = on a deleted decision:
/// manages, the project open.
/// </summary>
public sealed record DecisionRights(bool CanManage, bool CanWithdraw, bool CanDecide, bool CanRestore);

/// <summary>The caller's rights on a workspace's place in the hierarchy (WO-2026-16 SW-1), as on the workspace responses.</summary>
public sealed record WorkspaceParentRights(bool CanAddSubWorkspace, bool CanChangeParent);

/// <summary>
/// WO-2026-11 P-2 / P-2b access decisions. Visibility itself is the query filters'
/// job (a hidden record is 404 before these are asked); these decide what a visible
/// caller may change (403 <see cref="ProjectAccessDeniedException"/> with the reason).
/// In system context (no user) everything is allowed. Permission policies still apply
/// on top of every decision here. The response flags (<c>canManage</c>, <c>canWork</c>,
/// <c>canDelete</c>, <c>canManageSettings</c>, <c>canGiveDirection</c>) come from the
/// batch methods below, which apply the same rule.
/// </summary>
public interface IProjectAccessService
{
    /// <summary>
    /// The caller's access to the project, or null when they cannot see it.
    /// <paramref name="includeDeleted"/> also finds a soft-deleted project (restore).
    /// </summary>
    Task<ProjectAccess?> GetAsync(Guid projectId, bool includeDeleted = false);

    /// <summary>
    /// Throws <see cref="KeyNotFoundException"/> (404) when the project is hidden and
    /// <see cref="ProjectAccessDeniedException"/> (403) when the caller may not manage it.
    /// </summary>
    Task<ProjectAccess> EnsureCanManageAsync(Guid projectId, bool includeDeleted = false);

    /// <summary>
    /// WO-2026-12 F-2 (Q8): ask the project's managers for a status update —
    /// <see cref="ProjectAccess.CanRequestStatusUpdate"/>. 404 when the project is hidden,
    /// 403 (<see cref="ProjectAccessDeniedException.StatusUpdateRequestOnly"/>) when the
    /// caller is not a sponsor, viewer or manager of it, 409 when it is not Active or On Hold.
    /// </summary>
    Task<ProjectAccess> EnsureCanRequestStatusUpdateAsync(Guid projectId);

    /// <summary>
    /// WO-2026-12 F-3: decide a decision of the project whose owner is
    /// <paramref name="decisionOwnerUserId"/> — the decision owner, a sponsor of the project, or
    /// the Admin role seen at workspace level (through a project role alone only as owner or
    /// sponsor). 404 when the project is hidden, 403
    /// (<see cref="ProjectAccessDeniedException.DecidersOnly"/>) otherwise. Whether the decision
    /// is still pending is the caller's check (409, every role).
    /// </summary>
    Task<ProjectAccess> EnsureCanDecideAsync(Guid projectId, string decisionOwnerUserId);

    /// <summary>
    /// WO-2026-12 F-4: add or delete a dependency whose successor is <paramref name="successorProjectId"/> —
    /// whoever manages that project (<see cref="ProjectAccess.CanManage"/>) while it is open (Draft, Active,
    /// On Hold). 404 when the project is hidden, 403 (<see cref="ProjectAccessDeniedException"/>) without the
    /// manage right, 409 (<see cref="ProjectClosedForChangesException"/>) when it is closed. Seeing the
    /// predecessor is the caller's check (a hidden one is answered like one that does not exist). The flags
    /// <c>canAdd</c> / <c>canDelete</c> are <see cref="ActionTracker.Application.Features.ProjectDependencies.ProjectDependencyRules.CanChange"/>
    /// over <see cref="GetManyAsync"/>.
    /// </summary>
    Task<ProjectAccess> EnsureCanManageDependencyAsync(Guid successorProjectId);
    /// <summary>The caller's rights on each decision, for the decision response flags (same rules as the writes).</summary>
    Task<IReadOnlyDictionary<Guid, DecisionRights>> GetDecisionRightsAsync(IReadOnlyCollection<DecisionFacts> decisions);

    /// <summary>
    /// Whether the caller may work on the action item (edit, status, requests,
    /// escalation, updates, files, sub-items). P-2b: whoever manages its project, the
    /// item's creator and assignees; a standalone item: creator, assignees, admins of
    /// its workspace, the Admin role. With <paramref name="subItemId"/> (tick, updates
    /// and files of that sub-item) also that sub-item's assignees. Through a project
    /// role only (P-2 ceiling): a PM, or a team member assigned to the item / sub-item.
    /// False when the item is hidden.
    /// </summary>
    Task<bool> CanWorkOnItemAsync(Guid actionItemId, Guid? subItemId = null);

    /// <summary><see cref="CanWorkOnItemAsync"/> that throws: 404 when hidden, 403 when not allowed.</summary>
    Task EnsureCanWorkOnItemAsync(Guid actionItemId, Guid? subItemId = null);

    /// <summary>
    /// WO-2026-11 P-4b (AM-6, rules 2–4): a direct change of the planned dates of an item of
    /// <paramref name="projectId"/> — after <see cref="EnsureCanWorkOnItemAsync"/>. Draft:
    /// allowed; Active / On Hold: only someone who manages the project (403
    /// <see cref="ProjectAccessDeniedException.PlannedDatesManagersOnly"/> — they raise a
    /// date-change request instead); Pending Approval, Completed, Cancelled: 409.
    /// 404 when the project is hidden.
    /// </summary>
    Task EnsureCanChangeItemPlannedDatesAsync(Guid projectId);

    /// <summary>
    /// Delete or restore an action item (P-2b, B3): a project item needs the manage
    /// right on its project; a standalone item its creator, an admin of its workspace
    /// or the Admin role (not its assignees). The caller has already found the item.
    /// </summary>
    Task EnsureCanDeleteItemAsync(Guid workspaceId, Guid? projectId, string? createdByUserId);

    /// <summary>
    /// Give direction on an escalated item (P-2b, B4): its creator, a line manager
    /// (HR supervisor) of one of its assignees, whoever manages its project; for a
    /// standalone item the creator, a line manager, the workspace's admins and the
    /// Admin role. Never because of being an assignee. Whether the item is escalated
    /// is not part of this decision (the caller answers 409 for that).
    /// </summary>
    Task<bool> CanGiveDirectionAsync(Guid actionItemId);

    /// <summary><see cref="CanGiveDirectionAsync"/> that throws: 404 when hidden, 403 when not allowed.</summary>
    Task EnsureCanGiveDirectionAsync(Guid actionItemId);

    /// <summary>
    /// Whether the caller sees the item's workspace at workspace level (the rule as
    /// before P-2). False means they reach it only through a project role.
    /// </summary>
    Task<bool> IsWorkspaceLevelAsync(Guid workspaceId);

    /// <summary>
    /// Create in a workspace (P-2b, B2) — also the target of a move into another
    /// workspace. 404 when the caller does not see the workspace at workspace level;
    /// 403 unless they are an admin or member of it or hold the Admin, PMO Head or
    /// PMO Analyst role — for a project (<paramref name="project"/>) also when they
    /// are on its Project Managers list.
    /// </summary>
    Task EnsureCanCreateInWorkspaceAsync(Guid workspaceId, bool project);

    /// <summary><see cref="EnsureCanCreateInWorkspaceAsync"/> as a flag (workspace responses): false when hidden or not allowed.</summary>
    Task<bool> CanCreateInWorkspaceAsync(Guid workspaceId, bool project);

    /// <summary>
    /// Change a workspace's settings (P-2b): an admin of that workspace or the Admin
    /// role. False when hidden. Also finds a soft-deleted workspace (restore).
    /// </summary>
    Task<bool> CanManageWorkspaceAsync(Guid workspaceId);

    /// <summary><see cref="CanManageWorkspaceAsync"/> that throws: 404 when hidden, 403 when not allowed.</summary>
    Task EnsureCanManageWorkspaceAsync(Guid workspaceId);

    /// <summary>
    /// WO-2026-16 SW-1: create a sub-workspace under <paramref name="parentWorkspaceId"/> — whoever may change that
    /// workspace's settings (<see cref="EnsureCanManageWorkspaceAsync"/>), while it can have sub-workspaces
    /// (<see cref="ActionTracker.Application.Features.Workspaces.WorkspaceHierarchyRules.ParentRefusal"/>). 404 when
    /// hidden, 403 when not allowed, 409 with the reason otherwise.
    /// </summary>
    Task EnsureCanAddSubWorkspaceAsync(Guid parentWorkspaceId);

    /// <summary>
    /// WO-2026-16 SW-1: set, change or clear the parent of an existing workspace — the Admin role only. 404 when
    /// hidden, 403 otherwise. Setting is also refused (409) while the workspace could not be put under any parent
    /// (<see cref="ActionTracker.Application.Features.Workspaces.WorkspaceHierarchyRules.PlacingRefusal"/>);
    /// <paramref name="clearing"/> skips that — making a workspace top-level never breaks a rule.
    /// </summary>
    Task EnsureCanChangeParentAsync(Guid workspaceId, bool clearing = false);

    /// <summary>
    /// The flags <c>canAddSubWorkspace</c> (= <see cref="EnsureCanAddSubWorkspaceAsync"/> succeeds) and
    /// <c>canChangeParent</c> (= the parent could be set or cleared) of each workspace; a hidden one is left out.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, WorkspaceParentRights>> GetWorkspaceParentRightsAsync(IReadOnlyCollection<Guid> workspaceIds);

    /// <summary>
    /// WO-2026-16 SW-2b: a workspace without a parent is created by the Admin and PMO Head roles only
    /// (<see cref="ProjectAccessDeniedException.TopLevelWorkspaceRolesOnly"/>, 403); system context allowed.
    /// </summary>
    void EnsureCanCreateTopLevelWorkspace();

    /// <summary>The flag of <see cref="EnsureCanCreateTopLevelWorkspace"/> (<c>canCreateTopLevelWorkspace</c>).</summary>
    bool CanCreateTopLevelWorkspace();

    /// <summary>
    /// WO-2026-16 SW-2b: of <paramref name="workspaceIds"/>, those the caller has in their workspace list — whose
    /// <c>/api/workspaces/{id}/…</c> reads answer them. The rule of <c>IWorkspaceAccessResolver</c>
    /// (<c>WorkspaceListAccess</c>) with the private-workspace rule on top.
    /// </summary>
    Task<IReadOnlySet<Guid>> GetListedWorkspaceIdsAsync(IReadOnlyCollection<Guid> workspaceIds);

    /// <summary>The caller's access to each project, for the project response flags (same rule as <see cref="GetAsync"/>).</summary>
    Task<IReadOnlyDictionary<Guid, ProjectAccess>> GetManyAsync(IReadOnlyCollection<ProjectFacts> projects);

    /// <summary>The caller's rights on each item, for the item response flags (same rules as the guards).</summary>
    Task<IReadOnlyDictionary<Guid, ItemRights>> GetItemRightsAsync(IReadOnlyCollection<ItemFacts> items);

    /// <summary>Of <paramref name="workspaceIds"/>, those whose settings the caller may change (<c>canManageSettings</c>).</summary>
    Task<IReadOnlySet<Guid>> GetManageableWorkspaceIdsAsync(IReadOnlyCollection<Guid> workspaceIds);

    /// <summary>
    /// WO-2026-13 O-1: of <paramref name="workspaceIds"/>, those where
    /// <see cref="EnsureCanCreateInWorkspaceAsync"/> succeeds for the caller (B2) — a standalone
    /// action item, or a project when <paramref name="project"/>. The single-workspace guard and
    /// flag use the same decision, so the two never differ.
    /// </summary>
    Task<IReadOnlySet<Guid>> GetCreatableWorkspaceIdsAsync(IReadOnlyCollection<Guid> workspaceIds, bool project);
}
