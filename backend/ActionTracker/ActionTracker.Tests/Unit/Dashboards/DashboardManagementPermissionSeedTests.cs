using ActionTracker.Domain.Constants;
using ActionTracker.Infrastructure.Authorization;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-1 — the DashboardManagement permission area in the places the code
/// needs it: the policy constants, the catalogue (area 1000001c, five mappings) and the
/// default grants (Admin only, exactly the five mapped actions).
/// </summary>
public class DashboardManagementPermissionSeedTests : IDisposable
{
    private readonly AppDbContext _db = new(
        new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public void Dispose() => _db.Dispose();

    [Fact]
    public void The_policy_constants_name_the_five_actions()
    {
        new[]
        {
            PermissionPolicies.DashboardManagementView, PermissionPolicies.DashboardManagementCreate,
            PermissionPolicies.DashboardManagementEdit, PermissionPolicies.DashboardManagementDelete,
            PermissionPolicies.DashboardManagementAssign,
        }.Should().Equal(
            "DashboardManagement.View", "DashboardManagement.Create", "DashboardManagement.Edit",
            "DashboardManagement.Delete", "DashboardManagement.Assign");
    }

    [Fact]
    public async Task The_catalogue_seeds_the_area_with_its_five_mappings_and_only_Admin_gets_them()
    {
        await PermissionCatalogSeeder.SeedAsync(_db, NullLogger.Instance);
        await DefaultRolePermissionsSeeder.SeedAsync(_db, NullLogger.Instance);

        var area = await _db.PermissionAreas.SingleAsync(a => a.Name == "DashboardManagement");
        area.Id.Should().Be(new Guid("1000001c-0000-0000-0000-000000000000"));
        area.DisplayName.Should().Be("Dashboards Management");

        (await _db.AreaPermissionMappings.Where(m => m.AreaId == area.Id).Select(m => m.ActionName).ToListAsync())
            .Should().BeEquivalentTo(["View", "Create", "Edit", "Delete", "Assign"]);
        (await _db.AreaPermissionMappings.Where(m => m.AreaId == area.Id).Select(m => m.Id).ToListAsync())
            .Should().BeEquivalentTo(new[] { "01", "02", "03", "04", "07" }.Select(a => new Guid($"300022{a}-0000-0000-0000-000000000000")));

        var grants = await _db.RolePermissions.Where(r => r.AreaName == "DashboardManagement").ToListAsync();
        grants.Select(g => g.RoleName).Distinct().Should().Equal(AppRoles.Admin);
        grants.Select(g => g.ActionName).Should().BeEquivalentTo(["View", "Create", "Edit", "Delete", "Assign"]);
    }
}
