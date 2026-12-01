namespace ActionTracker.Domain.Entities;

/// <summary>
/// Limits a dashboard's data to a workspace (WO-2026-11 D-1). No links = everything
/// the viewer may already see; links = only those workspaces, intersected with what
/// the viewer may see. A link grants nothing.
/// <para>
/// Deliberately <b>no navigation to <see cref="Workspace"/></b>: a join through the
/// Workspace query filter would drop the link to a private workspace the reader is not
/// part of, and "linked only to that workspace" would read as "no links" — all of the
/// viewer's workspaces. Link rows are always read from this table on their own.
/// </para>
/// </summary>
public class DashboardWorkspace
{
    public Guid DashboardId { get; set; }

    public Guid WorkspaceId { get; set; }

    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    public string? AddedByUserId { get; set; }

    // Navigation
    public Dashboard Dashboard { get; set; } = null!;
}

/// <summary>
/// Narrows one widget to workspaces (WO-2026-11 D-1): its data comes from the
/// dashboard's links (if any) intersected with these (if any), intersected with what
/// the viewer may see. No navigation to <see cref="Workspace"/>, for the reason given
/// on <see cref="DashboardWorkspace"/>.
/// </summary>
public class DashboardWidgetWorkspace
{
    public Guid DashboardWidgetId { get; set; }

    public Guid WorkspaceId { get; set; }

    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    public string? AddedByUserId { get; set; }

    // Navigation
    public DashboardWidget Widget { get; set; } = null!;
}
