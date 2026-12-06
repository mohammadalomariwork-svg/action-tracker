using ActionTracker.Domain.Constants;

namespace ActionTracker.Application.Features.Dashboards;

/// <summary>
/// One widget of a system dashboard: a catalogue key, its width and — when it is not for
/// everyone who sees the dashboard — the one role it is for.
/// </summary>
public sealed record SystemWidgetDefinition(string Key, int ColSpan, string? OnlyForRole = null);

/// <summary>A system dashboard as it is seeded: found by <see cref="SystemKey"/>, widgets in order.</summary>
public sealed record SystemDashboardDefinition(
    string SystemKey, string Name, string Description, IReadOnlyList<SystemWidgetDefinition> Widgets);

/// <summary>
/// The four standard dashboards (WO-2026-11 D-3): the pages <c>/dashboard</c>, <c>/dashboard/actions</c>,
/// <c>/dashboard/projects</c> and <c>/dashboard/strategy</c> as dashboard records — the same widgets in the
/// same order and widths, assigned to everyone, each widget behind its own permission — and, since
/// WO-2026-11 D-5, "Staff performance": the three staff-performance widgets, assigned to everyone; their
/// permission (<c>ManagementDashboard.View</c>) decides who has the tab.
/// <para>
/// Widths: 1 = a third, 3 = the whole row; two 2-wide widgets next to each other share the row half and
/// half, and a row always fills its width (the client's <c>dashboard-rows.util.ts</c> lays them out).
/// </para>
/// <para>
/// <see cref="All"/> is what <c>SystemDashboardSeeder</c> inserts when a dashboard is missing. Changing it
/// changes new databases only: an existing dashboard is never touched.
/// </para>
/// </summary>
public static class SystemDashboards
{
    public const string Overview = "overview";
    public const string Actions  = "actions";
    public const string Projects = "projects";
    public const string Strategy = "strategy";
    public const string Staff    = "staff";      // WO-2026-11 D-5

    /// <summary>In tab order; a dashboard's sort order is its position, from 1.</summary>
    public static IReadOnlyList<SystemDashboardDefinition> All { get; } =
    [
        new(Overview, "Overview", "Your action items, your team's activity and the latest items",
        [
            new("projects.portfolio", 3, OnlyForRole: AppRoles.Admin),
            new("actions.summary", 3),
            new("actions.my-actions", 2), new("staff.team-activity", 2),
            new("actions.recent", 3),
        ]),
        new(Actions, "Action Items", "Performance and progress across every action item you can see",
        [
            new("actions.stats", 3),
            new("actions.status", 2), new("actions.created-vs-completed", 2),
            new("actions.by-priority", 1), new("actions.by-due", 1), new("actions.by-age", 1),
            new("staff.workload", 2), new("actions.by-workspace", 2),
        ]),
        new(Projects, "Projects", "Progress and health of every project you can see",
        [
            new("projects.stats", 3),
            new("projects.health", 1), new("projects.status", 1), new("projects.type-split", 1),
            new("projects.progress-bands", 2), new("projects.health-by-workspace", 2),
            new("projects.attention", 2), new("projects.milestones", 2),
        ]),
        new(Strategy, "Strategy", "KPI achievement, objectives and the strategic projects that deliver them",
        [
            new("strategy.stats", 3),
            new("strategy.kpi-health", 2), new("strategy.objectives-ranked", 2),
            new("strategy.kpis-weakest", 2), new("strategy.projects", 2),
            new("strategy.plans", 3),
        ]),
        new(Staff, "Staff performance", "On-time completion, overdue items and workload per person, over the items you can see",
        [
            new("staff.on-time-ranking", 2), new("staff.overdue-by-person", 2),
            new("staff.scorecard", 3),
        ]),
    ];
}
