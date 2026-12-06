namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>
/// <c>Dashboards:StaffPerformance</c> (WO-2026-11 D-5). <see cref="ActualDatesReliableFrom"/> is the
/// first day whose recorded actual end dates the staff widgets judge on time or late: the actual ends
/// the A-1 migration (applied 2026-11-24) wrote for items already Done were taken from each item's
/// last-edited day, not from when the work was finished. A completion with an earlier actual end still
/// counts as completed, and is left out of on time, late, on-time % and average days late — the widgets
/// and their drill-down lists say how many. Missing (or empty) in the configuration = 2026-11-24; to judge
/// every actual end, set an early date such as 2000-01-01.
/// </summary>
public sealed class StaffPerformanceOptions
{
    public const string Section = "Dashboards:StaffPerformance";

    /// <summary>The day actual dates began to be recorded (the A-1 migration in production).</summary>
    public static readonly DateTime DefaultActualDatesReliableFrom = new(2026, 11, 24, 0, 0, 0, DateTimeKind.Utc);

    public DateTime? ActualDatesReliableFrom { get; set; } = DefaultActualDatesReliableFrom;
}
