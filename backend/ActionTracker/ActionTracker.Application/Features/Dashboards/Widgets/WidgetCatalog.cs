using ActionTracker.Application.Features.Dashboard;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>Palette groups of the dashboard builder (WO-2026-11 Appendix A).</summary>
public enum WidgetCategory
{
    Strategy         = 1,
    Projects         = 2,
    Tasks            = 3,
    StaffPerformance = 4,
    Risks            = 5,

    /// <summary>WO-2026-12 W-1: the executive portfolio widgets (Appendix A "Portfolio").</summary>
    Portfolio        = 6,

    /// <summary>WO-2026-12 W-1: the office-action widgets (Appendix A "Office actions", AM-2 / AM-9).</summary>
    OfficeActions    = 7,

    /// <summary>WO-2026-12 W-3: the project drill-down widgets (Appendix A "Project").</summary>
    Project          = 8,

    /// <summary>WO-2026-12 W-5: the portfolio roadmap widgets (Appendix A "Roadmap").</summary>
    Roadmap          = 9,
}

/// <summary>
/// Kinds of widget setting. D-1 needs whole numbers only; WO-2026-12 F-6 adds a switch, one choice of a
/// fixed list and several choices of a fixed list (in the order chosen).
/// </summary>
public enum WidgetSettingType
{
    Integer     = 1,
    Boolean     = 2,
    Choice      = 3,
    MultiChoice = 4,
}

/// <summary>
/// How a widget's figures relate to the workspace the viewer chooses on a dashboard (WO-2026-15 DB-1). The dashboard
/// page says so on every widget that does not follow it fully.
/// </summary>
public enum WidgetWorkspaceFilter
{
    /// <summary>Every figure follows the chosen workspace.</summary>
    Follows = 1,

    /// <summary>Only its project figures follow it; plans, objectives and KPIs keep their org-unit scope (WO-2026-11 D-2, decision 3a).</summary>
    Partly = 2,

    /// <summary>Not filtered by workspace: plans, objectives and KPIs only.</summary>
    None = 3,

    /// <summary>
    /// WO-2026-12 W-1: the chosen workspace is the <b>office</b> — the figures cover it, the workspaces under its org unit
    /// and the projects that unit owns (AM-1), not that one workspace alone. The portfolio widgets.
    /// </summary>
    Office = 4,
}

/// <summary>One option of a <see cref="WidgetSettingType.Choice"/> or <see cref="WidgetSettingType.MultiChoice"/> setting.</summary>
public sealed record WidgetSettingOption(string Value, string Label);

/// <summary>
/// One setting a widget accepts in its <c>ConfigJson</c>: name, label, type, range and default.
/// <see cref="Min"/> / <see cref="Max"/> / <see cref="Default"/> are the whole-number range and default of an
/// <see cref="WidgetSettingType.Integer"/> setting (0 for the other types). The other types keep their options
/// and default in <see cref="Options"/> and <see cref="DefaultBoolean"/> / <see cref="DefaultChoice"/> /
/// <see cref="DefaultChoices"/> — build them with <see cref="Switch"/>, <see cref="OneOf"/>, <see cref="SomeOf"/>.
/// </summary>
public sealed record WidgetSettingDefinition(
    string Name, string Label, WidgetSettingType Type, int Min, int Max, int Default)
{
    public IReadOnlyList<WidgetSettingOption> Options { get; init; } = Array.Empty<WidgetSettingOption>();
    public bool DefaultBoolean { get; init; }
    public string? DefaultChoice { get; init; }
    public IReadOnlyList<string> DefaultChoices { get; init; } = Array.Empty<string>();

    /// <summary>A switch (WO-2026-12 F-6): <c>true</c> / <c>false</c>.</summary>
    public static WidgetSettingDefinition Switch(string name, string label, bool defaultValue) =>
        new(name, label, WidgetSettingType.Boolean, 0, 0, 0) { DefaultBoolean = defaultValue };

    /// <summary>One value of a fixed list (WO-2026-12 F-6). The default must be one of the options.</summary>
    public static WidgetSettingDefinition OneOf(
        string name, string label, IReadOnlyList<WidgetSettingOption> options, string defaultValue)
    {
        CheckOptions(name, options);
        if (options.All(o => o.Value != defaultValue))
            throw new ArgumentException($"The default of \"{name}\" must be one of its options.");
        return new(name, label, WidgetSettingType.Choice, 0, 0, 0) { Options = options, DefaultChoice = defaultValue };
    }

    /// <summary>
    /// Several values of a fixed list, in the order chosen (WO-2026-12 F-6): at least one, each once. The
    /// default must follow the same rule.
    /// </summary>
    public static WidgetSettingDefinition SomeOf(
        string name, string label, IReadOnlyList<WidgetSettingOption> options, IReadOnlyList<string> defaultValues)
    {
        CheckOptions(name, options);
        if (defaultValues.Count == 0 || defaultValues.Distinct(StringComparer.Ordinal).Count() != defaultValues.Count
            || defaultValues.Any(v => options.All(o => o.Value != v)))
            throw new ArgumentException($"The default of \"{name}\" must be at least one of its options, each once.");
        return new(name, label, WidgetSettingType.MultiChoice, 0, 0, 0) { Options = options, DefaultChoices = defaultValues };
    }

    private static void CheckOptions(string name, IReadOnlyList<WidgetSettingOption> options)
    {
        if (options.Count == 0 || options.Select(o => o.Value).Distinct(StringComparer.Ordinal).Count() != options.Count)
            throw new ArgumentException($"\"{name}\" needs at least one option, each value once.");
    }
}

/// <summary>
/// One catalogue entry. <see cref="RequiredPermission"/> ("Area.Action") is held on
/// top of <c>Dashboard.View</c>, which every viewer route needs; a widget is shown
/// only to users who hold it. Data providers arrive with WO-2026-11 D-2.
/// </summary>
public sealed record WidgetDefinition(
    string Key,
    WidgetCategory Category,
    string Title,
    string Description,
    string RequiredPermission,
    int DefaultColSpan,
    IReadOnlyList<WidgetSettingDefinition> Settings)
{
    /// <summary>The widget measures a year the viewer picks (WO-2026-11 D-3): the strategy widgets.</summary>
    public bool TakesYear => Category == WidgetCategory.Strategy;

    /// <summary>
    /// How its figures relate to the workspace the viewer picks (WO-2026-15 DB-1). Every widget follows it but the
    /// strategy widgets, whose plans, objectives and KPIs keep their org-unit scope (WO-2026-11 D-2, decision 3a):
    /// <c>strategy.projects</c> follows it, <c>strategy.stats</c> and <c>strategy.objectives-ranked</c> follow it in
    /// their project figures only, the others not at all. Set per key in <see cref="WidgetCatalog.All"/>.
    /// </summary>
    public WidgetWorkspaceFilter WorkspaceFilter { get; init; } = WidgetWorkspaceFilter.Follows;

    /// <summary>
    /// A reason to offer the workspace selector (WO-2026-11 D-3): its main figures follow a chosen workspace. Not the
    /// strategy widgets — not even <c>strategy.projects</c>, which follows a workspace chosen for the other widgets:
    /// their plans, objectives and KPIs keep the org-unit scope, so a selector on a strategy-only dashboard would change
    /// almost nothing (WO-2026-15 DB-1 keeps that until DB-2 makes the strategy widgets follow the workspace).
    /// </summary>
    public bool OffersWorkspaceChoice => Category != WidgetCategory.Strategy;
}

/// <summary>
/// The permission names the catalogue uses — the same strings as
/// <c>PermissionPolicies</c> in Infrastructure (a test keeps them equal).
/// </summary>
public static class WidgetPermissions
{
    public const string DashboardView           = "Dashboard.View";
    public const string StrategicPlansView      = "StrategicPlans.View";
    public const string ProjectsView            = "Projects.View";
    public const string ManagementDashboardView = "ManagementDashboard.View";
    public const string WorkspacesView          = "Workspaces.View";
}

/// <summary>
/// The widget catalogue: the only keys a dashboard may reference, each with its
/// category, required permission, default width and settings schema — the keys of
/// WO-2026-11 Appendix A (D-1) plus <c>actions.summary</c>, <c>projects.portfolio</c> and
/// <c>projects.behind-baseline</c> (D-2). Each key's data comes from its provider in
/// <c>Widgets/Providers</c> (D-2; the three new staff widgets since D-5).
/// <list type="bullet">
/// <item>Strategy widgets need <c>StrategicPlans.View</c> — the policy of <c>/api/dashboard/strategy</c>.</item>
/// <item>Project, task and the two existing staff widgets need <c>Dashboard.View</c> — the policy of today's endpoints.</item>
/// <item><c>projects.portfolio</c> needs <c>Workspaces.View</c> — the policy of <c>/api/workspaces/summary</c>.</item>
/// <item>The three new staff-performance widgets need <c>ManagementDashboard.View</c> (WO-2026-11 D-5).</item>
/// <item>Risk widgets need <c>Projects.View</c> — what the risk endpoints check.</item>
/// </list>
/// For ranked lists and tables <c>topN</c> is the number of rows shown before "Show all" /
/// "View all" (the data keeps today's caps); for <c>actions.recent</c> it is the number of
/// items loaded; <c>weeks</c> is the length of the created-vs-completed trend; <c>periodDays</c> is the
/// staff measures' period (WO-2026-11 D-5).
/// </summary>
public static class WidgetCatalog
{
    public const int MinColSpan = 1;
    public const int MaxColSpan = 3;

    /// <summary>"Rows shown" — the length of a ranked list or table.</summary>
    public static WidgetSettingDefinition TopN(int defaultValue) =>
        new("topN", "Rows shown", WidgetSettingType.Integer, 1, 50, defaultValue);

    /// <summary>"Weeks" — the length of a weekly trend.</summary>
    public static readonly WidgetSettingDefinition Weeks =
        new("weeks", "Weeks", WidgetSettingType.Integer, 4, 26, 8);

    /// <summary>"Period (days)" — the staff measures' period: the last N days ending today (WO-2026-11 D-5).</summary>
    public static readonly WidgetSettingDefinition PeriodDays =
        new("periodDays", "Period (days)", WidgetSettingType.Integer, 7, 730, 90);

    // ── WO-2026-12 W-1 settings ──────────────────────────────────────────────

    private static WidgetSettingOption O(string value, string label) => new(value, label);

    /// <summary><c>portfolio.stats</c>: the tiles and their order (Appendix A).</summary>
    public static readonly WidgetSettingDefinition StatsTiles = WidgetSettingDefinition.SomeOf("tiles", "Tiles",
        [
            O(PortfolioWidgetRules.TileActive, "Active projects"),
            O(PortfolioWidgetRules.TileHealth, "Portfolio health"),
            O(PortfolioWidgetRules.TileMilestonesOnTime, "Milestones on time"),
            O(PortfolioWidgetRules.TileBehind, "Behind schedule"),
            O(PortfolioWidgetRules.TileDoneVsPlan, "Actions done vs plan"),
            O(PortfolioWidgetRules.TileMilestonesNext30, "Milestones next 30 days"),
            O(PortfolioWidgetRules.TileOfficeActions, "Office actions open"),
            O(PortfolioWidgetRules.TileDecisions, "Decisions pending"),
            O(PortfolioWidgetRules.TileHighRisks, "Active high risks"),
        ],
        [
            PortfolioWidgetRules.TileActive, PortfolioWidgetRules.TileHealth, PortfolioWidgetRules.TileMilestonesOnTime,
            PortfolioWidgetRules.TileBehind, PortfolioWidgetRules.TileOfficeActions, PortfolioWidgetRules.TileDecisions,
        ]);

    /// <summary>The columns of <c>portfolio.department-health</c>, in the order chosen (the department and head always show).</summary>
    public static readonly IReadOnlyList<WidgetSettingOption> DepartmentColumns =
    [
        O("type", "Strategic / operational"),
        O("rag", "RAG mix"),
        O("doneVsPlan", "Actions done / plan"),
        O("milestonesNext30", "Milestones next 30 days"),
        O("milestonesOverdue", "Overdue milestones"),
        O("officeOpen", "Office actions open"),
        O("officeOverdue", "Office actions overdue"),
        O("trend", "Trend"),
    ];

    public static readonly WidgetSettingDefinition DepartmentHealthColumns = WidgetSettingDefinition.SomeOf(
        "columns", "Columns", DepartmentColumns, DepartmentColumns.Select(c => c.Value).ToList());

    public static readonly WidgetSettingDefinition ShowOther = WidgetSettingDefinition.Switch("showOther", "Show \"Other\"", true);
    public static readonly WidgetSettingDefinition IncludeAmber = WidgetSettingDefinition.Switch("includeAmber", "Include amber", true);
    public static readonly WidgetSettingDefinition ShowAgeing = WidgetSettingDefinition.Switch("showAgeing", "Show ageing", true);

    public const string GroupByType = "type";
    public const string GroupByClassification = "classification";

    public static readonly WidgetSettingDefinition TypeSplitGroupBy = WidgetSettingDefinition.OneOf("groupBy", "Group by",
        [O(GroupByType, "Project type"), O(GroupByClassification, "Internal classification")], GroupByType);

    /// <summary>"Days ahead" of <c>portfolio.upcoming-gates</c> (7–90, default 30).</summary>
    public static readonly WidgetSettingDefinition GatesDaysAhead = new("daysAhead", "Days ahead", WidgetSettingType.Integer,
        PortfolioWidgetRules.GatesDaysMin, PortfolioWidgetRules.GatesDaysMax, PortfolioWidgetRules.GatesDaysDefault);

    public static readonly WidgetSettingDefinition AllMilestones = WidgetSettingDefinition.Switch("allMilestones", "All milestones", false);

    // ── WO-2026-12 W-2 settings ──────────────────────────────────────────────

    /// <summary>The columns of <c>portfolio.project-table</c>, in the order chosen (the project's name and code always show).</summary>
    public static readonly IReadOnlyList<WidgetSettingOption> ProjectTableColumnOptions =
    [
        O("department", "Department"),
        O("type", "Type"),
        O("status", "Status"),
        O("rag", "RAG"),
        O("pm", "Project manager"),
        O("doneVsPlan", "Actions done / plan"),
        O("completion", "Completion"),
        O("nextMilestone", "Next milestone"),
        O("due", "Planned end"),
        O("variance", "Variance (WD)"),
        O("openActions", "Open actions"),
        O("lastUpdate", "Last update"),
    ];

    public static readonly WidgetSettingDefinition ProjectTableColumns = WidgetSettingDefinition.SomeOf("columns", "Columns",
        ProjectTableColumnOptions,
        ["type", "rag", "pm", "doneVsPlan", "nextMilestone", "due", "variance", "openActions", "lastUpdate"]);

    public static readonly WidgetSettingDefinition ProjectTableSort = WidgetSettingDefinition.OneOf("sortBy", "Default sort",
        [
            O(DepartmentViewRules.SortRag, "RAG, worst first"),
            O(DepartmentViewRules.SortVariance, "Most behind baseline first"),
            O(DepartmentViewRules.SortPlannedEnd, "Planned end, soonest first"),
            O(DepartmentViewRules.SortLastUpdate, "Longest without an update first"),
            O(DepartmentViewRules.SortCode, "Code"),
            O(DepartmentViewRules.SortName, "Name"),
        ],
        DepartmentViewRules.SortRag);

    public static readonly WidgetSettingDefinition IncludeNotStarted =
        WidgetSettingDefinition.Switch("includeDraft", "Include Draft and Pending Approval", false);

    public static readonly WidgetSettingDefinition RowsPerPage = new("pageSize", "Rows per page", WidgetSettingType.Integer,
        DepartmentViewRules.PageSizeMin, DepartmentViewRules.PageSizeMax, DepartmentViewRules.PageSizeDefault);

    public static readonly WidgetSettingDefinition MonthsBack = new("monthsBack", "Months back", WidgetSettingType.Integer,
        DepartmentViewRules.MonthsBackMin, DepartmentViewRules.MonthsBackMax, DepartmentViewRules.MonthsBackDefault);

    public static readonly WidgetSettingDefinition MonthsAhead = new("monthsAhead", "Months ahead", WidgetSettingType.Integer,
        DepartmentViewRules.MonthsAheadMin, DepartmentViewRules.MonthsAheadMax, DepartmentViewRules.MonthsAheadDefault);

    // ── WO-2026-12 W-3 settings ──────────────────────────────────────────────

    /// <summary><c>project.header</c>: the buttons shown (each still only where the server's flag allows it).</summary>
    public static readonly WidgetSettingDefinition HeaderButtons = WidgetSettingDefinition.SomeOf("buttons", "Buttons",
        [
            O(ProjectWidgetRules.ButtonOpen, "Open full project plan"),
            O(ProjectWidgetRules.ButtonRequest, "Request status update"),
            O(ProjectWidgetRules.ButtonAssign, "Assign action"),
        ],
        [ProjectWidgetRules.ButtonOpen, ProjectWidgetRules.ButtonRequest, ProjectWidgetRules.ButtonAssign]);

    /// <summary><c>project.stats</c>: the tiles and their order.</summary>
    public static readonly WidgetSettingDefinition ProjectStatsTiles = WidgetSettingDefinition.SomeOf("tiles", "Tiles",
        [
            O(ProjectWidgetRules.TileDoneVsPlan, "Actions done vs plan"),
            O(ProjectWidgetRules.TileCompletion, "Completion"),
            O(ProjectWidgetRules.TileLastUpdate, "Last status update"),
            O(ProjectWidgetRules.TileForecast, "Forecast finish"),
            O(ProjectWidgetRules.TileMilestones, "Milestones"),
            O(ProjectWidgetRules.TileActions, "Open actions"),
            O(ProjectWidgetRules.TileRisks, "Risks and issues"),
        ],
        [
            ProjectWidgetRules.TileDoneVsPlan, ProjectWidgetRules.TileCompletion, ProjectWidgetRules.TileLastUpdate,
            ProjectWidgetRules.TileForecast, ProjectWidgetRules.TileMilestones, ProjectWidgetRules.TileActions,
            ProjectWidgetRules.TileRisks,
        ]);

    public static readonly WidgetSettingDefinition KeyMilestonesOnly =
        WidgetSettingDefinition.Switch("keyOnly", "Gates and key milestones only", false);
    public static readonly WidgetSettingDefinition PhaseColumn = WidgetSettingDefinition.Switch("showPhase", "Phase column", false);
    public static readonly WidgetSettingDefinition OnlyMine = WidgetSettingDefinition.Switch("onlyMine", "Only mine", false);

    /// <summary><c>project.risks-issues</c>: the kinds listed (F-1 <c>RiskKind</c>).</summary>
    public static readonly WidgetSettingDefinition RiskKinds = WidgetSettingDefinition.SomeOf("kinds", "Kinds",
        [O(ProjectWidgetRules.KindRisk, "Risks"), O(ProjectWidgetRules.KindIssue, "Issues")],
        [ProjectWidgetRules.KindRisk, ProjectWidgetRules.KindIssue]);

    /// <summary><c>project.latest-status</c>: the lines of each text shown before "Show more".</summary>
    public static readonly WidgetSettingDefinition StatusLines = new("lines", "Lines before \"Show more\"", WidgetSettingType.Integer,
        ProjectWidgetRules.LinesMin, ProjectWidgetRules.LinesMax, ProjectWidgetRules.LinesDefault);

    // ── WO-2026-12 W-5 settings ──────────────────────────────────────────────

    /// <summary><c>roadmap.gantt</c>: the time axis — months over weeks, quarters over months, years over quarters.</summary>
    public static readonly WidgetSettingDefinition RoadmapZoom = WidgetSettingDefinition.OneOf("zoom", "Zoom",
        [O(RoadmapRules.ZoomMonth, "Month"), O(RoadmapRules.ZoomQuarter, "Quarter"), O(RoadmapRules.ZoomYear, "Year")],
        RoadmapRules.ZoomQuarter);

    public static readonly WidgetSettingDefinition RoadmapGroupBy = WidgetSettingDefinition.OneOf("groupBy", "Group by",
        [
            O(RoadmapRules.GroupDepartment, "Department"),
            O(RoadmapRules.GroupType, "Project type"),
            O(RoadmapRules.GroupWorkspace, "Workspace"),
            O(RoadmapRules.GroupNone, "No grouping"),
        ],
        RoadmapRules.GroupDepartment);

    public static readonly WidgetSettingDefinition RoadmapShowBaseline = WidgetSettingDefinition.Switch("showBaseline", "Show baseline", true);
    public static readonly WidgetSettingDefinition RoadmapShowGates =
        WidgetSettingDefinition.Switch("showGates", "Show gates and key milestones", true);
    public static readonly WidgetSettingDefinition RoadmapShowDependencies =
        WidgetSettingDefinition.Switch("showDependencies", "Show dependencies", true);
    public static readonly WidgetSettingDefinition RoadmapShowPeriods =
        WidgetSettingDefinition.Switch("showPeriods", "Show planning periods", true);

    /// <summary>The roadmap's range: months before and after the current one.</summary>
    public static readonly WidgetSettingDefinition RoadmapMonthsBack = new("monthsBack", "Months back", WidgetSettingType.Integer,
        RoadmapRules.MonthsBackMin, RoadmapRules.MonthsBackMax, RoadmapRules.MonthsBackDefault);

    public static readonly WidgetSettingDefinition RoadmapMonthsAhead = new("monthsAhead", "Months ahead", WidgetSettingType.Integer,
        RoadmapRules.MonthsAheadMin, RoadmapRules.MonthsAheadMax, RoadmapRules.MonthsAheadDefault);

    /// <summary>The load threshold (per department and month); 0 = the system's <c>Portfolio:MilestoneLoadThreshold</c>.</summary>
    public static readonly WidgetSettingDefinition RoadmapThreshold = new("threshold", "Load threshold (0 = the system's)",
        WidgetSettingType.Integer, RoadmapRules.ThresholdMin, RoadmapRules.ThresholdMax, RoadmapRules.ThresholdDefault);

    /// <summary><c>roadmap.watch-list</c>: the rules on.</summary>
    public static readonly WidgetSettingDefinition RoadmapRulesOn = WidgetSettingDefinition.SomeOf("rules", "Rules",
        [
            O(RoadmapRules.RulePeakMonth, "Peak month"),
            O(RoadmapRules.RuleTightDependency, "Tight dependency"),
            O(RoadmapRules.RuleGateCluster, "Gates in one fortnight"),
            O(RoadmapRules.RuleDepartmentLoad, "Department load in a quarter"),
            O(RoadmapRules.RuleGateInFreeze, "Gate inside a freeze"),
        ],
        [.. RoadmapRules.AllRules]);

    public static readonly WidgetSettingDefinition RoadmapSlackDays = new("slackDays", "Tight below (working days of slack)",
        WidgetSettingType.Integer, RoadmapRules.SlackDaysMin, RoadmapRules.SlackDaysMax, RoadmapRules.SlackDaysDefault);

    public static readonly WidgetSettingDefinition RoadmapMaxProjects = new("maxProjects", "Active projects per department and quarter",
        WidgetSettingType.Integer, RoadmapRules.MaxProjectsMin, RoadmapRules.MaxProjectsMax, RoadmapRules.MaxProjectsDefault);

    public static readonly WidgetSettingDefinition RoadmapMaxFindings = new("maxFindings", "Maximum findings",
        WidgetSettingType.Integer, RoadmapRules.MaxFindingsMin, RoadmapRules.MaxFindingsMax, RoadmapRules.MaxFindingsDefault);

    private static readonly WidgetSettingDefinition[] None = [];

    private static WidgetDefinition W(
        string key, WidgetCategory category, string title, string description, string permission,
        int span, params WidgetSettingDefinition[] settings) =>
        new(key, category, title, description, permission, span, settings.Length == 0 ? None : settings);

    private const WidgetCategory Strategy = WidgetCategory.Strategy;
    private const WidgetCategory Projects = WidgetCategory.Projects;
    private const WidgetCategory Tasks    = WidgetCategory.Tasks;
    private const WidgetCategory Staff    = WidgetCategory.StaffPerformance;
    private const WidgetCategory Risks    = WidgetCategory.Risks;
    private const WidgetCategory Folio    = WidgetCategory.Portfolio;
    private const WidgetCategory Office   = WidgetCategory.OfficeActions;
    private const WidgetCategory Project  = WidgetCategory.Project;
    private const WidgetCategory Roadmap  = WidgetCategory.Roadmap;

    private const string Dash   = WidgetPermissions.DashboardView;
    private const string Plans  = WidgetPermissions.StrategicPlansView;
    private const string Proj   = WidgetPermissions.ProjectsView;
    private const string Mgmt   = WidgetPermissions.ManagementDashboardView;
    private const string Ws     = WidgetPermissions.WorkspacesView;

    private const WidgetWorkspaceFilter ProjectFiguresOnly = WidgetWorkspaceFilter.Partly;
    private const WidgetWorkspaceFilter NotByWorkspace     = WidgetWorkspaceFilter.None;
    private const WidgetWorkspaceFilter AsOffice           = WidgetWorkspaceFilter.Office;

    /// <summary>Every widget, in palette order.</summary>
    public static IReadOnlyList<WidgetDefinition> All { get; } =
    [
        // ── Strategy ─────────────────────────────────────────────────────────
        // DB-1: what a chosen workspace changes — the strategic projects (rows, counts, the objectives' project
        // figures); plans, objectives and KPIs keep their org-unit scope (D-2, decision 3a) until WO-2026-15 DB-2.
        W("strategy.stats",             Strategy, "Strategy at a glance",
          "Plans, objectives, KPIs, average achievement, KPIs reporting, strategic projects and actuals awaiting approval.", Plans, 3)
          with { WorkspaceFilter = ProjectFiguresOnly },
        W("strategy.kpi-health",        Strategy, "KPI health",
          "KPIs by achievement band: on track, at risk, off track, no data.", Plans, 1)
          with { WorkspaceFilter = NotByWorkspace },
        W("strategy.objectives-ranked", Strategy, "Objectives by KPI health",
          "Strategic objectives ranked by the health of their KPIs.", Plans, 1, TopN(6))
          with { WorkspaceFilter = ProjectFiguresOnly },
        W("strategy.kpis-weakest",      Strategy, "Weakest KPIs",
          "KPIs with the lowest achievement first.", Plans, 2, TopN(8))
          with { WorkspaceFilter = NotByWorkspace },
        W("strategy.projects",          Strategy, "Strategic project delivery",
          "Projects linked to strategic objectives, with progress and health.", Plans, 2, TopN(8)),
        W("strategy.plans",             Strategy, "Strategic plans",
          "Plans in scope with their cycle, status and KPI achievement.", Plans, 3)
          with { WorkspaceFilter = NotByWorkspace },

        // ── Projects ─────────────────────────────────────────────────────────
        W("projects.stats",               Projects, "Portfolio at a glance",
          "Total, active, completed, on track, at risk and delayed projects, and average progress.", Dash, 3),
        W("projects.health",              Projects, "Project health",
          "Projects by health: on track, at risk, delayed.", Dash, 1),
        W("projects.status",              Projects, "Projects by status", "Projects by status.", Dash, 1),
        W("projects.type-split",          Projects, "Strategic vs operational",
          "Projects by global classification.", Dash, 1),
        W("projects.progress-bands",      Projects, "Progress of projects under way",
          "Active projects by progress band.", Dash, 1),
        W("projects.health-by-workspace", Projects, "Project health by workspace",
          "Each workspace's projects by health.", Dash, 1, TopN(8)),
        W("projects.attention",           Projects, "Projects needing attention",
          "Delayed and at-risk projects first.", Dash, 2, TopN(8)),
        W("projects.milestones",          Projects, "Late and upcoming milestones",
          "Milestones past their planned date or due soon.", Dash, 2, TopN(8)),
        W("projects.by-classification",   Projects, "Projects by internal classification",
          "Projects by their workspace's internal classification.", Dash, 1),
        // WO-2026-11 D-2: the Overview's portfolio cards (data of GET /api/workspaces/summary).
        W("projects.portfolio",           Projects, "Portfolio",
          "Workspaces and projects in scope: strategic and operational projects, completion and on-time delivery.", Ws, 3),
        // WO-2026-11 D-2: health counts from planned dates; this keeps a slip against the baseline visible.
        W("projects.behind-baseline",     Projects, "Behind baseline",
          "Active and on-hold projects, and their open milestones, whose planned end is later than the baseline.", Dash, 2, TopN(8)),

        // ── Tasks ────────────────────────────────────────────────────────────
        W("actions.stats",                Tasks, "Action items at a glance",
          "Total, open, completed, overdue and escalated items, completion and on-time rates.", Dash, 3),
        // WO-2026-11 D-2: the Overview's five action cards.
        W("actions.summary",              Tasks, "Action items summary",
          "Total actions, completion rate, on-time delivery, escalations and overdue items.", Dash, 3),
        W("actions.status",               Tasks, "Action items by status", "Action items by status.", Dash, 1),
        W("actions.created-vs-completed", Tasks, "Created vs completed",
          "Items created and completed per week.", Dash, 2, Weeks),
        W("actions.by-priority",          Tasks, "Open items by priority", "Open action items by priority.", Dash, 1),
        W("actions.by-due",               Tasks, "Open items by due date",
          "Open action items by due window: overdue, next 7 days, next 30 days, later.", Dash, 1),
        W("actions.by-age",               Tasks, "Open items by age", "Open action items by age.", Dash, 1),
        W("actions.by-workspace",         Tasks, "Action items by workspace",
          "Each workspace's action items by state.", Dash, 1, TopN(8)),
        W("actions.my-actions",           Tasks, "My actions",
          "The viewer's own assignments by status, priority and due date.", Dash, 2),
        W("actions.recent",               Tasks, "Recent action items",
          "The most recently created action items.", Dash, 2, TopN(5)),
        W("actions.by-tag",               Tasks, "Action items by tag",
          "Action items by custom tag.", Dash, 1, TopN(8)),

        // ── Staff performance (D-5) ──────────────────────────────────────────
        W("staff.team-activity",     Staff, "Team activity",
          "Action items per person, busiest first.", Dash, 1, TopN(10)),
        W("staff.workload",          Staff, "Team workload",
          "Open and overdue action items per person.", Dash, 1, TopN(8)),
        // WO-2026-11 D-5: StaffPerformanceRules, over the items in the widget's scope only.
        W("staff.on-time-ranking",   Staff, "On-time completion by person",
          "People ranked by the share of items completed on time in the period.", Mgmt, 1, TopN(10), PeriodDays),
        W("staff.overdue-by-person", Staff, "Overdue by person",
          "Overdue action items per person, most first.", Mgmt, 1, TopN(10)),
        W("staff.scorecard",         Staff, "Person scorecard",
          "Assigned, completed, completed on time, on-time %, average days late, overdue and open workload per person.", Mgmt, 2, TopN(10), PeriodDays),

        // ── Risks (ProjectRiskService stats) ─────────────────────────────────
        // "Active" = every status but Closed. Not "open": the project page's Risks tab uses
        // "open" for the status Open only (WO-2026-11 D-2, decision 7).
        W("risks.by-rating", Risks, "Active risks", "Active risks (every status but Closed) by rating.", Proj, 1),
        W("risks.top-open",  Risks, "Top active risks",
          "The highest-scored active risks (every status but Closed).", Proj, 2, TopN(8)),

        // ── Portfolio (WO-2026-12 W-1, Appendix A) ──────────────────────────
        // The F-6 portfolio of one office workspace (AM-1): the chosen workspace is the office. "Actions done" is
        // ProjectRules.Progress and every "vs plan" compares it with the planned % (AM-11).
        W("portfolio.stats",             Folio, "Portfolio overview",
          "Tiles over the office's projects with a RAG: active projects, health, milestones on time, behind schedule, actions done vs plan, milestones next 30 days, office actions, decisions, high risks.",
          Proj, 3, StatsTiles) with { WorkspaceFilter = AsOffice },
        W("portfolio.department-health", Folio, "Department health",
          "Per department: strategic and operational projects, RAG mix, actions done vs plan, milestones, office actions and trend.",
          Proj, 3, DepartmentHealthColumns, ShowOther) with { WorkspaceFilter = AsOffice },
        W("portfolio.attention",         Folio, "Red and amber projects",
          "Red and amber projects, worst first, with their issue, ask and working days behind baseline.",
          Proj, 2, TopN(5), IncludeAmber) with { WorkspaceFilter = AsOffice },
        W("portfolio.type-split",        Folio, "Strategic and operational portfolio",
          "Projects by type: RAG mix, actions done vs plan, behind schedule.",
          Proj, 1, TypeSplitGroupBy) with { WorkspaceFilter = AsOffice },
        W("portfolio.upcoming-gates",    Folio, "Gates and key milestones",
          "Gates and key milestones due in the next days, and overdue ones until done, with their forecast.",
          Proj, 2, GatesDaysAhead, AllMilestones, TopN(8)) with { WorkspaceFilter = AsOffice },

        // ── Office actions (WO-2026-12 W-1, AM-2 / AM-9) ────────────────────
        W("office.actions-by-department", Office, "Office actions by department",
          "Open, overdue, due in 7 days and on-time closure of the office's actions per department, with their age.",
          Dash, 1, PeriodDays, ShowAgeing) with { WorkspaceFilter = AsOffice },

        // ── Department view (WO-2026-12 W-2, Appendix A, slide 4) ───────────
        // The same F-6 portfolio as W-1: the chosen workspace is the office, the department tab narrows it (F-8).
        W("portfolio.project-table",        Folio, "Projects",
          "The office's projects with RAG, project manager, actions done against plan, next milestone, variance and last update; sortable by setting, exported to Excel.",
          Proj, 3, ProjectTableColumns, ProjectTableSort, IncludeNotStarted, RowsPerPage) with { WorkspaceFilter = AsOffice },
        W("portfolio.baseline-vs-forecast", Folio, "Baseline vs forecast",
          "Per project over the months: the baseline, the forecast finish (the current planned end) and the part past the baseline, with today.",
          Proj, 2, MonthsBack, MonthsAhead, TopN(10)) with { WorkspaceFilter = AsOffice },
        W("office.actions-list",            Office, "Office actions",
          "The office's most urgent open actions: most days overdue first, with owner, planned end and status.",
          Dash, 1, TopN(5)) with { WorkspaceFilter = AsOffice },

        // ── Project (WO-2026-12 W-3, Appendix A) ────────────────────────────
        // One project of the office's portfolio — the dashboard context's project (F-8); without one they ask for it
        // (project.decisions lists the whole portfolio instead). The row set's figures; "vs plan" = Actions done (AM-11).
        W("project.header",           Project, "Project header",
          "The project's code, name, RAG, objective, baseline end and last status update, with the buttons the viewer may use.",
          Proj, 3, HeaderButtons) with { WorkspaceFilter = AsOffice },
        W("project.stats",            Project, "Project figures",
          "Actions done vs plan, Completion, last status update, forecast finish, milestones, open actions, risks and issues.",
          Proj, 3, ProjectStatsTiles) with { WorkspaceFilter = AsOffice },
        W("project.milestones",       Project, "Project milestones",
          "Each milestone with its baseline, forecast, variance in working days, % done and status; gates marked.",
          Proj, 2, KeyMilestonesOnly, PhaseColumn) with { WorkspaceFilter = AsOffice },
        W("project.progress-history", Project, "Progress history",
          "Actions done week by week, coloured by that week's RAG, against the planned %.",
          Proj, 1, Weeks) with { WorkspaceFilter = AsOffice },
        W("project.decisions",        Project, "Pending decisions",
          "Pending decisions with when they were raised, the impact if late and the needed-by date; old ones marked. Without a project, every project of the office.",
          Proj, 1, OnlyMine, TopN(5)) with { WorkspaceFilter = AsOffice },
        W("project.risks-issues",     Project, "Top risks and issues",
          "The project's highest-scored active risks and issues, with kind, rating, owner and mitigation.",
          Proj, 1, TopN(3), RiskKinds) with { WorkspaceFilter = AsOffice },
        W("project.latest-status",    Project, "Latest status update",
          "Done, Next and Blockers of the last submitted status update, a stale notice and the last request.",
          Proj, 1, StatusLines) with { WorkspaceFilter = AsOffice },

        // ── Office action tracker (WO-2026-12 W-4, Appendix A, slide 6) ────
        // The office actions of W-1's portfolio (IOfficeScopeService, AM-2 / AM-9); every list is the widget's /items
        // through the action-item list with the F-5 filters. Settings: OfficeTrackerWidgetSettings.
        W("office.actions-stats",           Office, "Office action figures",
          "Open, overdue, due this week, on-time closure and average days to close against their targets, and extension requests.",
          Dash, 3, OfficeTrackerWidgetSettings.StatsTiles, OfficeTrackerWidgetSettings.OnTimeTarget,
          OfficeTrackerWidgetSettings.DaysTarget, PeriodDays) with { WorkspaceFilter = AsOffice },
        W("office.actions-tracker",         Office, "Office action tracker",
          "Every office action with filters by status, source, priority and owner, as a table, a read-only board or by owner; New action and Export to Excel.",
          Dash, 3, OfficeTrackerWidgetSettings.DefaultView, OfficeTrackerWidgetSettings.TrackerColumns,
          OfficeTrackerWidgetSettings.TrackerPageSize, OfficeTrackerWidgetSettings.ShowNewAction,
          OfficeTrackerWidgetSettings.ShowExport) with { WorkspaceFilter = AsOffice },
        W("office.actions-by-owner",        Office, "Office actions by owner",
          "The owners with the most open office actions: department, open, overdue and a load bar.",
          Dash, 1, TopN(6)) with { WorkspaceFilter = AsOffice },
        W("office.actions-by-source",       Office, "Office actions by source",
          "Office actions by where they came from: meeting, e-mail, manual, project milestone.",
          Dash, 1, OfficeTrackerWidgetSettings.SourceCount, PeriodDays) with { WorkspaceFilter = AsOffice },
        W(OfficeTrackerWidgetSettings.ClosedPerWeekKey, Office, "Office actions closed per week",
          "Office actions closed each week, on time and late; closures before actual dates were reliable are named, not judged.",
          Dash, 1, OfficeTrackerWidgetSettings.ClosedWeeks) with { WorkspaceFilter = AsOffice },

        // WO-2026-12 W-5 — the portfolio roadmap (Appendix A "Roadmap", slide 3); on the "Portfolio roadmap" system dashboard (W-6).
        W("roadmap.gantt",          Roadmap, "Portfolio roadmap",
          "Projects by department on a timeline: bars filled to Actions done and coloured by RAG, baseline, gates, dependencies, planning periods and today.",
          Proj, 3, RoadmapZoom, RoadmapGroupBy, RoadmapShowBaseline, RoadmapShowGates, RoadmapShowDependencies,
          RoadmapShowPeriods, RoadmapMonthsBack, RoadmapMonthsAhead) with { WorkspaceFilter = AsOffice },
        W("roadmap.load-by-month",  Roadmap, "Milestone load by month",
          "Gates and key milestones planned per department and month for six months, with totals; peaks over the threshold marked.",
          Proj, 2, RoadmapThreshold, AllMilestones) with { WorkspaceFilter = AsOffice },
        W("roadmap.watch-list",     Roadmap, "Roadmap watch-list",
          "Findings of fixed rules: peak months, tight dependencies, gates bunched in a fortnight, department load, gates in a freeze.",
          Proj, 1, RoadmapRulesOn, RoadmapSlackDays, RoadmapMaxProjects, RoadmapThreshold, RoadmapMaxFindings)
          with { WorkspaceFilter = AsOffice },
    ];

    private static readonly Dictionary<string, WidgetDefinition> ByKey =
        All.ToDictionary(w => w.Key, StringComparer.Ordinal);

    /// <summary>The entry for <paramref name="key"/> (exact, case-sensitive), or null when the catalogue has none.</summary>
    public static WidgetDefinition? Find(string? key) =>
        key is not null && ByKey.TryGetValue(key, out var widget) ? widget : null;
}
