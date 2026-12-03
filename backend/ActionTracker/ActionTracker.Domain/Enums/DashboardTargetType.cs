namespace ActionTracker.Domain.Enums;

/// <summary>
/// Who a dashboard is assigned to, or who a widget is shown to (WO-2026-11 D-1).
/// The target id is <c>AspNetRoles.Id</c>, <c>AspNetUsers.Id</c> or <c>UserGroups.Id</c>.
/// Stored as int.
/// <para>
/// <see cref="Everyone"/> (WO-2026-11 D-3) names every active user, whatever their roles — also
/// roles created later; its target id is always <c>*</c>. Assignments only: a widget without an
/// audience is already for everyone who sees its dashboard.
/// </para>
/// </summary>
public enum DashboardTargetType
{
    Role  = 1,
    User  = 2,
    Group = 3,
    Everyone = 4,
}
