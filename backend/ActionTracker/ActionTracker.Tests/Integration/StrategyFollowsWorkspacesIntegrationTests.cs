using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-15 DB-2 — the strategy widgets follow the dashboard's workspaces, through the real pipeline. It replaces
/// WO-2026-11 D-2 decision 3a ("strategy narrows only its project parts"). The world (<see cref="DashboardWidgetTestBase"/>)
/// links workspace A to Plan X, B to Plan Y and the private P to Plan Zeta (an org unit of its own):
/// <list type="bullet">
/// <item>a dashboard linked to A and B: no choice → X and Y; A chosen → X; B chosen → Y;</item>
/// <item>the rule narrows only: a Strategy Editor whose scope holds only Y sees Y or the empty state, never X;</item>
/// <item>an unlinked dashboard with no workspace chosen answers as before (the Strategy system dashboard for every
/// production role combination; the byte-for-byte proof against the code of before is the live capture);</item>
/// <item>hidden = unknown: a private workspace's link adds nothing for a viewer who cannot see it, its plan is never
/// named, and the answer equals a made-up id's;</item>
/// <item>every strategy figure equals its drill-down, with and without a workspace chosen, down to targets and actuals;</item>
/// <item>the builder's preview applies the rule.</item>
/// </list>
/// </summary>
public class StrategyFollowsWorkspacesIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public StrategyFollowsWorkspacesIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly string[] StrategyKeys =
        WidgetCatalog.All.Where(d => d.Category == WidgetCategory.Strategy).Select(d => d.Key).ToArray();

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<string> BodyAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url}: {body}");
        return body;
    }

    private async Task<JsonNode> GetAsync(string url, Session s) => JsonNode.Parse(await BodyAsync(url, s))!["data"]!;

    private static JsonNode? DataOf(JsonNode batch, string key) =>
        batch["widgets"]!.AsArray().Single(e => e!["widgetKey"]!.GetValue<string>() == key)!["data"];

    private static JsonArray Arr(JsonNode? node, string property) => node![property]!.AsArray();

    private static int Int(JsonNode? node, string property) => node![property]!.GetValue<int>();

    private static List<Guid> Ids(JsonNode? node, string property) =>
        Arr(node, property).Select(r => r!["id"]!.GetValue<Guid>()).ToList();

    /// <summary>The plans a batch's strategy widgets show — the same set in every widget (and their objectives, KPIs).</summary>
    private static HashSet<Guid> PlansOf(JsonNode batch)
    {
        var plans = Ids(DataOf(batch, "strategy.plans"), "planRows").ToHashSet();
        Ids(DataOf(batch, "strategy.stats"), "planRows").Should().BeEquivalentTo(plans, "strategy.stats lists the same plans");
        foreach (var key in new[] { "strategy.stats", "strategy.objectives-ranked" })
            Arr(DataOf(batch, key), "objectiveRows").Should().OnlyContain(o => plans.Contains(o!["planId"]!.GetValue<Guid>()), $"{key}: objectives of the plans in view");
        foreach (var key in new[] { "strategy.stats", "strategy.kpi-health", "strategy.objectives-ranked", "strategy.kpis-weakest" })
            Arr(DataOf(batch, key), "kpiRows").Should().OnlyContain(k => plans.Contains(k!["planId"]!.GetValue<Guid>()), $"{key}: KPIs of the plans in view");
        return plans;
    }

    /// <summary>Q11: every strategy widget says "No strategy is linked to the selected workspaces" — never everything.</summary>
    private static void ShowsTheEmptyState(JsonNode batch, string why)
    {
        foreach (var key in StrategyKeys)
        {
            var data = DataOf(batch, key)!;
            data["noLinkedStrategy"]!.GetValue<bool>().Should().BeTrue($"{key}: {why}");
            foreach (var rows in new[] { "planRows", "objectiveRows", "kpiRows", "projectRows" })
                if (data[rows] is JsonArray list) list.Should().BeEmpty($"{key}.{rows}: {why}");
        }
    }

    private async Task AddMemberAsync(Guid workspace, Session s)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.WorkspaceMembers.Add(new WorkspaceMember { WorkspaceId = workspace, UserId = s.UserId, UserName = s.UserId });
        await db.SaveChangesAsync();
    }

    private async Task LinkAsync(Guid workspace, Guid plan)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.WorkspaceStrategicPlans.Add(new WorkspaceStrategicPlan { WorkspaceId = workspace, StrategicPlanId = plan, LinkedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();
    }

    private static string Q(Guid? workspace) => workspace is { } id ? $"workspaceId={id}" : "";

    // ── The acceptance case ──────────────────────────────────────────────────

    [Fact]
    public async Task Linked_to_A_and_B_no_choice_shows_both_plans_and_a_chosen_workspace_its_own()
    {
        var w = await BuildWorldAsync();
        var (dash, _) = await DashboardForAsync(w.Admin.UserId, StrategyKeys, links: [w.A, w.B]);

        var both = await GetAsync($"/api/dashboards/{dash}/data", w.Admin);
        PlansOf(both).Should().BeEquivalentTo([w.PlanX, w.PlanY], "no choice: the plans of both links");
        DataOf(both, "strategy.plans")!["noLinkedStrategy"].Should().BeNull("there is a strategy to show");
        both["workspaces"]!.AsArray().Select(o => o!["id"]!.GetValue<Guid>()).Should().BeEquivalentTo([w.A, w.B], "the choice is offered");

        var a = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={w.A}", w.Admin);
        PlansOf(a).Should().Equal(w.PlanX);
        Ids(DataOf(a, "strategy.projects"), "projectRows").Should().Equal(w.ProjA);
        Arr(DataOf(a, "strategy.kpi-health"), "kpiRows").Select(k => k!["id"]!.GetValue<Guid>()).Should().Equal(w.KpiX);

        var b = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={w.B}", w.Admin);
        PlansOf(b).Should().Equal(w.PlanY);
        Arr(DataOf(b, "strategy.projects"), "projectRows").Should().BeEmpty();

        // Unlinked, no choice: every plan of the Admin's strategic scope as before — Plan Zeta too (its org unit is in the
        // Admin's scope; only its link is private) — and a chosen workspace narrows that dashboard the same way.
        var (open, _) = await DashboardForAsync(w.Admin.UserId, StrategyKeys);
        var all = await GetAsync($"/api/dashboards/{open}/data", w.Admin);
        PlansOf(all).Should().Contain([w.PlanX, w.PlanY, w.PlanZ]);
        all.ToJsonString().Should().NotContain("noLinkedStrategy");
        PlansOf(await GetAsync($"/api/dashboards/{open}/data?workspaceId={w.A}", w.Admin)).Should().Equal(w.PlanX);
    }

    [Fact]
    public async Task A_workspace_with_no_strategy_shows_the_empty_state_never_everything()
    {
        var w = await BuildWorldAsync();
        var (dash, _) = await DashboardForAsync(w.Admin.UserId, StrategyKeys, links: [w.A, w.B]);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.WorkspaceStrategicPlans.RemoveRange(db.WorkspaceStrategicPlans.Where(l => l.WorkspaceId == w.B));
            await db.SaveChangesAsync();
        }

        ShowsTheEmptyState(await GetAsync($"/api/dashboards/{dash}/data?workspaceId={w.B}", w.Admin), "B has no strategy");
        PlansOf(await GetAsync($"/api/dashboards/{dash}/data", w.Admin)).Should().Equal(w.PlanX);
    }

    [Fact]
    public async Task An_archived_plan_is_not_shown_through_a_link_as_it_is_not_shown_today()
    {
        var w = await BuildWorldAsync();
        Guid archived;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var x = (await db.StrategicPlans.FindAsync(w.PlanX))!.OrgUnitId;
            var plan = new StrategicPlan
            {
                Id = Guid.NewGuid(), Name = $"Plan Old {w.Suffix}", OrgUnitId = x, Status = StrategicPlanStatus.Archived,
                StartYear = DateTime.UtcNow.Year - 3, DurationYears = 3,
            };
            db.StrategicPlans.Add(plan);
            await db.SaveChangesAsync();
            archived = plan.Id;
        }
        await LinkAsync(w.A, archived);
        var (dash, _) = await DashboardForAsync(w.Admin.UserId, StrategyKeys, links: [w.A]);

        var a = await GetAsync($"/api/dashboards/{dash}/data", w.Admin);
        PlansOf(a).Should().Equal(w.PlanX);
        a.ToJsonString().Should().NotContain($"Plan Old {w.Suffix}");
    }

    // ── The rule narrows only ────────────────────────────────────────────────

    [Fact]
    public async Task A_viewer_whose_scope_holds_only_plan_Y_sees_Y_or_the_empty_state_never_X()
    {
        var w = await BuildWorldAsync();
        foreach (var s in new[] { w.SeOut, w.SeIn }) { await AddMemberAsync(w.A, s); await AddMemberAsync(w.B, s); }

        // SeOut: Strategy Editor of Y. A link to A (Plan X) never shows them X.
        var (forOut, outIds) = await DashboardForAsync(w.SeOut.UserId, StrategyKeys, links: [w.A, w.B]);
        PlansOf(await GetAsync($"/api/dashboards/{forOut}/data", w.SeOut)).Should().Equal(w.PlanY);
        PlansOf(await GetAsync($"/api/dashboards/{forOut}/data?workspaceId={w.B}", w.SeOut)).Should().Equal(w.PlanY);
        var outA = await GetAsync($"/api/dashboards/{forOut}/data?workspaceId={w.A}", w.SeOut);
        ShowsTheEmptyState(outA, "A's plan is outside their scope");
        outA.ToJsonString().Should().NotContain($"Plan X {w.Suffix}").And.NotContain($"KPI X {w.Suffix}");
        foreach (var ws in new Guid?[] { null, w.A, w.B })
            (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{forOut}/widgets/{outIds["strategy.kpis-weakest"]}/kpis/{w.KpiX}/measures?{Q(ws)}", w.SeOut))
                .Should().Be(HttpStatusCode.NotFound, $"KPI X is never theirs (workspace {ws})");

        // SeIn: Strategy Editor inside X. The mirror image.
        var (forIn, _) = await DashboardForAsync(w.SeIn.UserId, StrategyKeys, links: [w.A, w.B]);
        PlansOf(await GetAsync($"/api/dashboards/{forIn}/data", w.SeIn)).Should().Equal(w.PlanX);
        ShowsTheEmptyState(await GetAsync($"/api/dashboards/{forIn}/data?workspaceId={w.B}", w.SeIn), "B's plan is outside their scope");

        // Unlinked, no choice: their whole strategic scope as before.
        var (open, _) = await DashboardForAsync(w.SeOut.UserId, StrategyKeys);
        PlansOf(await GetAsync($"/api/dashboards/{open}/data", w.SeOut)).Should().Equal(w.PlanY);
    }

    [Fact]
    public async Task Nothing_in_scope_on_an_unlinked_dashboard_is_todays_empty_answer_not_Q11()
    {
        // Q10 / Q11: "no strategy is linked" only when the figures are limited to workspaces. A Strategy Editor whose
        // scope holds no plan gets today's empty answer on an unlinked dashboard — and the flag once it is limited.
        var w = await BuildWorldAsync();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var z = (await db.StrategicPlans.FindAsync(w.PlanZ))!.OrgUnitId;
            var empty = new OrgUnit { Id = Guid.NewGuid(), Name = $"Empty {w.Suffix}", Level = 2, ParentId = z, CreatedAt = DateTime.UtcNow };
            db.OrgUnits.Add(empty);
            (await db.Users.FindAsync(w.SeOut.UserId))!.OrgUnitId = empty.Id;
            await db.SaveChangesAsync();
        }

        var (open, _) = await DashboardForAsync(w.SeOut.UserId, StrategyKeys);
        var body = await BodyAsync($"/api/dashboards/{open}/data", w.SeOut);
        body.Should().NotContain("noLinkedStrategy", "unlinked: as before");
        var batch = JsonNode.Parse(body)!["data"]!;
        foreach (var key in StrategyKeys)
            foreach (var rows in new[] { "planRows", "objectiveRows", "kpiRows" })
                if (DataOf(batch, key)![rows] is JsonArray list) list.Should().BeEmpty($"{key}.{rows}: their scope holds no plan");
        var today = await GetAsync("/api/dashboard/strategy", w.SeOut);
        JsonNode.DeepEquals(DataOf(batch, "strategy.stats"), today).Should().BeTrue("unlinked: today's answer, byte for byte");

        await AddMemberAsync(w.A, w.SeOut);
        var (linked, _) = await DashboardForAsync(w.SeOut.UserId, StrategyKeys, links: [w.A]);
        ShowsTheEmptyState(await GetAsync($"/api/dashboards/{linked}/data", w.SeOut), "A's plan is outside their scope");
    }

    [Fact]
    public async Task A_workspace_reached_only_through_a_project_role_adds_no_plan()
    {
        // The lead PM manages a project of B but is not in B: B's links are workspace data they cannot read
        // (ST-1's GET …/strategies is WorkspaceLevelAccess), so choosing B shows no plan.
        var w = await BuildWorldAsync();
        var (dash, _) = await DashboardForAsync(w.LeadPm.UserId, StrategyKeys);
        var open = await GetAsync($"/api/dashboards/{dash}/data", w.LeadPm);
        open["workspaces"]!.AsArray().Select(o => o!["id"]!.GetValue<Guid>()).Should().Contain(w.B);
        PlansOf(open).Should().Contain(w.PlanY, "unlinked: their strategic scope as before");

        var b = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={w.B}", w.LeadPm);
        ShowsTheEmptyState(b, "B is theirs through a project role only");
        b.ToJsonString().Should().NotContain($"Plan Y {w.Suffix}");
    }

    // ── Unlinked and nothing chosen: as before ───────────────────────────────

    /// <summary>
    /// The production role combinations of active users on 2026-12-10 (1,690 people, read from ActionsCenter); the
    /// first role of each is one the test host seeds (the user signs in with it; SVP exists only in production, with no
    /// grants).
    /// </summary>
    public static TheoryData<string[]> ProductionCombinations => new()
    {
        { ["Team Member"] }, { ["Admin", "Team Member"] }, { ["Admin"] }, { ["Project Manager", "Team Member"] },
        { ["Team Member", "SVP"] }, { ["Admin", "Project Manager"] }, { ["Admin", "Project Manager", "Workspace Admin"] },
        { ["Admin", "Workspace Admin"] }, { ["Project Manager"] }, { ["Project Manager", "Team Member", "VP"] },
    };

    /// <summary>
    /// The Strategy system dashboard, unlinked, with no workspace chosen, in a world where workspaces have strategy links:
    /// every widget's data is the slice of today's <c>/api/dashboard/strategy</c> (computed without a narrowing) and says
    /// nothing of links. Grants are the test host's defaults; the live capture repeats it with production's grants against
    /// the code of before.
    /// </summary>
    [Theory]
    [MemberData(nameof(ProductionCombinations))]
    public async Task The_strategy_system_dashboard_unlinked_and_unchosen_answers_as_before(string[] roles)
    {
        var w = await BuildWorldAsync();
        var s = await SignInAsync($"db2.{string.Join("-", roles).Replace(" ", "")}.{w.Suffix}", roles[0]);
        using (var scope = Factory.Services.CreateScope())
        {
            var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = (await users.FindByIdAsync(s.UserId))!;
            foreach (var role in roles.Skip(1))
            {
                if (!await roleManager.RoleExistsAsync(role)) await roleManager.CreateAsync(new IdentityRole(role));   // SVP: no grants
                (await users.AddToRoleAsync(user, role)).Succeeded.Should().BeTrue(role);
            }
        }

        var mine = (await GetAsync("/api/dashboards/mine", s)).AsArray();
        var strategy = mine.SingleOrDefault(d => d!["systemKey"]?.GetValue<string>() == "strategy");
        if (strategy is null || Arr(strategy, "widgets").Count == 0)
        {
            (await StatusAsync(HttpMethod.Get, "/api/dashboard/strategy", s)).Should().Be(HttpStatusCode.Forbidden, "no Strategy page before either");
            return;
        }
        Arr(strategy, "widgets").Select(x => x!["workspaceFilter"]!.GetValue<string>()).Should().OnlyContain(f => f == "follows");

        var id = strategy["id"]!.GetValue<Guid>();
        var batchBody = await BodyAsync($"/api/dashboards/{id}/data", s);
        batchBody.Should().NotContain("noLinkedStrategy");
        var batch = JsonNode.Parse(batchBody)!["data"]!;
        var today = await GetAsync("/api/dashboard/strategy", s);

        foreach (var entry in batch["widgets"]!.AsArray())
        {
            var key = entry!["widgetKey"]!.GetValue<string>();
            var data = entry["data"]!;
            if (key == "strategy.stats") { JsonNode.DeepEquals(data, today).Should().BeTrue(key); continue; }
            foreach (var (property, value) in data.AsObject())
                JsonNode.DeepEquals(value, today[property]).Should().BeTrue($"{key}.{property}");
        }
        PlansOf(batch).Should().Contain([w.PlanX, w.PlanY], "links narrow nothing on an unlinked dashboard");
    }

    // ── Hidden = unknown ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_private_workspaces_link_adds_nothing_for_an_outsider_and_its_plan_is_never_named()
    {
        var w = await BuildWorldAsync();
        var (withP, withPIds) = await DashboardForAsync(w.Admin.UserId, StrategyKeys, links: [w.A, w.P]);
        var (onlyA, onlyAIds) = await DashboardForAsync(w.Admin.UserId, StrategyKeys, links: [w.A]);
        var (open, openIds) = await DashboardForAsync(w.Admin.UserId, StrategyKeys);
        var madeUp = Guid.NewGuid();

        // A + private P = A alone, widget by widget.
        var ap = await GetAsync($"/api/dashboards/{withP}/data", w.Admin);
        var a = await GetAsync($"/api/dashboards/{onlyA}/data", w.Admin);
        foreach (var key in StrategyKeys)
            DataOf(ap, key)!.ToJsonString().Should().Be(DataOf(a, key)!.ToJsonString(), $"{key}: A + private P vs A");
        ap.ToJsonString().Should().NotContain(w.PlanZName).And.NotContain($"KPI Z {w.Suffix}").And.NotContain(w.P.ToString());

        // P chosen = a made-up id chosen, byte for byte, on every route.
        foreach (var (board, ids) in new[] { (open, openIds), (withP, withPIds), (onlyA, onlyAIds) })
        {
            var asHidden = await BodyAsync($"/api/dashboards/{board}/data?workspaceId={w.P}", w.Admin);
            asHidden.Should().Be(await BodyAsync($"/api/dashboards/{board}/data?workspaceId={madeUp}", w.Admin));
            asHidden.Should().NotContain(w.PlanZName).And.NotContain(w.P.ToString());
            ShowsTheEmptyState(JsonNode.Parse(asHidden)!["data"]!, "a hidden workspace is chosen");
            foreach (var key in StrategyKeys)
                (await BodyAsync($"/api/dashboards/{board}/widgets/{ids[key]}/data?workspaceId={w.P}", w.Admin))
                    .Should().Be(await BodyAsync($"/api/dashboards/{board}/widgets/{ids[key]}/data?workspaceId={madeUp}", w.Admin), key);
            foreach (var kpi in new[] { w.KpiZ, w.KpiX })
            {
                var hidden = await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}/widgets/{ids["strategy.kpis-weakest"]}/kpis/{kpi}/measures?workspaceId={w.P}", w.Admin);
                var unknown = await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}/widgets/{ids["strategy.kpis-weakest"]}/kpis/{kpi}/measures?workspaceId={madeUp}", w.Admin);
                hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
                unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
                (await hidden.Content.ReadAsStringAsync()).Should().Be(await unknown.Content.ReadAsStringAsync());
            }
        }

        // Someone who sees P gets its plan through the link (PMO Analyst: every org unit in scope; a member of P).
        var insider = await SignInAsync($"db2.insider.{w.Suffix}", AppRoles.PmoAnalyst);
        await AddMemberAsync(w.P, insider);
        var (theirs, _) = await DashboardForAsync(insider.UserId, StrategyKeys, links: [w.A, w.P]);
        PlansOf(await GetAsync($"/api/dashboards/{theirs}/data", insider)).Should().BeEquivalentTo([w.PlanX, w.PlanZ]);
        PlansOf(await GetAsync($"/api/dashboards/{theirs}/data?workspaceId={w.P}", insider)).Should().Equal(w.PlanZ);
    }

    // ── Figure = drill-down, with and without a workspace chosen ─────────────

    /// <summary>
    /// Every strategy figure against the list its drill-down opens: the rows lists from the widget's own data (the drawer
    /// lists exactly those), each KPI's targets and actuals through the KPI level with the same workspace, each strategic
    /// project's milestones and their items through the widget's routes. Returns how many comparisons it made.
    /// </summary>
    private async Task<int> FiguresEqualDrillsAsync(Guid dash, Dictionary<string, Guid> ids, Session s, Guid? workspace)
    {
        var batch = await GetAsync($"/api/dashboards/{dash}/data?{Q(workspace)}", s);
        var n = 0;
        int Equal(int actual, int expected, string what) { actual.Should().Be(expected, $"{what} (workspace {workspace})"); return 1; }

        async Task KpiLevels(string key, JsonArray kpis)
        {
            foreach (var k in kpis)
            {
                var m = await GetAsync($"/api/dashboards/{dash}/widgets/{ids[key]}/kpis/{k!["id"]}/measures?year={batch["year"]}&{Q(workspace)}", s);
                // A list the caller may not open is null with the reason (D-5); the drawer then says so instead.
                if (m["targets"] is JsonArray targets) n += Equal(targets.Count, Int(k, "targetCount"), $"{key}: targets of {k["name"]}");
                if (m["actuals"] is JsonArray actuals) n += Equal(actuals.Count, Int(k, "actualCount"), $"{key}: actuals of {k["name"]}");
            }
        }

        async Task ProjectLevels(string key, JsonArray projects)
        {
            foreach (var p in projects)
            {
                var url = $"/api/dashboards/{dash}/widgets/{ids[key]}/projects/{p!["id"]}/milestones?{Q(workspace)}";
                if (await StatusAsync(HttpMethod.Get, url, s) == HttpStatusCode.Forbidden) continue;   // no Milestones.View: the drawer says so
                var milestones = Arr(await GetAsync(url, s), "milestones");
                n += Equal(milestones.Count, Int(p, "milestonesTotal"), $"{key}: milestones of {p["code"]}");
                foreach (var ms in milestones)
                    n += Equal(Int(await GetAsync($"/api/dashboards/{dash}/widgets/{ids[key]}/items?pageSize=1&projectId={p["id"]}&milestoneId={ms!["id"]}&{Q(workspace)}", s), "totalCount"),
                        Int(ms, "actionCount"), $"{key}: items of {ms["name"]}");
            }
        }

        var stats = DataOf(batch, "strategy.stats");
        var kpiRows = Arr(stats, "kpiRows");
        n += Equal(Arr(stats, "planRows").Count, Int(stats, "plans"), "strategy.stats: plans");
        n += Equal(Arr(stats, "objectiveRows").Count, Int(stats, "objectives"), "strategy.stats: objectives");
        n += Equal(kpiRows.Count, Int(stats, "kpis"), "strategy.stats: KPIs");
        n += Equal(kpiRows.Count(k => k!["achievement"] is not null), Int(stats, "kpisWithData"), "strategy.stats: KPIs reporting");
        n += Equal(Arr(stats, "projectRows").Count, Int(stats, "strategicProjects"), "strategy.stats: strategic projects");
        await KpiLevels("strategy.stats", kpiRows);
        await ProjectLevels("strategy.stats", Arr(stats, "projectRows"));

        foreach (var key in new[] { "strategy.kpi-health", "strategy.kpis-weakest" })
            await KpiLevels(key, Arr(DataOf(batch, key), "kpiRows"));

        var objectives = DataOf(batch, "strategy.objectives-ranked");
        foreach (var o in Arr(objectives, "objectiveRows"))
            n += Equal(Arr(objectives, "kpiRows").Count(k => k!["objectiveId"]!.GetValue<Guid>() == o!["id"]!.GetValue<Guid>()), Int(o, "kpiCount"), $"KPIs of {o!["code"]}");
        await KpiLevels("strategy.objectives-ranked", Arr(objectives, "kpiRows"));

        await ProjectLevels("strategy.projects", Arr(DataOf(batch, "strategy.projects"), "projectRows"));

        foreach (var p in Arr(DataOf(batch, "strategy.plans"), "planRows"))
        {
            var plan = p!["id"]!.GetValue<Guid>();
            n += Equal(Arr(stats, "objectiveRows").Count(o => o!["planId"]!.GetValue<Guid>() == plan), Int(p, "objectiveCount"), $"objectives of {p["name"]}");
            n += Equal(kpiRows.Count(k => k!["planId"]!.GetValue<Guid>() == plan), Int(p, "kpiCount"), $"KPIs of {p["name"]}");
        }
        return n;
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("seout")]
    [InlineData("wsadmin")]
    public async Task Every_strategy_figure_equals_its_drilldown_with_and_without_a_workspace_down_to_targets_and_actuals(string persona)
    {
        var w = await BuildWorldAsync();
        var s = persona switch { "admin" => w.Admin, "seout" => w.SeOut, _ => w.WsAdmin };
        if (persona == "seout") { await AddMemberAsync(w.A, s); await AddMemberAsync(w.B, s); }
        if (persona == "wsadmin") await AddMemberAsync(w.B, s);
        var (linked, linkedIds) = await DashboardForAsync(s.UserId, StrategyKeys, links: [w.A, w.B]);
        var (open, openIds) = await DashboardForAsync(s.UserId, StrategyKeys);

        var compared = 0;
        foreach (var ws in new Guid?[] { null, w.A, w.B })
        {
            compared += await FiguresEqualDrillsAsync(linked, linkedIds, s, ws);
            compared += await FiguresEqualDrillsAsync(open, openIds, s, ws);
        }
        compared.Should().BeGreaterThan(20);

        // A KPI outside the figures is not reachable through the KPI level, chosen workspace or not.
        (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{linked}/widgets/{linkedIds["strategy.kpi-health"]}/kpis/{w.KpiY}/measures?workspaceId={w.A}", s))
            .Should().Be(HttpStatusCode.NotFound, "KPI Y is of B's plan, not A's");
        if (persona == "admin")
        {
            var x = await GetAsync($"/api/dashboards/{linked}/widgets/{linkedIds["strategy.kpi-health"]}/kpis/{w.KpiX}/measures?workspaceId={w.A}", s);
            (Arr(x, "targets").Count, Arr(x, "actuals").Count).Should().Be((1, 1), "KPI X's target and approved actual");
        }
    }

    // ── The builder's preview ────────────────────────────────────────────────

    [Fact]
    public async Task The_preview_applies_the_rule_to_the_drafts_links()
    {
        var w = await BuildWorldAsync();
        async Task<JsonNode> PreviewAsync(Guid[] links)
        {
            var response = await SendAsync(HttpMethod.Post, "/api/admin/dashboards/preview", w.Admin, new
            {
                name = "DB-2 preview", isActive = true, sortOrder = 0, workspaceIds = links, assignments = Array.Empty<object>(),
                widgets = new[] { new { widgetKey = "strategy.plans", colSpan = 3, isVisible = true, audience = Array.Empty<object>(), workspaceIds = Array.Empty<Guid>() } },
            });
            var text = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(HttpStatusCode.OK, text);
            return JsonNode.Parse(text)!["data"]!["widgets"]![0]!["data"]!;
        }

        Ids(await PreviewAsync([w.A]), "planRows").Should().Equal(w.PlanX);
        Ids(await PreviewAsync([w.A, w.B]), "planRows").Should().BeEquivalentTo([w.PlanX, w.PlanY]);
        var withP = await PreviewAsync([w.A, w.P]);
        Ids(withP, "planRows").Should().Equal(w.PlanX);
        withP.ToJsonString().Should().NotContain(w.PlanZName);
        Ids(await PreviewAsync([]), "planRows").Should().Contain([w.PlanX, w.PlanY, w.PlanZ], "no link: the whole scope as before");
    }
}
