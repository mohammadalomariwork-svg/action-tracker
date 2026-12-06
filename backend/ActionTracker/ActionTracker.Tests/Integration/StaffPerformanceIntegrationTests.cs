using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-5 through the real pipeline: the three staff-performance widgets. Their figures cover
/// only the items in the widget's scope for the viewer — also in a private workspace — and each figure
/// equals the rows of its drill-down list (every page, grouped by status, every row openable). Without
/// <c>ManagementDashboard.View</c> the widgets are 403 and the seeded "Staff performance" dashboard has
/// nothing for the viewer (no tab).
/// </summary>
public class StaffPerformanceIntegrationTests : DashboardDrillTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public StaffPerformanceIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly string[] StaffKeys = ["staff.on-time-ranking", "staff.overdue-by-person", "staff.scorecard"];

    private async Task<(Guid Dashboard, Dictionary<string, Guid> Widgets)> StaffDashboardAsync(DrillWorld d, Session s, Guid[]? links = null)
    {
        var config = $"{{\"periodDays\":{d.PeriodDays}}}";
        return await DashboardForAsync(s.UserId, [.. StaffKeys, "staff.team-activity", "staff.workload"], links,
            new Dictionary<string, string> { ["staff.on-time-ranking"] = config, ["staff.scorecard"] = config });
    }

    private static List<JsonNode> People(JsonNode? data) => data!["people"]!.AsArray().Select(p => p!).ToList();

    [Theory]
    [InlineData("admin")]
    [InlineData("wsadmin")]
    [InlineData("member")]
    [InlineData("leadpm")]
    [InlineData("projectonly")]
    [InlineData("pmember")]
    public async Task Every_staff_figure_equals_its_list_and_every_listed_item_opens_for_the_viewer(string persona)
    {
        var d = await BuildDrillWorldAsync();
        var s = Persona(d.W, persona);
        await GrantManagementAsync(s);
        var (dash, ids) = await StaffDashboardAsync(d, s);
        var card = (await DataAsync($"/api/dashboards/{dash}/widgets/{ids["staff.scorecard"]}/data", s))!["data"];

        Int(card, "periodDays").Should().Be(d.PeriodDays);
        card!["actualDatesReliableFrom"]!.GetValue<DateTime>().Date.Should().Be(d.ReliableFrom);
        var mine = People(card).Where(p => d.People.Contains(Str(p, "userId"))).ToList();
        mine.Should().NotBeEmpty();

        var sc = ids["staff.scorecard"];
        foreach (var p in mine)
        {
            var who = $"{persona} → {Str(p, "userName")}";
            var a = $"assigneeId={Str(p, "userId")}";
            foreach (var (measure, property) in new[] { ("assigned", "assigned"), ("completed", "completed"), ("onTime", "onTime"),
                         ("late", "late"), ("notJudged", "notJudged") })
                (await ListBehindAsync(dash, sc, s, $"{a}&measure={measure}")).Should().HaveCount(Int(p, property), $"{who}: {property}");
            (await ListBehindAsync(dash, sc, s, $"{a}&overdueOnly=true")).Should().HaveCount(Int(p, "overdue"), $"{who}: overdue");
            (await ListBehindAsync(dash, sc, s, $"{a}&openOnly=true")).Should().HaveCount(Int(p, "open"), $"{who}: open");
            (Int(p, "onTime") + Int(p, "late") + Int(p, "notJudged")).Should().Be(Int(p, "completed"), who);
        }
        (await ListBehindAsync(dash, sc, s, "measure=notJudged")).Should().HaveCount(Int(card, "notJudgedItems"));
        (await ListBehindAsync(dash, sc, s, "measure=noActualEnd")).Should().HaveCount(Int(card, "noActualEndItems"));

        // The ranking and the overdue list are slices of the same people.
        var ranking = People((await DataAsync($"/api/dashboards/{dash}/widgets/{ids["staff.on-time-ranking"]}/data", s))!["data"]);
        ranking.Select(p => Str(p, "userId")).Should().BeEquivalentTo(
            People(card).Where(p => Int(p, "onTime") + Int(p, "late") > 0).Select(p => Str(p, "userId")));
        var overdue = People((await DataAsync($"/api/dashboards/{dash}/widgets/{ids["staff.overdue-by-person"]}/data", s))!["data"]);
        overdue.Select(p => Str(p, "userId")).Should().BeEquivalentTo(
            People(card).Where(p => Int(p, "overdue") > 0).Select(p => Str(p, "userId")));
        foreach (var p in overdue.Where(p => d.People.Contains(Str(p, "userId"))))
            (await ListBehindAsync(dash, ids["staff.overdue-by-person"], s, $"assigneeId={Str(p, "userId")}&overdueOnly=true"))
                .Should().HaveCount(Int(p, "overdue"));

        // Team activity and workload (WO-2026-11 D-5, decision 4): a person's list grouped by status equals their total.
        foreach (var key in new[] { "staff.team-activity", "staff.workload" })
        {
            var team = (await DataAsync($"/api/dashboards/{dash}/widgets/{ids[key]}/data", s))!["data"]!["team"]!.AsArray();
            foreach (var p in team.Where(p => d.People.Contains(Str(p, "userId"))))
                (await ListBehindAsync(dash, ids[key], s, $"assigneeId={Str(p, "userId")}", openEach: false)).Should().HaveCount(Int(p, "total"));
        }
    }

    [Fact]
    public async Task The_member_s_figures_are_the_hand_built_cases_and_nothing_from_a_workspace_he_does_not_see()
    {
        var d = await BuildDrillWorldAsync();
        var s = d.W.Member;
        await GrantManagementAsync(s);
        var (dash, ids) = await StaffDashboardAsync(d, s);
        var card = (await DataAsync($"/api/dashboards/{dash}/widgets/{ids["staff.scorecard"]}/data", s))!["data"];
        var me = People(card).Single(p => Str(p, "userId") == s.UserId);

        // On time: on time + due day; late: late, on the reliable day, shared; not judged: the day before the reliable day.
        // His item in B (a workspace he does not see) is in none of them.
        (Int(me, "completed"), Int(me, "onTime"), Int(me, "late"), Int(me, "notJudged")).Should().Be((6, 2, 3, 1));
        me["onTimeRate"]!.GetValue<decimal>().Should().Be(40.0m);
        var rows = await AllRowsAsync(dash, ids["staff.scorecard"], s, $"assigneeId={s.UserId}&measure=completed");
        rows.Select(r => r["id"]!.GetValue<Guid>()).Should().NotContain(d.MemberInB);
    }

    [Fact]
    public async Task A_viewer_never_gets_a_person_s_figures_from_a_private_workspace_they_do_not_see()
    {
        var d = await BuildDrillWorldAsync();
        await GrantManagementAsync(d.W.Admin, d.W.PMember, d.W.ProjectOnly);

        // Admin is assigned to two items of the private workspace P, but is not one of its people.
        var (dash, ids) = await StaffDashboardAsync(d, d.W.Admin);
        var card = (await DataAsync($"/api/dashboards/{dash}/widgets/{ids["staff.scorecard"]}/data", d.W.Admin))!["data"];
        People(card).Should().NotContain(p => Str(p, "userId") == d.W.PMember.UserId, "PMember's items are all in P");
        foreach (var query in new[] { "measure=completed", "measure=assigned", "overdueOnly=true", "openOnly=true" })
        {
            var listed = (await AllRowsAsync(dash, ids["staff.scorecard"], d.W.Admin, $"assigneeId={d.W.Admin.UserId}&{query}"))
                .Select(r => r["id"]!.GetValue<Guid>()).ToList();
            listed.Should().NotContain([d.PrivateStandalone, d.PrivateProjectItem], query);
        }

        // PMember sees P: both items count for them — and for Admin as a person, since PMember can open them.
        var (pd, pids) = await StaffDashboardAsync(d, d.W.PMember);
        var pcard = (await DataAsync($"/api/dashboards/{pd}/widgets/{pids["staff.scorecard"]}/data", d.W.PMember))!["data"];
        var admin = People(pcard).Single(p => Str(p, "userId") == d.W.Admin.UserId);
        (await AllRowsAsync(pd, pids["staff.scorecard"], d.W.PMember, $"assigneeId={d.W.Admin.UserId}&measure=assigned"))
            .Select(r => r["id"]!.GetValue<Guid>()).Should().Contain([d.PrivateStandalone, d.PrivateProjectItem]).And.HaveCount(Int(admin, "assigned"));

        // The project-only viewer of P1 sees its item only — not the standalone one beside it.
        var (od, oids) = await StaffDashboardAsync(d, d.W.ProjectOnly);
        var ocard = (await DataAsync($"/api/dashboards/{od}/widgets/{oids["staff.scorecard"]}/data", d.W.ProjectOnly))!["data"];
        var adminSeen = People(ocard).Single(p => Str(p, "userId") == d.W.Admin.UserId);
        var seen = await AllRowsAsync(od, oids["staff.scorecard"], d.W.ProjectOnly, $"assigneeId={d.W.Admin.UserId}&measure=assigned");
        seen.Select(r => r["id"]!.GetValue<Guid>()).Should().Equal(d.PrivateProjectItem);
        Int(adminSeen, "assigned").Should().Be(1);
    }

    [Fact]
    public async Task A_link_narrows_the_people_and_their_figures_to_the_linked_workspace()
    {
        var d = await BuildDrillWorldAsync();
        await GrantManagementAsync(d.W.Admin);
        var (dash, ids) = await StaffDashboardAsync(d, d.W.Admin, links: [d.W.B]);
        var card = (await DataAsync($"/api/dashboards/{dash}/widgets/{ids["staff.scorecard"]}/data", d.W.Admin))!["data"];
        var mine = People(card).Where(p => d.People.Contains(Str(p, "userId"))).ToList();

        mine.Select(p => Str(p, "userId")).Should().BeEquivalentTo([d.W.Member.UserId, d.W.Admin.UserId, d.W.LeadPm.UserId]);
        foreach (var p in mine)
        foreach (var row in await ListBehindAsync(dash, ids["staff.scorecard"], d.W.Admin, $"assigneeId={Str(p, "userId")}"))
            row["workspaceId"]!.GetValue<Guid>().Should().Be(d.W.B);

        // The chosen workspace narrows the same way (WO-2026-11 D-3) and never widens: A is outside the link.
        var narrowed = (await DataAsync($"/api/dashboards/{dash}/widgets/{ids["staff.scorecard"]}/data?workspaceId={d.W.A}", d.W.Admin))!["data"];
        People(narrowed).Where(p => d.People.Contains(Str(p, "userId"))).Should().BeEmpty();
    }

    [Fact]
    public async Task Without_ManagementDashboard_View_the_three_widgets_are_403_and_the_staff_dashboard_has_no_tab()
    {
        var d = await BuildDrillWorldAsync();
        var s = d.W.Admin;   // the test host's Admin role does not hold ManagementDashboard.View (nor does any role in production)
        var (dash, ids) = await StaffDashboardAsync(d, s);

        foreach (var key in StaffKeys)
        foreach (var url in new[] { "data", "items?measure=completed", "items/status-counts?overdueOnly=true" })
        {
            var response = await SendAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{ids[key]}/{url}", s);
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{key} {url}");
            (await MessageAsync(response)).Should().Be("This widget needs the ManagementDashboard.View permission.");
        }
        var batch = await DataAsync($"/api/dashboards/{dash}/data", s);
        batch!["widgets"]!.AsArray().Select(e => Str(e, "widgetKey")).Should().Equal("staff.team-activity", "staff.workload");

        var staff = await StaffDashboardIdAsync();
        var mine = (await DataAsync("/api/dashboards/mine", s))!.AsArray();
        mine.Single(x => x!["id"]!.GetValue<Guid>() == staff)!["widgets"]!.AsArray().Should().BeEmpty("no widget, no tab");
        (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{staff}/data", s)).Should().Be(HttpStatusCode.OK);
        ((await DataAsync($"/api/dashboards/{staff}/data", s))!["widgets"]!.AsArray()).Should().BeEmpty();

        await GrantManagementAsync(s);
        mine = (await DataAsync("/api/dashboards/mine", s))!.AsArray();
        mine.Single(x => x!["id"]!.GetValue<Guid>() == staff)!["widgets"]!.AsArray().Select(w => Str(w, "widgetKey"))
            .Should().Equal(StaffKeys);
        ((await DataAsync($"/api/dashboards/{staff}/data", s))!["widgets"]!.AsArray())
            .Should().HaveCount(3).And.OnlyContain(e => e!["data"] != null && !e["failed"]!.GetValue<bool>());
    }

    private async Task<Guid> StaffDashboardIdAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.Dashboards.SingleAsync(x => x.SystemKey == SystemDashboards.Staff)).Id;
    }

    [Fact]
    public async Task A_measure_needs_a_widget_with_a_period_and_a_known_name()
    {
        var d = await BuildDrillWorldAsync();
        var s = d.W.Admin;
        await GrantManagementAsync(s);
        var (dash, ids) = await DashboardForAsync(s.UserId, [.. StaffKeys, "staff.team-activity", "actions.status"]);

        foreach (var key in new[] { "staff.overdue-by-person", "staff.team-activity", "actions.status" })
        foreach (var route in new[] { "items", "items/status-counts" })
        {
            var response = await SendAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{ids[key]}/{route}?measure=completed", s);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, key);
            (await MessageAsync(response)).Should().Be($"Widget \"{key}\" has no period, so it lists no measure.");
        }
        var unknown = await SendAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{ids["staff.scorecard"]}/items?measure=OnTime", s);
        unknown.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(unknown)).Should().StartWith("\"OnTime\" is not a measure.");

        // The period comes from the stored setting, never from the request.
        var stored = Int(await DataAsync($"/api/dashboards/{dash}/widgets/{ids["staff.scorecard"]}/items?pageSize=1&measure=completed", s), "totalCount");
        Int(await DataAsync($"/api/dashboards/{dash}/widgets/{ids["staff.scorecard"]}/items?pageSize=1&measure=completed&periodDays=730", s), "totalCount")
            .Should().Be(stored);
    }

    [Fact]
    public async Task The_period_setting_changes_the_figures_and_their_lists_together()
    {
        var d = await BuildDrillWorldAsync();
        var s = d.W.Member;
        await GrantManagementAsync(s);
        var (dash, ids) = await DashboardForAsync(s.UserId, ["staff.scorecard"],
            configs: new Dictionary<string, string> { ["staff.scorecard"] = "{\"periodDays\":7}" });
        var card = (await DataAsync($"/api/dashboards/{dash}/widgets/{ids["staff.scorecard"]}/data", s))!["data"];
        Int(card, "periodDays").Should().Be(7);
        var me = People(card).Single(p => Str(p, "userId") == s.UserId);
        foreach (var (measure, property) in new[] { ("assigned", "assigned"), ("completed", "completed"), ("notJudged", "notJudged") })
            (await ListBehindAsync(dash, ids["staff.scorecard"], s, $"assigneeId={s.UserId}&measure={measure}", openEach: false))
                .Should().HaveCount(Int(me, property));
        Int(me, "notJudged").Should().Be(0, "the day before the reliable day is outside the last 7 days");
    }
}
