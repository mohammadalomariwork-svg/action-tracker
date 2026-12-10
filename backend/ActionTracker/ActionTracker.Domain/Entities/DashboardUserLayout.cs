namespace ActionTracker.Domain.Entities;

/// <summary>
/// One user's own order of the widgets of one dashboard (WO-2026-15 DB-3, Q8). It changes only the order in which
/// the widgets shown to that user are drawn — never which widgets are shown, their width, settings or data scope —
/// and only for that user; the dashboard's own order stays the standard one. No row = the standard order.
/// <para>
/// <see cref="OrderJson"/> holds only ids of widgets the user was shown on this dashboard when they saved (the
/// service drops any other id from the request before it is stored), as a JSON array in order. On reading, the
/// saved ids come first in their order, then any widget shown since, in the standard order; an id no longer shown
/// is skipped. Removing the layout ("Reset to the standard order") deletes the row.
/// </para>
/// <para>
/// No query filter: read only for the request user (<c>DashboardUserLayouts.Where(l => l.UserId == me)</c>) by the
/// dashboard viewer, after the dashboard and its widgets were resolved for them.
/// </para>
/// </summary>
public class DashboardUserLayout
{
    public Guid DashboardId { get; set; }

    public string UserId { get; set; } = string.Empty;

    /// <summary>The user's widget ids in order, as a JSON array of GUID strings (≤ 4,000 characters; a dashboard holds at most 50).</summary>
    public string OrderJson { get; set; } = "[]";

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
