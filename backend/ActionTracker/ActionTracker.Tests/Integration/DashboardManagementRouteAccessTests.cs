using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using ActionTracker.Application.Permissions;
using ActionTracker.Domain.Constants;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-1. Finds every route under <c>/api/admin/dashboards</c> and
/// <c>/api/admin/user-groups</c>, plus <c>/api/dashboards/widget-catalog</c>, by
/// reflection. Each must carry a DashboardManagement policy (View on reads, another
/// action on writes) — a route added later without one fails here — and over HTTP: a
/// Team Member (no DashboardManagement) gets 403 on every one, a holder of only
/// DashboardManagement.View passes the reads and gets 403 on every write, an Admin passes
/// them all.
/// </summary>
public class DashboardManagementRouteAccessTests : DashboardsIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    private readonly ITestOutputHelper _out;

    public DashboardManagementRouteAccessTests(ActionTrackerWebApplicationFactory factory, ITestOutputHelper output) : base(factory)
        => _out = output;

    private sealed record Route(string Method, string Template, ControllerActionDescriptor Action);

    private List<Route> ManagementRoutes()
    {
        var provider = Factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>();
        return provider.ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(a => a.AttributeRouteInfo?.Template is { } t
                && (t.StartsWith("api/admin/dashboards", StringComparison.OrdinalIgnoreCase)
                    || t.StartsWith("api/admin/user-groups", StringComparison.OrdinalIgnoreCase)
                    || t.Equals("api/dashboards/widget-catalog", StringComparison.OrdinalIgnoreCase)))
            .SelectMany(a => (a.ActionConstraints?.OfType<HttpMethodActionConstraint>().SelectMany(c => c.HttpMethods)
                              ?? new[] { "GET" })
                .Select(m => new Route(m, a.AttributeRouteInfo!.Template!, a)))
            .OrderBy(r => r.Template).ThenBy(r => r.Method)
            .ToList();
    }

    private static List<string> Policies(ControllerActionDescriptor action) =>
        action.MethodInfo.GetCustomAttributes<AuthorizeAttribute>(true)
            .Concat(action.ControllerTypeInfo.GetCustomAttributes<AuthorizeAttribute>(true))
            .Select(a => a.Policy)
            .OfType<string>()
            .ToList();

    /// <summary>
    /// WO-2026-11 D-4: the builder's preview is a read sent as a POST (it carries the draft), so it needs View like
    /// the other reads. The builder's save needs View at the route and decides Edit / Assign per change in the
    /// service; <see cref="ActionTracker.API.Filters.DashboardSaveAccessAttribute"/> refuses a holder of neither
    /// before model validation (the HTTP test below checks the 403).
    /// </summary>
    private static bool IsRead(Route route) =>
        route.Method == "GET"
        || (route.Method == "POST" && route.Template.Equals("api/admin/dashboards/preview", StringComparison.OrdinalIgnoreCase));

    private static bool IsBuilderSave(Route route) =>
        route.Method == "PUT" && route.Template.Equals("api/admin/dashboards/{id:guid}/definition", StringComparison.OrdinalIgnoreCase);

    [Fact]
    public void Every_management_route_carries_a_DashboardManagement_policy()
    {
        var routes = ManagementRoutes();
        routes.Count.Should().BeGreaterThanOrEqualTo(27, "18 dashboard routes, 8 group routes and the catalogue");
        routes.Should().Contain(r => IsBuilderSave(r), "the builder's save (WO-2026-11 D-4) is a management route");

        var wrong = new List<string>();
        foreach (var route in routes)
        {
            var policies = Policies(route.Action);
            var expectView = IsRead(route) || IsBuilderSave(route);
            var ok = policies.Count == 1
                && policies[0].StartsWith("DashboardManagement.", StringComparison.Ordinal)
                && (policies[0] == "DashboardManagement.View") == expectView;
            if (IsBuilderSave(route)
                && route.Action.MethodInfo.GetCustomAttribute<ActionTracker.API.Filters.DashboardSaveAccessAttribute>() is null)
                ok = false;
            if (!ok) wrong.Add($"{route.Method} {route.Template}: [{string.Join(", ", policies)}]");
        }
        wrong.Should().BeEmpty("reads need DashboardManagement.View and writes another DashboardManagement action (the builder's save: View + Edit or Assign in its filter)");
    }

    private static string Fill(string template)
    {
        var url = "/" + template.TrimStart('/');
        url = Regex.Replace(url, @"\{userId(:[^}]*)?\}", "someone");
        return Regex.Replace(url, @"\{[^}]+\}", Guid.NewGuid().ToString());
    }

    /// <summary>A role holding nothing but DashboardManagement.View.</summary>
    private async Task<string> ViewOnlyRoleAsync()
    {
        var name = "D1 Dashboards Reader " + Unique();
        using var scope = Factory.Services.CreateScope();
        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await roles.CreateAsync(new IdentityRole(name));
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.RolePermissions.Add(new RolePermission
        {
            Id = Guid.NewGuid(), RoleName = name,
            AreaId = PermissionCatalogSeeder.AreaDashboardManagement, AreaName = "DashboardManagement",
            ActionId = PermissionCatalogSeeder.ActionView, ActionName = "View", IsActive = true, CreatedBy = "test",
        });
        await db.SaveChangesAsync();
        return name;
    }

    [Fact]
    public async Task Only_DashboardManagement_holders_reach_the_management_routes()
    {
        var n = Unique();
        var team     = await SignInAsync($"d1.routes.team.{n}", AppRoles.TeamMember);
        var viewOnly = await SignInAsync($"d1.routes.reader.{n}", await ViewOnlyRoleAsync());
        var admin    = await SignInAsync($"d1.routes.admin.{n}", AppRoles.Admin);

        var wrong = new List<string>();
        foreach (var route in ManagementRoutes())
        {
            var method = new HttpMethod(route.Method);
            var url = Fill(route.Template);
            object? body = method == HttpMethod.Get || method == HttpMethod.Delete ? null : new { };

            var asTeam   = await StatusAsync(method, url, team, body);
            var asReader = await StatusAsync(method, url, viewOnly, body);
            var asAdmin  = await StatusAsync(method, url, admin, body);
            _out.WriteLine($"{route.Method,-6} {route.Template,-70} team {(int)asTeam} reader {(int)asReader} admin {(int)asAdmin}");

            if (asTeam != HttpStatusCode.Forbidden) wrong.Add($"{route.Method} {route.Template}: Team Member got {(int)asTeam}");
            var readerExpected403 = !IsRead(route);
            if ((asReader == HttpStatusCode.Forbidden) != readerExpected403)
                wrong.Add($"{route.Method} {route.Template}: View-only holder got {(int)asReader}");
            if (asAdmin is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
                wrong.Add($"{route.Method} {route.Template}: Admin got {(int)asAdmin}");
        }
        wrong.Should().BeEmpty();
    }
}
