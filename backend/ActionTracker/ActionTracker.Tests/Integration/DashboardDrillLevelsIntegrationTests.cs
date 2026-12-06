using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using FluentAssertions;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-5 — the deeper drill-down levels through the real pipeline, for every kind of user:
/// project → milestones → action items → sub-items, and KPI → targets and actuals. At every level the
/// number shown equals the rows of the next level under the same scope, and no level lists a record the
/// user cannot open (each row's own page answers 200).
/// </summary>
public class DashboardDrillLevelsIntegrationTests : DashboardDrillTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public DashboardDrillLevelsIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly string[] ProjectKeys = ["projects.stats", "projects.health-by-workspace", "strategy.projects"];

    private string MilestonesUrl(Guid dash, Guid widget, Guid project, string query = "") =>
        $"/api/dashboards/{dash}/widgets/{widget}/projects/{project}/milestones{query}";

    /// <summary>Workspace → projects (widget data) → milestones → action items → sub-items, each count = the next level's rows.</summary>
    [Theory]
    [InlineData("admin")]
    [InlineData("wsadmin")]
    [InlineData("member")]
    [InlineData("leadpm")]
    [InlineData("projectonly")]
    [InlineData("pmember")]
    [InlineData("sein")]
    public async Task Project_milestone_item_and_sub_item_levels_count_exactly_the_next_level_and_open_for_the_user(string persona)
    {
        var d = await BuildDrillWorldAsync();
        var s = Persona(d.W, persona);
        var (dash, ids) = await DashboardForAsync(s.UserId, ProjectKeys);
        var batch = await DataAsync($"/api/dashboards/{dash}/data", s);
        var checkedMilestones = 0;
        var noMilestonesView = false;

        foreach (var entry in batch!["widgets"]!.AsArray())
        {
            var key = Str(entry, "widgetKey");
            var data = entry!["data"]!;
            var projects = (data["projects"] ?? data["projectRows"])!.AsArray().Where(p => Str(p, "name").EndsWith(d.W.Suffix)).ToList();
            foreach (var project in projects)
            {
                var pid = project!["id"]!.GetValue<Guid>();
                (await StatusAsync(HttpMethod.Get, $"/api/projects/{pid}", s)).Should().Be(HttpStatusCode.OK, $"{persona} sees {Str(project, "name")} on {key}");

                var response = await SendAsync(HttpMethod.Get, MilestonesUrl(dash, ids[key], pid), s);
                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    // The test host's default grants leave some roles without Milestones.View (production: everyone has it).
                    (await MessageAsync(response)).Should().Be("You need the Milestones.View permission to see a project's milestones.");
                    (await StatusAsync(HttpMethod.Get, $"/api/projects/{pid}/milestones", s)).Should().Be(HttpStatusCode.Forbidden,
                        "the level refuses exactly whom the milestone pages refuse");
                    noMilestonesView = true;
                    continue;
                }
                var level = await DataAsync(MilestonesUrl(dash, ids[key], pid), s);
                var milestones = level!["milestones"]!.AsArray();
                milestones.Should().HaveCount(Int(project, "milestonesTotal"), $"{key}: {Str(project, "name")} milestones");
                milestones.Select(m => m!["id"]!.GetValue<Guid>()).Should().NotContain(d.CancelledMilestone);

                foreach (var milestone in milestones)
                {
                    var mid = milestone!["id"]!.GetValue<Guid>();
                    (await StatusAsync(HttpMethod.Get, $"/api/projects/{pid}/milestones/{mid}", s)).Should().Be(HttpStatusCode.OK);
                    var items = await ListBehindAsync(dash, ids[key], s, $"projectId={pid}&milestoneId={mid}");
                    items.Should().HaveCount(Int(milestone, "actionCount"), $"{key}: {Str(milestone, "name")} items");
                    foreach (var item in items.Where(i => Int(i, "subItemCount") > 0))
                    {
                        var subs = await DataAsync($"/api/action-items/{item["id"]}/sub-items", s);
                        subs!["items"]!.AsArray().Should().HaveCount(Int(item, "subItemCount"));
                    }
                    checkedMilestones++;
                }
            }
        }
        if (persona is "admin" or "wsadmin" or "member" or "leadpm" or "projectonly" or "pmember" && !noMilestonesView)
            checkedMilestones.Should().BeGreaterThan(0, $"{persona} reaches at least one milestone");
    }

    [Fact]
    public async Task An_item_s_sub_item_level_counts_its_live_sub_items_only()
    {
        var d = await BuildDrillWorldAsync();
        var s = d.W.Member;
        var (dash, ids) = await DashboardForAsync(s.UserId, ["staff.workload"]);
        var rows = await ListBehindAsync(dash, ids["staff.workload"], s, $"assigneeId={s.UserId}");
        var parent = rows.Single(r => r["id"]!.GetValue<Guid>() == d.ItemWithSubItems);
        Int(parent, "subItemCount").Should().Be(2, "the deleted one is not counted");
        (await DataAsync($"/api/action-items/{d.ItemWithSubItems}/sub-items", s))!["items"]!.AsArray().Should().HaveCount(2);
    }

    [Fact]
    public async Task A_milestone_s_count_is_the_list_of_the_chosen_workspace_and_link()
    {
        var d = await BuildDrillWorldAsync();
        var s = d.W.Admin;
        var (dash, ids) = await DashboardForAsync(s.UserId, ["projects.stats"], links: [d.W.A]);
        var widget = ids["projects.stats"];

        var level = await DataAsync(MilestonesUrl(dash, widget, d.W.ProjA, $"?workspaceId={d.W.A}"), s);
        foreach (var m in level!["milestones"]!.AsArray())
            (await ListBehindAsync(dash, widget, s, $"projectId={d.W.ProjA}&milestoneId={m!["id"]}&workspaceId={d.W.A}"))
                .Should().HaveCount(Int(m, "actionCount"));
        level["milestones"]!.AsArray().Sum(m => Int(m, "actionCount")).Should().Be(3, "two on the late milestone, one on the soon one; none on the Cancelled one counts");

        // Outside the link, outside the chosen workspace: not shown.
        (await StatusAsync(HttpMethod.Get, MilestonesUrl(dash, widget, d.W.ProjB), s)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, MilestonesUrl(dash, widget, d.W.ProjA, $"?workspaceId={d.W.B}"), s)).Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_project_the_user_cannot_see_is_404_and_so_is_a_private_one()
    {
        var d = await BuildDrillWorldAsync();
        var (dash, ids) = await DashboardForAsync(d.W.Member.UserId, ["projects.stats"]);
        (await StatusAsync(HttpMethod.Get, MilestonesUrl(dash, ids["projects.stats"], d.W.ProjB), d.W.Member)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, MilestonesUrl(dash, ids["projects.stats"], d.W.ProjP), d.W.Member)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, MilestonesUrl(dash, ids["projects.stats"], Guid.NewGuid()), d.W.Member)).Should().Be(HttpStatusCode.NotFound);

        var (adash, aids) = await DashboardForAsync(d.W.Admin.UserId, ["projects.stats"]);
        (await StatusAsync(HttpMethod.Get, MilestonesUrl(adash, aids["projects.stats"], d.W.ProjP), d.W.Admin))
            .Should().Be(HttpStatusCode.NotFound, "Admin is not one of the private workspace's people");

        // Someone else's dashboard: not shown.
        (await StatusAsync(HttpMethod.Get, MilestonesUrl(adash, aids["projects.stats"], d.W.ProjA), d.W.Member)).Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_milestone_level_needs_Milestones_View_and_a_widget_with_project_rows()
    {
        var d = await BuildDrillWorldAsync();
        var s = d.W.Admin;   // holds Milestones.View and Workspaces.View (portfolio) in the test host
        var (dash, ids) = await DashboardForAsync(s.UserId, ["projects.stats", "projects.portfolio", "actions.status", "staff.workload"]);
        (await StatusAsync(HttpMethod.Get, MilestonesUrl(dash, ids["projects.stats"], d.W.ProjA), s)).Should().Be(HttpStatusCode.OK);

        foreach (var key in new[] { "actions.status", "projects.portfolio", "staff.workload" })
        {
            var response = await SendAsync(HttpMethod.Get, MilestonesUrl(dash, ids[key], d.W.ProjA), s);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest, key);
            (await MessageAsync(response)).Should().Be($"Widget \"{key}\" lists no projects.");
        }

        await RevokeViewAsync(s, PermissionCatalogSeeder.AreaMilestones, "Milestones");
        var refused = await SendAsync(HttpMethod.Get, MilestonesUrl(dash, ids["projects.stats"], d.W.ProjA), s);
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(refused)).Should().Be("You need the Milestones.View permission to see a project's milestones.");
    }

    // ── KPI → targets and actuals ────────────────────────────────────────────

    private static readonly string[] KpiKeys = ["strategy.kpi-health", "strategy.objectives-ranked", "strategy.kpis-weakest"];

    [Theory]
    [InlineData("admin")]
    [InlineData("wsadmin")]
    [InlineData("sein")]
    [InlineData("seout")]
    public async Task Each_KPI_row_counts_exactly_its_targets_and_actuals(string persona)
    {
        var d = await BuildDrillWorldAsync();
        var s = Persona(d.W, persona);
        var (dash, ids) = await DashboardForAsync(s.UserId, KpiKeys);
        var batch = await DataAsync($"/api/dashboards/{dash}/data", s);
        var seen = 0;

        foreach (var entry in batch!["widgets"]!.AsArray())
        {
            var key = Str(entry, "widgetKey");
            foreach (var kpi in entry!["data"]!["kpiRows"]!.AsArray().Where(k => Str(k, "name").EndsWith(d.W.Suffix)))
            {
                var url = $"/api/dashboards/{dash}/widgets/{ids[key]}/kpis/{kpi!["id"]}/measures";
                var response = await SendAsync(HttpMethod.Get, url, s);
                seen++;
                if (response.StatusCode == HttpStatusCode.Forbidden) continue;   // neither KPIs.View nor KpiActuals.View (test host grants)
                var level = await DataAsync(url, s);
                if (level!["targets"] is JsonArray targets)
                    targets.Should().HaveCount(Int(kpi, "targetCount"), $"{key} {Str(kpi, "name")} targets");
                else Str(level, "targetsNote").Should().Be(WidgetDrillService.TargetsPermissionNote);
                if (level["actuals"] is JsonArray actuals)
                {
                    actuals.Should().HaveCount(Int(kpi, "actualCount"), $"{key} {Str(kpi, "name")} actuals");
                    var achievements = actuals.Select(a => a!["achievement"]!.GetValue<decimal>()).ToList();
                    if (achievements.Count > 0)
                        achievements.Average().Should().BeApproximately(kpi["achievement"]!.GetValue<decimal>(), 0.05m, "the row's mean");
                    else kpi["achievement"].Should().BeNull();
                }
                else Str(level, "actualsNote").Should().Be(WidgetDrillService.ActualsPermissionNote);
            }
        }

        seen.Should().BeGreaterThan(0);
        if (persona == "seout")   // KPI X is outside their plan's subtree: not a row, and its level is 404
            (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{ids["strategy.kpis-weakest"]}/kpis/{d.KpiX}/measures", s))
                .Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task KPI_X_lists_the_two_targets_with_a_value_and_the_one_approved_actual_with_an_achievement()
    {
        var d = await BuildDrillWorldAsync();
        var (dash, ids) = await DashboardForAsync(d.W.SeIn.UserId, ["strategy.kpis-weakest"]);
        var level = await DataAsync($"/api/dashboards/{dash}/widgets/{ids["strategy.kpis-weakest"]}/kpis/{d.KpiX}/measures", d.W.SeIn);

        level!["targets"]!.AsArray().Select(t => (Int(t, "month"), t!["target"]!.GetValue<decimal>())).Should().Equal((3, 100m), (6, 50m));
        level["targets"]!.AsArray().Select(t => Str(t, "direction")).Should().Equal("higherIsBetter", "lowerIsBetter");
        // The world's 80 against 100 (Q0 as seeded), and 40 against 50, lower is better: 125 %. Not: the approved actual
        // on a target without a value, the pending one, the draft one, last year's.
        level["actuals"]!.AsArray().Select(a => (Str(a, "periodType"), Int(a, "periodIndex"), a!["achievement"]!.GetValue<decimal>()))
            .Should().Equal(("quarter", 0, 80m), ("quarter", 2, 125m));
        level["targetsNote"].Should().BeNull();

        // Another year: nothing counted, nothing listed.
        var other = await DataAsync($"/api/dashboards/{dash}/widgets/{ids["strategy.kpis-weakest"]}/kpis/{d.KpiX}/measures?year={DateTime.UtcNow.Year - 1}", d.W.SeIn);
        other!["targets"]!.AsArray().Should().HaveCount(1);
        other["actuals"]!.AsArray().Should().HaveCount(1);
    }

    [Fact]
    public async Task A_KPI_of_an_archived_plan_is_no_row_and_its_level_is_404()
    {
        var d = await BuildDrillWorldAsync();
        Guid archivedKpi;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var unit = await db.OrgUnits.SingleAsync(o => o.Id == d.W.OrgX1);
            var plan = new StrategicPlan { Id = Guid.NewGuid(), Name = $"Old {d.W.Suffix}", OrgUnitId = unit.Id, Status = StrategicPlanStatus.Archived, StartYear = DateTime.UtcNow.Year - 3, DurationYears = 3 };
            var objective = new StrategicObjective { Id = Guid.NewGuid(), ObjectiveCode = $"SO-OLD-{d.W.Suffix}", Statement = "Old", OrgUnitId = unit.Id, StrategicPlanId = plan.Id };
            var kpi = new Kpi { Id = Guid.NewGuid(), KpiNumber = 1, Name = $"KPI Old {d.W.Suffix}", StrategicObjectiveId = objective.Id, Period = MeasurementPeriod.Yearly };
            db.AddRange(plan, objective, kpi,
                new KpiTarget { Id = Guid.NewGuid(), KpiId = kpi.Id, Year = DateTime.UtcNow.Year, Month = 1, Target = 10 });
            await db.SaveChangesAsync();
            archivedKpi = kpi.Id;
        }
        var (dash, ids) = await DashboardForAsync(d.W.SeIn.UserId, ["strategy.kpis-weakest"]);
        (await DataAsync($"/api/dashboards/{dash}/data", d.W.SeIn))!["widgets"]![0]!["data"]!["kpiRows"]!.AsArray()
            .Select(k => k!["id"]!.GetValue<Guid>()).Should().NotContain(archivedKpi);
        (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{ids["strategy.kpis-weakest"]}/kpis/{archivedKpi}/measures", d.W.SeIn))
            .Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Targets_need_KPIs_View_actuals_need_KpiActuals_View_and_a_non_strategy_widget_is_refused()
    {
        var d = await BuildDrillWorldAsync();
        var s = d.W.SeIn;
        var (dash, ids) = await DashboardForAsync(s.UserId, ["strategy.kpis-weakest", "actions.status"]);
        var url = $"/api/dashboards/{dash}/widgets/{ids["strategy.kpis-weakest"]}/kpis/{d.KpiX}/measures";

        var wrong = await SendAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{ids["actions.status"]}/kpis/{d.KpiX}/measures", s);
        wrong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(wrong)).Should().Be("Widget \"actions.status\" lists no KPIs.");

        await RevokeViewAsync(s, PermissionCatalogSeeder.AreaKPIs, "KPIs");
        var level = await DataAsync(url, s);
        level!["targets"].Should().BeNull();
        Str(level, "targetsNote").Should().Be(WidgetDrillService.TargetsPermissionNote);
        level["actuals"]!.AsArray().Should().HaveCount(2);
        level["actualsNote"].Should().BeNull();

        await RevokeViewAsync(s, PermissionCatalogSeeder.AreaKpiActuals, "KpiActuals");
        var refused = await SendAsync(HttpMethod.Get, url, s);
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(refused)).Should().Be("You need the KPIs.View or KpiActuals.View permission to see a KPI's targets and actuals.");
    }

    [Fact]
    public async Task Every_new_level_needs_Dashboard_View_and_a_signed_in_user()
    {
        var d = await BuildDrillWorldAsync();
        var s = d.W.WsAdmin;
        var (dash, ids) = await DashboardForAsync(s.UserId, ["projects.stats", "strategy.kpis-weakest", "staff.workload"]);
        var urls = new[]
        {
            MilestonesUrl(dash, ids["projects.stats"], d.W.ProjA),
            $"/api/dashboards/{dash}/widgets/{ids["strategy.kpis-weakest"]}/kpis/{d.KpiX}/measures",
            $"/api/dashboards/{dash}/widgets/{ids["staff.workload"]}/items/status-counts",
        };
        foreach (var url in urls) (await StatusAsync(HttpMethod.Get, url, null)).Should().Be(HttpStatusCode.Unauthorized, url);
        await RevokeViewAsync(s, PermissionCatalogSeeder.AreaDashboard, "Dashboard");
        foreach (var url in urls) (await StatusAsync(HttpMethod.Get, url, s)).Should().Be(HttpStatusCode.Forbidden, url);
    }
}
