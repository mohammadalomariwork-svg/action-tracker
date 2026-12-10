using ActionTracker.Application.Features.Dashboard.DTOs;

namespace ActionTracker.Application.Features.Dashboard.Interfaces;

/// <summary>
/// Aggregations behind the Overview, Action Items, Projects and Strategy
/// dashboards. Unlike the older <see cref="IDashboardService"/>, every method
/// here is scoped to what the calling user may see (workspace membership for
/// action items and projects, strategic org-unit scope for strategy).
/// </summary>
public interface IDashboardAnalyticsService
{
    /// <summary>Action items assigned to the caller.</summary>
    Task<MyActionsDashboardDto> GetMyActionsAsync(CancellationToken ct);

    /// <summary>Per-person counts across the action items the caller can see, busiest first.</summary>
    Task<List<TeamMemberActivityDto>> GetTeamActivityAsync(CancellationToken ct);

    Task<ActionItemsDashboardDto> GetActionItemsAsync(CancellationToken ct);

    Task<ProjectsDashboardDto> GetProjectsAsync(CancellationToken ct);

    /// <param name="year">Year to measure KPI achievement for; defaults to the current year.</param>
    Task<StrategyDashboardDto> GetStrategyAsync(int? year, CancellationToken ct);

    // ── WO-2026-11 D-2: the same figures, narrowed to a dashboard's workspace link ──
    // A null narrowing runs exactly the code path of the methods above (today's figures).

    Task<MyActionsDashboardDto> GetMyActionsAsync(DashboardNarrowing? narrowing, CancellationToken ct);

    /// <param name="trendWeeks">Length of the created-vs-completed trend (8 on the Actions page).</param>
    Task<ActionItemsDashboardDto> GetActionItemsAsync(DashboardNarrowing? narrowing, int trendWeeks, CancellationToken ct);

    Task<ProjectsDashboardDto> GetProjectsAsync(DashboardNarrowing? narrowing, CancellationToken ct);

    /// <summary>
    /// WO-2026-15 DB-2 (replaces WO-2026-11 D-2 decision 3a, which narrowed only the project parts): with a narrowing,
    /// the plans in view are the viewer's strategic scope <b>∩</b> the plans linked (ST-1) to the narrowing's workspaces —
    /// objectives, KPIs, targets, actuals and strategic projects follow those plans; none = an empty answer with
    /// <see cref="StrategyDashboardDto.NoLinkedStrategy"/>, never everything. It only narrows: a link never adds a plan
    /// outside the viewer's scope. A null narrowing is exactly <see cref="GetStrategyAsync(int?, CancellationToken)"/>.
    /// </summary>
    Task<StrategyDashboardDto> GetStrategyAsync(int? year, DashboardNarrowing? narrowing, CancellationToken ct);

    // ── WO-2026-11 D-5 ───────────────────────────────────────────────────────

    /// <summary>
    /// Per-person staff measures (<see cref="StaffPerformanceRules"/>) over the last
    /// <paramref name="periodDays"/> days, counted over the action items the caller sees today,
    /// narrowed like every other action figure. Actual ends before
    /// <paramref name="actualDatesReliableFrom"/> are completed but not judged.
    /// </summary>
    Task<StaffPerformanceDto> GetStaffPerformanceAsync(
        DashboardNarrowing? narrowing, int periodDays, DateTime? actualDatesReliableFrom, CancellationToken ct);

    /// <summary>
    /// The targets and actuals of one KPI row of <see cref="GetStrategyAsync(int?, CancellationToken)"/>
    /// (<see cref="KpiCountRules"/>): null when the KPI is not among the caller's strategy figures.
    /// </summary>
    Task<StrategyKpiMeasuresDto?> GetKpiMeasuresAsync(Guid kpiId, int? year, CancellationToken ct);

    /// <summary>
    /// WO-2026-15 DB-2: the same, for a KPI row of <see cref="GetStrategyAsync(int?, DashboardNarrowing?, CancellationToken)"/>
    /// with that narrowing — the plans in view are the same set, so the level lists exactly what the row counted; null
    /// when the KPI is not among them.
    /// </summary>
    Task<StrategyKpiMeasuresDto?> GetKpiMeasuresAsync(Guid kpiId, int? year, DashboardNarrowing? narrowing, CancellationToken ct);
}
