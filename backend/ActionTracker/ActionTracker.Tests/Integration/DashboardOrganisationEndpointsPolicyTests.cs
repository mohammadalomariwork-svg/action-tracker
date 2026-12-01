using System.Net;
using ActionTracker.Application.Permissions;
using ActionTracker.Domain.Constants;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-1 step 2. The four organisation-wide endpoints of <c>DashboardController</c>
/// (private-workspace filters only, no workspace-membership scope) need the permission of
/// the screen that calls them: <c>/management</c> and <c>/team-workload</c> →
/// <c>ManagementDashboard.View</c> (the <c>/management</c> page; team-workload has no caller);
/// <c>/kpis</c> and <c>/status-breakdown</c> → <c>Reports.View</c> (the Reports page). Before,
/// two needed <c>Dashboard.View</c> (every user) and two nothing.
/// Seeded grants: Team Member has neither; Workspace Admin and Admin have Reports.View;
/// nobody has ManagementDashboard.View by default (not even Admin — as in production).
/// </summary>
public class DashboardOrganisationEndpointsPolicyTests : DashboardsIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public DashboardOrganisationEndpointsPolicyTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    /// <summary>A role holding only ManagementDashboard.View.</summary>
    private async Task<string> ManagementReaderRoleAsync()
    {
        var name = "D1s2 Management Reader " + Unique();
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>().CreateAsync(new IdentityRole(name));
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.RolePermissions.Add(new RolePermission
        {
            Id = Guid.NewGuid(), RoleName = name,
            AreaId = PermissionCatalogSeeder.AreaManagementDashboard, AreaName = "ManagementDashboard",
            ActionId = PermissionCatalogSeeder.ActionView, ActionName = "View", IsActive = true, CreatedBy = "test",
        });
        await db.SaveChangesAsync();
        return name;
    }

    [Theory]
    [InlineData("/api/dashboard/management")]
    [InlineData("/api/dashboard/team-workload")]
    [InlineData("/api/dashboard/kpis")]
    [InlineData("/api/dashboard/status-breakdown")]
    public async Task A_user_without_the_screens_permission_gets_403(string url)
    {
        var team = await SignInAsync($"d1s2.team.{Unique()}", AppRoles.TeamMember);   // Dashboard.View only
        (await StatusAsync(HttpMethod.Get, url, team)).Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ManagementDashboard_View_opens_management_and_team_workload_only()
    {
        var reader = await SignInAsync($"d1s2.mgmt.{Unique()}", await ManagementReaderRoleAsync());
        (await StatusAsync(HttpMethod.Get, "/api/dashboard/management", reader)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, "/api/dashboard/team-workload", reader)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, "/api/dashboard/kpis", reader)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Get, "/api/dashboard/status-breakdown", reader)).Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Reports_View_opens_kpis_and_status_breakdown_only()
    {
        var wsAdmin = await SignInAsync($"d1s2.wsadmin.{Unique()}", AppRoles.WorkspaceAdmin);   // Reports.View, as in production
        (await StatusAsync(HttpMethod.Get, "/api/dashboard/kpis", wsAdmin)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, "/api/dashboard/status-breakdown", wsAdmin)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, "/api/dashboard/management", wsAdmin)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Get, "/api/dashboard/team-workload", wsAdmin)).Should().Be(HttpStatusCode.Forbidden);

        var admin = await SignInAsync($"d1s2.admin.{Unique()}", AppRoles.Admin);   // no ManagementDashboard.View by default
        (await StatusAsync(HttpMethod.Get, "/api/dashboard/kpis", admin)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, "/api/dashboard/management", admin)).Should().Be(HttpStatusCode.Forbidden);
    }
}
