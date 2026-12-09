using ActionTracker.Domain.Constants;
using ActionTracker.Infrastructure.Authorization;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ActionTracker.Tests.Unit.OutlookAddin;

/// <summary>
/// WO-2026-13 O-1 (Q2) — the OutlookAddin.Use permission: the policy constant, the catalogue
/// (area 1000001d, action Use 20000009, one mapping) and the default grants — exactly the roles
/// the seeder gives ActionItems.Create, under the seeder's insert-only rule (a grant an
/// administrator removed is never added again).
/// </summary>
public class OutlookAddinPermissionSeedTests : IDisposable
{
    private readonly AppDbContext _db = new(
        new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public void Dispose() => _db.Dispose();

    private async Task SeedAsync()
    {
        await PermissionCatalogSeeder.SeedAsync(_db, NullLogger.Instance);
        await DefaultRolePermissionsSeeder.SeedAsync(_db, NullLogger.Instance);
        _db.ChangeTracker.Clear();
    }

    [Fact]
    public void The_policy_constant_is_OutlookAddin_Use()
        => PermissionPolicies.OutlookAddinUse.Should().Be("OutlookAddin.Use");

    [Fact]
    public async Task The_catalogue_seeds_the_area_the_Use_action_and_one_mapping()
    {
        await SeedAsync();

        var area = await _db.PermissionAreas.SingleAsync(a => a.Name == "OutlookAddin");
        area.Id.Should().Be(new Guid("1000001d-0000-0000-0000-000000000000"));
        area.DisplayName.Should().Be("Outlook Add-in");

        var use = await _db.PermissionActions.SingleAsync(a => a.Name == "Use");
        use.Id.Should().Be(new Guid("20000009-0000-0000-0000-000000000000"));

        var mappings = await _db.AreaPermissionMappings.Where(m => m.AreaId == area.Id).ToListAsync();
        mappings.Should().ContainSingle();
        mappings[0].ActionId.Should().Be(use.Id);
        mappings[0].ActionName.Should().Be("Use");
        mappings[0].Id.Should().Be(new Guid("30002309-0000-0000-0000-000000000000"));

        // No other area got the new action.
        (await _db.AreaPermissionMappings.CountAsync(m => m.ActionId == use.Id)).Should().Be(1);
    }

    [Fact]
    public async Task Use_goes_to_exactly_the_roles_the_seeder_gives_ActionItems_Create()
    {
        await SeedAsync();

        var create = await _db.RolePermissions.IgnoreQueryFilters()
            .Where(r => r.AreaId == PermissionCatalogSeeder.AreaActionItems && r.ActionId == PermissionCatalogSeeder.ActionCreate)
            .Select(r => r.RoleName).ToListAsync();
        var use = await _db.RolePermissions.IgnoreQueryFilters()
            .Where(r => r.AreaId == PermissionCatalogSeeder.AreaOutlookAddin)
            .ToListAsync();

        use.Should().OnlyContain(r => r.ActionId == PermissionCatalogSeeder.ActionUse && r.ActionName == "Use"
            && r.AreaName == "OutlookAddin" && r.IsActive && !r.IsDeleted);
        use.Select(r => r.RoleName).Should().OnlyHaveUniqueItems();
        use.Select(r => r.RoleName).Should().BeEquivalentTo(create);
        use.Select(r => r.RoleName).Should().BeEquivalentTo(new[]
        {
            AppRoles.Admin, AppRoles.PmoHead, AppRoles.PmoAnalyst, AppRoles.ProjectManager,
            AppRoles.ProjectCoordinator, AppRoles.TeamMember, AppRoles.VP,
        });
        use.Select(r => r.RoleName).Should().NotContain([AppRoles.Viewer, AppRoles.WorkspaceAdmin, AppRoles.ProjectSponsor, AppRoles.StrategyEditor]);
    }

    [Fact]
    public async Task A_removed_Use_grant_is_not_added_again_and_a_second_run_inserts_nothing()
    {
        await SeedAsync();
        var row = await _db.RolePermissions.SingleAsync(r =>
            r.RoleName == AppRoles.TeamMember && r.AreaId == PermissionCatalogSeeder.AreaOutlookAddin);
        row.IsDeleted = true;
        row.IsActive = false;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        var before = await _db.RolePermissions.IgnoreQueryFilters().CountAsync();

        await SeedAsync();

        (await _db.RolePermissions.IgnoreQueryFilters().CountAsync()).Should().Be(before);
        (await _db.RolePermissions.IgnoreQueryFilters().CountAsync(r =>
            r.RoleName == AppRoles.TeamMember && r.AreaId == PermissionCatalogSeeder.AreaOutlookAddin)).Should().Be(1);
        (await _db.RolePermissions.IgnoreQueryFilters().SingleAsync(r => r.Id == row.Id)).IsDeleted.Should().BeTrue();
    }
}
