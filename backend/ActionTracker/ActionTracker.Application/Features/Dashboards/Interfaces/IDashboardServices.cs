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
    /// always inside the dashboard's links. Empty when no widget follows a workspace.
    /// </summary>
    Task<List<DashboardWorkspaceOptionDto>> GetWorkspaceOptionsAsync(IReadOnlyCollection<ShownWidget> widgets, CancellationToken ct = default);

    /// <summary>The widget catalogue for the builder.</summary>
    List<WidgetCatalogEntryDto> GetCatalog();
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
