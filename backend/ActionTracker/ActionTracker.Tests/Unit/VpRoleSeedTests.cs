using ActionTracker.Application.Permissions;
using ActionTracker.Domain.Constants;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace ActionTracker.Tests.Unit;

/// <summary>
/// WO-2026-12 F-5 (AM-4) — the VP role: <see cref="RoleSeeder"/> adds it when no role of that name
/// exists and never touches one that does; <see cref="DefaultRolePermissionsSeeder"/> gives it exactly
/// eleven default grants (View on Dashboard, Workspaces, Projects, Milestones, ActionItems,
/// StrategicObjectives, KPIs, StrategicPlans, KpiActuals; ActionItems.Create; since WO-2026-13 O-1 also
/// OutlookAddin.Use, which every holder of ActionItems.Create gets) under the seeder's
/// insert-only rule.
/// </summary>
public class VpRoleSeedTests : IDisposable
{
    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    public void Dispose() => _db.Dispose();

    private static readonly (Guid Area, string AreaName, Guid Action, string ActionName)[] Expected =
    [
        (PermissionCatalogSeeder.AreaDashboard,           "Dashboard",           PermissionCatalogSeeder.ActionView,   "View"),
        (PermissionCatalogSeeder.AreaWorkspaces,          "Workspaces",          PermissionCatalogSeeder.ActionView,   "View"),
        (PermissionCatalogSeeder.AreaProjects,            "Projects",            PermissionCatalogSeeder.ActionView,   "View"),
        (PermissionCatalogSeeder.AreaMilestones,          "Milestones",          PermissionCatalogSeeder.ActionView,   "View"),
        (PermissionCatalogSeeder.AreaActionItems,         "ActionItems",         PermissionCatalogSeeder.ActionView,   "View"),
        (PermissionCatalogSeeder.AreaStrategicObjectives, "StrategicObjectives", PermissionCatalogSeeder.ActionView,   "View"),
        (PermissionCatalogSeeder.AreaKPIs,                "KPIs",                PermissionCatalogSeeder.ActionView,   "View"),
        (PermissionCatalogSeeder.AreaStrategicPlans,      "StrategicPlans",      PermissionCatalogSeeder.ActionView,   "View"),
        (PermissionCatalogSeeder.AreaKpiActuals,          "KpiActuals",          PermissionCatalogSeeder.ActionView,   "View"),
        (PermissionCatalogSeeder.AreaActionItems,         "ActionItems",         PermissionCatalogSeeder.ActionCreate, "Create"),
        // WO-2026-13 O-1 (Q2): every role holding ActionItems.Create also gets OutlookAddin.Use.
        (PermissionCatalogSeeder.AreaOutlookAddin,        "OutlookAddin",        PermissionCatalogSeeder.ActionUse,    "Use"),
    ];

    private Task SeedGrantsAsync() => DefaultRolePermissionsSeeder.SeedAsync(_db, NullLogger.Instance);

    [Fact]
    public async Task A_fresh_database_gives_the_VP_role_exactly_its_eleven_grants()
    {
        await SeedGrantsAsync();

        var rows = await _db.RolePermissions.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.RoleName == AppRoles.VP).ToListAsync();
        rows.Should().HaveCount(11);
        rows.Should().OnlyContain(r => r.IsActive && !r.IsDeleted);
        rows.Select(r => (r.AreaId, r.AreaName, r.ActionId, r.ActionName)).Should().BeEquivalentTo(Expected);
        rows.Select(r => r.AreaName).Should().NotContain(["Reports", "UserManagement", "PermissionsManagement", "Roles",
            "ManagementDashboard", "DashboardManagement", "Risks"], "no administration and no organisation-wide figures");
    }

    [Fact]
    public async Task A_removed_VP_grant_is_not_restored_and_a_second_run_inserts_nothing()
    {
        await SeedGrantsAsync();
        var create = await _db.RolePermissions.SingleAsync(r =>
            r.RoleName == AppRoles.VP && r.AreaId == PermissionCatalogSeeder.AreaActionItems && r.ActionId == PermissionCatalogSeeder.ActionCreate);
        create.IsDeleted = true;
        create.IsActive = false;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        var before = await _db.RolePermissions.IgnoreQueryFilters().CountAsync();

        await SeedGrantsAsync();

        (await _db.RolePermissions.IgnoreQueryFilters().CountAsync()).Should().Be(before);
        (await _db.RolePermissions.IgnoreQueryFilters().SingleAsync(r => r.Id == create.Id)).IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task The_VP_lines_add_rows_for_the_VP_role_only()
    {
        await SeedGrantsAsync();
        var vpRows = await _db.RolePermissions.IgnoreQueryFilters().CountAsync(r => r.RoleName == AppRoles.VP);
        var senior = await _db.RolePermissions.IgnoreQueryFilters().CountAsync(r => r.RoleName == "SVP");
        vpRows.Should().Be(11);
        senior.Should().Be(0, "the existing SVP role is someone else's and gets nothing from the seeder");
    }

    // ── RoleSeeder ────────────────────────────────────────────────────────────

    private static ServiceProvider IdentityServices(string dbName)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(dbName));
        services.AddIdentityCore<ActionTracker.Domain.Entities.ApplicationUser>()
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<AppDbContext>();
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task The_role_seeder_adds_VP_once_and_keeps_an_existing_role_of_that_name()
    {
        var name = Guid.NewGuid().ToString();
        await using var provider = IdentityServices(name);

        await RoleSeeder.SeedAsync(provider);
        await RoleSeeder.SeedAsync(provider);
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Roles.CountAsync(r => r.NormalizedName == "VP")).Should().Be(1);
            (await db.Roles.SingleAsync(r => r.NormalizedName == "VP")).Name.Should().Be("VP");
        }

        // A database where a role "vp" (any case) already exists: left as it is, no second one.
        var other = Guid.NewGuid().ToString();
        await using var provider2 = IdentityServices(other);
        string existingId;
        using (var scope = provider2.CreateScope())
        {
            var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            var existing = new IdentityRole("vp");
            (await roles.CreateAsync(existing)).Succeeded.Should().BeTrue();
            existingId = existing.Id;
        }
        await RoleSeeder.SeedAsync(provider2);
        using (var scope = provider2.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var vp = await db.Roles.Where(r => r.NormalizedName == "VP").ToListAsync();
            vp.Should().ContainSingle().Which.Id.Should().Be(existingId);
            vp[0].Name.Should().Be("vp");
        }
    }
}
