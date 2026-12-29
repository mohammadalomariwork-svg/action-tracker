namespace ActionTracker.Application.Features.Workspaces.DTOs;

/// <summary>
/// Aggregate statistics across all workspaces for the dashboard cards.
/// </summary>
public class WorkspaceSummaryDto
{
    public int TotalWorkspaces { get; set; }
    public int ActiveWorkspaces { get; set; }
    public int StrategicProjects { get; set; }
    public int OperationalProjects { get; set; }
    public int StandaloneActionItems { get; set; }
    public int ProjectActionItems { get; set; }
    public int StrategicActionItems { get; set; }
    public decimal ProjectCompletionRate { get; set; }
    public decimal ProjectOnTimeDeliveryRate { get; set; }
    public decimal StandaloneCompletionRate { get; set; }
    public decimal StandaloneOnTimeDeliveryRate { get; set; }

    /// <summary>
    /// WO-2026-16 SW-2b: true when the caller's role creates top-level workspaces (Admin, PMO Head); left out
    /// otherwise. The <c>Workspaces.Create</c> permission is still needed. Filled by <c>GET /api/workspaces/summary</c>
    /// only — the portfolio widget uses the same figures and carries no flag.
    /// </summary>
    public bool? CanCreateTopLevelWorkspace { get; set; }
}
