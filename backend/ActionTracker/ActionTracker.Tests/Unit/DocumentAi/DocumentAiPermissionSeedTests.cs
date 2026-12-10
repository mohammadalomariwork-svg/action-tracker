using System.Reflection;
using ActionTracker.API.Controllers;
using ActionTracker.Domain.Constants;
using ActionTracker.Infrastructure.Authorization;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ActionTracker.Tests.Unit.DocumentAi;

/// <summary>
/// WO-2026-14 MM-1 (Q4) — the DocumentAi permissions: the policy constants, the catalogue (area
/// 1000001e, number 24, View and Edit), the default grants (Admin only, under the seeder's
/// insert-only rule) and a DocumentAi policy on every settings route.
/// </summary>
public class DocumentAiPermissionSeedTests : IDisposable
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
    public void The_policy_constants_are_DocumentAi_View_and_Edit()
    {
        PermissionPolicies.DocumentAiView.Should().Be("DocumentAi.View");
        PermissionPolicies.DocumentAiEdit.Should().Be("DocumentAi.Edit");
    }

    [Fact]
    public async Task The_catalogue_seeds_area_24_with_View_and_Edit()
    {
        await SeedAsync();

        var area = await _db.PermissionAreas.SingleAsync(a => a.Name == "DocumentAi");
        area.Id.Should().Be(new Guid("1000001e-0000-0000-0000-000000000000"));
        area.DisplayName.Should().Be("AI Document Parsing");
        area.DisplayOrder.Should().Be(24);
        (await _db.PermissionAreas.CountAsync(a => a.DisplayOrder == 24)).Should().Be(1);

        var mappings = await _db.AreaPermissionMappings.Where(m => m.AreaId == area.Id).OrderBy(m => m.ActionName).ToListAsync();
        mappings.Select(m => (m.Id, m.ActionId, m.ActionName)).Should().Equal(
            (new Guid("30002403-0000-0000-0000-000000000000"), PermissionCatalogSeeder.ActionEdit, "Edit"),
            (new Guid("30002401-0000-0000-0000-000000000000"), PermissionCatalogSeeder.ActionView, "View"));
    }

    [Fact]
    public async Task Only_the_Admin_role_gets_DocumentAi_View_and_Edit()
    {
        await SeedAsync();

        var grants = await _db.RolePermissions.IgnoreQueryFilters()
            .Where(r => r.AreaId == PermissionCatalogSeeder.AreaDocumentAi).ToListAsync();

        grants.Should().OnlyContain(r => r.RoleName == AppRoles.Admin && r.AreaName == "DocumentAi" && r.IsActive && !r.IsDeleted);
        grants.Select(r => r.ActionName).Should().BeEquivalentTo("View", "Edit");
    }

    [Fact]
    public async Task A_grant_an_administrator_removed_is_not_added_again()
    {
        await SeedAsync();
        var edit = await _db.RolePermissions.SingleAsync(r => r.AreaId == PermissionCatalogSeeder.AreaDocumentAi && r.ActionName == "Edit");
        edit.IsDeleted = true;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        await SeedAsync();

        (await _db.RolePermissions.CountAsync(r => r.AreaId == PermissionCatalogSeeder.AreaDocumentAi)).Should().Be(1);
    }

    [Fact]
    public void Every_settings_route_carries_a_DocumentAi_policy_and_the_status_route_only_sign_in()
    {
        var settings = typeof(DocumentAiConfigController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any()).ToList();
        settings.Should().HaveCount(3);
        typeof(DocumentAiConfigController).GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();

        foreach (var action in settings)
        {
            action.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty(action.Name);
            var policies = action.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy).ToList();
            policies.Should().ContainSingle(action.Name);
            var expected = action.GetCustomAttributes<HttpGetAttribute>().Any()
                ? PermissionPolicies.DocumentAiView
                : PermissionPolicies.DocumentAiEdit;
            policies[0].Should().Be(expected, action.Name);
        }

        typeof(DocumentAiStatusController).GetCustomAttributes<AuthorizeAttribute>().Should().ContainSingle();
        typeof(DocumentAiStatusController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
            .Should().ContainSingle().Which.GetCustomAttributes<AllowAnonymousAttribute>().Should().BeEmpty();
    }
}
