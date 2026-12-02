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

    /// <summary>Plans, objectives and KPIs keep their org-unit scope; only the project parts narrow.</summary>
    Task<StrategyDashboardDto> GetStrategyAsync(int? year, DashboardNarrowing? narrowing, CancellationToken ct);
}
