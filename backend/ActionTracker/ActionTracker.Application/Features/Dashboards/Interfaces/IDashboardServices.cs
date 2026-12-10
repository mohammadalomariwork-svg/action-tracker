using ActionTracker.Application.Features.Dashboards.DTOs;

namespace ActionTracker.Application.Features.Dashboards.Interfaces;

/// <summary>
/// Dashboards as the request user sees them (WO-2026-11 D-1). An assignment decides
/// what is shown, never what data can be read: <see cref="GetScopeAsync"/> only ever
/// narrows the caller's own access. A dashboard the caller is not assigned to — or
/// that is inactive or deleted — is <see cref="KeyNotFoundException"/> (404).
/// </summary>
public interface IDashboardViewerService
{
    /// <summary>
    /// Active dashboards assigned to the caller directly, through a live group, through a role
    /// or to everyone — each once, ordered User, Group, Role / Everyone, then sort order, then
    /// name — each with the widgets shown to them (WO-2026-11 D-3; none = nothing on it is for
    /// them). Empty for an unknown or inactive user.
    /// </summary>
    Task<List<DashboardViewDto>> GetMineAsync(CancellationToken ct = default);

    /// <summary>The dashboard with only the widgets shown to the caller: visible, in the catalogue, audience matching, required permission held.</summary>
    Task<DashboardViewDto> GetAsync(Guid dashboardId, CancellationToken ct = default);

    /// <summary>
    /// WO-2026-15 DB-3 (Q8): saves the caller's own widget order of one of their dashboards — system dashboards too —
    /// and answers the dashboard as <see cref="GetAsync"/> then does. Only ids of widgets shown to the caller on it are
    /// kept (any other is ignored, never refused, so nothing is revealed); the shown widgets left out follow in the
    /// standard order; an order equal to the standard one removes the saved one. Changes nothing for anyone else and
    /// nothing of the dashboard. 404 when the dashboard is not one of the caller's.
    /// </summary>
    Task<DashboardViewDto> SaveMyLayoutAsync(Guid dashboardId, IReadOnlyList<Guid> widgetIds, CancellationToken ct = default);

    /// <summary>WO-2026-15 DB-3: "Reset to the standard order" — removes the caller's own order of the dashboard (if any) and answers it. 404 as <see cref="GetAsync"/>.</summary>
    Task<DashboardViewDto> ResetMyLayoutAsync(Guid dashboardId, CancellationToken ct = default);

    /// <summary>
    /// WO-2026-12 F-8: the dashboard's context settings and the scope it covers for the caller without a chosen workspace
    /// — null when the dashboard shows no filter-bar control and requires no parameter (then a data request answers as
    /// before). Checks nothing itself: call it only after <see cref="GetShownWidgetsAsync"/> for the same dashboard.
    /// </summary>
    Task<DashboardContextSetup?> GetContextSetupAsync(Guid dashboardId, CancellationToken ct = default);

    /// <summary>
    /// The one method D-2's data providers call: the workspaces (and project-role
    /// projects) whose data the dashboard — or one of its widgets — may show to the
    /// caller. Dashboard links, narrowed by the widget's links, intersected with what
    /// the caller sees; no links = the caller's own scope unchanged. 404 when the
    /// dashboard or widget is not shown to the caller.
    /// </summary>
    Task<DashboardDataScope> GetScopeAsync(Guid dashboardId, Guid? widgetId, CancellationToken ct = default);

    /// <summary>
    /// WO-2026-11 D-2: the widgets whose data the caller may load, each with its key,
    /// stored settings and server-side scope. With <paramref name="widgetId"/>: that one
    /// widget — 404 (<see cref="KeyNotFoundException"/>) when the dashboard or widget is not
    /// shown to the caller (not assigned, inactive, hidden, not in the catalogue, audience),
    /// 403 (<see cref="DashboardWidgetForbiddenException"/>) when the audience matches but
    /// the caller lacks the widget's required permission. Without: every widget shown to them.
    /// <para>
    /// <paramref name="workspaceId"/> (WO-2026-11 D-3) is the workspace the caller chose: it narrows
    /// each scope like one more link and never widens it — an unknown, hidden or unlinked workspace
    /// leaves nothing.
    /// </para>
    /// </summary>
    Task<IReadOnlyList<ShownWidget>> GetShownWidgetsAsync(
        Guid dashboardId, Guid? widgetId, Guid? workspaceId = null, CancellationToken ct = default);

    /// <summary>
    /// The workspaces these widgets' figures cover for the caller when none is chosen, by title
    /// (WO-2026-11 D-3): the ones they see, plus those they reach only through a project role —
    /// always inside the dashboard's links. Empty when no widget is shown (every catalogue widget follows a workspace
    /// since WO-2026-15 DB-2).
    /// </summary>
    Task<List<DashboardWorkspaceOptionDto>> GetWorkspaceOptionsAsync(IReadOnlyCollection<ShownWidget> widgets, CancellationToken ct = default);

    /// <summary>The widget catalogue for the builder.</summary>
    List<WidgetCatalogEntryDto> GetCatalog();

    // ── WO-2026-11 D-4: the builder's preview ────────────────────────────────

    /// <summary>A user as a viewer (roles, live groups); null for an unknown or inactive user — they see no dashboard.</summary>
    Task<DashboardViewer?> LoadViewerAsync(string userId, CancellationToken ct = default);

    /// <summary>
    /// The stored dashboards <paramref name="viewer"/> gets, in tab order, each with the widgets shown to them
    /// given the permissions <paramref name="granted"/> ("Area.Action") — what <see cref="GetMineAsync"/> answers
    /// that person. Layout only; no data.
    /// </summary>
    Task<List<DashboardViewDto>> GetDashboardsForAsync(DashboardViewer viewer, IReadOnlySet<string> granted, CancellationToken ct = default);

    /// <summary>
    /// The <b>request user's</b> own data scope for widgets of a dashboard that is not (yet) theirs: the given
    /// dashboard links narrowed by each widget's links (and <paramref name="workspaceId"/>), intersected with
    /// what the request user sees — the rule of <see cref="GetShownWidgetsAsync"/>. One entry per widget, in order.
    /// </summary>
    Task<IReadOnlyList<(DashboardDataScope Scope, DashboardDataScope Covered)>> GetCallerScopesAsync(
        IReadOnlyCollection<Guid> dashboardLinks, IReadOnlyList<IReadOnlyCollection<Guid>> widgetLinks, Guid? workspaceId,
        CancellationToken ct = default);
}

/// <summary>
/// The builder's preview (WO-2026-11 D-4): a draft drawn with the <b>caller's own</b> figures. With a role or a
/// user, the layout is theirs — which tabs, which widgets and why not — but every figure is still the caller's;
/// nothing is ever computed for the person previewed.
/// </summary>
public interface IDashboardPreviewService
{
    Task<DashboardPreviewDto> PreviewAsync(DashboardPreviewRequestDto request, int? year, Guid? workspaceId, CancellationToken ct = default);
}

/// <summary>How claiming a dashboard for a save ended (WO-2026-11 D-4).</summary>
public enum DashboardClaimResult
{
    Claimed  = 1,
    NotFound = 2,
    /// <summary>The stored version is no longer the one the save was built on.</summary>
    Stale    = 3,
}

/// <summary>
/// The version check of a builder save (WO-2026-11 D-4), inside the save's own transaction: a conditional
/// update stamps the dashboard row only while its stored version is still the expected one, so of two saves
/// built on the same version exactly one succeeds (the other waits on the row and then finds it changed).
/// Implemented in Infrastructure (it needs the relational provider); on the InMemory provider of the tests
/// it compares the versions without a transaction.
/// </summary>
public interface IDashboardVersionLock
{
    Task<IDashboardSaveClaim> ClaimAsync(Guid dashboardId, DateTime expectedVersion, string userId, CancellationToken ct = default);
}

/// <summary>A claimed save. Disposing it without <see cref="CommitAsync"/> rolls everything back, the stamp included.</summary>
public interface IDashboardSaveClaim : IAsyncDisposable
{
    DashboardClaimResult Result { get; }
    Task CommitAsync(CancellationToken ct = default);
}

/// <summary>
/// Dashboard definitions for administrators (WO-2026-11 D-1). 404
/// (<see cref="KeyNotFoundException"/>) for an unknown or deleted dashboard / widget,
/// 400 (<see cref="ArgumentException"/>) for a broken rule, 409
/// (<see cref="DashboardConflictException"/>) for a duplicate name and for any change
/// to a system dashboard except its assignments.
/// </summary>
public interface IDashboardAdminService
{
    Task<List<DashboardSummaryDto>> GetAllAsync(bool includeDeleted, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> GetAsync(Guid dashboardId, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> CreateAsync(CreateDashboardDto dto, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> UpdateAsync(Guid dashboardId, UpdateDashboardDto dto, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> SetActiveAsync(Guid dashboardId, SetDashboardActiveDto dto, string userId, CancellationToken ct = default);
    Task DeleteAsync(Guid dashboardId, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> RestoreAsync(Guid dashboardId, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> CloneAsync(Guid dashboardId, CloneDashboardDto dto, string userId, CancellationToken ct = default);

    Task<DashboardDetailDto> AddWidgetAsync(Guid dashboardId, AddDashboardWidgetDto dto, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> UpdateWidgetAsync(Guid dashboardId, Guid widgetId, UpdateDashboardWidgetDto dto, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> DeleteWidgetAsync(Guid dashboardId, Guid widgetId, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> ReorderWidgetsAsync(Guid dashboardId, ReorderDashboardWidgetsDto dto, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> SetWidgetAudienceAsync(Guid dashboardId, Guid widgetId, DashboardTargetsDto dto, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> SetWidgetWorkspacesAsync(Guid dashboardId, Guid widgetId, DashboardWorkspacesDto dto, string userId, CancellationToken ct = default);

    Task<DashboardDetailDto> SetAssignmentsAsync(Guid dashboardId, DashboardTargetsDto dto, string userId, CancellationToken ct = default);
    Task<DashboardDetailDto> SetWorkspacesAsync(Guid dashboardId, DashboardWorkspacesDto dto, string userId, CancellationToken ct = default);

    /// <summary>
    /// WO-2026-11 D-4: the whole builder in one transaction — details, active flag, workspaces, assignments and the
    /// widgets in order — with exactly the rules of the routes above. What changed decides the permission it needs:
    /// details, active flag, layout, settings and links need Edit; assignments and widget audiences need Assign
    /// (<see cref="DashboardManagementForbiddenException"/>, 403); a system dashboard accepts only assignments (409).
    /// <paramref name="dto"/>.Version must still be the stored one, checked by a conditional update inside the
    /// transaction (409 otherwise). Everything is checked before anything is written; a refusal changes nothing.
    /// </summary>
    Task<DashboardDetailDto> SaveDefinitionAsync(Guid dashboardId, SaveDashboardDefinitionDto dto, string userId, CancellationToken ct = default);
}

/// <summary>
/// User groups (WO-2026-11 D-1, Q1): named lists of users, managed by an
/// administrator; no Azure AD sync. Soft delete; 404 for an unknown or deleted group,
/// 400 for a broken rule, 409 for a duplicate name.
/// </summary>
public interface IUserGroupService
{
    Task<List<UserGroupSummaryDto>> GetAllAsync(bool includeDeleted, CancellationToken ct = default);
    Task<UserGroupDetailDto> GetAsync(Guid groupId, CancellationToken ct = default);
    Task<UserGroupDetailDto> CreateAsync(CreateUserGroupDto dto, string userId, CancellationToken ct = default);
    Task<UserGroupDetailDto> UpdateAsync(Guid groupId, UpdateUserGroupDto dto, string userId, CancellationToken ct = default);
    Task DeleteAsync(Guid groupId, string userId, CancellationToken ct = default);
    Task<UserGroupDetailDto> RestoreAsync(Guid groupId, string userId, CancellationToken ct = default);
    Task<UserGroupDetailDto> AddMembersAsync(Guid groupId, AddUserGroupMembersDto dto, string userId, CancellationToken ct = default);
    Task<UserGroupDetailDto> RemoveMemberAsync(Guid groupId, string memberUserId, string userId, CancellationToken ct = default);
}
