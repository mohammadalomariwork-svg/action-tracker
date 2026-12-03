using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

/// <summary>
/// Assigns a dashboard to a role, a user or a group (WO-2026-11 D-1). No foreign
/// key on <see cref="TargetId"/> (like <c>Document.RelatedEntityId</c>): a row whose
/// role was deleted, whose user is inactive or whose group is deleted stays and
/// matches nobody (a restored group or reactivated user matches again; a new role
/// with the same name has a new id and inherits nothing). Removing an assignment
/// deletes the row.
/// </summary>
public class DashboardAssignment
{
    public Guid Id { get; set; }

    public Guid DashboardId { get; set; }

    public DashboardTargetType TargetType { get; set; }

    /// <summary>
    /// <c>AspNetRoles.Id</c>, <c>AspNetUsers.Id</c> or <c>UserGroups.Id</c> (lower-case "D" format);
    /// <c>*</c> for <see cref="DashboardTargetType.Everyone"/>.
    /// </summary>
    public string TargetId { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByUserId { get; set; }

    // Navigation
    public Dashboard Dashboard { get; set; } = null!;
}

/// <summary>
/// Limits one widget to roles, users or groups (WO-2026-11 D-1). A widget without
/// rows is shown to everyone who sees its dashboard; a widget with rows only to
/// those they match — rows that all point at a deleted role, an inactive user or a
/// deleted group therefore show it to nobody, never to everyone.
/// </summary>
public class DashboardWidgetAudience
{
    public Guid Id { get; set; }

    public Guid DashboardWidgetId { get; set; }

    public DashboardTargetType TargetType { get; set; }

    /// <summary>Same ids as <see cref="DashboardAssignment.TargetId"/>.</summary>
    public string TargetId { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByUserId { get; set; }

    // Navigation
    public DashboardWidget Widget { get; set; } = null!;
}
