using System.Net;
using System.Text.Json;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-1 through the real pipeline: <c>/api/dashboards/mine</c> and
/// <c>/{id}</c> (Dashboard.View) follow assignments by role id and hide widgets whose
/// permission the caller lacks; an unassigned or inactive dashboard is 404;
/// <c>/widget-catalog</c> is for DashboardManagement.View; Swagger lists every new route.
/// Seeded grants: Team Member = Dashboard.View (no StrategicPlans.View), Viewer = no
/// Dashboard.View, Admin = everything incl. DashboardManagement.
/// </summary>
public class DashboardsControllerIntegrationTests : DashboardsIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public DashboardsControllerIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task Mine_and_get_follow_role_assignments_and_hide_widgets_without_their_permission()
    {
        var n = Unique();
        var team  = await SignInAsync($"d1.view.team.{n}", AppRoles.TeamMember);
        var admin = await SignInAsync($"d1.view.admin.{n}", AppRoles.Admin);
        var teamRole = await RoleIdAsync(AppRoles.TeamMember);
        var adminRole = await RoleIdAsync(AppRoles.Admin);

        var board = await SeedDashboardAsync($"D1 board {n}",
            assignments: [(DashboardTargetType.Role, teamRole), (DashboardTargetType.Role, adminRole)],
            widgets: ["actions.status", "strategy.kpi-health"]);
        var unassigned = await SeedDashboardAsync($"D1 unassigned {n}", widgets: ["actions.status"]);
        var inactive = await SeedDashboardAsync($"D1 inactive {n}", active: false,
            assignments: [(DashboardTargetType.User, team.UserId)]);

        var mine = await ReadAsync<List<MyDashboardDto>>(await SendAsync(HttpMethod.Get, "/api/dashboards/mine", team));
        mine.Should().Contain(d => d.Id == board && d.AssignedVia == DashboardTargetType.Role);
        mine.Should().NotContain(d => d.Id == unassigned || d.Id == inactive);

        var asTeam = await ReadAsync<DashboardViewDto>(await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}", team));
        asTeam.Widgets.Select(w => w.WidgetKey).Should().Equal("actions.status");
        var asAdmin = await ReadAsync<DashboardViewDto>(await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}", admin));
        asAdmin.Widgets.Select(w => w.WidgetKey).Should().Equal("actions.status", "strategy.kpi-health");

        (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{unassigned}", team)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{inactive}", team)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{Guid.NewGuid()}", team)).Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Viewer_routes_need_Dashboard_View()
    {
        var viewer = await SignInAsync($"d1.view.viewer.{Unique()}", "Viewer");
        (await StatusAsync(HttpMethod.Get, "/api/dashboards/mine", viewer)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{Guid.NewGuid()}", viewer)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Get, "/api/dashboards/mine", null!)).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_widget_catalog_is_for_DashboardManagement_View_and_lists_every_key()
    {
        var n = Unique();
        var team  = await SignInAsync($"d1.cat.team.{n}", AppRoles.TeamMember);
        var admin = await SignInAsync($"d1.cat.admin.{n}", AppRoles.Admin);

        (await StatusAsync(HttpMethod.Get, "/api/dashboards/widget-catalog", team)).Should().Be(HttpStatusCode.Forbidden);
        var catalog = await ReadAsync<List<WidgetCatalogEntryDto>>(await SendAsync(HttpMethod.Get, "/api/dashboards/widget-catalog", admin));
        catalog.Should().HaveCount(59);   // Appendix A (32) + the three D-2 keys + the six W-1 keys + the three W-2 keys + the seven W-3 keys + the five W-4 keys + the three W-5 keys
        catalog.Single(c => c.Key == "actions.recent").Settings.Should().ContainSingle(s => s.Name == "topN" && s.Max == 50);
        catalog.Single(c => c.Key == "risks.top-open").RequiredPermission.Should().Be("Projects.View");
    }

    [Fact]
    public async Task Swagger_lists_every_new_route_with_its_403()
    {
        var response = await Factory.CreateClient().GetAsync("/swagger/v1/swagger.json");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");

        var expected = new[]
        {
            "/api/dashboards/mine", "/api/dashboards/{id}", "/api/dashboards/widget-catalog",
            "/api/admin/dashboards", "/api/admin/dashboards/{id}", "/api/admin/dashboards/{id}/active",
            "/api/admin/dashboards/{id}/restore", "/api/admin/dashboards/{id}/clone", "/api/admin/dashboards/{id}/widgets",
            "/api/admin/dashboards/{id}/widgets/reorder", "/api/admin/dashboards/{id}/widgets/{widgetId}",
            "/api/admin/dashboards/{id}/widgets/{widgetId}/audience", "/api/admin/dashboards/{id}/widgets/{widgetId}/workspaces",
            "/api/admin/dashboards/{id}/assignments", "/api/admin/dashboards/{id}/workspaces",
            "/api/admin/user-groups", "/api/admin/user-groups/{id}", "/api/admin/user-groups/{id}/restore",
            "/api/admin/user-groups/{id}/members", "/api/admin/user-groups/{id}/members/{userId}",
        };
        foreach (var path in expected)
        {
            paths.TryGetProperty(path, out var item).Should().BeTrue($"Swagger should list {path}");
            foreach (var operation in item.EnumerateObject())
                operation.Value.GetProperty("responses").TryGetProperty("403", out _)
                    .Should().BeTrue($"{operation.Name.ToUpperInvariant()} {path} documents its 403");
        }
    }
}
