using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Dashboard.DTOs;
using ActionTracker.Application.Helpers;

namespace ActionTracker.Application.Features.Dashboards.Widgets.Providers;

// Task widgets (WO-2026-11 D-2). The action-items source is the data of
// GET /api/dashboard/action-items; with the Actions page's 8-week trend every one of
// these shares one computation.

internal static class ActionSource
{
    /// <summary>The Actions page's trend length — the source every action widget but the trend shares.</summary>
    public const int PageTrendWeeks = 8;

    public static Task<ActionItemsDashboardDto> Of(WidgetDataContext c, CancellationToken ct) =>
        c.Sources.ActionItemsAsync(PageTrendWeeks, ct);
}

public sealed class ActionsStatsProvider : WidgetDataProvider<ActionsStatsData>
{
    public override string Key => "actions.stats";

    public override async Task<ActionsStatsData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await ActionSource.Of(c, ct);
        return new ActionsStatsData
        {
            Total = d.Total, Open = d.Open, Completed = d.Completed, Overdue = d.Overdue, Escalated = d.Escalated,
            CompletionRate = d.CompletionRate, OnTimeRate = d.OnTimeRate,
        };
    }
}

public sealed class ActionsSummaryProvider : WidgetDataProvider<ActionsSummaryData>
{
    public override string Key => "actions.summary";

    public override async Task<ActionsSummaryData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await ActionSource.Of(c, ct);
        return new ActionsSummaryData
        {
            Total = d.Total, CompletionRate = d.CompletionRate, OnTimeRate = d.OnTimeRate,
            Escalated = d.Escalated, Overdue = d.Overdue,
        };
    }
}

public sealed class ActionsStatusProvider : WidgetDataProvider<ActionsStatusData>
{
    public override string Key => "actions.status";

    public override async Task<ActionsStatusData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await ActionSource.Of(c, ct);
        return new ActionsStatusData { Total = d.Total, ByStatus = d.ByStatus };
    }
}

/// <summary>The trend's length is the widget's <c>weeks</c> setting (8 on the Actions page).</summary>
public sealed class ActionsCreatedVsCompletedProvider : WidgetDataProvider<ActionsTrendData>
{
    public override string Key => "actions.created-vs-completed";

    public override async Task<ActionsTrendData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.ActionItemsAsync(c.Settings.Int("weeks"), ct);
        return new ActionsTrendData { Trend = d.Trend };
    }
}

public sealed class ActionsByPriorityProvider : WidgetDataProvider<ActionsByPriorityData>
{
    public override string Key => "actions.by-priority";

    public override async Task<ActionsByPriorityData> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        new() { ByPriority = (await ActionSource.Of(c, ct)).ByPriority };
}

public sealed class ActionsByDueProvider : WidgetDataProvider<ActionsByDueData>
{
    public override string Key => "actions.by-due";

    public override async Task<ActionsByDueData> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        new() { ByDue = (await ActionSource.Of(c, ct)).ByDue };
}

public sealed class ActionsByAgeProvider : WidgetDataProvider<ActionsByAgeData>
{
    public override string Key => "actions.by-age";

    public override async Task<ActionsByAgeData> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        new() { ByAge = (await ActionSource.Of(c, ct)).ByAge };
}

/// <summary>Up to 12 workspaces, as today; <c>topN</c> is how many show before "Show all".</summary>
public sealed class ActionsByWorkspaceProvider : WidgetDataProvider<ActionsByWorkspaceData>
{
    public override string Key => "actions.by-workspace";

    public override async Task<ActionsByWorkspaceData> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        new() { ByWorkspace = (await ActionSource.Of(c, ct)).ByWorkspace };
}

/// <summary>The data of GET /api/dashboard/my-actions.</summary>
public sealed class ActionsMyActionsProvider : WidgetDataProvider<MyActionsDashboardDto>
{
    public override string Key => "actions.my-actions";

    public override Task<MyActionsDashboardDto> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        c.Sources.MyActionsAsync(ct);
}

/// <summary>The newest <c>topN</c> action items, as the Overview's Recent Items asks them.</summary>
public sealed class ActionsRecentProvider : WidgetDataProvider<PagedResult<ActionItemResponseDto>>
{
    public override string Key => "actions.recent";

    public override Task<PagedResult<ActionItemResponseDto>> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        c.Sources.RecentAsync(c.Settings.Int("topN"), ct);
}

public sealed class ActionsByTagProvider : WidgetDataProvider<ActionsByTagData>
{
    public override string Key => "actions.by-tag";

    public override async Task<ActionsByTagData> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        new() { Tags = await c.Sources.ActionsByTagAsync(ct) };
}

// ── Staff (the two that existed before D-5; the D-5 ones are in StaffWidgetProviders) ──

/// <summary>The Overview's Team Activity: the <c>team</c> rows of the action-items source.</summary>
public sealed class StaffTeamActivityProvider : WidgetDataProvider<TeamData>
{
    public override string Key => "staff.team-activity";

    public override async Task<TeamData> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        new() { Team = (await ActionSource.Of(c, ct)).Team };
}

/// <summary>The Actions page's Team workload: the same rows.</summary>
public sealed class StaffWorkloadProvider : WidgetDataProvider<TeamData>
{
    public override string Key => "staff.workload";

    public override async Task<TeamData> GetAsync(WidgetDataContext c, CancellationToken ct) =>
        new() { Team = (await ActionSource.Of(c, ct)).Team };
}
