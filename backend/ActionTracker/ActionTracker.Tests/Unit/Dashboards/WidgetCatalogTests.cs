using System.Reflection;
using System.Text.Json;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Infrastructure.Authorization;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-1 — the widget catalogue holds exactly the keys of Appendix A with the
/// agreed required permissions, and widget settings are validated against each key's
/// schema (topN and weeks only for now — decision 6).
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

    [Fact]
    public void The_catalogue_holds_exactly_the_keys_of_Appendix_A_once_each()
    {
        WidgetCatalog.All.Select(w => w.Key).Should().BeEquivalentTo(AppendixA);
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
    public void Each_category_requires_the_permission_of_the_data_it_shows(string prefix, WidgetCategory category, string permission)
    {
        var widgets = WidgetCatalog.All.Where(w => w.Key.StartsWith(prefix, StringComparison.Ordinal)).ToList();
        widgets.Should().NotBeEmpty();
        widgets.Should().OnlyContain(w => w.Category == category && w.RequiredPermission == permission);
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
    public void Settings_are_topN_or_weeks_only_with_defaults_inside_their_range_and_widths_one_to_three()
    {
        WidgetCatalog.All.SelectMany(w => w.Settings).Select(s => s.Name).Distinct().Should().BeSubsetOf(["topN", "weeks"]);
        WidgetCatalog.All.SelectMany(w => w.Settings).Should().OnlyContain(s => s.Default >= s.Min && s.Default <= s.Max);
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
