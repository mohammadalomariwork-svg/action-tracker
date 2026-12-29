using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DashboardEntity = ActionTracker.Domain.Entities.Dashboard;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-15 DB-1 — the workspace filter on every dashboard, through the real pipeline:
/// <list type="bullet">
/// <item>the recorded table — for the five standard dashboards and an administrator's dashboard, with a viewer who
/// sees many workspaces, one, and none — of what the page offers: a selector (two or more), the one workspace named
/// (one), nothing (none);</item>
/// <item>every widget says on <c>/mine</c> how it relates to the filter;</item>
/// <item>with a workspace chosen, every widget's figure equals the count of the list its drill-down opens, level by
/// level (table-driven: a row per catalogue key, a new key fails until it has one);</item>
/// <item>a chosen workspace the viewer cannot see is answered exactly like one that does not exist.</item>
/// </list>
/// </summary>
public class DashboardWorkspaceFilterIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public DashboardWorkspaceFilterIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly int Done = (int)ActionStatus.Done;

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<JsonNode> GetAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url}: {body}");
        return JsonNode.Parse(body)!["data"]!;
    }

    private async Task<string> BodyAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url}: {body}");
        return body;
    }

    private static List<Guid> Options(JsonNode batch) =>
        batch["workspaces"]!.AsArray().Select(o => o!["id"]!.GetValue<Guid>()).ToList();

    private static JsonNode? DataOf(JsonNode batch, string key) =>
        batch["widgets"]!.AsArray().Single(e => e!["widgetKey"]!.GetValue<string>() == key)!["data"];

    private static bool Has(JsonNode batch, string key) =>
        batch["widgets"]!.AsArray().Any(e => e!["widgetKey"]!.GetValue<string>() == key);

    private static int Int(JsonNode? node, string property) => node![property]!.GetValue<int>();

    private static JsonArray Arr(JsonNode? node, string property) => node![property]!.AsArray();

    private static string Q(JsonNode? value) => Uri.EscapeDataString(value!.GetValue<string>());

    /// <summary>One dashboard assigned to each of <paramref name="viewers"/>, with the given widgets and links.</summary>
    private async Task<Guid> SharedDashboardAsync(IEnumerable<Session> viewers, IEnumerable<string> keys, Guid[] links)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var d = new DashboardEntity { Id = Guid.NewGuid(), Name = "DB1 " + Unique(), CreatedAt = DateTime.UtcNow };
        d.NormalizedName = d.Name.ToUpperInvariant();
        db.Dashboards.Add(d);
        foreach (var v in viewers)
            db.DashboardAssignments.Add(new DashboardAssignment { Id = Guid.NewGuid(), DashboardId = d.Id, TargetType = DashboardTargetType.User, TargetId = v.UserId });
        foreach (var ws in links) db.DashboardWorkspaces.Add(new DashboardWorkspace { DashboardId = d.Id, WorkspaceId = ws });
        var order = 1;
        foreach (var key in keys)
            db.DashboardWidgets.Add(new DashboardWidget
            {
                Id = Guid.NewGuid(), DashboardId = d.Id, WidgetKey = key, SortOrder = order++, ColSpan = 1, ConfigJson = "{}", CreatedAt = DateTime.UtcNow,
            });
        await db.SaveChangesAsync();
        return d.Id;
    }

    private Task GrantStaffAsync(Session s) => GrantViewAsync(s, PermissionCatalogSeeder.AreaManagementDashboard, "ManagementDashboard");

    // ── The recorded table ───────────────────────────────────────────────────

    /// <summary>
    /// The table of the DB-1 report: what each kind of viewer is offered on each dashboard. "selector" = two or more
    /// workspaces ("All workspaces" first); "named" = exactly one, named as text; "nothing" = none to offer. Since
    /// WO-2026-15 DB-2 the Strategy dashboard offers them like the others: its widgets follow the workspace (before, it
    /// offered none to anyone).
    /// </summary>
    [Fact]
    public async Task Each_kind_of_viewer_is_offered_the_recorded_workspace_choice_on_each_dashboard()
    {
        var w = await BuildWorldAsync();
        var none = await SignInAsync($"db1.none.{w.Suffix}", AppRoles.WorkspaceAdmin);   // in no workspace, no project role
        var viewers = new (string Kind, Session S)[] { ("many", w.Admin), ("one", w.WsAdmin), ("none", none) };
        foreach (var (_, s) in viewers) await GrantStaffAsync(s);   // the Staff performance tab is in the table too
        var custom = await SharedDashboardAsync(viewers.Select(v => v.S),
            ["actions.stats", "projects.health", "strategy.kpi-health", "strategy.projects"], [w.A, w.B]);

        string[] dashboards = ["overview", "actions", "projects", "strategy", "staff", "custom"];
        var expected = new Dictionary<string, string>();
        foreach (var d in dashboards)
            foreach (var (kind, _) in viewers)
                expected[$"{d}/{kind}"] = kind == "none" ? "nothing" : kind == "many" ? "selector" : "named";

        var recorded = new Dictionary<string, string>();
        foreach (var (kind, s) in viewers)
        {
            var mine = (await GetAsync("/api/dashboards/mine", s)).AsArray();
            foreach (var d in dashboards)
            {
                var view = d == "custom"
                    ? mine.SingleOrDefault(x => x!["id"]!.GetValue<Guid>() == custom)
                    : mine.SingleOrDefault(x => x!["systemKey"]?.GetValue<string>() == d);
                if (view is null || Arr(view, "widgets").Count == 0) { recorded[$"{d}/{kind}"] = "no tab"; continue; }

                var options = Options(await GetAsync($"/api/dashboards/{view["id"]}/data", s));
                recorded[$"{d}/{kind}"] = options.Count switch { 0 => "nothing", 1 => "named", _ => "selector" };
                if (options.Count == 1) options.Should().Equal([w.A], $"{d}/{kind}: the one workspace they see");
                if (d == "custom" && kind == "many") options.Should().BeEquivalentTo([w.A, w.B], "the links limit what is offered");
                if (options.Count > 1) options.Should().NotContain(w.P, "a private workspace the viewer is not in is never offered");
            }
        }
        recorded.Should().Equal(expected);
    }

    // ── What each widget says ────────────────────────────────────────────────

    [Fact]
    public async Task Every_widget_on_mine_says_how_it_relates_to_the_workspace_filter()
    {
        var w = await BuildWorldAsync();
        await GrantStaffAsync(w.Admin);
        var keys = WidgetCatalog.All.Select(d => d.Key).ToArray();
        var (dash, _) = await DashboardForAsync(w.Admin.UserId, keys);

        var view = (await GetAsync("/api/dashboards/mine", w.Admin)).AsArray().Single(x => x!["id"]!.GetValue<Guid>() == dash)!;
        var said = Arr(view, "widgets").ToDictionary(x => x!["widgetKey"]!.GetValue<string>(), x => x!["workspaceFilter"]!.GetValue<string>());
        said.Keys.Should().BeEquivalentTo(keys);
        foreach (var d in WidgetCatalog.All)
            said[d.Key].Should().Be(d.WorkspaceFilter switch
            {
                WidgetWorkspaceFilter.Follows => "follows", WidgetWorkspaceFilter.Partly => "partly",
                WidgetWorkspaceFilter.Office => "office", _ => "none",
            }, d.Key);
        said.Count(x => x.Value != "follows").Should().Be(24,
            "the six W-1, three W-2, seven W-3, five W-4 and three W-5 widgets take it as the office; since DB-2 the strategy widgets follow it");
        said.Where(x => x.Value == "office").Select(x => x.Key).Should().BeEquivalentTo(
            PortfolioFigureChecks.Keys.Concat(DepartmentViewFigureChecks.Keys).Concat(ProjectFigureChecks.Keys)
                .Concat(OfficeTrackerFigureChecks.Keys).Concat(RoadmapFigureChecks.Keys));
    }

    // ── Figure = list, with a workspace chosen ───────────────────────────────

    private sealed record Ctx(Guid Dashboard, Dictionary<string, Guid> Ids, Session S, Guid Ws, JsonNode Batch, int Year);

    /// <summary>The rows of a widget's drill-down list as the drawer asks for them: the chosen workspace as the filter's.</summary>
    private async Task<int> ItemsAsync(Ctx c, string key, string query, bool mine = false) =>
        Int(await GetAsync($"/api/dashboards/{c.Dashboard}/widgets/{c.Ids[key]}/items?pageSize=1&workspaceId={c.Ws}&{query}{(mine ? "&mine=true" : "")}", c.S),
            "totalCount");

    private async Task<int> SameAsync(Ctx c, string key, string query, int figure, bool mine = false)
    {
        (await ItemsAsync(c, key, query, mine)).Should().Be(figure, $"{key} ?{query} (workspace {c.Ws})");
        return 1;
    }

    /// <summary>A project row's next level: its milestones (= <c>milestonesTotal</c>), then each milestone's items (= <c>actionCount</c>).</summary>
    private async Task<int> ProjectLevelsAsync(Ctx c, string key, JsonArray projects)
    {
        var n = 0;
        foreach (var p in projects)
        {
            var url = $"/api/dashboards/{c.Dashboard}/widgets/{c.Ids[key]}/projects/{p!["id"]}/milestones?workspaceId={c.Ws}";
            if (await StatusAsync(HttpMethod.Get, url, c.S) == HttpStatusCode.Forbidden) continue;   // no Milestones.View: the drawer says so instead
            var milestones = Arr(await GetAsync(url, c.S), "milestones");
            milestones.Count.Should().Be(Int(p, "milestonesTotal"), $"{key}: milestones of {p["code"]}");
            n++;
            foreach (var m in milestones)
                n += await SameAsync(c, key, $"projectId={p["id"]}&milestoneId={m!["id"]}", Int(m, "actionCount"));
        }
        return n;
    }

    /// <summary>A KPI row's next level: the targets and actuals it counted.</summary>
    private async Task<int> KpiLevelsAsync(Ctx c, string key, JsonArray kpis)
    {
        var n = 0;
        foreach (var k in kpis)
        {
            // WO-2026-15 DB-2: the KPI level takes the chosen workspace as the data routes do (the drawer sends it).
            var measures = await GetAsync($"/api/dashboards/{c.Dashboard}/widgets/{c.Ids[key]}/kpis/{k!["id"]}/measures?year={c.Year}&workspaceId={c.Ws}", c.S);
            if (measures["targets"] is JsonArray targets) { targets.Count.Should().Be(Int(k, "targetCount"), $"{key}: targets of {k["name"]}"); n++; }
            if (measures["actuals"] is JsonArray actuals) { actuals.Count.Should().Be(Int(k, "actualCount"), $"{key}: actuals of {k["name"]}"); n++; }
        }
        return n;
    }

    private static int Rows(JsonArray rows, Func<JsonNode, bool> match) => rows.Count(r => match(r!));

    private static int Equal(int actual, int expected, string what)
    {
        actual.Should().Be(expected, what);
        return 1;
    }

    private async Task<int> ActionCardsAsync(Ctx c, string key, bool withOpenAndCompleted)
    {
        var d = DataOf(c.Batch, key);
        var n = await SameAsync(c, key, "", Int(d, "total"))
              + await SameAsync(c, key, "overdueOnly=true", Int(d, "overdue"))
              + await SameAsync(c, key, "isEscalated=true", Int(d, "escalated"));
        if (withOpenAndCompleted)
            n += await SameAsync(c, key, "openOnly=true", Int(d, "open"))
               + await SameAsync(c, key, $"status={Done}", Int(d, "completed"));
        return n;
    }

    private async Task<int> SlicesAsync(Ctx c, string key, string array, Func<JsonNode, string> query, bool mine = false)
    {
        var n = 0;
        foreach (var slice in Arr(DataOf(c.Batch, key), array))
            n += await SameAsync(c, key, query(slice!), Int(slice, "count"), mine);
        return n;
    }

    private async Task<int> PeopleAsync(Ctx c, string key, string array, string[] figures)
    {
        var n = 0;
        foreach (var p in Arr(DataOf(c.Batch, key), array))
        {
            var who = $"assigneeId={Q(p!["userId"])}";
            foreach (var figure in figures)
                n += await SameAsync(c, key, figure switch
                {
                    "total"   => who,
                    "overdue" => $"{who}&overdueOnly=true",
                    "open"    => $"{who}&openOnly=true",
                    _         => $"{who}&measure={figure}",   // assigned, completed, onTime, late, notJudged — the D-5 measures
                }, Int(p, figure));
        }
        return n;
    }

    /// <summary>The staff widgets' period note: items completed but not judged, and items with no actual end (D-5).</summary>
    private async Task<int> PeriodNoteAsync(Ctx c, string key)
    {
        var d = DataOf(c.Batch, key);
        return await SameAsync(c, key, "measure=notJudged", Int(d, "notJudgedItems"))
             + await SameAsync(c, key, "measure=noActualEnd", Int(d, "noActualEndItems"));
    }

    private async Task<int> ProjectRowsAsync(Ctx c, string key)
    {
        var d = DataOf(c.Batch, key);
        var rows = Arr(d, "projects");
        return Equal(rows.Count, Int(d, "total"), $"{key}: total = the rows it groups") + await ProjectLevelsAsync(c, key, rows);
    }

    /// <summary>
    /// One row per catalogue key: the figures the widget shows and the lists its drill-downs open — the action-item
    /// lists through the widget's <c>/items</c> route with the chosen workspace as the filter's (as the drawer asks),
    /// the row lists from the widget's own data (the drawer lists exactly those), the deeper levels through their
    /// routes. Returns how many comparisons it made; 0 only for the keys that open no list.
    /// </summary>
    private static readonly Dictionary<string, Func<DashboardWorkspaceFilterIntegrationTests, Ctx, Task<int>>> FigureEqualsList = new()
    {
        ["actions.stats"]   = (t, c) => t.ActionCardsAsync(c, "actions.stats", withOpenAndCompleted: true),
        ["actions.summary"] = (t, c) => t.ActionCardsAsync(c, "actions.summary", withOpenAndCompleted: false),
        ["actions.status"]  = async (t, c) =>
            await t.SameAsync(c, "actions.status", "", Int(DataOf(c.Batch, "actions.status"), "total"))
            + await t.SlicesAsync(c, "actions.status", "byStatus", s => $"status={Q(s["key"])}"),
        ["actions.created-vs-completed"] = (_, _) => Task.FromResult(0),   // a trend: no drill-down
        ["actions.by-priority"] = (t, c) => t.SlicesAsync(c, "actions.by-priority", "byPriority", s => $"priority={Q(s["key"])}&openOnly=true"),
        ["actions.by-due"]      = (t, c) => t.SlicesAsync(c, "actions.by-due", "byDue", s => $"dueBucket={Q(s["key"])}"),
        ["actions.by-age"]      = (t, c) => t.SlicesAsync(c, "actions.by-age", "byAge", s => $"ageBucket={Q(s["key"])}"),
        ["actions.by-workspace"] = async (t, c) =>
        {
            var n = 0;
            foreach (var row in Arr(DataOf(c.Batch, "actions.by-workspace"), "byWorkspace"))
            {
                row!["workspaceId"]!.GetValue<Guid>().Should().Be(c.Ws, "only the chosen workspace has a row");
                n += await t.SameAsync(c, "actions.by-workspace", "", Int(row, "total"))
                   + await t.SameAsync(c, "actions.by-workspace", "openOnly=true", Int(row, "open"))
                   + await t.SameAsync(c, "actions.by-workspace", "overdueOnly=true", Int(row, "overdue"))
                   + await t.SameAsync(c, "actions.by-workspace", $"status={Done}", Int(row, "completed"));
            }
            return n;
        },
        ["actions.my-actions"] = async (t, c) =>
        {
            const string k = "actions.my-actions";
            var d = DataOf(c.Batch, k);
            return await t.SameAsync(c, k, "", Int(d, "total"), mine: true)
                 + await t.SameAsync(c, k, "openOnly=true", Int(d, "open"), mine: true)
                 + await t.SameAsync(c, k, "overdueOnly=true", Int(d, "overdue"), mine: true)
                 + await t.SameAsync(c, k, $"status={Done}", Int(d, "completed"), mine: true)
                 + await t.SlicesAsync(c, k, "byStatus", s => $"status={Q(s["key"])}", mine: true)
                 + await t.SlicesAsync(c, k, "byPriority", s => $"priority={Q(s["key"])}&openOnly=true", mine: true)
                 + await t.SlicesAsync(c, k, "byDue", s => $"dueBucket={Q(s["key"])}", mine: true);
        },
        ["actions.recent"] = (t, c) => t.SameAsync(c, "actions.recent", "", Int(DataOf(c.Batch, "actions.recent"), "totalCount")),
        ["actions.by-tag"] = async (t, c) =>
        {
            var n = 0;
            foreach (var tag in Arr(DataOf(c.Batch, "actions.by-tag"), "tags"))
                n += await t.SameAsync(c, "actions.by-tag", $"tagIds={tag!["tagId"]}", Int(tag, "total"));
            return n;
        },
        ["staff.team-activity"]     = (t, c) => t.PeopleAsync(c, "staff.team-activity", "team", ["total"]),
        ["staff.workload"]          = (t, c) => t.PeopleAsync(c, "staff.workload", "team", ["total"]),
        ["staff.on-time-ranking"]   = async (t, c) => await t.PeriodNoteAsync(c, "staff.on-time-ranking") + await t.PeopleAsync(c,
                                          "staff.on-time-ranking", "people", ["assigned", "completed", "onTime", "late", "notJudged", "overdue", "open"]),
        ["staff.overdue-by-person"] = (t, c) => t.PeopleAsync(c, "staff.overdue-by-person", "people", ["overdue"]),
        ["staff.scorecard"]         = async (t, c) => await t.PeriodNoteAsync(c, "staff.scorecard") + await t.PeopleAsync(c,
                                          "staff.scorecard", "people", ["assigned", "completed", "onTime", "late", "notJudged", "overdue", "open"]),

        ["projects.stats"] = async (t, c) =>
        {
            const string k = "projects.stats";
            var d = DataOf(c.Batch, k);
            var rows = Arr(d, "projects");
            string Health(JsonNode r) => r["health"]!.GetValue<string>();
            return Equal(rows.Count, Int(d, "total"), "projects.stats: total")
                 + Equal(Rows(rows, r => r["status"]!.GetValue<int>() == (int)ProjectStatus.Active), Int(d, "active"), "projects.stats: active")
                 + Equal(Rows(rows, r => Health(r) == "Completed"), Int(d, "completed"), "projects.stats: completed")
                 + Equal(Rows(rows, r => Health(r) == "OnTrack"), Int(d, "onTrack"), "projects.stats: on track")
                 + Equal(Rows(rows, r => Health(r) == "AtRisk"), Int(d, "atRisk"), "projects.stats: at risk")
                 + Equal(Rows(rows, r => Health(r) == "Delayed"), Int(d, "delayed"), "projects.stats: delayed")
                 + await t.ProjectLevelsAsync(c, k, rows);
        },
        ["projects.health"]              = (t, c) => t.ProjectRowsAsync(c, "projects.health"),
        ["projects.status"]              = (t, c) => t.ProjectRowsAsync(c, "projects.status"),
        ["projects.type-split"]          = (t, c) => t.ProjectRowsAsync(c, "projects.type-split"),
        ["projects.progress-bands"]      = (t, c) => t.ProjectRowsAsync(c, "projects.progress-bands"),
        ["projects.health-by-workspace"] = (t, c) => t.ProjectRowsAsync(c, "projects.health-by-workspace"),
        ["projects.attention"]           = (t, c) => t.ProjectRowsAsync(c, "projects.attention"),
        ["projects.milestones"] = (_, c) =>
        {
            var d = DataOf(c.Batch, "projects.milestones");
            return Task.FromResult(Equal(Rows(Arr(d, "milestones"), m => m["isLate"]!.GetValue<bool>()), Int(d, "milestonesDelayed"),
                "projects.milestones: late = the late rows it lists"));
        },
        ["projects.by-classification"] = async (t, c) =>
        {
            const string k = "projects.by-classification";
            var d = DataOf(c.Batch, k);
            var rows = Arr(d, "projects");
            var ids = rows.Select(r => r!["id"]!.GetValue<Guid>()).ToHashSet();
            var n = 0;
            foreach (var g in Arr(d, "groups"))
            {
                var members = Arr(g, "projectIds").Select(x => x!.GetValue<Guid>()).ToList();
                n += Equal(members.Count(ids.Contains), Int(g, "total"), $"{k}: {g!["name"]}");
            }
            return n + await t.ProjectLevelsAsync(c, k, rows);
        },
        ["projects.portfolio"]       = (_, _) => Task.FromResult(0),   // its cards open pages, not a list
        ["projects.behind-baseline"] = (_, _) => Task.FromResult(0),   // the rows it shows are the rows it opens

        ["risks.by-rating"] = (_, c) =>
        {
            var d = DataOf(c.Batch, "risks.by-rating");
            var risks = Arr(d, "risks");
            var n = Equal(risks.Count, Int(d, "total"), "risks.by-rating: total");
            foreach (var slice in Arr(d, "byRating"))
                n += Equal(Rows(risks, r => r["rating"]!.GetValue<int>().ToString() == slice!["key"]!.GetValue<string>()), Int(slice, "count"),
                    $"risks.by-rating: {slice!["label"]}");
            return Task.FromResult(n);
        },
        ["risks.top-open"] = (_, c) =>
        {
            var d = DataOf(c.Batch, "risks.top-open");
            return Task.FromResult(Equal(Arr(d, "risks").Count, Int(d, "total"), "risks.top-open: total"));
        },

        ["strategy.stats"] = async (t, c) =>
        {
            const string k = "strategy.stats";
            var d = DataOf(c.Batch, k);
            var kpis = Arr(d, "kpiRows");
            return Equal(Arr(d, "planRows").Count, Int(d, "plans"), "strategy.stats: plans")
                 + Equal(Arr(d, "objectiveRows").Count, Int(d, "objectives"), "strategy.stats: objectives")
                 + Equal(kpis.Count, Int(d, "kpis"), "strategy.stats: KPIs")
                 + Equal(Rows(kpis, r => r["achievement"] is not null), Int(d, "kpisWithData"), "strategy.stats: KPIs reporting")
                 + Equal(Arr(d, "projectRows").Count, Int(d, "strategicProjects"), "strategy.stats: strategic projects")
                 + await t.KpiLevelsAsync(c, k, kpis)
                 + await t.ProjectLevelsAsync(c, k, Arr(d, "projectRows"));
        },
        ["strategy.kpi-health"]  = (t, c) => t.KpiLevelsAsync(c, "strategy.kpi-health", Arr(DataOf(c.Batch, "strategy.kpi-health"), "kpiRows")),
        ["strategy.kpis-weakest"] = (t, c) => t.KpiLevelsAsync(c, "strategy.kpis-weakest", Arr(DataOf(c.Batch, "strategy.kpis-weakest"), "kpiRows")),
        ["strategy.objectives-ranked"] = async (t, c) =>
        {
            const string k = "strategy.objectives-ranked";
            var d = DataOf(c.Batch, k);
            var kpis = Arr(d, "kpiRows");
            var n = 0;
            foreach (var o in Arr(d, "objectiveRows"))
                n += Equal(Rows(kpis, r => r["objectiveId"]!.GetValue<Guid>() == o!["id"]!.GetValue<Guid>()), Int(o, "kpiCount"), $"{k}: KPIs of {o!["code"]}");
            return n + await t.KpiLevelsAsync(c, k, kpis);
        },
        ["strategy.projects"] = (t, c) => t.ProjectLevelsAsync(c, "strategy.projects", Arr(DataOf(c.Batch, "strategy.projects"), "projectRows")),
        ["strategy.plans"]    = (_, _) => Task.FromResult(0),   // the plan rows it shows are the rows it opens; a plan row leads to its page

        // WO-2026-12 W-1: the chosen workspace is the office (AM-1); project and milestone figures against the widget's own
        // rows, office actions through /items with createdByOfficeOf and the department (PortfolioFigureChecks).
        ["portfolio.stats"]              = (t, c) => t.PortfolioAsync(c, "portfolio.stats"),
        ["portfolio.department-health"]  = (t, c) => t.PortfolioAsync(c, "portfolio.department-health"),
        ["portfolio.attention"]          = (t, c) => t.PortfolioAsync(c, "portfolio.attention"),
        ["portfolio.type-split"]         = (t, c) => t.PortfolioAsync(c, "portfolio.type-split"),
        ["portfolio.upcoming-gates"]     = (t, c) => t.PortfolioAsync(c, "portfolio.upcoming-gates"),
        ["office.actions-by-department"] = (t, c) => t.PortfolioAsync(c, "office.actions-by-department"),

        // WO-2026-12 W-2: the department view — the table's and chart's projects are their own rows; a project's open and
        // overdue actions and the office actions through /items (DepartmentViewFigureChecks).
        ["portfolio.project-table"]        = (t, c) => t.DepartmentViewAsync(c, "portfolio.project-table"),
        ["portfolio.baseline-vs-forecast"] = (t, c) => t.DepartmentViewAsync(c, "portfolio.baseline-vs-forecast"),
        ["office.actions-list"]            = (t, c) => t.DepartmentViewAsync(c, "office.actions-list"),

        // WO-2026-12 W-3: the same office; no project in the context here, so project.decisions lists the office's pending
        // decisions and the others ask for a project (ProjectFigureChecks; with a project: ProjectDrilldownWidgetsIntegrationTests).
        ["project.header"]           = (t, c) => t.ProjectAsync(c, "project.header"),
        ["project.stats"]            = (t, c) => t.ProjectAsync(c, "project.stats"),
        ["project.milestones"]       = (t, c) => t.ProjectAsync(c, "project.milestones"),
        ["project.progress-history"] = (t, c) => t.ProjectAsync(c, "project.progress-history"),
        ["project.decisions"]        = (t, c) => t.ProjectAsync(c, "project.decisions"),
        ["project.risks-issues"]     = (t, c) => t.ProjectAsync(c, "project.risks-issues"),
        ["project.latest-status"]    = (t, c) => t.ProjectAsync(c, "project.latest-status"),

        // WO-2026-12 W-4: the office action tracker on the same office — every figure through /items with createdByOfficeOf
        // and the F-5 filters or a measure (OfficeTrackerFigureChecks).
        ["office.actions-stats"]           = (t, c) => t.OfficeTrackerAsync(c, "office.actions-stats"),
        ["office.actions-tracker"]         = (t, c) => t.OfficeTrackerAsync(c, "office.actions-tracker"),
        ["office.actions-by-owner"]        = (t, c) => t.OfficeTrackerAsync(c, "office.actions-by-owner"),
        ["office.actions-by-source"]       = (t, c) => t.OfficeTrackerAsync(c, "office.actions-by-source"),
        ["office.actions-closed-per-week"] = (t, c) => t.OfficeTrackerAsync(c, "office.actions-closed-per-week"),

        // WO-2026-12 W-5: the roadmap — every figure against the rows, milestones and findings it lists (RoadmapFigureChecks).
        ["roadmap.gantt"]         = (t, c) => t.RoadmapAsync(c, "roadmap.gantt"),
        ["roadmap.load-by-month"] = (t, c) => t.RoadmapAsync(c, "roadmap.load-by-month"),
        ["roadmap.watch-list"]    = (t, c) => t.RoadmapAsync(c, "roadmap.watch-list"),
    };

    private Task<int> OfficeTrackerAsync(Ctx c, string key) =>
        OfficeTrackerFigureChecks.CheckAsync(key, DataOf(c.Batch, key), (k, query) => ItemsAsync(c, k, query));

    private Task<int> RoadmapAsync(Ctx c, string key) => Task.FromResult(RoadmapFigureChecks.Check(key, DataOf(c.Batch, key)));

    private Task<int> DepartmentViewAsync(Ctx c, string key) =>
        DepartmentViewFigureChecks.CheckAsync(key, DataOf(c.Batch, key), (k, query) => ItemsAsync(c, k, query));

    private Task<int> ProjectAsync(Ctx c, string key) =>
        ProjectFigureChecks.CheckAsync(key, DataOf(c.Batch, key), (k, query) => ItemsAsync(c, k, query));

    private Task<int> PortfolioAsync(Ctx c, string key) =>
        PortfolioFigureChecks.CheckAsync(key, DataOf(c.Batch, key), (k, query) => ItemsAsync(c, k, query));

    private static readonly HashSet<string> OpensNoList =
        ["actions.created-vs-completed", "projects.portfolio", "projects.behind-baseline", "strategy.plans"];

    [Fact]
    public void Every_catalogue_widget_has_a_row_in_the_figure_equals_list_table() =>
        FigureEqualsList.Keys.Should().BeEquivalentTo(WidgetCatalog.All.Select(d => d.Key),
            "a new widget must say how its figure is checked against its drill-down with a workspace chosen");

    [Theory]
    [InlineData("admin", "A")]
    [InlineData("admin", "B")]
    [InlineData("wsadmin", "A")]
    [InlineData("leadpm", "B")]   // B is theirs through a project role only
    [InlineData("divadmin", "A")]    // WO-2026-16 SW-2: A is theirs only as the admin …
    [InlineData("divmember", "A")]   // … or a member of the division A belongs to
    public async Task With_a_workspace_chosen_every_widgets_figure_equals_its_drilldown(string persona, string chosen)
    {
        var w = await BuildWorldAsync();
        var inherited = persona.StartsWith("div", StringComparison.Ordinal);
        var s = inherited ? await SignInAsync($"db1.{persona}.{w.Suffix}", AppRoles.WorkspaceAdmin)
            : persona switch { "admin" => w.Admin, "wsadmin" => w.WsAdmin, _ => w.LeadPm };
        var ws = chosen == "A" ? w.A : w.B;
        if (inherited)
        {
            var division = await AddWorkspaceAsync("SW-2 division", persona == "divadmin" ? [s.UserId] : [], persona == "divadmin" ? [] : [s.UserId]);
            await SetParentAsync(ws, division);
        }
        await GrantStaffAsync(s);
        var keys = WidgetCatalog.All.Select(d => d.Key).ToArray();
        var (dash, ids) = await DashboardForAsync(s.UserId, keys);
        var year = DateTime.UtcNow.Year;

        var all = await GetAsync($"/api/dashboards/{dash}/data", s);
        Options(all).Should().Contain(ws, "it is a workspace this viewer is offered");
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={ws}", s);
        Options(batch).Should().Equal(Options(all), "choosing a workspace does not change what can be chosen");

        var c = new Ctx(dash, ids, s, ws, batch, year);
        var checkedKeys = new Dictionary<string, int>();
        foreach (var key in keys.Where(k => Has(batch, k)))
            checkedKeys[key] = await FigureEqualsList[key](this, c);

        if (persona == "admin" && chosen == "A")
        {
            checkedKeys.Keys.Should().BeEquivalentTo(keys, "the Admin is shown every widget");
            checkedKeys.Where(x => !OpensNoList.Contains(x.Key)).Should().OnlyContain(x => x.Value > 0,
                "workspace A has data behind every widget that opens a list");
            Int(DataOf(batch, "actions.stats"), "total").Should().Be(7, "the seven live items of A");
        }
        checkedKeys.Values.Sum().Should().BeGreaterThan(0);
        if (!inherited) return;

        // And the whole answer is the one of somebody who belongs to A themselves.
        checkedKeys["actions.stats"].Should().BeGreaterThan(0);
        Int(DataOf(batch, "actions.stats"), "total").Should().Be(7, "the seven live items of A");
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (persona == "divadmin") db.WorkspaceAdmins.Add(new WorkspaceAdmin { WorkspaceId = ws, AdminUserId = s.UserId, AdminUserName = "SW-2" });
            else db.WorkspaceMembers.Add(new WorkspaceMember { WorkspaceId = ws, UserId = s.UserId, UserName = "SW-2" });
            await db.SaveChangesAsync();
        }
        await SetParentAsync(ws, null);
        var asOwn = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={ws}", s);
        foreach (var (a, b) in Arr(batch, "widgets").Zip(Arr(asOwn, "widgets")))
            a!.ToJsonString().Should().Be(b!.ToJsonString(), a["widgetKey"]!.GetValue<string>());
        Options(asOwn).Should().Equal(Options(batch));
    }

    private async Task SetParentAsync(Guid workspace, Guid? parent)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Workspaces.SingleAsync(x => x.Id == workspace)).ParentWorkspaceId = parent;
        await db.SaveChangesAsync();
    }

    // ── A chosen workspace the viewer cannot see ─────────────────────────────

    [Fact]
    public async Task A_chosen_workspace_that_is_hidden_is_answered_exactly_like_one_that_does_not_exist()
    {
        var w = await BuildWorldAsync();
        await GrantStaffAsync(w.Admin);
        var keys = WidgetCatalog.All.Select(d => d.Key).ToArray();
        var (open, ids) = await DashboardForAsync(w.Admin.UserId, keys);
        var (toA, toAIds) = await DashboardForAsync(w.Admin.UserId, keys, links: [w.A]);
        var madeUp = Guid.NewGuid();

        // Private P (the Admin is not in it) and B outside the dashboard's link, each against a made-up id.
        foreach (var (board, hidden, widgetIds) in new[] { (open, w.P, ids), (toA, w.B, toAIds) })
        {
            var asHidden = await BodyAsync($"/api/dashboards/{board}/data?workspaceId={hidden}", w.Admin);
            var asMadeUp = await BodyAsync($"/api/dashboards/{board}/data?workspaceId={madeUp}", w.Admin);
            foreach (var (a, b) in Arr(JsonNode.Parse(asHidden)!["data"], "widgets").Zip(Arr(JsonNode.Parse(asMadeUp)!["data"], "widgets")))
                a!.ToJsonString().Should().Be(b!.ToJsonString(), a["widgetKey"]!.GetValue<string>());
            asHidden.Should().Be(asMadeUp, "a hidden workspace is answered like one that does not exist");
            asHidden.Should().NotContain(hidden.ToString()).And.NotContain($"Vault {w.Suffix}")
                .And.NotContain(w.PlanZName, "WO-2026-15 DB-2: the private workspace's plan is never named through it");
            Options(JsonNode.Parse(asHidden)!["data"]!).Should().NotContain(hidden);
            Int(DataOf(JsonNode.Parse(asHidden)!["data"]!, "actions.stats"), "total").Should().Be(0);

            foreach (var key in new[] { "actions.stats", "projects.stats", "strategy.projects", "staff.scorecard",
                         "strategy.stats", "strategy.kpi-health", "strategy.objectives-ranked", "strategy.kpis-weakest", "strategy.plans" }
                         .Concat(PortfolioFigureChecks.Keys).Concat(DepartmentViewFigureChecks.Keys).Concat(ProjectFigureChecks.Keys)
                         .Concat(OfficeTrackerFigureChecks.Keys).Concat(RoadmapFigureChecks.Keys))
            {
                var widget = widgetIds[key];
                (await BodyAsync($"/api/dashboards/{board}/widgets/{widget}/data?workspaceId={hidden}", w.Admin))
                    .Should().Be(await BodyAsync($"/api/dashboards/{board}/widgets/{widget}/data?workspaceId={madeUp}", w.Admin), key);
            }
            foreach (var key in new[] { "actions.stats", "portfolio.stats", "office.actions-by-department", "office.actions-list" })
                (await BodyAsync($"/api/dashboards/{board}/widgets/{widgetIds[key]}/items?workspaceId={hidden}", w.Admin))
                    .Should().Be(await BodyAsync($"/api/dashboards/{board}/widgets/{widgetIds[key]}/items?workspaceId={madeUp}", w.Admin), key);
        }
    }
}
