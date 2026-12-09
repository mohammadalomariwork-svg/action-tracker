namespace ActionTracker.Domain.Enums;

/// <summary>
/// What a dashboard must be opened with (WO-2026-12 F-8). Opened without it, the dashboard shows a
/// picker of the departments or projects in scope instead of its widgets. Stored as int.
/// </summary>
public enum DashboardParameter
{
    None       = 0,
    Department = 1,
    Project    = 2,
}
