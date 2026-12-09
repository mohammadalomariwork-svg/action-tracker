using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 F-8 through the real pipeline. A dashboard without context settings — the five standard ones and one holding
/// every catalogue widget — answers byte for byte the same with and without the new query values, for every persona, on
/// every data and drill-down route, and <c>/mine</c> carries no context for it. A value that is not one is 400 on every
/// route. A dashboard with context settings carries them on <c>/mine</c> and a context block on <c>/data</c>; a required
/// department leaves every widget uncomputed until one is chosen, and a department the caller cannot see is answered
/// exactly like one that does not exist.
/// </summary>
public class DashboardContextIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public DashboardContextIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    /// <summary>
    /// Every catalogue widget but the portfolio ones (WO-2026-12 W-1): those are what the values narrow, also on a dashboard
    /// without context settings (<c>DashboardContextDataTests</c>, <see cref="PortfolioWidgetsIntegrationTests"/>).
    /// </summary>
    private static readonly string[] AllKeys = WidgetCatalog.All.Select(d => d.Key).Except(PortfolioKeys).ToArray();

    private async Task<string> BodyAsync(string url, Session s, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(expected, $"GET {url}: {body}");
        return body;
    }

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

    private static string With(string url, string query) => url + (url.Contains('?') ? "&" : "?") + query;

    // ── Byte identity for dashboards without context settings ────────────────

    [Theory]
    [InlineData("admin")]
    [InlineData("wsadmin")]
    [InlineData("member")]
    [InlineData("leadpm")]
    [InlineData("projectonly")]
    [InlineData("sein")]
    [InlineData("seout")]
    public async Task A_dashboard_without_context_settings_answers_byte_for_byte_alike_with_and_without_the_new_values(string persona)
    {
        var w = await BuildWorldAsync();
        var s = Persona(w, persona);
        await DashboardForAsync(s.UserId, AllKeys);

        // Valid values of every kind, among them a project and departments that exist and ones that do not. The project
        // is a new value on the data routes only: on the drill-down lists projectId is the existing list filter.
        (string Context, string? Project)[] contexts =
        [
            ($"departmentId={Guid.NewGuid()}&projectType=Strategic&rag=Red&period=thisYear", $"projectId={Guid.NewGuid()}"),
            ($"departmentId={w.OrgX1}&projectType=operational&rag=green&period=thisMonth", $"projectId={w.ProjA}"),
            ("departmentId=other&rag=Amber&period=2026-01-01..2026-06-30", $"projectId={w.ProjP}"),
            ("departmentId=OTHER&projectType=Operational&period=thisQuarter", null),
        ];

        var mine = await BodyAsync("/api/dashboards/mine", s);
        mine.Should().NotContain("\"context\"", "no dashboard of this world has context settings");
        var dashboards = JsonNode.Parse(mine)!["data"]!.AsArray().Select(d => d!["id"]!.GetValue<Guid>()).ToList();
        dashboards.Should().NotBeEmpty();

        var compared = 0;
        foreach (var dash in dashboards)
        {
            var view = await BodyAsync($"/api/dashboards/{dash}", s);
            view.Should().NotContain("\"context\"");

            var batchUrl = $"/api/dashboards/{dash}/data";
            var batch = await BodyAsync(batchUrl, s);
            batch.Should().NotContain("\"context\"");
            var urls = new List<string> { batchUrl };
            foreach (var option in JsonNode.Parse(batch)!["data"]!["workspaces"]!.AsArray().Take(2))
                urls.Add($"{batchUrl}?workspaceId={option!["id"]!.GetValue<Guid>()}");

            foreach (var widget in JsonNode.Parse(view)!["data"]!["widgets"]!.AsArray())
            {
                var id = widget!["id"]!.GetValue<Guid>();
                var key = widget["widgetKey"]!.GetValue<string>();
                urls.Add($"/api/dashboards/{dash}/widgets/{id}/data");
                if (key.StartsWith("actions.") || key.StartsWith("staff."))
                {
                    urls.Add($"/api/dashboards/{dash}/widgets/{id}/items?pageSize=5&sortBy=createdAt");
                    urls.Add($"/api/dashboards/{dash}/widgets/{id}/items/status-counts");
                }
            }

            foreach (var url in urls)
            {
                var before = await BodyAsync(url, s);
                foreach (var (values, project) in contexts)
                {
                    var context = project is null || url.Contains("/items") ? values : $"{values}&{project}";
                    (await BodyAsync(With(url, context), s)).Should().Be(before, $"{persona}: {url} with {context}");
                    compared++;
                }
            }
        }
        compared.Should().BeGreaterThan(100);
    }

    [Theory]
    [InlineData("rag=Purple", "is not a RAG")]
    [InlineData("projectType=Program", "is not a project type")]
    [InlineData("period=lastWeek", "is not a period")]
    [InlineData("period=2026-05-01..2026-01-01", "cannot end before it starts")]
    [InlineData("period=2020-01-01..2026-01-01", "at most 3 years")]
    [InlineData("departmentId=finance", "is not a department")]
    public async Task A_value_that_is_not_one_is_400_on_every_route(string query, string reason)
    {
        var w = await BuildWorldAsync();
        var (dash, ids) = await DashboardForAsync(w.Admin.UserId, ["actions.stats", "projects.stats"]);

        foreach (var url in new[]
                 {
                     $"/api/dashboards/{dash}/data",
                     $"/api/dashboards/{dash}/widgets/{ids["projects.stats"]}/data",
                     $"/api/dashboards/{dash}/widgets/{ids["actions.stats"]}/items",
                     $"/api/dashboards/{dash}/widgets/{ids["actions.stats"]}/items/status-counts",
                 })
        {
            var body = await BodyAsync(With(url, query), w.Admin, HttpStatusCode.BadRequest);
            JsonNode.Parse(body)!["message"]!.GetValue<string>().Should().Contain(reason, url);
        }
    }

    // ── A dashboard with context settings ────────────────────────────────────

    /// <summary>
    /// Workspace A becomes an office on the world's root unit (X and Y are its child units); ProjA is owned by X, ProjP —
    /// in the private workspace the Admin cannot see — by Y. A dashboard that requires a department, with the filter bar,
    /// is assigned to the Admin.
    /// </summary>
    private async Task<(World W, Guid Dash, Guid X, Guid Y)> ContextWorldAsync()
    {
        var w = await BuildWorldAsync();
        var (dash, _) = await DashboardForAsync(w.Admin.UserId, ["projects.stats", "actions.stats"]);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var x = await db.OrgUnits.Where(u => u.Id == w.OrgX1).Select(u => u.ParentId!.Value).SingleAsync();
        var root = await db.OrgUnits.Where(u => u.Id == x).Select(u => u.ParentId!.Value).SingleAsync();
        var y = await db.OrgUnits.Where(u => u.ParentId == root && u.Id != x).Select(u => u.Id).SingleAsync();

        (await db.Workspaces.IgnoreQueryFilters().SingleAsync(ws => ws.Id == w.A)).OrgUnitId = root;
        (await db.Projects.IgnoreQueryFilters().SingleAsync(p => p.Id == w.ProjA)).OwnerOrgUnitId = x;
        (await db.Projects.IgnoreQueryFilters().SingleAsync(p => p.Id == w.ProjP)).OwnerOrgUnitId = y;
        var d = await db.Dashboards.SingleAsync(e => e.Id == dash);
        d.FilterDepartments = true;
        d.FilterRag = true;
        d.FilterPeriod = true;
        d.RequiredParameter = DashboardParameter.Department;
        d.PrintPaperSize = DashboardPaperSize.A3Landscape;
        d.DepartmentDashboardId = dash;
        await db.SaveChangesAsync();
        return (w, dash, x, y);
    }

    private static JsonNode Data(string body) => JsonNode.Parse(body)!["data"]!;

    /// <summary>The answer without the moment it was computed (two requests never share it).</summary>
    private static string Stable(string body)
    {
        var node = JsonNode.Parse(body)!;
        node["data"]!["context"]?.AsObject().Remove("computedAt");
        return node.ToJsonString();
    }

    [Fact]
    public async Task Mine_and_the_dashboard_carry_its_context_settings()
    {
        var (w, dash, _, _) = await ContextWorldAsync();

        foreach (var view in new[]
                 {
                     Data(await BodyAsync("/api/dashboards/mine", w.Admin)).AsArray().Single(d => d!["id"]!.GetValue<Guid>() == dash)!,
                     Data(await BodyAsync($"/api/dashboards/{dash}", w.Admin)),
                 })
        {
            var context = view["context"]!;
            context["filterBar"]!["departments"]!.GetValue<bool>().Should().BeTrue();
            context["filterBar"]!["rag"]!.GetValue<bool>().Should().BeTrue();
            context["filterBar"]!["period"]!.GetValue<bool>().Should().BeTrue();
            context["filterBar"]!["projectType"]!.GetValue<bool>().Should().BeFalse();
            context["requires"]!.GetValue<string>().Should().Be("department");
            context["paperSize"]!.GetValue<string>().Should().Be("a3Landscape");
            context["drillTargets"]!["department"]!.GetValue<Guid>().Should().Be(dash);
        }
    }

    [Fact]
    public async Task A_required_department_leaves_every_widget_uncomputed_until_one_is_chosen()
    {
        var (w, dash, x, _) = await ContextWorldAsync();
        var url = $"/api/dashboards/{dash}/data?workspaceId={w.A}";

        var none = Data(await BodyAsync(url, w.Admin));
        none["context"]!["missing"]!.GetValue<string>().Should().Be("department");
        none["context"]!["departments"]!.AsArray().Select(t => t!["key"]!.GetValue<string>())
            .Should().Contain(x.ToString(), "X holds ProjA, which the Admin sees");
        foreach (var widget in none["widgets"]!.AsArray())
        {
            widget!["data"].Should().BeNull();
            widget["note"]!.GetValue<string>().Should().Be(DashboardContextRules.ChooseDepartmentMessage);
        }
        var single = Data(await BodyAsync(
            $"/api/dashboards/{dash}/widgets/{none["widgets"]![0]!["widgetId"]!.GetValue<Guid>()}/data?workspaceId={w.A}", w.Admin));
        single["data"].Should().BeNull();
        single["note"]!.GetValue<string>().Should().Be(DashboardContextRules.ChooseDepartmentMessage);

        var chosen = Data(await BodyAsync($"{url}&departmentId={x}", w.Admin));
        chosen["context"]!["missing"].Should().BeNull();
        chosen["context"]!["departmentId"]!.GetValue<string>().Should().Be(x.ToString());
        foreach (var widget in chosen["widgets"]!.AsArray())
        {
            widget!["data"].Should().NotBeNull();
            widget["note"].Should().BeNull();
        }
    }

    [Fact]
    public async Task A_department_holding_only_projects_the_caller_cannot_see_is_answered_like_one_that_does_not_exist()
    {
        var (w, dash, _, y) = await ContextWorldAsync();
        var url = $"/api/dashboards/{dash}/data?workspaceId={w.A}";

        var hidden  = await BodyAsync($"{url}&departmentId={y}", w.Admin);
        var unknown = await BodyAsync($"{url}&departmentId={Guid.NewGuid()}", w.Admin);

        Data(hidden)["context"]!["departments"]!.AsArray().Select(t => t!["key"]!.GetValue<string>())
            .Should().NotContain(y.ToString(), "Y holds only ProjP, in a private workspace the Admin cannot see");
        Data(hidden)["context"]!["departmentUnavailable"]!.GetValue<bool>().Should().BeTrue();
        hidden.Should().NotContain(y.ToString());
        Stable(hidden).Should().Be(Stable(unknown));
    }
}
