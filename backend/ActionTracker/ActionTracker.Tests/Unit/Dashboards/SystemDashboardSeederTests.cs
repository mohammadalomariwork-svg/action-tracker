using System.Text.Json;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Data.Seeders;
using ActionTracker.Infrastructure.Data.Startup;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-3 — the standard dashboards are inserted once: a second run inserts nothing, an
/// assignment an administrator removed is not re-added, an existing dashboard is never changed, and
/// the seeder is skipped while its tables are missing.
/// </summary>
public class SystemDashboardSeederTests : DashboardTestBase
{
    private const string Me = "u-admin";

    public SystemDashboardSeederTests()
    {
        User(Me, AppRoles.Admin);
    }

    private async Task SeedAsync()
    {
        Db.ChangeTracker.Clear();
        await SystemDashboardSeeder.SeedAsync(Db, NullLogger.Instance);
        Db.ChangeTracker.Clear();
    }

    /// <summary>Every row of the dashboard tables, as JSON — equal before and after means nothing was written.</summary>
    private async Task<string> SnapshotAsync() => JsonSerializer.Serialize(new object[]
    {
        await Db.Dashboards.IgnoreQueryFilters().AsNoTracking().OrderBy(d => d.Id).ToListAsync(),
        await Db.DashboardWidgets.AsNoTracking().OrderBy(d => d.Id).ToListAsync(),
        await Db.DashboardAssignments.AsNoTracking().OrderBy(d => d.Id).ToListAsync(),
        await Db.DashboardWidgetAudiences.AsNoTracking().OrderBy(d => d.Id).ToListAsync(),
        await Db.DashboardWorkspaces.AsNoTracking().CountAsync(),
        await Db.DashboardWidgetWorkspaces.AsNoTracking().CountAsync(),
    });

    private async Task<Dashboard> BySystemKeyAsync(string key) =>
        await Db.Dashboards.IgnoreQueryFilters().AsNoTracking().SingleAsync(d => d.SystemKey == key);

    [Fact]
    public async Task The_first_run_inserts_the_five_dashboards_with_their_widgets_and_one_assignment_to_everyone()
    {
        await SeedAsync();

        var dashboards = await Db.Dashboards.AsNoTracking().OrderBy(d => d.SortOrder).ToListAsync();
        dashboards.Select(d => (d.SystemKey, d.Name, d.SortOrder, d.IsSystem, d.IsActive)).Should().Equal(
            ("overview", "Overview", 1, true, true), ("actions", "Action Items", 2, true, true),
            ("projects", "Projects", 3, true, true), ("strategy", "Strategy", 4, true, true),
            ("staff", "Staff performance", 5, true, true));   // WO-2026-11 D-5

        // The rows a new database's first start inserts (D-3's 27 widgets + D-5's 3).
        (await Db.DashboardWidgets.CountAsync()).Should().Be(30);
        (await Db.DashboardAssignments.CountAsync()).Should().Be(5);
        (await Db.DashboardWidgetAudiences.CountAsync()).Should().Be(1);
        (await Db.DashboardWorkspaces.CountAsync()).Should().Be(0);

        (await Db.DashboardAssignments.AsNoTracking().ToListAsync())
            .Should().OnlyContain(a => a.TargetType == DashboardTargetType.Everyone && a.TargetId == "*");

        foreach (var dashboard in dashboards)
        {
            var definition = SystemDashboards.All.Single(d => d.SystemKey == dashboard.SystemKey);
            var widgets = await Db.DashboardWidgets.AsNoTracking().Where(w => w.DashboardId == dashboard.Id).OrderBy(w => w.SortOrder).ToListAsync();
            widgets.Select(w => (w.WidgetKey, w.ColSpan)).Should().Equal(definition.Widgets.Select(w => (w.Key, w.ColSpan)));
            widgets.Select(w => w.SortOrder).Should().Equal(Enumerable.Range(1, widgets.Count));
            widgets.Should().OnlyContain(w => w.Title == null && w.ConfigJson == "{}" && w.IsVisible);
        }

        var audience = await Db.DashboardWidgetAudiences.AsNoTracking().SingleAsync();
        (await Db.DashboardWidgets.FindAsync(audience.DashboardWidgetId))!.WidgetKey.Should().Be("projects.portfolio");
        (audience.TargetType, audience.TargetId).Should().Be((DashboardTargetType.Role, Role(AppRoles.Admin)));
    }

    [Fact]
    public async Task A_second_run_inserts_and_changes_nothing()
    {
        await SeedAsync();
        var first = await SnapshotAsync();

        await SeedAsync();

        (await SnapshotAsync()).Should().Be(first);
    }

    [Fact]
    public async Task An_assignment_an_administrator_removed_is_not_re_added()
    {
        await SeedAsync();
        var projects = (await BySystemKeyAsync("projects")).Id;
        await As(Me, () => Admin().SetAssignmentsAsync(projects, new DashboardTargetsDto { Targets = [] }, Me));
        var edited = await SnapshotAsync();

        await SeedAsync();

        (await SnapshotAsync()).Should().Be(edited);
        (await Db.DashboardAssignments.AnyAsync(a => a.DashboardId == projects)).Should().BeFalse();
    }

    [Fact]
    public async Task A_dashboard_already_present_is_not_changed_even_when_it_differs_is_inactive_or_deleted()
    {
        await SeedAsync();
        var overview = await Db.Dashboards.SingleAsync(d => d.SystemKey == "overview");
        overview.Name = "Home"; overview.NormalizedName = "HOME"; overview.SortOrder = 9; overview.IsActive = false;
        (await Db.Dashboards.SingleAsync(d => d.SystemKey == "strategy")).IsDeleted = true;
        Db.DashboardWidgets.Remove(await Db.DashboardWidgets.FirstAsync(w => w.DashboardId == overview.Id));
        await Db.SaveChangesAsync();
        var edited = await SnapshotAsync();

        await SeedAsync();

        (await SnapshotAsync()).Should().Be(edited);
    }

    [Fact]
    public async Task Only_the_missing_dashboard_is_inserted()
    {
        await SeedAsync();
        Db.Dashboards.Remove(await Db.Dashboards.Include(d => d.Widgets).Include(d => d.Assignments).SingleAsync(d => d.SystemKey == "actions"));
        await Db.SaveChangesAsync();
        var others = await Db.Dashboards.AsNoTracking().OrderBy(d => d.SortOrder).Select(d => d.Id).ToListAsync();

        await SeedAsync();

        (await BySystemKeyAsync("actions")).SortOrder.Should().Be(2);
        (await Db.Dashboards.AsNoTracking().Where(d => d.SystemKey != "actions").OrderBy(d => d.SortOrder).Select(d => d.Id).ToListAsync())
            .Should().Equal(others);
        (await Db.DashboardWidgets.CountAsync()).Should().Be(30);
        (await Db.DashboardAssignments.CountAsync()).Should().Be(5);
    }

    /// <summary>
    /// WO-2026-11 D-5 — production today: the four D-3 dashboards (seeded 2026-12-03) and an administrator's
    /// own at sort order 5. The next start inserts exactly "Staff performance" — 1 dashboard, 3 widgets with
    /// <c>{}</c>, 1 assignment to everyone, no audience, no link — and changes nothing else.
    /// </summary>
    [Fact]
    public async Task On_productions_four_the_next_start_inserts_exactly_Staff_performance_and_changes_nothing_else()
    {
        await SeedAsync();
        var staff = await Db.Dashboards.Include(d => d.Widgets).Include(d => d.Assignments).SingleAsync(d => d.SystemKey == "staff");
        Db.Dashboards.Remove(staff);
        await Db.SaveChangesAsync();
        Dashboard("test", sortOrder: 5);
        Db.ChangeTracker.Clear();
        var before = await SnapshotAsync();
        var rowsBefore = (Dashboards: await Db.Dashboards.CountAsync(), Widgets: await Db.DashboardWidgets.CountAsync(),
            Assignments: await Db.DashboardAssignments.CountAsync(), Audiences: await Db.DashboardWidgetAudiences.CountAsync(),
            Links: await Db.DashboardWorkspaces.CountAsync());

        await SeedAsync();

        var inserted = await Db.Dashboards.AsNoTracking().SingleAsync(d => d.SystemKey == "staff");
        (inserted.Name, inserted.SortOrder, inserted.IsSystem, inserted.IsActive, inserted.Description).Should()
            .Be(("Staff performance", 5, true, true, "On-time completion, overdue items and workload per person, over the items you can see"));
        (await Db.DashboardWidgets.AsNoTracking().Where(w => w.DashboardId == inserted.Id).OrderBy(w => w.SortOrder)
                .Select(w => new { w.WidgetKey, w.ColSpan, w.SortOrder, w.ConfigJson, w.IsVisible, w.Title }).ToListAsync())
            .Should().Equal(
                new { WidgetKey = "staff.on-time-ranking", ColSpan = 2, SortOrder = 1, ConfigJson = "{}", IsVisible = true, Title = (string?)null },
                new { WidgetKey = "staff.overdue-by-person", ColSpan = 2, SortOrder = 2, ConfigJson = "{}", IsVisible = true, Title = (string?)null },
                new { WidgetKey = "staff.scorecard", ColSpan = 3, SortOrder = 3, ConfigJson = "{}", IsVisible = true, Title = (string?)null });
        (await Db.DashboardAssignments.AsNoTracking().Where(a => a.DashboardId == inserted.Id).Select(a => new { a.TargetType, a.TargetId }).ToListAsync())
            .Should().Equal(new { TargetType = DashboardTargetType.Everyone, TargetId = "*" });
        (await Db.Dashboards.CountAsync(), await Db.DashboardWidgets.CountAsync(), await Db.DashboardAssignments.CountAsync(),
                await Db.DashboardWidgetAudiences.CountAsync(), await Db.DashboardWorkspaces.CountAsync())
            .Should().Be((rowsBefore.Dashboards + 1, rowsBefore.Widgets + 3, rowsBefore.Assignments + 1, rowsBefore.Audiences, rowsBefore.Links));

        // Everything that was there is as it was.
        Db.Dashboards.Remove(await Db.Dashboards.Include(d => d.Widgets).Include(d => d.Assignments).SingleAsync(d => d.SystemKey == "staff"));
        await Db.SaveChangesAsync();
        (await SnapshotAsync()).Should().Be(before);
    }

    [Fact]
    public async Task A_name_a_live_dashboard_has_taken_gets_a_free_variation_and_the_other_dashboard_is_untouched()
    {
        var taken = Dashboard("projects");
        Dashboard("Overview", deleted: true);   // a deleted dashboard keeps no name

        await SeedAsync();

        (await BySystemKeyAsync("projects")).Name.Should().Be("Projects (standard)");
        (await BySystemKeyAsync("overview")).Name.Should().Be("Overview");
        (await Db.Dashboards.FindAsync(taken))!.SystemKey.Should().BeNull();
    }

    [Fact]
    public async Task Without_the_Admin_role_the_Overview_waits_rather_than_show_its_portfolio_to_everyone()
    {
        Db.UserRoles.RemoveRange(Db.UserRoles);
        Db.Roles.RemoveRange(Db.Roles);
        await Db.SaveChangesAsync();

        await SeedAsync();
        (await Db.Dashboards.AsNoTracking().OrderBy(d => d.SortOrder).Select(d => d.SystemKey).ToListAsync())
            .Should().Equal("actions", "projects", "strategy", "staff");

        Role(AppRoles.Admin);
        await SeedAsync();
        (await BySystemKeyAsync("overview")).SortOrder.Should().Be(1);
    }

    // ── Missing tables ───────────────────────────────────────────────────────

    [Fact]
    public async Task The_seeder_is_skipped_while_one_of_its_tables_is_missing()
    {
        // The SQL Server model against a database that has every table but the dashboard ones.
        using var sql = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=(unused);Database=unused").Options);
        var existing = new[] { typeof(Microsoft.AspNetCore.Identity.IdentityRole) }.SelectMany(type =>
        {
            var entity = sql.Model.FindEntityType(type)!;
            var store = Microsoft.EntityFrameworkCore.Metadata.StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
            return entity.GetProperties().Select(p => ("dbo", entity.GetTableName()!, p.GetColumnName(store)!));
        }).ToList();
        var missing = EfDatabaseSchemaOperations.FindMissing(sql.Model, SystemDashboardSeeder.RequiredEntities, existing);
        missing.Should().BeEquivalentTo(
            "dbo.Dashboards", "dbo.DashboardWidgets", "dbo.DashboardAssignments", "dbo.DashboardWidgetAudiences");

        var schema = new Mock<IDatabaseSchemaOperations>();
        schema.SetupGet(s => s.IsRelational).Returns(true);
        schema.Setup(s => s.GetPendingMigrationsAsync(It.IsAny<CancellationToken>())).ReturnsAsync(["20261201204009_Add_Dashboards"]);
        schema.Setup(s => s.FindMissingSchemaObjectsAsync(SystemDashboardSeeder.RequiredEntities, It.IsAny<CancellationToken>())).ReturnsAsync(missing);
        var startup = await DatabaseStartup.InitializeAsync(schema.Object, migrateOnStartup: false, NullLogger.Instance);

        var ran = await startup.RunSeederAsync(nameof(SystemDashboardSeeder), SystemDashboardSeeder.RequiredEntities, SeedAsync);

        ran.Should().BeFalse();
        (await Db.Dashboards.AnyAsync()).Should().BeFalse();
    }

    /// <summary>The start must pass the seeder's own table list, or the skip above never happens.</summary>
    [Fact]
    public void The_startup_registers_the_seeder_with_its_table_list()
    {
        var program = File.ReadAllText(Path.Combine(BackendRoot(), "ActionTracker.API", "Program.cs"));
        program.Should().MatchRegex(
            @"SeedWithContext\(nameof\(SystemDashboardSeeder\),\s*SystemDashboardSeeder\.RequiredEntities,\s*SystemDashboardSeeder\.SeedAsync\)");
        program.IndexOf("nameof(SystemDashboardSeeder)", StringComparison.Ordinal).Should()
            .BeGreaterThan(program.IndexOf("nameof(RoleSeeder)", StringComparison.Ordinal), "it needs the Admin role's id");
    }

    private static string BackendRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "ActionTracker.sln"))) return dir.FullName;
        throw new InvalidOperationException("ActionTracker.sln not found above the test output.");
    }

    // ── The definitions ──────────────────────────────────────────────────────

    [Fact]
    public void Every_definition_uses_catalogue_widgets_valid_widths_and_storable_texts()
    {
        SystemDashboards.All.Select(d => d.SystemKey).Should().OnlyHaveUniqueItems().And.OnlyContain(k => k.Length <= 50);
        foreach (var dashboard in SystemDashboards.All)
        {
            DashboardNameRules.NameProblem(dashboard.Name, "dashboard").Should().BeNull();
            dashboard.Description.Length.Should().BeLessThanOrEqualTo(DashboardNameRules.MaxDashboardDescription);
            dashboard.Widgets.Select(w => w.Key).Should().OnlyHaveUniqueItems();
            foreach (var widget in dashboard.Widgets)
            {
                WidgetCatalog.Find(widget.Key).Should().NotBeNull(widget.Key);
                widget.ColSpan.Should().BeInRange(WidgetCatalog.MinColSpan, WidgetCatalog.MaxColSpan);
            }
        }
    }

    [Fact]
    public async Task A_seeded_dashboard_is_locked_but_can_be_assigned_and_cloned()
    {
        await SeedAsync();
        var overview = (await BySystemKeyAsync("overview")).Id;

        var rename = () => As(Me, () => Admin().UpdateAsync(overview, new UpdateDashboardDto { Name = "Mine" }, Me));
        await rename.Should().ThrowAsync<DashboardConflictException>().WithMessage("*is a system dashboard*");

        var detail = await As(Me, () => Admin().GetAsync(overview, Me));
        detail.IsForEveryone.Should().BeTrue();
        detail.Assignments.Should().ContainSingle(a => a.TargetType == DashboardTargetType.Everyone && a.Name == "Everyone" && a.IsAvailable);

        var copy = await As(Me, () => Admin().CloneAsync(overview, new CloneDashboardDto(), Me));
        copy.IsSystem.Should().BeFalse();
        copy.Assignments.Should().BeEmpty("a copy reaches nobody until it is assigned");
        copy.Widgets.Single(w => w.WidgetKey == "projects.portfolio").Audience.Should().ContainSingle(a => a.Name == AppRoles.Admin);
    }
}
