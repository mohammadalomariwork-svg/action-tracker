using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-2 through the real pipeline. Under no workspace link every widget equals
/// today's endpoint for the same person (Admin, workspace admin, plain member, lead PM of a
/// project outside their workspaces, project-only person in a private workspace, Strategy
/// Editors inside and outside a plan's subtree). Under a link every figure equals the same
/// figure over only the linked workspaces and the drill-down's row count; a linked private
/// workspace the viewer cannot see contributes nothing. The data routes answer 404 for what
/// is not shown and 403 (with the reason) for a missing widget permission.
/// </summary>
public class DashboardWidgetDataIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public DashboardWidgetDataIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly string[] AllKeys = WidgetCatalog.All.Select(d => d.Key).ToArray();
    private static readonly int Done = (int)ActionStatus.Done;

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<JsonNode?> DataAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url}: {body}");
        return JsonNode.Parse(body)!["data"];
    }

    private static void Same(JsonNode? actual, JsonNode? expected, string what) =>
        JsonNode.DeepEquals(actual, expected).Should().BeTrue(
            $"{what} should equal today's figure.\nwidget:   {actual?.ToJsonString()}\nexpected: {expected?.ToJsonString()}");

    private static Session Persona(World w, string name) => name switch
    {
        "admin"       => w.Admin,
        "wsadmin"     => w.WsAdmin,
        "member"      => w.Member,
        "leadpm"      => w.LeadPm,
        "projectonly" => w.ProjectOnly,
        "sein"        => w.SeIn,
        "seout"       => w.SeOut,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    /// <summary>Today's endpoint behind a widget; Whole = the widget's data is that endpoint's data.</summary>
    private static (string Url, bool Whole)? SourceOf(string key, int? year = null) => !ProviderKeys.Contains(key) ? null : key switch
    {
        "actions.my-actions" => ("/api/dashboard/my-actions", true),
        "actions.recent"     => ("/api/action-items?pageNumber=1&pageSize=5&sortBy=createdAt&sortDescending=true", true),
        "projects.portfolio" => ("/api/workspaces/summary", true),
        "strategy.stats"     => ($"/api/dashboard/strategy?year={year ?? DateTime.UtcNow.Year}", true),
        "actions.by-tag" or "projects.behind-baseline" => null,             // new — checked on their own
        "staff.on-time-ranking" or "staff.overdue-by-person" or "staff.scorecard" => null,   // D-5 — StaffPerformanceIntegrationTests
        _ when key.StartsWith("risks.")    => null,
        _ when key.StartsWith("actions.") || key.StartsWith("staff.") => ("/api/dashboard/action-items", false),
        _ when key.StartsWith("projects.") => ("/api/dashboard/projects", false),
        _ when key.StartsWith("strategy.") => ($"/api/dashboard/strategy?year={year ?? DateTime.UtcNow.Year}", false),
        _ => null,
    };

    /// <summary>Properties a widget adds to today's data.</summary>
    private static readonly Dictionary<string, string[]> Added = new()
    {
        ["projects.by-classification"] = ["groups"],
    };

    private static List<JsonObject> Entries(JsonNode? batch) =>
        batch!["widgets"]!.AsArray().Select(x => x!.AsObject()).ToList();

    private static JsonNode? DataOf(JsonNode? batch, string key) =>
        Entries(batch).Single(e => e["widgetKey"]!.GetValue<string>() == key)["data"];

    private static bool Has(JsonNode? batch, string key) =>
        Entries(batch).Any(e => e["widgetKey"]!.GetValue<string>() == key);

    private static int Int(JsonNode? node, string property) => node![property]!.GetValue<int>();

    /// <summary>A slice key as a query value ("90+" must not arrive as "90 ").</summary>
    private static string Q(JsonNode? key) => Uri.EscapeDataString(key!.GetValue<string>());

    private async Task<int> ItemsAsync(Guid dashboard, Guid widget, Session s, string query = "") =>
        Int(await DataAsync($"/api/dashboards/{dashboard}/widgets/{widget}/items?pageSize=1&{query}", s), "totalCount");

    // ── Parity under no link ─────────────────────────────────────────────────

    [Theory]
    [InlineData("admin")]
    [InlineData("wsadmin")]
    [InlineData("member")]
    [InlineData("leadpm")]
    [InlineData("projectonly")]
    [InlineData("sein")]
    [InlineData("seout")]
    public async Task Under_no_link_every_widget_equals_todays_endpoint_for_the_same_person(string persona)
    {
        var w = await BuildWorldAsync();
        var s = Persona(w, persona);
        var (dash, ids) = await DashboardForAsync(s.UserId, AllKeys);

        var shown = (await DataAsync($"/api/dashboards/{dash}", s))!["widgets"]!.AsArray()
            .Select(x => x!["id"]!.GetValue<Guid>()).ToList();
        var batch = await DataAsync($"/api/dashboards/{dash}/data", s);
        Int(batch, "year").Should().Be(DateTime.UtcNow.Year);
        var entries = Entries(batch);
        entries.Select(e => e["widgetId"]!.GetValue<Guid>()).Should().Equal(shown, "the batch holds exactly the widgets shown, in order");

        var endpoints = new Dictionary<string, JsonNode?>();
        async Task<JsonNode?> Endpoint(string url)
        {
            if (!endpoints.TryGetValue(url, out var node)) endpoints[url] = node = await DataAsync(url, s);
            return node;
        }

        var compared = 0;
        foreach (var e in entries)
        {
            var key = e["widgetKey"]!.GetValue<string>();
            Same(await DataAsync($"/api/dashboards/{dash}/widgets/{ids[key]}/data", s), e, $"{key} (single route vs batch)");

            var data = e["data"];
            if (PortfolioKeys.Contains(key))
            {
                // W-1: a portfolio widget — no endpoint of before; its figures are checked against its lists elsewhere.
                data.Should().NotBeNull(key);
                e["note"].Should().BeNull(key);
                continue;
            }
            if (!ProviderKeys.Contains(key))
            {
                data.Should().BeNull();
                e["note"]!.GetValue<string>().Should().Be(WidgetDataService.NoDataYet);
                continue;
            }
            e["note"].Should().BeNull();
            if (SourceOf(key) is not { } source) continue;

            var expected = await Endpoint(source.Url);
            if (source.Whole)
                Same(data, expected, key);
            else
                foreach (var (property, value) in data!.AsObject())
                {
                    if (Added.TryGetValue(key, out var added) && added.Contains(property)) continue;
                    expected!.AsObject().ContainsKey(property).Should().BeTrue($"{key}.{property} is a property of {source.Url}");
                    Same(value, expected[property], $"{key}.{property}");
                }
            if (key == "staff.team-activity")
                Same(data!["team"], await Endpoint("/api/dashboard/team-activity"), "staff.team-activity vs /api/dashboard/team-activity");
            compared++;
        }
        compared.Should().BeGreaterThan(0);

        // Not shown although assigned: only a missing permission — 403 with the reason, and today's endpoint refuses too.
        foreach (var key in AllKeys.Where(k => !Has(batch, k)))
        {
            var response = await SendAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{ids[key]}/data", s);
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden, key);
            (await MessageAsync(response)).Should().Contain(WidgetCatalog.Find(key)!.RequiredPermission);
            if (SourceOf(key) is { } source)
                (await StatusAsync(HttpMethod.Get, source.Url, s)).Should().Be(HttpStatusCode.Forbidden, $"{key}: {source.Url}");
        }
    }

    [Fact]
    public async Task Admin_with_ManagementDashboard_View_is_shown_every_widget_each_with_data()
    {
        var w = await BuildWorldAsync();
        await GrantViewAsync(w.Admin, PermissionCatalogSeeder.AreaManagementDashboard, "ManagementDashboard");
        var (dash, _) = await DashboardForAsync(w.Admin.UserId, AllKeys);
        var batch = await DataAsync($"/api/dashboards/{dash}/data", w.Admin);

        Entries(batch).Select(e => e["widgetKey"]!.GetValue<string>()).Should().Equal(AllKeys);
        ProviderKeys.Concat(PortfolioKeys).Should().BeEquivalentTo(AllKeys, "every catalogue key has a provider since D-5");
        Entries(batch).Where(e => e["data"] is null || e["note"] is not null || e["failed"]!.GetValue<bool>())
            .Select(e => e["widgetKey"]!.GetValue<string>()).Should().BeEmpty();
    }

    // ── The new widgets ──────────────────────────────────────────────────────

    [Theory]
    [InlineData("admin")]
    [InlineData("wsadmin")]
    [InlineData("member")]
    [InlineData("leadpm")]
    [InlineData("projectonly")]
    public async Task Each_tag_count_equals_its_drilldown_and_a_private_tag_is_never_named_to_someone_outside_it(string persona)
    {
        var w = await BuildWorldAsync();
        var s = Persona(w, persona);
        var (dash, ids) = await DashboardForAsync(s.UserId, ["actions.by-tag"]);
        var tags = DataOf(await DataAsync($"/api/dashboards/{dash}/data", s), "actions.by-tag")!["tags"]!.AsArray();

        foreach (var tag in tags)
        {
            var id = tag!["tagId"]!.GetValue<Guid>();
            (await ItemsAsync(dash, ids["actions.by-tag"], s, $"tagIds={id}")).Should().Be(Int(tag, "total"));
            (await ItemsAsync(dash, ids["actions.by-tag"], s, $"tagIds={id}&openOnly=true")).Should().Be(Int(tag, "open"));
            (await ItemsAsync(dash, ids["actions.by-tag"], s, $"tagIds={id}&overdueOnly=true")).Should().Be(Int(tag, "overdue"));
            (await ItemsAsync(dash, ids["actions.by-tag"], s, $"tagIds={id}&status={Done}")).Should().Be(Int(tag, "completed"));
        }

        var names = tags.Select(t => t!["name"]!.GetValue<string>()).ToList();
        names.Should().NotContain($"secret-{w.Suffix}").And.NotContain($"stray-{w.Suffix}");
        if (persona is "admin" or "wsadmin" or "member")
        {
            var urgent = tags.Single(t => t!["tagId"]!.GetValue<Guid>() == w.TagA)!;
            (Int(urgent, "total"), Int(urgent, "open"), Int(urgent, "overdue")).Should().Be((2, 2, 1));
        }
        else
            names.Should().NotContain($"urgent-{w.Suffix}");
    }

    [Fact]
    public async Task The_member_of_a_private_workspace_sees_its_tag()
    {
        var w = await BuildWorldAsync();
        var (dash, _) = await DashboardForAsync(w.PMember.UserId, ["actions.by-tag"]);
        var tags = DataOf(await DataAsync($"/api/dashboards/{dash}/data", w.PMember), "actions.by-tag")!["tags"]!.AsArray();
        tags.Select(t => t!["name"]!.GetValue<string>()).Should().Equal($"secret-{w.Suffix}");
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("member")]
    [InlineData("leadpm")]
    [InlineData("projectonly")]
    public async Task Classification_groups_cover_exactly_the_project_rows(string persona)
    {
        var w = await BuildWorldAsync();
        var s = Persona(w, persona);
        var (dash, _) = await DashboardForAsync(s.UserId, ["projects.by-classification"]);
        var data = DataOf(await DataAsync($"/api/dashboards/{dash}/data", s), "projects.by-classification")!;

        var rows = data["projects"]!.AsArray().Select(p => p!["id"]!.GetValue<Guid>()).ToList();
        var grouped = data["groups"]!.AsArray().SelectMany(g => g!["projectIds"]!.AsArray().Select(x => x!.GetValue<Guid>())).ToList();
        grouped.Should().BeEquivalentTo(rows, "every row in exactly one group");
        data["groups"]!.AsArray().Sum(g => Int(g, "total")).Should().Be(rows.Count);
        if (rows.Contains(w.ProjA))
            data["groups"]!.AsArray().Single(g => g!["projectIds"]!.AsArray().Any(x => x!.GetValue<Guid>() == w.ProjA))!
                ["name"]!.GetValue<string>().Should().Be($"Capital {w.Suffix}");
    }

    [Theory]
    [InlineData("admin", true, true)]
    [InlineData("member", true, false)]
    [InlineData("leadpm", false, true)]
    [InlineData("projectonly", false, false)]
    public async Task Risks_are_every_status_but_Closed_highest_score_first_within_the_viewers_projects(
        string persona, bool seesA, bool seesB)
    {
        var w = await BuildWorldAsync();
        var s = Persona(w, persona);
        var (dash, _) = await DashboardForAsync(s.UserId, ["risks.by-rating", "risks.top-open"]);
        var batch = await DataAsync($"/api/dashboards/{dash}/data", s);
        if (!Has(batch, "risks.top-open")) { persona.Should().NotBe("admin"); return; }   // no Projects.View

        var mine = DataOf(batch, "risks.top-open")!["risks"]!.AsArray()
            .Where(r => r!["title"]!.GetValue<string>().EndsWith(w.Suffix))
            .Select(r => r!["title"]!.GetValue<string>()).ToList();
        var expected = new List<string>();
        if (seesA) expected.Add($"Supplier {w.Suffix}");
        if (seesB) expected.Add($"Budget {w.Suffix}");
        mine.Should().Equal(expected);

        var byRating = DataOf(batch, "risks.by-rating")!;
        byRating["byRating"]!.AsArray().Sum(x => Int(x, "count")).Should().Be(Int(byRating, "total"));
        Int(byRating, "total").Should().Be(Int(DataOf(batch, "risks.top-open"), "total"));
    }

    [Theory]
    [InlineData("admin", true)]
    [InlineData("member", true)]
    [InlineData("leadpm", false)]
    public async Task Behind_baseline_lists_under_way_projects_and_open_milestones_that_slipped(string persona, bool seesA)
    {
        var w = await BuildWorldAsync();
        var s = Persona(w, persona);
        var (dash, _) = await DashboardForAsync(s.UserId, ["projects.behind-baseline"]);
        var data = DataOf(await DataAsync($"/api/dashboards/{dash}/data", s), "projects.behind-baseline")!;

        var projects = data["projects"]!.AsArray().Select(p => p!["id"]!.GetValue<Guid>()).ToList();
        var milestones = data["milestones"]!.AsArray()
            .Where(m => m!["projectId"]!.GetValue<Guid>() == w.ProjA).Select(m => m!["name"]!.GetValue<string>()).ToList();
        projects.Should().NotContain(w.ProjA2, "a Completed project is not under way");
        if (seesA)
        {
            projects.Should().Contain(w.ProjA);
            milestones.Should().Equal($"late {w.Suffix}");   // not "done" (Completed), not "even" (no slip), not "soon" (no baseline)
        }
        else
        {
            projects.Should().NotContain(w.ProjA);
            milestones.Should().BeEmpty();
        }
    }

    // ── Linked scope ─────────────────────────────────────────────────────────

    [Fact]
    public async Task A_link_gives_every_figure_over_the_linked_workspace_alone()
    {
        var w = await BuildWorldAsync();
        var (linked, _) = await DashboardForAsync(w.Admin.UserId, AllKeys, links: [w.A]);
        var (reference, _) = await DashboardForAsync(w.RefA.UserId, AllKeys);   // RefA sees workspace A and nothing else
        var actual = await DataAsync($"/api/dashboards/{linked}/data", w.Admin);
        var expected = await DataAsync($"/api/dashboards/{reference}/data", w.RefA);

        var compared = new List<string>();
        foreach (var key in ProviderKeys.Where(k => Has(expected, k)))
        {
            if (key == "actions.my-actions") continue;   // the viewer's own items — see the drill-down test
            if (key == "actions.recent")
            {
                Int(DataOf(actual, key), "totalCount").Should().Be(Int(DataOf(expected, key), "totalCount"));
                DataOf(actual, key)!["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()).Should()
                    .Equal(DataOf(expected, key)!["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()));
            }
            else
                Same(DataOf(actual, key), DataOf(expected, key), $"{key} linked to A");
            compared.Add(key);
        }
        compared.Should().Contain(["actions.stats", "actions.by-workspace", "staff.workload", "projects.stats",
            "projects.milestones", "projects.behind-baseline", "strategy.stats", "risks.top-open", "actions.by-tag", "actions.recent"]);
        Int(DataOf(actual, "actions.stats"), "total").Should().Be(7, "the seven items of workspace A");
    }

    [Fact]
    public async Task Strategy_keeps_plans_objectives_and_KPIs_on_their_org_unit_scope_and_narrows_only_its_projects()
    {
        var w = await BuildWorldAsync();
        var keys = new[] { "strategy.stats" };
        var (none, _) = await DashboardForAsync(w.Admin.UserId, keys);
        var (toA, _) = await DashboardForAsync(w.Admin.UserId, keys, links: [w.A]);
        var (toB, _) = await DashboardForAsync(w.Admin.UserId, keys, links: [w.B]);
        var all = DataOf(await DataAsync($"/api/dashboards/{none}/data", w.Admin), "strategy.stats")!;
        var a = DataOf(await DataAsync($"/api/dashboards/{toA}/data", w.Admin), "strategy.stats")!;
        var b = DataOf(await DataAsync($"/api/dashboards/{toB}/data", w.Admin), "strategy.stats")!;

        foreach (var property in new[] { "plans", "objectives", "kpis", "kpisWithData", "planRows", "kpiRows", "avgAchievement", "actualsPendingApproval", "actualsByStatus" })
        {
            Same(a[property], all[property], $"{property} linked to A");
            Same(b[property], all[property], $"{property} linked to B");
        }

        // Objective rows: the objective and its KPIs as today; their project figures count the linked projects only.
        string[] projectParts = ["projectCount", "projectsCompleted", "avgProjectProgress"];
        JsonArray WithoutProjects(JsonNode node) => new(node["objectiveRows"]!.AsArray()
            .Select(r => { var o = r!.DeepClone().AsObject(); foreach (var p in projectParts) o.Remove(p); return (JsonNode?)o; }).ToArray());
        Same(WithoutProjects(a), WithoutProjects(all), "objective rows without their project figures (A)");
        Same(WithoutProjects(b), WithoutProjects(all), "objective rows without their project figures (B)");
        foreach (var (node, link) in new[] { (a, "A"), (b, "B"), (all, "none") })
            foreach (var row in node["objectiveRows"]!.AsArray())
            {
                var objective = row!["id"]!.GetValue<Guid>();
                Int(row, "projectCount").Should().Be(node["projectRows"]!.AsArray()
                    .Count(p => p!["strategicObjectiveId"]?.GetValue<Guid>() == objective), $"objective {objective}, link {link}");
            }
        Int(a, "strategicProjects").Should().Be(a["projectRows"]!.AsArray().Count);

        a["projectRows"]!.AsArray().Select(p => p!["id"]!.GetValue<Guid>()).Should().Equal(w.ProjA);
        b["projectRows"]!.AsArray().Should().BeEmpty();
        all["projectRows"]!.AsArray().Select(p => p!["id"]!.GetValue<Guid>()).Should().Contain(w.ProjA);
    }

    [Fact]
    public async Task A_linked_private_workspace_the_viewer_cannot_see_contributes_nothing()
    {
        var w = await BuildWorldAsync();
        await GrantViewAsync(w.Admin, PermissionCatalogSeeder.AreaManagementDashboard, "ManagementDashboard");   // the D-5 staff widgets too
        var (withP, _) = await DashboardForAsync(w.Admin.UserId, AllKeys, links: [w.A, w.P]);
        var (onlyA, _) = await DashboardForAsync(w.Admin.UserId, AllKeys, links: [w.A]);
        var (onlyP, _) = await DashboardForAsync(w.Admin.UserId, AllKeys, links: [w.P]);
        var (none, _) = await DashboardForAsync(w.Admin.UserId, AllKeys);
        var ap = await DataAsync($"/api/dashboards/{withP}/data", w.Admin);
        var a = await DataAsync($"/api/dashboards/{onlyA}/data", w.Admin);
        var p = await DataAsync($"/api/dashboards/{onlyP}/data", w.Admin);
        var all = await DataAsync($"/api/dashboards/{none}/data", w.Admin);

        foreach (var key in ProviderKeys) Same(DataOf(ap, key), DataOf(a, key), $"{key}: A + private P vs A");

        Int(DataOf(p, "actions.stats"), "total").Should().Be(0);
        Int(DataOf(p, "actions.my-actions"), "total").Should().Be(0);
        Int(DataOf(p, "actions.recent"), "totalCount").Should().Be(0);
        Int(DataOf(p, "projects.stats"), "total").Should().Be(0);
        Int(DataOf(p, "projects.portfolio"), "totalWorkspaces").Should().Be(0);
        Int(DataOf(p, "risks.top-open"), "total").Should().Be(0);
        DataOf(p, "staff.scorecard")!["people"]!.AsArray().Should().BeEmpty();
        DataOf(p, "actions.by-tag")!["tags"]!.AsArray().Should().BeEmpty();
        DataOf(p, "strategy.projects")!["projectRows"]!.AsArray().Should().BeEmpty();
        Same(DataOf(p, "strategy.plans"), DataOf(all, "strategy.plans"), "plans are not narrowed");
    }

    [Fact]
    public async Task A_project_only_person_keeps_their_project_inside_a_link_to_its_workspace_and_nothing_elsewhere()
    {
        var w = await BuildWorldAsync();
        var s = w.ProjectOnly;
        var (none, _) = await DashboardForAsync(s.UserId, AllKeys);
        var (toP, _) = await DashboardForAsync(s.UserId, AllKeys, links: [w.P]);
        var (toA, _) = await DashboardForAsync(s.UserId, AllKeys, links: [w.A]);
        var all = await DataAsync($"/api/dashboards/{none}/data", s);
        var p = await DataAsync($"/api/dashboards/{toP}/data", s);
        var a = await DataAsync($"/api/dashboards/{toA}/data", s);

        Int(DataOf(all, "actions.stats"), "total").Should().Be(2, "the two items of the project they view");
        foreach (var key in ProviderKeys.Where(k => Has(all, k)))
            Same(DataOf(p, key), DataOf(all, key), $"{key}: linked to their project's workspace");
        Int(DataOf(a, "actions.stats"), "total").Should().Be(0);
        Int(DataOf(a, "actions.my-actions"), "total").Should().Be(0);
        Int(DataOf(a, "projects.stats"), "total").Should().Be(0);
    }

    [Fact]
    public async Task A_widget_link_narrows_that_widget_only()
    {
        var w = await BuildWorldAsync();
        var (dash, _) = await DashboardForAsync(w.Admin.UserId, ["actions.stats", "actions.status"],
            widgetLinks: new() { ["actions.stats"] = [w.A] });
        var batch = await DataAsync($"/api/dashboards/{dash}/data", w.Admin);
        var today = await DataAsync("/api/dashboard/action-items", w.Admin);

        Int(DataOf(batch, "actions.stats"), "total").Should().Be(7);
        Int(DataOf(batch, "actions.status"), "total").Should().Be(Int(today, "total"));
        Int(today, "total").Should().BeGreaterThan(7);
    }

    // ── Every figure equals its drill-down ───────────────────────────────────

    [Theory]
    [InlineData("admin", "A")]
    [InlineData("admin", "")]
    [InlineData("member", "")]
    [InlineData("member", "A")]
    [InlineData("leadpm", "B")]
    [InlineData("projectonly", "")]
    [InlineData("projectonly", "P")]
    public async Task Every_action_figure_equals_the_row_count_of_its_drilldown(string persona, string link)
    {
        var w = await BuildWorldAsync();
        var s = Persona(w, persona);
        Guid[]? links = link switch { "A" => [w.A], "B" => [w.B], "P" => [w.P], _ => null };
        var keys = new[] { "actions.stats", "actions.status", "actions.by-priority", "actions.by-due", "actions.by-age",
            "actions.by-workspace", "actions.my-actions", "staff.workload" };
        var (dash, ids) = await DashboardForAsync(s.UserId, keys, links: links);
        var batch = await DataAsync($"/api/dashboards/{dash}/data", s);

        async Task Check(string key, string query, int figure, bool mine = false) =>
            (await ItemsAsync(dash, ids[key], s, query + (mine ? "&mine=true" : ""))).Should().Be(figure, $"{key} ?{query}");

        var stats = DataOf(batch, "actions.stats")!;
        await Check("actions.stats", "", Int(stats, "total"));
        await Check("actions.stats", "openOnly=true", Int(stats, "open"));
        await Check("actions.stats", $"status={Done}", Int(stats, "completed"));
        await Check("actions.stats", "overdueOnly=true", Int(stats, "overdue"));
        await Check("actions.stats", "isEscalated=true", Int(stats, "escalated"));
        foreach (var slice in DataOf(batch, "actions.status")!["byStatus"]!.AsArray())
            await Check("actions.status", $"status={Q(slice!["key"])}", Int(slice, "count"));
        foreach (var slice in DataOf(batch, "actions.by-priority")!["byPriority"]!.AsArray())
            await Check("actions.by-priority", $"priority={Q(slice!["key"])}&openOnly=true", Int(slice, "count"));
        foreach (var slice in DataOf(batch, "actions.by-due")!["byDue"]!.AsArray())
            await Check("actions.by-due", $"dueBucket={Q(slice!["key"])}", Int(slice, "count"));
        foreach (var slice in DataOf(batch, "actions.by-age")!["byAge"]!.AsArray())
            await Check("actions.by-age", $"ageBucket={Q(slice!["key"])}", Int(slice, "count"));
        foreach (var row in DataOf(batch, "actions.by-workspace")!["byWorkspace"]!.AsArray())
        {
            var ws = row!["workspaceId"]!.GetValue<Guid>();
            await Check("actions.by-workspace", $"workspaceId={ws}", Int(row, "total"));
            await Check("actions.by-workspace", $"workspaceId={ws}&openOnly=true", Int(row, "open"));
            await Check("actions.by-workspace", $"workspaceId={ws}&overdueOnly=true", Int(row, "overdue"));
            await Check("actions.by-workspace", $"workspaceId={ws}&status={Done}", Int(row, "completed"));
        }
        foreach (var row in DataOf(batch, "staff.workload")!["team"]!.AsArray())
            await Check("staff.workload", $"assigneeId={Q(row!["userId"])}", Int(row, "total"));

        var mine = DataOf(batch, "actions.my-actions")!;
        await Check("actions.my-actions", "", Int(mine, "total"), mine: true);
        await Check("actions.my-actions", "openOnly=true", Int(mine, "open"), mine: true);
        await Check("actions.my-actions", "overdueOnly=true", Int(mine, "overdue"), mine: true);
        await Check("actions.my-actions", $"status={Done}", Int(mine, "completed"), mine: true);
        foreach (var slice in mine["byStatus"]!.AsArray())
            await Check("actions.my-actions", $"status={Q(slice!["key"])}", Int(slice, "count"), mine: true);
        foreach (var slice in mine["byPriority"]!.AsArray())
            await Check("actions.my-actions", $"priority={Q(slice!["key"])}&openOnly=true", Int(slice, "count"), mine: true);
        foreach (var slice in mine["byDue"]!.AsArray())
            await Check("actions.my-actions", $"dueBucket={Q(slice!["key"])}", Int(slice, "count"), mine: true);

        if (persona == "member" && link == "")
            Int(mine, "total").Should().Be(4, "also the item assigned to them in a workspace they do not belong to");
        if (persona == "member" && link == "A")
            Int(mine, "total").Should().Be(3);
    }

    [Fact]
    public async Task A_drilldown_filter_cannot_widen_the_widgets_scope()
    {
        var w = await BuildWorldAsync();
        var (dash, ids) = await DashboardForAsync(w.Admin.UserId, ["actions.stats"], links: [w.A]);
        (await ItemsAsync(dash, ids["actions.stats"], w.Admin, $"workspaceId={w.B}")).Should().Be(0);
        (await ItemsAsync(dash, ids["actions.stats"], w.Admin, "includeDeleted=true")).Should().Be(7);
        (await ItemsAsync(dash, ids["actions.stats"], w.Admin, $"visibleWorkspaceIds={w.B}&roleProjectIds={w.ProjB}")).Should().Be(7);
    }

    // ── Settings and year ────────────────────────────────────────────────────

    [Fact]
    public async Task Settings_change_the_trend_length_and_the_number_of_recent_items()
    {
        var w = await BuildWorldAsync();
        var (dash, _) = await DashboardForAsync(w.Admin.UserId, ["actions.created-vs-completed", "actions.recent"],
            configs: new() { ["actions.created-vs-completed"] = """{"weeks":12}""", ["actions.recent"] = """{"topN":3}""" });
        var batch = await DataAsync($"/api/dashboards/{dash}/data", w.Admin);

        DataOf(batch, "actions.created-vs-completed")!["trend"]!.AsArray().Should().HaveCount(12);
        Same(DataOf(batch, "actions.recent"),
            await DataAsync("/api/action-items?pageNumber=1&pageSize=3&sortBy=createdAt&sortDescending=true", w.Admin), "recent (topN 3)");
        Entries(batch).Single(e => e["widgetKey"]!.GetValue<string>() == "actions.recent")["settings"]!["topN"]!.GetValue<int>().Should().Be(3);
    }

    [Fact]
    public async Task The_year_is_a_request_parameter_and_defaults_to_the_current_year()
    {
        var w = await BuildWorldAsync();
        var last = DateTime.UtcNow.Year - 1;
        var (dash, ids) = await DashboardForAsync(w.Admin.UserId, ["strategy.stats", "strategy.kpi-health"]);

        var batch = await DataAsync($"/api/dashboards/{dash}/data?year={last}", w.Admin);
        Int(batch, "year").Should().Be(last);
        Same(DataOf(batch, "strategy.stats"), await DataAsync($"/api/dashboard/strategy?year={last}", w.Admin), "strategy for last year");
        Same(await DataAsync($"/api/dashboards/{dash}/widgets/{ids["strategy.stats"]}/data?year={last}", w.Admin),
            Entries(batch)[0], "single route with a year");

        var current = DataOf(await DataAsync($"/api/dashboards/{dash}/data", w.Admin), "strategy.stats")!;
        Int(current, "year").Should().Be(DateTime.UtcNow.Year);
        Same(current, await DataAsync("/api/dashboard/strategy", w.Admin), "strategy without a year");
    }

    // ── Errors ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task What_is_not_shown_is_404_on_every_data_route()
    {
        var w = await BuildWorldAsync();
        var (theirs, theirWidgets) = await DashboardForAsync(w.WsAdmin.UserId, ["actions.stats"]);
        var (mine, myWidgets) = await DashboardForAsync(w.Member.UserId, ["actions.stats", "actions.status", "actions.by-due"]);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.DashboardWidgets.SingleAsync(x => x.Id == myWidgets["actions.status"])).IsVisible = false;
            db.DashboardWidgetAudiences.Add(new DashboardWidgetAudience
            {
                Id = Guid.NewGuid(), DashboardWidgetId = myWidgets["actions.by-due"], TargetType = DashboardTargetType.User, TargetId = w.Admin.UserId,
            });
            await db.SaveChangesAsync();
        }

        string[] Routes(Guid d, Guid widget) =>
            [$"/api/dashboards/{d}/widgets/{widget}/data", $"/api/dashboards/{d}/widgets/{widget}/items"];

        foreach (var url in Routes(theirs, theirWidgets["actions.stats"]).Append($"/api/dashboards/{theirs}/data")
                     .Concat(Routes(Guid.NewGuid(), myWidgets["actions.stats"]))
                     .Concat(Routes(mine, Guid.NewGuid()))
                     .Concat(Routes(mine, theirWidgets["actions.stats"]))       // a widget of another dashboard
                     .Concat(Routes(mine, myWidgets["actions.status"]))         // hidden
                     .Concat(Routes(mine, myWidgets["actions.by-due"])))        // audience is someone else
            (await StatusAsync(HttpMethod.Get, url, w.Member)).Should().Be(HttpStatusCode.NotFound, url);

        Entries(await DataAsync($"/api/dashboards/{mine}/data", w.Member)).Select(e => e["widgetKey"]!.GetValue<string>())
            .Should().Equal("actions.stats");
    }

    [Fact]
    public async Task A_missing_widget_permission_is_403_with_the_reason_and_the_batch_leaves_the_widget_out()
    {
        var w = await BuildWorldAsync();
        await RevokeViewAsync(w.WsAdmin, PermissionCatalogSeeder.AreaStrategicPlans, "StrategicPlans");
        var (dash, ids) = await DashboardForAsync(w.WsAdmin.UserId, ["actions.stats", "strategy.stats"]);

        foreach (var url in new[] { $"/api/dashboards/{dash}/widgets/{ids["strategy.stats"]}/data", $"/api/dashboards/{dash}/widgets/{ids["strategy.stats"]}/items" })
        {
            var response = await SendAsync(HttpMethod.Get, url, w.WsAdmin);
            response.StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
            (await MessageAsync(response)).Should().Be("This widget needs the StrategicPlans.View permission.");
        }
        Entries(await DataAsync($"/api/dashboards/{dash}/data", w.WsAdmin)).Select(e => e["widgetKey"]!.GetValue<string>())
            .Should().Equal("actions.stats");
    }

    [Fact]
    public async Task Every_data_route_needs_Dashboard_View_and_a_signed_in_user()
    {
        // strategy.stats needs StrategicPlans.View, which the workspace admin keeps: only the routes' own policy refuses it.
        var w = await BuildWorldAsync();
        var (dash, ids) = await DashboardForAsync(w.WsAdmin.UserId, ["actions.stats", "strategy.stats"]);
        var urls = new List<string> { $"/api/dashboards/{dash}/data" };
        foreach (var widget in ids.Values)
            urls.AddRange([$"/api/dashboards/{dash}/widgets/{widget}/data", $"/api/dashboards/{dash}/widgets/{widget}/items"]);
        foreach (var url in urls)
        {
            (await StatusAsync(HttpMethod.Get, url, null)).Should().Be(HttpStatusCode.Unauthorized, url);
            (await StatusAsync(HttpMethod.Get, url, w.WsAdmin)).Should().Be(HttpStatusCode.OK, url);
        }

        await RevokeViewAsync(w.WsAdmin, PermissionCatalogSeeder.AreaDashboard, "Dashboard");
        foreach (var url in urls)
            (await StatusAsync(HttpMethod.Get, url, w.WsAdmin)).Should().Be(HttpStatusCode.Forbidden, url);
    }

    [Fact]
    public async Task The_tag_filter_of_a_drilldown_needs_ActionItems_View()
    {
        var w = await BuildWorldAsync();
        var (dash, ids) = await DashboardForAsync(w.Member.UserId, ["actions.by-tag"]);
        var url = $"/api/dashboards/{dash}/widgets/{ids["actions.by-tag"]}/items?tagIds={w.TagA}";
        (await ItemsAsync(dash, ids["actions.by-tag"], w.Member, $"tagIds={w.TagA}")).Should().Be(2);

        await RevokeViewAsync(w.Member, PermissionCatalogSeeder.AreaActionItems, "ActionItems");
        var response = await SendAsync(HttpMethod.Get, url, w.Member);
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(response)).Should().Be("You need the ActionItems.View permission to filter by tag.");
        (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{ids["actions.by-tag"]}/items", w.Member))
            .Should().Be(HttpStatusCode.OK, "without the tag filter");
    }
}
