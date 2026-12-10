namespace ActionTracker.Domain.Entities;

/// <summary>
/// WO-2026-15 ST-1: one strategic plan linked to a workspace — a workspace can be linked to
/// several plans. Replaces the single <see cref="Workspace.StrategicPlanId"/> (kept, no longer
/// read or written). Key = the pair; no soft delete: removing a link deletes the row.
/// <para>No query filter and no navigation from <see cref="Workspace"/> (the Dashboard link
/// tables' pattern): read a workspace's links only after the workspace was loaded through its
/// own filter for the caller (<c>WorkspaceStrategyLinks</c>).</para>
/// </summary>
public class WorkspaceStrategicPlan
{
    public Guid WorkspaceId { get; set; }

    public Guid StrategicPlanId { get; set; }

    /// <summary>When the link was made (UTC). Copied links carry the migration's time.</summary>
    public DateTime LinkedAt { get; set; }

    /// <summary>Who made the link; null on the links copied from the old single column.</summary>
    public string? LinkedByUserId { get; set; }
}
