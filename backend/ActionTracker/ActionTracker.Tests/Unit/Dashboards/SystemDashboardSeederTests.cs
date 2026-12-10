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
/// the seeder is skipped while its tables are missing. WO-2026-12 W-6 — the five executive dashboards:
/// assigned to the VP role, seeded with their context and drill targets, exactly the rows production's
/// next start inserts.
/// </summary>
public class SystemDashboardSeederTests : DashboardTestBase
{
    private const string Me = "u-admin";

    public SystemDashboardSeederTests()
    {
        User(Me, AppRoles.Admin);
        Role(AppRoles.VP);   // WO-2026-12 W-6: the executive dashboards are assigned to it
    }

    private static readonly string[] ExecKeys = ["exec-overview", "exec-department", "exec-project", "exec-actions", "exec-roadmap"];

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
    public async Task The_first_run_inserts_the_ten_dashboards_with_their_widgets_and_their_one_assignment()
    {
        await SeedAsync();

        var dashboards = await Db.Dashboards.AsNoTracking().OrderBy(d => d.SortOrder).ToListAsync();
        dashboards.Select(d => (d.SystemKey, d.Name, d.SortOrder, d.IsSystem, d.IsActive)).Should().Equal(
            ("overview", "Overview", 1, true, true), ("actions", "Action Items", 2, true, true),
            ("projects", "Projects", 3, true, true), ("strategy", "Strategy", 4, true, true),
            ("staff", "Staff performance", 5, true, true),   // WO-2026-11 D-5
            ("exec-overview", "Portfolio overview", 6, true, true), ("exec-department", "Department view", 7, true, true),
            ("exec-project", "Project view", 8, true, true), ("exec-actions", "Office action tracker", 9, true, true),
            ("exec-roadmap", "Portfolio roadmap", 10, true, true));   // WO-2026-12 W-6

        // The rows a new database's first start inserts (D-3's 27 widgets + D-5's 3 + W-6's 25).
        (await Db.DashboardWidgets.CountAsync()).Should().Be(55);
        (await Db.DashboardAssignments.CountAsync()).Should().Be(10);
        (await Db.DashboardWidgetAudiences.CountAsync()).Should().Be(1);
        (await Db.DashboardWorkspaces.CountAsync()).Should().Be(0);

        // One assignment each: everyone for D-3 / D-5, the VP role for W-6 (AM-5).
        var assignments = await Db.DashboardAssignments.AsNoTracking().ToListAsync();
        foreach (var dashboard in dashboards)
            assignments.Where(a => a.DashboardId == dashboard.Id).Select(a => (a.TargetType, a.TargetId)).Should().ContainSingle()
                .Which.Should().Be(ExecKeys.Contains(dashboard.SystemKey!) ? (DashboardTargetType.Role, Role(AppRoles.VP)) : (DashboardTargetType.Everyone, "*"),
                    dashboard.SystemKey);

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
        (await Db.DashboardWidgets.CountAsync()).Should().Be(55);
        (await Db.DashboardAssignments.CountAsync()).Should().Be(10);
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

    // ── WO-2026-12 W-6: the executive dashboards ─────────────────────────────

    /// <summary>A dashboard's context columns and drill targets as stored.</summary>
    private static object ContextOf(Dashboard d) => new
    {
        d.FilterDepartments, d.FilterProjectType, d.FilterRag, d.FilterPeriod, d.RequiredParameter, d.PrintPaperSize,
        d.DepartmentDashboardId, d.ProjectDashboardId, d.TrackerDashboardId, d.RoadmapDashboardId, d.OfficeWorkspaceId,
    };

    /// <summary>
    /// Production on 2026-12-10 (read-only): the five D-3 / D-5 dashboards (sort orders 1–5, assigned to everyone),
    /// a live "test" dashboard of an administrator (sort order 6, assigned to the Admin role, an office pin), deleted
    /// ones, and the VP role with nobody in it. The next start inserts exactly the five executive dashboards — 5
    /// <c>Dashboards</c>, 25 <c>DashboardWidgets</c> with <c>{}</c>, 5 <c>DashboardAssignments</c> to the VP role, no
    /// audience, no link — with their context and drill targets, and changes nothing else. The expected rows are
    /// written out here, not read from the definitions.
    /// </summary>
    [Fact]
    public async Task On_productions_five_the_next_start_inserts_exactly_the_five_executive_dashboards_and_changes_nothing_else()
    {
        await SeedAsync();
        await RemoveExecutiveDashboardsAsync();
        var test = Dashboard("test", sortOrder: 6);
        AssignRole(test, AppRoles.Admin);
        Widget(test, "projects.status", 1); Widget(test, "portfolio.stats", 2);
        (await Db.Dashboards.FindAsync(test))!.OfficeWorkspaceId = Guid.NewGuid();
        await Db.SaveChangesAsync();
        Dashboard("AI-VP-Dashboard", sortOrder: 6, deleted: true);
        Db.ChangeTracker.Clear();
        var before = await SnapshotAsync();
        var rowsBefore = (Dashboards: await Db.Dashboards.IgnoreQueryFilters().CountAsync(), Widgets: await Db.DashboardWidgets.CountAsync(),
            Assignments: await Db.DashboardAssignments.CountAsync(), Audiences: await Db.DashboardWidgetAudiences.CountAsync(),
            Links: await Db.DashboardWorkspaces.CountAsync(), WidgetLinks: await Db.DashboardWidgetWorkspaces.CountAsync());

        await SeedAsync();

        var inserted = await Db.Dashboards.AsNoTracking().Where(d => d.SystemKey != null && ExecKeys.Contains(d.SystemKey))
            .OrderBy(d => d.SortOrder).ToListAsync();
        Guid Id(string key) => inserted.Single(d => d.SystemKey == key).Id;
        inserted.Select(d => new { d.SystemKey, d.Name, d.SortOrder, d.IsSystem, d.IsActive, d.IsDeleted, d.UpdatedAt, d.Description })
            .Should().Equal(
                new { SystemKey = (string?)"exec-overview", Name = "Portfolio overview", SortOrder = 6, IsSystem = true, IsActive = true, IsDeleted = false, UpdatedAt = (DateTime?)null,
                      Description = (string?)"The office's projects by department: figures, department health, projects needing attention, office actions, project types and the gates ahead" },
                new { SystemKey = (string?)"exec-department", Name = "Department view", SortOrder = 7, IsSystem = true, IsActive = true, IsDeleted = false, UpdatedAt = (DateTime?)null,
                      Description = (string?)"One department of the office: its figures, its projects, baseline against forecast and its most urgent office actions" },
                new { SystemKey = (string?)"exec-project", Name = "Project view", SortOrder = 8, IsSystem = true, IsActive = true, IsDeleted = false, UpdatedAt = (DateTime?)null,
                      Description = (string?)"One project of the office: header, figures, milestones, progress history, decisions, risks and issues, and its latest status" },
                new { SystemKey = (string?)"exec-actions", Name = "Office action tracker", SortOrder = 9, IsSystem = true, IsActive = true, IsDeleted = false, UpdatedAt = (DateTime?)null,
                      Description = (string?)"The action items the office created: figures against their targets, the tracker, owners, sources and closures per week" },
                new { SystemKey = (string?)"exec-roadmap", Name = "Portfolio roadmap", SortOrder = 10, IsSystem = true, IsActive = true, IsDeleted = false, UpdatedAt = (DateTime?)null,
                      Description = (string?)"The office's projects on a timeline with gates, dependencies and planning periods, the milestone load by month and the watch-list" });

        // The context (F-8): filter bar, required parameter, paper; every one leads to the department view, the project
        // view, the tracker and the roadmap (a dashboard of that kind leads to itself).
        var (dept, proj, act, road) = (Id("exec-department"), Id("exec-project"), Id("exec-actions"), Id("exec-roadmap"));
        inserted.Select(ContextOf).Should().Equal(
            new { FilterDepartments = true, FilterProjectType = true, FilterRag = true, FilterPeriod = true, RequiredParameter = DashboardParameter.None, PrintPaperSize = DashboardPaperSize.A4Landscape,
                  DepartmentDashboardId = (Guid?)dept, ProjectDashboardId = (Guid?)proj, TrackerDashboardId = (Guid?)act, RoadmapDashboardId = (Guid?)road, OfficeWorkspaceId = (Guid?)null },
            new { FilterDepartments = true, FilterProjectType = true, FilterRag = true, FilterPeriod = true, RequiredParameter = DashboardParameter.Department, PrintPaperSize = DashboardPaperSize.A4Landscape,
                  DepartmentDashboardId = (Guid?)dept, ProjectDashboardId = (Guid?)proj, TrackerDashboardId = (Guid?)act, RoadmapDashboardId = (Guid?)road, OfficeWorkspaceId = (Guid?)null },
            new { FilterDepartments = false, FilterProjectType = false, FilterRag = false, FilterPeriod = false, RequiredParameter = DashboardParameter.Project, PrintPaperSize = DashboardPaperSize.A4Landscape,
                  DepartmentDashboardId = (Guid?)dept, ProjectDashboardId = (Guid?)proj, TrackerDashboardId = (Guid?)act, RoadmapDashboardId = (Guid?)road, OfficeWorkspaceId = (Guid?)null },
            new { FilterDepartments = true, FilterProjectType = false, FilterRag = false, FilterPeriod = false, RequiredParameter = DashboardParameter.None, PrintPaperSize = DashboardPaperSize.A4Landscape,
                  DepartmentDashboardId = (Guid?)dept, ProjectDashboardId = (Guid?)proj, TrackerDashboardId = (Guid?)act, RoadmapDashboardId = (Guid?)road, OfficeWorkspaceId = (Guid?)null },
            new { FilterDepartments = true, FilterProjectType = false, FilterRag = true, FilterPeriod = false, RequiredParameter = DashboardParameter.None, PrintPaperSize = DashboardPaperSize.A3Landscape,
                  DepartmentDashboardId = (Guid?)dept, ProjectDashboardId = (Guid?)proj, TrackerDashboardId = (Guid?)act, RoadmapDashboardId = (Guid?)road, OfficeWorkspaceId = (Guid?)null });

        // 25 widgets, in order, each with "{}", visible and its catalogue title.
        async Task<List<(string, int, int)>> WidgetsOf(string key)
        {
            var id = Id(key);
            return (await Db.DashboardWidgets.AsNoTracking().Where(w => w.DashboardId == id).OrderBy(w => w.SortOrder).ToListAsync())
                .Select(w => { (w.ConfigJson, w.IsVisible, w.Title).Should().Be(("{}", true, (string?)null)); return (w.WidgetKey, w.ColSpan, w.SortOrder); })
                .ToList();
        }
        (await WidgetsOf("exec-overview")).Should().Equal(("portfolio.stats", 3, 1), ("portfolio.department-health", 3, 2),
            ("portfolio.attention", 2, 3), ("office.actions-by-department", 1, 4), ("portfolio.type-split", 1, 5), ("portfolio.upcoming-gates", 2, 6));
        (await WidgetsOf("exec-department")).Should().Equal(("portfolio.stats", 3, 1), ("portfolio.project-table", 3, 2),
            ("portfolio.baseline-vs-forecast", 2, 3), ("office.actions-list", 1, 4));
        (await WidgetsOf("exec-project")).Should().Equal(("project.header", 3, 1), ("project.stats", 3, 2), ("project.milestones", 2, 3),
            ("project.progress-history", 1, 4), ("project.decisions", 1, 5), ("project.risks-issues", 1, 6), ("project.latest-status", 1, 7));
        (await WidgetsOf("exec-actions")).Should().Equal(("office.actions-stats", 3, 1), ("office.actions-tracker", 3, 2),
            ("office.actions-by-owner", 1, 3), ("office.actions-by-source", 1, 4), ("office.actions-closed-per-week", 1, 5));
        (await WidgetsOf("exec-roadmap")).Should().Equal(("roadmap.gantt", 3, 1), ("roadmap.load-by-month", 2, 2), ("roadmap.watch-list", 1, 3));

        var vp = Role(AppRoles.VP);
        (await Db.DashboardAssignments.AsNoTracking().Where(a => inserted.Select(d => d.Id).Contains(a.DashboardId))
                .Select(a => new { a.TargetType, a.TargetId }).ToListAsync())
            .Should().HaveCount(5).And.OnlyContain(a => a.TargetType == DashboardTargetType.Role && a.TargetId == vp);
        (await Db.Dashboards.IgnoreQueryFilters().CountAsync(), await Db.DashboardWidgets.CountAsync(), await Db.DashboardAssignments.CountAsync(),
                await Db.DashboardWidgetAudiences.CountAsync(), await Db.DashboardWorkspaces.CountAsync(), await Db.DashboardWidgetWorkspaces.CountAsync())
            .Should().Be((rowsBefore.Dashboards + 5, rowsBefore.Widgets + 25, rowsBefore.Assignments + 5, rowsBefore.Audiences,
                rowsBefore.Links, rowsBefore.WidgetLinks));

        // Everything that was there is as it was.
        await RemoveExecutiveDashboardsAsync();
        (await SnapshotAsync()).Should().Be(before);
    }

    /// <summary>Removes the five executive dashboards' rows (their targets on one another first).</summary>
    private async Task RemoveExecutiveDashboardsAsync()
    {
        var exec = await Db.Dashboards.Include(d => d.Widgets).Include(d => d.Assignments)
            .Where(d => d.SystemKey != null && ExecKeys.Contains(d.SystemKey)).ToListAsync();
        foreach (var d in exec)
            (d.DepartmentDashboardId, d.ProjectDashboardId, d.TrackerDashboardId, d.RoadmapDashboardId) = (null, null, null, null);
        await Db.SaveChangesAsync();
        Db.Dashboards.RemoveRange(exec);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task The_standard_dashboards_keep_no_context_and_the_executive_ones_take_theirs_from_the_definitions()
    {
        await SeedAsync();

        foreach (var definition in SystemDashboards.All)
        {
            var d = await BySystemKeyAsync(definition.SystemKey);
            var c = definition.Context;
            Guid? IdOf(string? key) => key is null ? null : Db.Dashboards.AsNoTracking().Single(x => x.SystemKey == key).Id;
            ContextOf(d).Should().BeEquivalentTo(new
            {
                FilterDepartments = c.Departments, FilterProjectType = c.ProjectType, FilterRag = c.Rag, FilterPeriod = c.Period,
                RequiredParameter = c.Requires, PrintPaperSize = c.Paper,
                DepartmentDashboardId = IdOf(c.DepartmentTarget), ProjectDashboardId = IdOf(c.ProjectTarget),
                TrackerDashboardId = IdOf(c.TrackerTarget), RoadmapDashboardId = IdOf(c.RoadmapTarget), OfficeWorkspaceId = (Guid?)null,
            }, o => o.WithStrictOrdering(), definition.SystemKey);
            if (!ExecKeys.Contains(definition.SystemKey))
                (c, definition.ForRole).Should().Be((new SystemDashboardContext(), (string?)null), "the D-3 / D-5 dashboards are unchanged");
            else
                definition.ForRole.Should().Be(AppRoles.VP);
        }
    }

    /// <summary>The names never say "VP"; every widget is in the catalogue and its seeded settings (none) are valid.</summary>
    [Fact]
    public void The_executive_definitions_are_neutral_known_and_valid()
    {
        var exec = SystemDashboards.All.Where(d => ExecKeys.Contains(d.SystemKey)).ToList();
        exec.Select(d => d.SystemKey).Should().Equal(ExecKeys);
        exec.Should().OnlyContain(d => !System.Text.RegularExpressions.Regex.IsMatch(d.Name + " " + d.Description, @"\bVP\b|vice", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
        foreach (var widget in exec.SelectMany(d => d.Widgets))
        {
            var entry = WidgetCatalog.Find(widget.Key);
            entry.Should().NotBeNull(widget.Key);
            widget.ColSpan.Should().BeInRange(1, 3);
            widget.OnlyForRole.Should().BeNull();
            WidgetSettings.Normalize(entry!, JsonDocument.Parse("{}").RootElement).Should().Be("{}", widget.Key);
        }
        SystemDashboards.All.Select(d => d.Name).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Without_the_VP_role_the_executive_dashboards_wait_and_a_later_start_inserts_them_wired()
    {
        Db.Roles.Remove(await Db.Roles.SingleAsync(r => r.Name == AppRoles.VP));
        await Db.SaveChangesAsync();

        await SeedAsync();
        (await Db.Dashboards.AsNoTracking().OrderBy(d => d.SortOrder).Select(d => d.SystemKey).ToListAsync())
            .Should().Equal("overview", "actions", "projects", "strategy", "staff");

        Role(AppRoles.VP);
        await SeedAsync();
        var exec = await Db.Dashboards.AsNoTracking().Where(d => d.SystemKey != null && ExecKeys.Contains(d.SystemKey)).ToListAsync();
        exec.Should().HaveCount(5);
        var (department, roadmap) = (exec.Single(x => x.SystemKey == "exec-department").Id, exec.Single(x => x.SystemKey == "exec-roadmap").Id);
        exec.Should().OnlyContain(d => d.DepartmentDashboardId == department && d.RoadmapDashboardId == roadmap);
    }

    /// <summary>
    /// A missing executive dashboard is inserted with its targets to the ones already there; those keep exactly what
    /// they had — the seeder never writes a target on a dashboard it did not insert in the same run.
    /// </summary>
    [Fact]
    public async Task A_missing_executive_dashboard_is_inserted_wired_and_the_others_are_not_rewired()
    {
        await SeedAsync();
        var department = await Db.Dashboards.Include(d => d.Widgets).Include(d => d.Assignments).SingleAsync(d => d.SystemKey == "exec-department");
        foreach (var d in await Db.Dashboards.Where(d => d.DepartmentDashboardId == department.Id).ToListAsync())
            d.DepartmentDashboardId = null;   // the targets the others had on it go with it
        await Db.SaveChangesAsync();
        Db.Dashboards.Remove(department);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        var others = await Db.Dashboards.AsNoTracking().Where(d => d.SystemKey != null && ExecKeys.Contains(d.SystemKey))
            .OrderBy(d => d.SortOrder).Select(d => new { d.Id, d.DepartmentDashboardId, d.ProjectDashboardId, d.TrackerDashboardId, d.RoadmapDashboardId })
            .ToListAsync();

        await SeedAsync();

        var inserted = await BySystemKeyAsync("exec-department");
        (inserted.SortOrder, inserted.RequiredParameter).Should().Be((7, DashboardParameter.Department));
        var project = (await BySystemKeyAsync("exec-project")).Id;
        (inserted.DepartmentDashboardId, inserted.ProjectDashboardId).Should().Be((inserted.Id, project));
        (await Db.Dashboards.AsNoTracking().Where(d => d.SystemKey != null && ExecKeys.Contains(d.SystemKey) && d.SystemKey != "exec-department")
                .OrderBy(d => d.SortOrder).Select(d => new { d.Id, d.DepartmentDashboardId, d.ProjectDashboardId, d.TrackerDashboardId, d.RoadmapDashboardId })
                .ToListAsync())
            .Should().Equal(others, "an existing dashboard is never changed");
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
