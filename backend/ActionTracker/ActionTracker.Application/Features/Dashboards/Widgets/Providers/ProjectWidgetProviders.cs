using ActionTracker.Application.Common.Extensions;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.DTOs;
using ActionTracker.Application.Features.Workspaces.DTOs;

namespace ActionTracker.Application.Features.Dashboards.Widgets.Providers;

// Project widgets (WO-2026-11 D-2). The projects source is the data of
// GET /api/dashboard/projects: rows with progress and health worked out on the server
// (ProjectRules); the charts group them in the browser as today, so a drill-down lists
// exactly the rows a segment counted.

public sealed class ProjectsStatsProvider : WidgetDataProvider<ProjectsStatsData>
{
    public override string Key => "projects.stats";

    public override async Task<ProjectsStatsData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.ProjectsAsync(ct);
        return new ProjectsStatsData
        {
            Total = d.Total, Active = d.Active, Completed = d.Completed, OnTrack = d.OnTrack, AtRisk = d.AtRisk,
            Delayed = d.Delayed, AvgProgress = d.AvgProgress, Projects = d.Projects,
        };
    }
}

/// <summary>Shared by the widgets that group the project rows in the browser.</summary>
public abstract class ProjectRowsProvider : WidgetDataProvider<ProjectRowsData>
{
    public override async Task<ProjectRowsData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.ProjectsAsync(ct);
        return new ProjectRowsData { Total = d.Total, Projects = d.Projects };
    }
}

public sealed class ProjectsHealthProvider : ProjectRowsProvider { public override string Key => "projects.health"; }
public sealed class ProjectsStatusProvider : ProjectRowsProvider { public override string Key => "projects.status"; }
public sealed class ProjectsTypeSplitProvider : ProjectRowsProvider { public override string Key => "projects.type-split"; }
public sealed class ProjectsProgressBandsProvider : ProjectRowsProvider { public override string Key => "projects.progress-bands"; }
public sealed class ProjectsHealthByWorkspaceProvider : ProjectRowsProvider { public override string Key => "projects.health-by-workspace"; }

/// <summary>Rows already ordered delayed → at risk → by end date; <c>topN</c> rows show before "View all".</summary>
public sealed class ProjectsAttentionProvider : ProjectRowsProvider { public override string Key => "projects.attention"; }

public sealed class ProjectsMilestonesProvider : WidgetDataProvider<ProjectMilestonesData>
{
    public override string Key => "projects.milestones";

    public override async Task<ProjectMilestonesData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.ProjectsAsync(ct);
        return new ProjectMilestonesData
        {
            MilestonesTotal = d.MilestonesTotal, MilestonesCompleted = d.MilestonesCompleted,
            MilestonesDelayed = d.MilestonesDelayed, MilestonesDueSoon = d.MilestonesDueSoon, Milestones = d.Milestones,
        };
    }
}

public sealed class ProjectsByClassificationProvider : WidgetDataProvider<ProjectsByClassificationData>
{
    public override string Key => "projects.by-classification";

    public override async Task<ProjectsByClassificationData> GetAsync(WidgetDataContext c, CancellationToken ct) => new()
    {
        Groups   = await c.Sources.ProjectsByClassificationAsync(ct),
        Projects = (await c.Sources.ProjectsAsync(ct)).Projects,
    };
}

/// <summary>The data of GET /api/workspaces/summary (the Overview's portfolio cards).</summary>
public sealed class ProjectsPortfolioProvider : WidgetDataProvider<WorkspaceSummaryDto>
{
    public override string Key => "projects.portfolio";

    public override Task<WorkspaceSummaryDto> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        c.Sources.PortfolioAsync(ct);
}

public sealed class ProjectsBehindBaselineProvider : WidgetDataProvider<BehindBaselineData>
{
    public override string Key => "projects.behind-baseline";

    public override Task<BehindBaselineData> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        c.Sources.BehindBaselineAsync(ct);
}

// ── Strategy: the plans in view are the viewer's strategic scope ∩ the plans linked to
//    the widget's workspaces when it is limited to some (WO-2026-15 DB-2, replacing
//    WO-2026-11 D-2 decision 3a); objectives, KPIs and projects follow them. Each slice
//    carries NoLinkedStrategy (Q11). The year is a request parameter, the current year by
//    default (decision 11).

/// <summary>The whole strategy source: the seven cards and every row their drill-downs list.</summary>
public sealed class StrategyStatsProvider : WidgetDataProvider<StrategyDashboardDto>
{
    public override string Key => "strategy.stats";

    public override Task<StrategyDashboardDto> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        c.Sources.StrategyAsync(ct);
}

public sealed class StrategyKpiHealthProvider : WidgetDataProvider<StrategyKpiHealthData>
{
    public override string Key => "strategy.kpi-health";

    public override async Task<StrategyKpiHealthData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.StrategyAsync(ct);
        return new StrategyKpiHealthData
        {
            Year = d.Year, AvgAchievement = d.AvgAchievement, KpiRows = d.KpiRows, NoLinkedStrategy = d.NoLinkedStrategy,
        };
    }
}

public sealed class StrategyObjectivesRankedProvider : WidgetDataProvider<StrategyObjectivesData>
{
    public override string Key => "strategy.objectives-ranked";

    public override async Task<StrategyObjectivesData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.StrategyAsync(ct);
        return new StrategyObjectivesData
        {
            Year = d.Year, ObjectiveRows = d.ObjectiveRows, KpiRows = d.KpiRows, NoLinkedStrategy = d.NoLinkedStrategy,
        };
    }
}

public sealed class StrategyKpisWeakestProvider : WidgetDataProvider<StrategyKpisData>
{
    public override string Key => "strategy.kpis-weakest";

    public override async Task<StrategyKpisData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.StrategyAsync(ct);
        return new StrategyKpisData { Year = d.Year, KpiRows = d.KpiRows, NoLinkedStrategy = d.NoLinkedStrategy };
    }
}

public sealed class StrategyProjectsProvider : WidgetDataProvider<StrategyProjectsData>
{
    public override string Key => "strategy.projects";

    public override async Task<StrategyProjectsData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.StrategyAsync(ct);
        return new() { ProjectRows = d.ProjectRows, NoLinkedStrategy = d.NoLinkedStrategy };
    }
}

public sealed class StrategyPlansProvider : WidgetDataProvider<StrategyPlansData>
{
    public override string Key => "strategy.plans";

    public override async Task<StrategyPlansData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.StrategyAsync(ct);
        return new() { PlanRows = d.PlanRows, NoLinkedStrategy = d.NoLinkedStrategy };
    }
}

// ── Risks: "active" = every status but Closed (RiskRules) ────────────────────

public sealed class RisksByRatingProvider : WidgetDataProvider<RisksByRatingData>
{
    public override string Key => "risks.by-rating";

    public override async Task<RisksByRatingData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var risks = await c.Sources.ActiveRisksAsync(ct);
        return new RisksByRatingData
        {
            Total = risks.Count,
            ByRating = RiskRules.RatingOrder
                .Select(r => new ChartSliceDto
                {
                    Key = ((int)r).ToString(),
                    Label = r.GetDescription(),
                    Count = risks.Count(x => x.Rating == (int)r),
                })
                .ToList(),
            Risks = risks,
        };
    }
}

/// <summary>Every active risk, highest score first; <c>topN</c> rows show before "View all".</summary>
public sealed class RisksTopOpenProvider : WidgetDataProvider<TopRisksData>
{
    public override string Key => "risks.top-open";

    public override async Task<TopRisksData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var risks = await c.Sources.ActiveRisksAsync(ct);
        return new TopRisksData { Total = risks.Count, Risks = risks };
    }
}
