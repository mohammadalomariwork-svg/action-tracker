using System.Reflection;
using System.Text.Json;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Infrastructure.Authorization;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-1 / D-2 — the widget catalogue holds exactly the keys of Appendix A plus the
/// three D-2 keys (actions.summary, projects.portfolio, projects.behind-baseline) with the
/// agreed required permissions, and widget settings are validated against each key's
/// schema (topN and weeks — decision 6; periodDays since WO-2026-11 D-5).
/// </summary>
public class WidgetCatalogTests
{
    private static readonly string[] AppendixA =
    [
        "strategy.stats", "strategy.kpi-health", "strategy.objectives-ranked", "strategy.kpis-weakest", "strategy.projects", "strategy.plans",
        "projects.stats", "projects.health", "projects.status", "projects.type-split", "projects.progress-bands",
        "projects.health-by-workspace", "projects.attention", "projects.milestones", "projects.by-classification",
        "actions.stats", "actions.status", "actions.created-vs-completed", "actions.by-priority", "actions.by-due", "actions.by-age",
        "actions.by-workspace", "actions.my-actions", "actions.recent", "actions.by-tag",
        "staff.team-activity", "staff.workload", "staff.on-time-ranking", "staff.overdue-by-person", "staff.scorecard",
        "risks.by-rating", "risks.top-open",
    ];

    /// <summary>Added by WO-2026-11 D-2 (decisions 1 and 2, and the baseline widget).</summary>
    private static readonly string[] AddedByD2 = ["actions.summary", "projects.portfolio", "projects.behind-baseline"];

    /// <summary>Added by WO-2026-12 W-1 (portfolio overview).</summary>
    private static readonly string[] AddedByW1 =
    [
        "portfolio.stats", "portfolio.department-health", "portfolio.attention", "portfolio.type-split",
        "portfolio.upcoming-gates", "office.actions-by-department",
    ];

    // WO-2026-12 W-2: the department view.
    private static readonly string[] AddedByW2 =
    [
        "portfolio.project-table", "portfolio.baseline-vs-forecast", "office.actions-list",
    ];

    /// <summary>Added by WO-2026-12 W-3 (project drill-down).</summary>
    private static readonly string[] AddedByW3 =
    [
        "project.header", "project.stats", "project.milestones", "project.progress-history", "project.decisions",
        "project.risks-issues", "project.latest-status",
    ];

    /// <summary>Added by WO-2026-12 W-4 (office action tracker).</summary>
    private static readonly string[] AddedByW4 =
    [
        "office.actions-stats", "office.actions-tracker", "office.actions-by-owner", "office.actions-by-source",
        "office.actions-closed-per-week",
    ];

    /// <summary>Added by WO-2026-12 W-5 (portfolio roadmap).</summary>
    private static readonly string[] AddedByW5 = ["roadmap.gantt", "roadmap.load-by-month", "roadmap.watch-list"];

    [Fact]
    public void The_catalogue_holds_exactly_the_keys_of_Appendix_A_D2_and_W1_once_each()
    {
        WidgetCatalog.All.Select(w => w.Key).Should().BeEquivalentTo(AppendixA.Concat(AddedByD2).Concat(AddedByW1).Concat(AddedByW2).Concat(AddedByW3).Concat(AddedByW4).Concat(AddedByW5));
        WidgetCatalog.All.Select(w => w.Key).Should().OnlyHaveUniqueItems();
        WidgetCatalog.Find("actions.status").Should().NotBeNull();
        WidgetCatalog.Find("Actions.Status").Should().BeNull("keys are exact");
        WidgetCatalog.Find("actions.unknown").Should().BeNull();
    }

    [Theory]
    [InlineData("strategy.", WidgetCategory.Strategy, PermissionPolicies.StrategicPlansView)]
    [InlineData("projects.", WidgetCategory.Projects, PermissionPolicies.DashboardView)]
    [InlineData("actions.", WidgetCategory.Tasks, PermissionPolicies.DashboardView)]
    [InlineData("risks.", WidgetCategory.Risks, PermissionPolicies.ProjectsView)]
    [InlineData("portfolio.", WidgetCategory.Portfolio, PermissionPolicies.ProjectsView)]
    [InlineData("office.", WidgetCategory.OfficeActions, PermissionPolicies.DashboardView)]
    [InlineData("project.", WidgetCategory.Project, PermissionPolicies.ProjectsView)]
    public void Each_category_requires_the_permission_of_the_data_it_shows(string prefix, WidgetCategory category, string permission)
    {
        var widgets = WidgetCatalog.All
            .Where(w => w.Key.StartsWith(prefix, StringComparison.Ordinal) && w.Key != "projects.portfolio")
            .ToList();
        widgets.Should().NotBeEmpty();
        widgets.Should().OnlyContain(w => w.Category == category && w.RequiredPermission == permission);
    }

    [Fact]
    public void The_portfolio_widget_needs_what_its_endpoint_needs_and_risk_widgets_say_active()
    {
        WidgetCatalog.Find("projects.portfolio")!.RequiredPermission.Should().Be(PermissionPolicies.WorkspacesView);
        WidgetCatalog.Find("projects.portfolio")!.Category.Should().Be(WidgetCategory.Projects);
        WidgetCatalog.Find("risks.by-rating")!.Title.Should().Be("Active risks");
        WidgetCatalog.Find("risks.top-open")!.Title.Should().Be("Top active risks");
        WidgetCatalog.All.Where(w => w.Key.StartsWith("risks.")).Should().OnlyContain(w => !w.Title.Contains("open", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Existing_staff_widgets_need_Dashboard_View_and_the_new_ones_ManagementDashboard_View()
    {
        WidgetCatalog.Find("staff.team-activity")!.RequiredPermission.Should().Be(PermissionPolicies.DashboardView);
        WidgetCatalog.Find("staff.workload")!.RequiredPermission.Should().Be(PermissionPolicies.DashboardView);
        foreach (var key in new[] { "staff.on-time-ranking", "staff.overdue-by-person", "staff.scorecard" })
            WidgetCatalog.Find(key)!.RequiredPermission.Should().Be(PermissionPolicies.ManagementDashboardView);
        WidgetCatalog.All.Where(w => w.Key.StartsWith("staff.")).Should().OnlyContain(w => w.Category == WidgetCategory.StaffPerformance);
    }

    /// <summary>
    /// WO-2026-15 DB-1: how each widget relates to a chosen workspace — what <c>GetStrategyAsync</c> narrows (the
    /// strategic projects: rows, counts, the objectives' project figures) and what it leaves on the org-unit scope.
    /// Only the non-strategy widgets are a reason to offer the selector (WO-2026-11 D-3).
    /// </summary>
    [Fact]
    public void Each_widget_says_how_it_follows_a_chosen_workspace_and_only_non_strategy_widgets_offer_the_choice()
    {
        var expected = new Dictionary<string, WidgetWorkspaceFilter>
        {
            ["strategy.stats"]             = WidgetWorkspaceFilter.Partly,
            ["strategy.kpi-health"]        = WidgetWorkspaceFilter.None,
            ["strategy.objectives-ranked"] = WidgetWorkspaceFilter.Partly,
            ["strategy.kpis-weakest"]      = WidgetWorkspaceFilter.None,
            ["strategy.projects"]          = WidgetWorkspaceFilter.Follows,
            ["strategy.plans"]             = WidgetWorkspaceFilter.None,
            // WO-2026-12 W-1: the chosen workspace is the office (AM-1), not one workspace.
            ["portfolio.stats"]               = WidgetWorkspaceFilter.Office,
            ["portfolio.department-health"]   = WidgetWorkspaceFilter.Office,
            ["portfolio.attention"]           = WidgetWorkspaceFilter.Office,
            ["portfolio.type-split"]          = WidgetWorkspaceFilter.Office,
            ["portfolio.upcoming-gates"]      = WidgetWorkspaceFilter.Office,
            ["office.actions-by-department"]  = WidgetWorkspaceFilter.Office,
            // WO-2026-12 W-2: the department view, on the same office.
            ["portfolio.project-table"]        = WidgetWorkspaceFilter.Office,
            ["portfolio.baseline-vs-forecast"] = WidgetWorkspaceFilter.Office,
            ["office.actions-list"]            = WidgetWorkspaceFilter.Office,
            // WO-2026-12 W-3: the project widgets read the same office's portfolio.
            ["project.header"]                = WidgetWorkspaceFilter.Office,
            ["project.stats"]                 = WidgetWorkspaceFilter.Office,
            ["project.milestones"]            = WidgetWorkspaceFilter.Office,
            ["project.progress-history"]      = WidgetWorkspaceFilter.Office,
            ["project.decisions"]             = WidgetWorkspaceFilter.Office,
            ["project.risks-issues"]          = WidgetWorkspaceFilter.Office,
            ["project.latest-status"]         = WidgetWorkspaceFilter.Office,
            // WO-2026-12 W-4: the office action tracker, on the same office.
            ["office.actions-stats"]           = WidgetWorkspaceFilter.Office,
            ["office.actions-tracker"]         = WidgetWorkspaceFilter.Office,
            ["office.actions-by-owner"]        = WidgetWorkspaceFilter.Office,
            ["office.actions-by-source"]       = WidgetWorkspaceFilter.Office,
            ["office.actions-closed-per-week"] = WidgetWorkspaceFilter.Office,
            // WO-2026-12 W-5: the roadmap reads the same office's portfolio.
            ["roadmap.gantt"]                 = WidgetWorkspaceFilter.Office,
            ["roadmap.load-by-month"]         = WidgetWorkspaceFilter.Office,
            ["roadmap.watch-list"]            = WidgetWorkspaceFilter.Office,
        };
        foreach (var w in WidgetCatalog.All)
        {
            w.WorkspaceFilter.Should().Be(expected.GetValueOrDefault(w.Key, WidgetWorkspaceFilter.Follows), w.Key);
            w.OffersWorkspaceChoice.Should().Be(w.Category != WidgetCategory.Strategy, w.Key);
        }
    }

    [Fact]
    public void Every_required_permission_is_a_registered_policy()
    {
        var policies = typeof(PermissionPolicies).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
        WidgetCatalog.All.Should().OnlyContain(w => policies.Contains(w.RequiredPermission));
        WidgetPermissions.DashboardView.Should().Be(PermissionPolicies.DashboardView);
        WidgetPermissions.StrategicPlansView.Should().Be(PermissionPolicies.StrategicPlansView);
        WidgetPermissions.ProjectsView.Should().Be(PermissionPolicies.ProjectsView);
        WidgetPermissions.ManagementDashboardView.Should().Be(PermissionPolicies.ManagementDashboardView);
    }

    [Fact]
    public void Settings_are_the_agreed_ones_with_defaults_inside_their_range_and_widths_one_to_three()
    {
        WidgetCatalog.All.SelectMany(w => w.Settings).Select(s => s.Name).Distinct().Should().BeSubsetOf(
            ["topN", "weeks", "periodDays",
             // WO-2026-12 W-1 (Appendix A): the first catalogue widgets with switch / choice / multiple-choice settings.
             "tiles", "columns", "showOther", "includeAmber", "groupBy", "daysAhead", "allMilestones", "showAgeing",
             // WO-2026-12 W-2 (Appendix A): the project table's sort, Draft switch and page size; the chart's months.
             "sortBy", "includeDraft", "pageSize", "monthsBack", "monthsAhead",
             // WO-2026-12 W-3 (Appendix A "Project").
             "buttons", "keyOnly", "showPhase", "onlyMine", "kinds", "lines",
             // WO-2026-12 W-4 (Appendix A "Office actions"): targets, the tracker's view and buttons, the source count.
             "onTimeTarget", "daysTarget", "view", "showNew", "showExport", "count",
             // WO-2026-12 W-5 (Appendix A "Roadmap"): zoom, group by, the four switches, the range; threshold; rules.
             "zoom", "showBaseline", "showGates", "showDependencies", "showPeriods", "threshold", "rules", "slackDays",
             "maxProjects", "maxFindings"]);
        // WO-2026-11 D-5: the staff measures' period; W-1: the office actions' on-time closure uses the same measures.
        WidgetCatalog.All.Where(w => w.Settings.Any(s => s.Name == "periodDays")).Select(w => w.Key).Should()
            .Equal("staff.on-time-ranking", "staff.scorecard", "office.actions-by-department",
                "office.actions-stats", "office.actions-by-source");   // W-4
        WidgetCatalog.PeriodDays.Should().Be(new WidgetSettingDefinition("periodDays", "Period (days)", WidgetSettingType.Integer, 7, 730, 90));
        WidgetCatalog.All.SelectMany(w => w.Settings).Where(s => s.Type == WidgetSettingType.Integer)
            .Should().OnlyContain(s => s.Default >= s.Min && s.Default <= s.Max);
        foreach (var s in WidgetCatalog.All.SelectMany(w => w.Settings))
        {
            if (s.Type == WidgetSettingType.Choice)
                s.Options.Select(o => o.Value).Should().Contain(s.DefaultChoice, s.Name);
            if (s.Type == WidgetSettingType.MultiChoice)
            {
                s.DefaultChoices.Should().NotBeEmpty(s.Name).And.OnlyHaveUniqueItems();
                s.DefaultChoices.Should().BeSubsetOf(s.Options.Select(o => o.Value), s.Name);
            }
        }
        // WO-2026-12 W-1: Appendix A's defaults.
        WidgetCatalog.Find("portfolio.stats")!.Settings.Single().DefaultChoices.Should()
            .Equal("active", "health", "milestonesOnTime", "behind", "officeActions", "decisions");
        WidgetCatalog.Find("portfolio.upcoming-gates")!.Settings.Should().ContainSingle(s => s.Name == "daysAhead" && s.Default == 30 && s.Min == 7 && s.Max == 90);
        WidgetCatalog.Find("portfolio.attention")!.Settings.Should().ContainSingle(s => s.Name == "includeAmber" && s.DefaultBoolean);
        WidgetCatalog.Find("portfolio.type-split")!.Settings.Should().ContainSingle(s => s.Name == "groupBy" && s.DefaultChoice == "type");
        // WO-2026-12 W-3: Appendix A's defaults and ranges.
        WidgetCatalog.Find("project.header")!.Settings.Single().DefaultChoices.Should().Equal("open", "request", "assign");
        WidgetCatalog.Find("project.stats")!.Settings.Single().DefaultChoices.Should()
            .Equal("doneVsPlan", "completion", "lastUpdate", "forecast", "milestones", "actions", "risks");
        WidgetCatalog.Find("project.milestones")!.Settings.Should().OnlyContain(s => s.Type == WidgetSettingType.Boolean && !s.DefaultBoolean);
        WidgetCatalog.Find("project.progress-history")!.Settings.Should().ContainSingle(s => s.Name == "weeks" && s.Default == 8 && s.Min == 4 && s.Max == 26);
        WidgetCatalog.Find("project.decisions")!.Settings.Should().Contain(s => s.Name == "onlyMine" && !s.DefaultBoolean)
            .And.Contain(s => s.Name == "topN" && s.Default == 5);
        WidgetCatalog.Find("project.risks-issues")!.Settings.Should().Contain(s => s.Name == "topN" && s.Default == 3)
            .And.Contain(s => s.Name == "kinds" && s.DefaultChoices.SequenceEqual(new[] { "Risk", "Issue" }));
        WidgetCatalog.Find("project.latest-status")!.Settings.Should().ContainSingle(s => s.Name == "lines" && s.Default == 4 && s.Min == 1 && s.Max == 20);
        // WO-2026-12 W-5: Appendix A's settings and defaults.
        WidgetCatalog.Find("roadmap.gantt")!.Settings.Select(s => s.Name).Should().Equal(
            "zoom", "groupBy", "showBaseline", "showGates", "showDependencies", "showPeriods", "monthsBack", "monthsAhead");
        WidgetCatalog.Find("roadmap.gantt")!.Settings.Should().Contain(s => s.Name == "zoom" && s.DefaultChoice == "quarter")
            .And.Contain(s => s.Name == "groupBy" && s.DefaultChoice == "department"
                              && s.Options.Select(o => o.Value).SequenceEqual(new[] { "department", "type", "workspace", "none" }))
            .And.Contain(s => s.Name == "monthsBack" && s.Default == 2).And.Contain(s => s.Name == "monthsAhead" && s.Default == 12);
        WidgetCatalog.Find("roadmap.gantt")!.Settings.Where(s => s.Type == WidgetSettingType.Boolean).Should()
            .HaveCount(4).And.OnlyContain(s => s.DefaultBoolean);
        WidgetCatalog.Find("roadmap.load-by-month")!.Settings.Select(s => s.Name).Should().Equal("threshold", "allMilestones");
        WidgetCatalog.Find("roadmap.load-by-month")!.Settings.Should().Contain(s => s.Name == "threshold" && s.Default == 0 && s.Min == 0);
        WidgetCatalog.Find("roadmap.watch-list")!.Settings.Should()
            .Contain(s => s.Name == "rules" && s.DefaultChoices.SequenceEqual(new[] { "peakMonth", "tightDependency", "gateCluster", "departmentLoad", "gateInFreeze" }))
            .And.Contain(s => s.Name == "maxFindings" && s.Default == 6)
            .And.Contain(s => s.Name == "slackDays" && s.Default == 5)
            .And.Contain(s => s.Name == "maxProjects" && s.Default == 5);
        WidgetCatalog.All.Where(w => w.Category == WidgetCategory.Roadmap).Select(w => w.Key).Should().Equal(AddedByW5);
        WidgetCatalog.All.Should().OnlyContain(w => w.DefaultColSpan >= 1 && w.DefaultColSpan <= 3);
        WidgetCatalog.Find("actions.created-vs-completed")!.Settings.Should().ContainSingle(s => s.Name == "weeks" && s.Default == 8);
    }

    // ── Settings validation ─────────────────────────────────────────────────

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static readonly WidgetDefinition Recent = WidgetCatalog.Find("actions.recent")!;     // topN 1–50
    private static readonly WidgetDefinition Status = WidgetCatalog.Find("actions.status")!;     // no settings

    [Fact]
    public void Missing_null_or_empty_settings_are_stored_as_an_empty_object()
    {
        WidgetSettings.Normalize(Status, null).Should().Be("{}");
        WidgetSettings.Normalize(Status, Json("null")).Should().Be("{}");
        WidgetSettings.Normalize(Status, Json("{}")).Should().Be("{}");
        WidgetSettings.Normalize(Recent, Json("""{ "topN" : 12 }""")).Should().Be("""{"topN":12}""");
    }

    [Theory]
    [InlineData("""[1]""", "*must be a JSON object*")]
    [InlineData("""{"topN":0}""", "*from 1 to 50*")]
    [InlineData("""{"topN":51}""", "*from 1 to 50*")]
    [InlineData("""{"topN":5.5}""", "*whole number*")]
    [InlineData("""{"topN":"5"}""", "*whole number*")]
    [InlineData("""{"topN":5,"topN":6}""", "*more than once*")]
    [InlineData("""{"TopN":5}""", "*has no setting \"TopN\"*")]
    [InlineData("""{"weeks":8}""", "*has no setting \"weeks\"*")]
    public void Settings_that_break_the_schema_are_refused(string json, string message)
    {
        var act = () => WidgetSettings.Normalize(Recent, Json(json));
        act.Should().Throw<ArgumentException>().WithMessage(message);
    }

    [Fact]
    public void A_widget_without_settings_refuses_any()
    {
        var act = () => WidgetSettings.Normalize(Status, Json("""{"topN":5}"""));
        act.Should().Throw<ArgumentException>().WithMessage("*has no settings*");
    }

    [Fact]
    public void Settings_longer_than_the_column_are_refused()
    {
        var act = () => WidgetSettings.Normalize(Recent, Json("{\"topN\":5" + new string(' ', 4000) + "}"));
        act.Should().Throw<ArgumentException>().WithMessage("*at most 4000*");
    }
}
