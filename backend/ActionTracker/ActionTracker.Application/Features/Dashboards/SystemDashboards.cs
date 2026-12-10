using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards;

/// <summary>
/// One widget of a system dashboard: a catalogue key, its width and — when it is not for
/// everyone who sees the dashboard — the one role it is for.
/// </summary>
public sealed record SystemWidgetDefinition(string Key, int ColSpan, string? OnlyForRole = null);

/// <summary>
/// The dashboard context (WO-2026-12 F-8) a system dashboard is seeded with: the filter-bar controls, the parameter it
/// must be opened with, its paper and its drill targets — each target named by the <b>system key</b> of the dashboard it
/// opens (the seeder resolves it to that dashboard's id; a target may be the dashboard itself). The defaults are the
/// D-3 dashboards' "no context".
/// </summary>
public sealed record SystemDashboardContext(
    bool Departments = false, bool ProjectType = false, bool Rag = false, bool Period = false,
    DashboardParameter Requires = DashboardParameter.None,
    DashboardPaperSize Paper = DashboardPaperSize.A4Landscape,
    string? DepartmentTarget = null, string? ProjectTarget = null, string? TrackerTarget = null, string? RoadmapTarget = null)
{
    /// <summary>The system keys this context's drill targets name.</summary>
    public IEnumerable<string> TargetKeys() =>
        new[] { DepartmentTarget, ProjectTarget, TrackerTarget, RoadmapTarget }.OfType<string>().Distinct();
}

/// <summary>
/// A system dashboard as it is seeded: found by <see cref="SystemKey"/>, widgets in order. Assigned to everyone,
/// or — when <see cref="ForRole"/> is set (WO-2026-12 W-6, AM-5) — to that one role only.
/// </summary>
public sealed record SystemDashboardDefinition(
    string SystemKey, string Name, string Description, IReadOnlyList<SystemWidgetDefinition> Widgets)
{
    /// <summary>The role (by name) the dashboard is assigned to; null = everyone (WO-2026-11 D-3).</summary>
    public string? ForRole { get; init; }

    /// <summary>The dashboard context it is seeded with (WO-2026-12 F-8); the default is none.</summary>
    public SystemDashboardContext Context { get; init; } = new();
}

/// <summary>
/// The four standard dashboards (WO-2026-11 D-3): the pages <c>/dashboard</c>, <c>/dashboard/actions</c>,
/// <c>/dashboard/projects</c> and <c>/dashboard/strategy</c> as dashboard records — the same widgets in the
/// same order and widths, assigned to everyone, each widget behind its own permission — and, since
/// WO-2026-11 D-5, "Staff performance": the three staff-performance widgets, assigned to everyone; their
/// permission (<c>ManagementDashboard.View</c>) decides who has the tab.
/// <para>
/// WO-2026-12 W-6 (AM-5) adds the five executive dashboards — portfolio overview, department view, project view, office
/// action tracker and portfolio roadmap — assigned to the <b>VP</b> role only, so nobody else's tabs change. They read an
/// office (the workspace chosen, AM-1), need no per-office set-up, lead to one another (each has the same four drill
/// targets: department → the department view, project → the project view, tracker, roadmap) and come after the
/// standard dashboards in tab order, the portfolio overview first. Their names never say "VP".
/// </para>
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

    // WO-2026-12 W-6 — the executive dashboards (AM-5: assigned to the VP role).
    public const string ExecOverview   = "exec-overview";
    public const string ExecDepartment = "exec-department";
    public const string ExecProject    = "exec-project";
    public const string ExecActions    = "exec-actions";
    public const string ExecRoadmap    = "exec-roadmap";

    /// <summary>The four drill targets every executive dashboard has: each kind of click opens the dashboard of that kind.</summary>
    private static SystemDashboardContext Exec(
        bool departments = false, bool projectType = false, bool rag = false, bool period = false,
        DashboardParameter requires = DashboardParameter.None, DashboardPaperSize paper = DashboardPaperSize.A4Landscape) =>
        new(departments, projectType, rag, period, requires, paper,
            DepartmentTarget: ExecDepartment, ProjectTarget: ExecProject, TrackerTarget: ExecActions, RoadmapTarget: ExecRoadmap);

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

        // ── WO-2026-12 W-6: the executive dashboards (mockup slides 2–6), for the VP role (AM-5) ──
        new(ExecOverview, "Portfolio overview",
            "The office's projects by department: figures, department health, projects needing attention, office actions, project types and the gates ahead",
        [
            new("portfolio.stats", 3),
            new("portfolio.department-health", 3),
            new("portfolio.attention", 2), new("office.actions-by-department", 1),
            new("portfolio.type-split", 1), new("portfolio.upcoming-gates", 2),
        ]) { ForRole = AppRoles.VP, Context = Exec(departments: true, projectType: true, rag: true, period: true) },
        new(ExecDepartment, "Department view",
            "One department of the office: its figures, its projects, baseline against forecast and its most urgent office actions",
        [
            new("portfolio.stats", 3),
            new("portfolio.project-table", 3),
            new("portfolio.baseline-vs-forecast", 2), new("office.actions-list", 1),
        ]) { ForRole = AppRoles.VP, Context = Exec(departments: true, projectType: true, rag: true, period: true, requires: DashboardParameter.Department) },
        new(ExecProject, "Project view",
            "One project of the office: header, figures, milestones, progress history, decisions, risks and issues, and its latest status",
        [
            new("project.header", 3),
            new("project.stats", 3),
            new("project.milestones", 2), new("project.progress-history", 1),
            new("project.decisions", 1), new("project.risks-issues", 1), new("project.latest-status", 1),
        ]) { ForRole = AppRoles.VP, Context = Exec(requires: DashboardParameter.Project) },
        new(ExecActions, "Office action tracker",
            "The action items the office created: figures against their targets, the tracker, owners, sources and closures per week",
        [
            new("office.actions-stats", 3),
            new("office.actions-tracker", 3),
            new("office.actions-by-owner", 1), new("office.actions-by-source", 1), new("office.actions-closed-per-week", 1),
        ]) { ForRole = AppRoles.VP, Context = Exec(departments: true) },
        new(ExecRoadmap, "Portfolio roadmap",
            "The office's projects on a timeline with gates, dependencies and planning periods, the milestone load by month and the watch-list",
        [
            new("roadmap.gantt", 3),
            new("roadmap.load-by-month", 2), new("roadmap.watch-list", 1),
        ]) { ForRole = AppRoles.VP, Context = Exec(departments: true, rag: true, paper: DashboardPaperSize.A3Landscape) },
    ];
}
