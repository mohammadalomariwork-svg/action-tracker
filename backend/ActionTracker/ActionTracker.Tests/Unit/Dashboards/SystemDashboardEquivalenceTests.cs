using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data.Seeders;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-3 — nobody loses or gains anything: for every role combination that exists among the
/// active users in production (read-only snapshot of 2026-12-03: roles, their grants, the number of
/// people), the dashboards and widgets served from the records are the pages and blocks that person
/// saw before. What they saw before is <see cref="TodaysPages"/>: the conditions written in the old
/// routes, tab bar and pages — not the new resolution.
/// </summary>
public class SystemDashboardEquivalenceTests : DashboardTestBase
{
    /// <summary>Production's grants of the permissions the pages and widgets ask for.</summary>
    private static readonly Dictionary<string, string[]> ProductionGrants = new()
    {
        ["Admin"]               = ["Dashboard", "StrategicPlans", "Workspaces", "Projects"],
        ["PMO Head"]            = ["Dashboard", "StrategicPlans", "Workspaces", "Projects"],
        ["PMO Analyst"]         = ["Dashboard", "StrategicPlans", "Workspaces", "Projects"],
        ["Workspace Admin"]     = ["Dashboard", "StrategicPlans", "Workspaces"],
        ["Strategy Editor"]     = ["Dashboard", "StrategicPlans"],
        ["Project Manager"]     = ["Dashboard", "Projects"],
        ["Project Coordinator"] = ["Dashboard", "Projects"],
        ["Project Sponsor"]     = ["Dashboard", "Projects"],
        ["Team Member"]         = ["Dashboard", "Projects"],
        ["SVP"] = [], ["test"] = [], ["Viewer"] = [],
    };

    public SystemDashboardEquivalenceTests()
    {
        foreach (var (role, areas) in ProductionGrants)
        {
            Role(role);
            foreach (var area in areas) Grant(role, area);
        }
        SystemDashboardSeeder.SeedAsync(Db, NullLogger.Instance).GetAwaiter().GetResult();
        Db.ChangeTracker.Clear();
    }

    // ── What each person saw before D-3 ──────────────────────────────────────

    private static readonly string[] ActionsPage =
        ["actions.stats", "actions.status", "actions.created-vs-completed", "actions.by-priority", "actions.by-due", "actions.by-age", "staff.workload", "actions.by-workspace"];
    private static readonly string[] ProjectsPage =
        ["projects.stats", "projects.health", "projects.status", "projects.type-split", "projects.progress-bands", "projects.health-by-workspace", "projects.attention", "projects.milestones"];
    private static readonly string[] StrategyPage =
        ["strategy.stats", "strategy.kpi-health", "strategy.objectives-ranked", "strategy.kpis-weakest", "strategy.projects", "strategy.plans"];

    /// <summary>The pages a person had as tabs, in order, with the blocks on each (none = no page).</summary>
    private static List<(string Page, string[] Blocks)> TodaysPages(string[] roles)
    {
        var granted = roles.SelectMany(r => ProductionGrants[r]).ToHashSet();
        if (!granted.Contains("Dashboard")) return [];            // permissionGuard → /access-denied

        var overview = new List<string>();
        // team-dashboard: roles include 'Admin' (or the deleted 'Manager'), and /api/workspaces/summary answers (Workspaces.View)
        if (roles.Contains("Admin") && granted.Contains("Workspaces")) overview.Add("projects.portfolio");
        overview.AddRange(["actions.summary", "actions.my-actions", "staff.team-activity", "actions.recent"]);

        var pages = new List<(string, string[])> { ("Overview", overview.ToArray()), ("Action Items", ActionsPage), ("Projects", ProjectsPage) };
        if (granted.Contains("StrategicPlans")) pages.Add(("Strategy", StrategyPage));   // dash-tabs `needs`
        return pages;
    }

    /// <summary>The tabs a person gets now: their dashboards that have something for them.</summary>
    private async Task<List<(string Page, string[] Blocks)>> TabsAsync(string user) =>
        (await As(user, () => Viewer().GetMineAsync()))
            .Where(d => d.Widgets.Count > 0)
            .Select(d => (d.Name, d.Widgets.Select(w => w.WidgetKey).ToArray()))
            .ToList();

    private static void ShouldBeTheSame(List<(string Page, string[] Blocks)> now, List<(string Page, string[] Blocks)> before, string who)
    {
        now.Select(p => p.Page).Should().Equal(before.Select(p => p.Page), who);
        foreach (var (page, blocks) in before)
            now.Single(p => p.Page == page).Blocks.Should().Equal(blocks, $"{who}, {page}");
    }

    /// <summary>Every combination held by an active user in production, with how many people hold it (1,690 in all).</summary>
    [Theory]
    [InlineData(1672, "Team Member")]
    [InlineData(6, "Admin", "Team Member")]
    [InlineData(4, "Admin")]
    [InlineData(3, "Project Manager", "Team Member")]
    [InlineData(2, "Admin", "Project Manager", "Workspace Admin")]
    [InlineData(1, "SVP", "Team Member")]
    [InlineData(1, "Admin", "Project Manager")]
    [InlineData(1, "Project Manager")]
    public async Task Everyone_in_production_gets_the_dashboards_and_widgets_they_had_as_pages_and_blocks(int people, params string[] roles)
    {
        User("u-someone", roles);
        var before = TodaysPages(roles);
        before.Should().NotBeEmpty();

        ShouldBeTheSame(await TabsAsync("u-someone"), before, $"{people} × {string.Join(" + ", roles)}");
    }

    /// <summary>Roles nobody holds alone today: whoever gets one sees what the old pages would have shown them.</summary>
    [Fact]
    public async Task Every_single_role_gets_what_the_old_pages_showed_it()
    {
        foreach (var role in ProductionGrants.Keys)
        {
            var user = User("u-" + role.ToLowerInvariant().Replace(' ', '-'), role);
            var before = TodaysPages([role]);
            if (before.Count == 0) continue;   // the viewer routes answer 403 (Dashboard.View), as the page guard refused them
            ShouldBeTheSame(await TabsAsync(user), before, role);
        }
    }

    [Fact]
    public async Task A_role_created_later_and_a_permission_granted_later_work_at_once_without_any_assignment()
    {
        User("u-new", "Faculty Lead");                       // a role that did not exist when the dashboards were seeded
        Grant("Faculty Lead", "Dashboard");
        (await TabsAsync("u-new")).Select(t => t.Page).Should().Equal("Overview", "Action Items", "Projects");

        Grant("Faculty Lead", "StrategicPlans");
        (await TabsAsync("u-new")).Select(t => t.Page).Should().Equal("Overview", "Action Items", "Projects", "Strategy");

        Revoke("u-new", "StrategicPlans");                   // a user override takes it away again
        (await TabsAsync("u-new")).Select(t => t.Page).Should().Equal("Overview", "Action Items", "Projects");
    }

    /// <summary>Decision 3: the dashboard reaches them, but nothing on it does — the client shows no tab for it.</summary>
    [Fact]
    public async Task A_dashboard_with_nothing_for_someone_is_listed_without_widgets()
    {
        User("u-team", "Team Member");
        var mine = await As("u-team", () => Viewer().GetMineAsync());
        mine.Single(d => d.SystemKey == "strategy").Widgets.Should().BeEmpty();
        mine.Single(d => d.SystemKey == "staff").Widgets.Should().BeEmpty();   // WO-2026-11 D-5: ManagementDashboard.View
        mine.Where(d => d.SystemKey is not ("strategy" or "staff")).Should().OnlyContain(d => d.Widgets.Count > 0);
    }

    /// <summary>
    /// WO-2026-11 D-5: "Staff performance" is assigned to everyone, but its three widgets need
    /// ManagementDashboard.View, which no role holds in production — so nobody has the tab until it is granted.
    /// </summary>
    [Fact]
    public async Task Staff_performance_is_a_tab_only_for_holders_of_ManagementDashboard_View()
    {
        User("u-lead", "Project Manager");
        (await TabsAsync("u-lead")).Select(t => t.Page).Should().Equal("Overview", "Action Items", "Projects");

        Grant("Project Manager", "ManagementDashboard");
        var tabs = await TabsAsync("u-lead");
        tabs.Select(t => t.Page).Should().Equal("Overview", "Action Items", "Projects", "Staff performance");
        tabs.Last().Blocks.Should().Equal("staff.on-time-ranking", "staff.overdue-by-person", "staff.scorecard");

        Revoke("u-lead", "ManagementDashboard");               // a user override takes it away again
        (await TabsAsync("u-lead")).Select(t => t.Page).Should().Equal("Overview", "Action Items", "Projects");
    }

    /// <summary>Decision 2: "everyone" ranks with a role, so Overview stays the first tab next to a role's own dashboard.</summary>
    [Fact]
    public async Task A_dashboard_for_a_role_comes_after_the_system_ones_and_one_for_a_group_or_user_first()
    {
        User("u-ann", "Team Member");
        var group = Group("Ops", "u-ann");
        var byRole = Dashboard("Alpha for the role", sortOrder: 5);
        var byGroup = Dashboard("For the group", sortOrder: 6);
        var byUser = Dashboard("For Ann", sortOrder: 7);
        AssignRole(byRole, "Team Member"); AssignGroup(byGroup, group); AssignUser(byUser, "u-ann");
        foreach (var d in new[] { byRole, byGroup, byUser }) Widget(d, "actions.status");

        var mine = await As("u-ann", () => Viewer().GetMineAsync());

        mine.Where(d => d.Widgets.Count > 0).Select(d => d.Name).Should()
            .Equal("For Ann", "For the group", "Overview", "Action Items", "Projects", "Alpha for the role");
        mine.Single(d => d.SystemKey == "overview").AssignedVia.Should().Be(DashboardTargetType.Everyone);
    }

    // ── "Everyone" as a target ───────────────────────────────────────────────

    [Fact]
    public async Task Everyone_means_every_active_user_and_nobody_else()
    {
        var d = Dashboard("Notice board");
        Assign(d, DashboardTargetType.Everyone, "*");
        Widget(d, "actions.status");
        User("u-no-role");
        User("u-off", false, "Team Member");

        (await As("u-no-role", () => Viewer().GetMineAsync())).Should().Contain(x => x.Id == d);
        (await As("u-off", () => Viewer().GetMineAsync())).Should().BeEmpty("a deactivated user sees no dashboard");
        (await As("u-ghost", () => Viewer().GetMineAsync())).Should().BeEmpty("an unknown user sees no dashboard");
    }

    [Fact]
    public async Task An_administrator_can_assign_a_dashboard_to_everyone_and_take_it_back_but_not_a_widget()
    {
        const string me = "u-admin";
        User(me, "Admin"); User("u-team", "Team Member");
        var board = (await As(me, () => Admin().CreateAsync(new CreateDashboardDto { Name = "Notices" }, me))).Id;
        var widget = Widget(board, "actions.status");

        // The id sent is ignored: everyone has one stored form.
        var detail = await As(me, () => Admin().SetAssignmentsAsync(board, new DashboardTargetsDto
        {
            Targets = [new() { TargetType = DashboardTargetType.Everyone }, new() { TargetType = DashboardTargetType.Everyone, TargetId = "x" }],
        }, me));
        detail.Assignments.Should().ContainSingle(a => a.TargetType == DashboardTargetType.Everyone && a.TargetId == "*");
        detail.IsForEveryone.Should().BeTrue();
        (await As(me, () => Admin().GetAllAsync(false, me))).Single(x => x.Id == board).IsForEveryone.Should().BeTrue();
        (await As("u-team", () => Viewer().GetMineAsync())).Should().Contain(x => x.Id == board);

        await As(me, () => Admin().SetAssignmentsAsync(board, new DashboardTargetsDto(), me));
        (await As("u-team", () => Viewer().GetMineAsync())).Should().NotContain(x => x.Id == board);

        var audience = () => As(me, () => Admin().SetWidgetAudienceAsync(board, widget,
            new DashboardTargetsDto { Targets = [new() { TargetType = DashboardTargetType.Everyone }] }, me));
        await audience.Should().ThrowAsync<ArgumentException>().WithMessage("Leave the audience empty*");
    }

    // ── What the renderer needs of a widget ──────────────────────────────────

    [Fact]
    public async Task A_widget_says_whether_its_title_is_its_own_and_whether_it_takes_a_year()
    {
        User("u-boss", "Admin");
        var d = Dashboard("Mixed");
        AssignUser(d, "u-boss");
        Widget(d, "actions.status", 1);
        var renamed = Widget(d, "strategy.kpi-health", 2);
        Db.DashboardWidgets.Find(renamed)!.Title = "How we score";
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        var widgets = (await As("u-boss", () => Viewer().GetAsync(d))).Widgets;
        widgets.Select(w => (w.Title, w.CustomTitle, w.TakesYear)).Should()
            .Equal(("Action items by status", null, false), ("How we score", "How we score", true));
        WidgetCatalog.All.Where(w => w.TakesYear).Should().OnlyContain(w => w.Key.StartsWith("strategy.")).And.HaveCount(6);
    }
}
