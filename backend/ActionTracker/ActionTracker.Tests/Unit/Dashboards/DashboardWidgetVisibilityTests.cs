using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-1 — which widgets of a dashboard a person sees: the widget is visible,
/// its key is in the catalogue, its audience matches (no rows = everyone on the
/// dashboard) and the person holds the widget's required permission (role grants and
/// user overrides, through the real <c>EffectivePermissionService</c>).
/// </summary>
public class DashboardWidgetVisibilityTests : DashboardTestBase
{
    private readonly Guid _board;

    public DashboardWidgetVisibilityTests()
    {
        User("u-team", "Team Member");
        User("u-lead", "Team Member", "Strategy Lead");
        Grant("Team Member", "Dashboard");
        Grant("Strategy Lead", "StrategicPlans");
        _board = Dashboard("Board");
        AssignRole(_board, "Team Member");
    }

    private async Task<List<string>> WidgetKeysAsync(string user) =>
        (await As(user, () => Viewer().GetAsync(_board))).Widgets.Select(w => w.WidgetKey).ToList();

    [Fact]
    public async Task A_widget_is_hidden_by_its_audience()
    {
        var leads = Group("Leads", "u-lead");
        Widget(_board, "actions.status", 1);
        Widget(_board, "actions.by-due", 2, audience: (DashboardTargetType.Group, leads.ToString()));

        (await WidgetKeysAsync("u-team")).Should().Equal("actions.status");
        (await WidgetKeysAsync("u-lead")).Should().Equal("actions.status", "actions.by-due");
    }

    [Fact]
    public async Task A_widget_is_hidden_when_the_user_lacks_its_required_permission()
    {
        Widget(_board, "actions.status", 1);
        Widget(_board, "strategy.kpi-health", 2);        // StrategicPlans.View
        Widget(_board, "staff.scorecard", 3);            // ManagementDashboard.View — nobody here holds it
        Widget(_board, "risks.top-open", 4);             // Projects.View — nobody here holds it

        (await WidgetKeysAsync("u-team")).Should().Equal("actions.status");
        (await WidgetKeysAsync("u-lead")).Should().Equal("actions.status", "strategy.kpi-health");
    }

    [Fact]
    public async Task A_widget_is_shown_when_audience_and_permission_both_pass()
    {
        Widget(_board, "strategy.kpi-health", 1, audience: (DashboardTargetType.Role, Role("Strategy Lead")));
        Widget(_board, "strategy.plans", 2, audience: (DashboardTargetType.User, "u-team"));   // audience yes, permission no

        (await WidgetKeysAsync("u-lead")).Should().Equal("strategy.kpi-health");
        (await WidgetKeysAsync("u-team")).Should().BeEmpty();
    }

    [Fact]
    public async Task An_audience_of_only_deleted_inactive_or_vanished_targets_shows_the_widget_to_nobody_not_to_everyone()
    {
        User("u-gone", false);   // inactive
        var deletedGroup = Group("Old team", "u-team", "u-lead");
        Db.UserGroups.Find(deletedGroup)!.IsDeleted = true;
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        Widget(_board, "actions.status", 1,
            audience: [(DashboardTargetType.Group, deletedGroup.ToString()),
                       (DashboardTargetType.User, "u-gone"),
                       (DashboardTargetType.Role, Guid.NewGuid().ToString())]);   // a role id that no longer exists

        (await WidgetKeysAsync("u-team")).Should().BeEmpty();
        (await WidgetKeysAsync("u-lead")).Should().BeEmpty();
    }

    [Fact]
    public async Task A_hidden_widget_or_a_key_no_longer_in_the_catalogue_is_shown_to_nobody()
    {
        Widget(_board, "actions.status", 1, visible: false);
        Widget(_board, "actions.retired-widget", 2);

        (await WidgetKeysAsync("u-lead")).Should().BeEmpty();
    }

    [Fact]
    public async Task A_user_override_that_revokes_the_permission_hides_the_widget()
    {
        Widget(_board, "strategy.kpi-health", 1);
        Revoke("u-lead", "StrategicPlans");

        (await WidgetKeysAsync("u-lead")).Should().BeEmpty();
    }

    [Fact]
    public async Task Widgets_come_in_sort_order_with_the_catalogue_title_unless_overridden()
    {
        var second = Widget(_board, "actions.status", 2);
        Widget(_board, "actions.by-age", 1);
        var w = Db.DashboardWidgets.Find(second)!;
        w.Title = "Where things stand";
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        var widgets = (await As("u-team", () => Viewer().GetAsync(_board))).Widgets;
        widgets.Select(x => x.Title).Should().Equal("Open items by age", "Where things stand");
    }
}
