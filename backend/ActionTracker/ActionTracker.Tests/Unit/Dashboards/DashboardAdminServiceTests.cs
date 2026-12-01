using System.Text.Json;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-1 — Dashboards Management: names, the system-dashboard lock (409 for
/// everything but assignments and clone), clone, widgets against the catalogue,
/// assignment targets, and workspace links (only visible ones named or changed; hidden
/// ones kept and counted).
/// </summary>
public class DashboardAdminServiceTests : DashboardTestBase
{
    private const string Me = "u-admin";
    private readonly Guid _alpha, _vault;

    public DashboardAdminServiceTests()
    {
        User(Me, "Admin");
        User("u-vic", "Team Member");
        _alpha = Workspace("Alpha");
        _vault = Workspace("Vault", isPrivate: true, members: ["u-vic"]);   // Me cannot see it
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private Task<DashboardDetailDto> CreateAsync(string name) =>
        As(Me, () => Admin().CreateAsync(new CreateDashboardDto { Name = name }, Me));

    // ── Names ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("team overview")]
    [InlineData("  TEAM   Overview ")]
    public async Task Names_are_unique_among_live_dashboards_ignoring_case(string again)
    {
        await CreateAsync("Team Overview");
        var act = () => CreateAsync(again);
        await act.Should().ThrowAsync<DashboardConflictException>().WithMessage("*already exists*");
    }

    [Fact]
    public async Task A_deleted_name_can_be_reused_and_restoring_onto_a_taken_name_is_a_conflict()
    {
        var first = await CreateAsync("Team Overview");
        await As(Me, () => Admin().DeleteAsync(first.Id, Me));
        await CreateAsync("team overview");

        var restore = () => As(Me, () => Admin().RestoreAsync(first.Id, Me));
        await restore.Should().ThrowAsync<DashboardConflictException>();
    }

    // ── System dashboards ────────────────────────────────────────────────────

    [Fact]
    public async Task A_system_dashboard_refuses_every_change_but_its_assignments_with_409()
    {
        var system = Dashboard("Overview", system: true);
        var widget = Widget(system, "actions.status");
        var svc = Admin();

        var attempts = new Func<Task>[]
        {
            () => As(Me, () => svc.DeleteAsync(system, Me)),
            () => As(Me, () => svc.UpdateAsync(system, new UpdateDashboardDto { Name = "Renamed" }, Me)),
            () => As(Me, () => svc.SetActiveAsync(system, new SetDashboardActiveDto { IsActive = false }, Me)),
            () => As(Me, () => svc.AddWidgetAsync(system, new AddDashboardWidgetDto { WidgetKey = "actions.by-age" }, Me)),
            () => As(Me, () => svc.UpdateWidgetAsync(system, widget, new UpdateDashboardWidgetDto { ColSpan = 2 }, Me)),
            () => As(Me, () => svc.DeleteWidgetAsync(system, widget, Me)),
            () => As(Me, () => svc.ReorderWidgetsAsync(system, new ReorderDashboardWidgetsDto { WidgetIds = [widget] }, Me)),
            () => As(Me, () => svc.SetWidgetAudienceAsync(system, widget, new DashboardTargetsDto(), Me)),
            () => As(Me, () => svc.SetWidgetWorkspacesAsync(system, widget, new DashboardWorkspacesDto(), Me)),
            () => As(Me, () => svc.SetWorkspacesAsync(system, new DashboardWorkspacesDto { WorkspaceIds = [_alpha] }, Me)),
        };
        foreach (var attempt in attempts)
            await attempt.Should().ThrowAsync<DashboardConflictException>().WithMessage("*is a system dashboard*");

        var stored = await Db.Dashboards.IgnoreQueryFilters().SingleAsync(d => d.Id == system);
        stored.Should().Match<ActionTracker.Domain.Entities.Dashboard>(d => !d.IsDeleted && d.IsActive && d.Name == "Overview");
        (await Db.DashboardWidgets.CountAsync(w => w.DashboardId == system)).Should().Be(1);

        var assigned = await As(Me, () => svc.SetAssignmentsAsync(system,
            new DashboardTargetsDto { Targets = [new() { TargetType = DashboardTargetType.Role, TargetId = Role("Team Member") }] }, Me));
        assigned.Assignments.Should().ContainSingle(a => a.Name == "Team Member");
    }

    [Fact]
    public async Task A_system_dashboard_cannot_be_deleted_but_its_clone_can()
    {
        var system = Dashboard("Overview", system: true);
        var delete = () => As(Me, () => Admin().DeleteAsync(system, Me));
        await delete.Should().ThrowAsync<DashboardConflictException>();

        var clone = await As(Me, () => Admin().CloneAsync(system, new CloneDashboardDto(), Me));
        clone.IsSystem.Should().BeFalse();
        clone.SystemKey.Should().BeNull();
        await As(Me, () => Admin().DeleteAsync(clone.Id, Me));
        (await Db.Dashboards.IgnoreQueryFilters().SingleAsync(d => d.Id == clone.Id)).IsDeleted.Should().BeTrue();
    }

    // ── Clone ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Clone_copies_widgets_audiences_and_every_workspace_link_but_not_the_assignments()
    {
        var source = Dashboard("Ops", system: true);
        AssignRole(source, "Team Member");
        LinkDashboard(source, _alpha, _vault);           // Vault: hidden from Me
        var w1 = Widget(source, "actions.status", 1, audience: (DashboardTargetType.User, "u-vic"));
        Widget(source, "actions.by-age", 2, visible: false);
        LinkWidget(w1, _vault);

        var clone = await As(Me, () => Admin().CloneAsync(source, new CloneDashboardDto(), Me));

        clone.Name.Should().Be("Copy of Ops");
        clone.Assignments.Should().BeEmpty();
        clone.Workspaces.Select(w => w.WorkspaceId).Should().Equal(_alpha);
        clone.HiddenWorkspaceCount.Should().Be(1, "the link to Vault is copied although Me cannot see it");
        (await Db.DashboardWorkspaces.Where(x => x.DashboardId == clone.Id).Select(x => x.WorkspaceId).ToListAsync())
            .Should().BeEquivalentTo([_alpha, _vault]);
        clone.Widgets.Select(w => (w.WidgetKey, w.IsVisible, w.SortOrder)).Should().Equal(
            ("actions.status", true, 1), ("actions.by-age", false, 2));
        clone.Widgets[0].Audience.Should().ContainSingle(a => a.TargetId == "u-vic");
        clone.Widgets[0].HiddenWorkspaceCount.Should().Be(1);

        var second = await As(Me, () => Admin().CloneAsync(source, new CloneDashboardDto(), Me));
        second.Name.Should().Be("Copy of Ops (2)");
    }

    // ── Widgets ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_widget_must_be_a_catalogue_key_with_valid_settings_and_width()
    {
        var d = await CreateAsync("Board");
        var svc = Admin();

        var unknown = () => As(Me, () => svc.AddWidgetAsync(d.Id, new AddDashboardWidgetDto { WidgetKey = "actions.everything" }, Me));
        await unknown.Should().ThrowAsync<ArgumentException>().WithMessage("*not a widget of the catalogue*");

        var badSetting = () => As(Me, () => svc.AddWidgetAsync(d.Id,
            new AddDashboardWidgetDto { WidgetKey = "actions.status", Settings = Json("""{"topN":5}""") }, Me));
        await badSetting.Should().ThrowAsync<ArgumentException>().WithMessage("*has no settings*");

        var outOfRange = () => As(Me, () => svc.AddWidgetAsync(d.Id,
            new AddDashboardWidgetDto { WidgetKey = "actions.recent", Settings = Json("""{"topN":51}""") }, Me));
        await outOfRange.Should().ThrowAsync<ArgumentException>().WithMessage("*1 to 50*");

        var wide = () => As(Me, () => svc.AddWidgetAsync(d.Id, new AddDashboardWidgetDto { WidgetKey = "actions.status", ColSpan = 4 }, Me));
        await wide.Should().ThrowAsync<ArgumentException>();

        var ok = await As(Me, () => svc.AddWidgetAsync(d.Id,
            new AddDashboardWidgetDto { WidgetKey = "actions.recent", Settings = Json("""{"topN":7}"""), Title = "  Latest  " }, Me));
        ok.Widgets.Should().ContainSingle();
        ok.Widgets[0].Should().Match<DashboardWidgetAdminDto>(w => w.Title == "Latest" && w.ColSpan == 2 && w.InCatalog);
        ok.Widgets[0].Settings.GetProperty("topN").GetInt32().Should().Be(7);
    }

    [Fact]
    public async Task Removing_a_widget_takes_its_audience_and_links_and_closes_the_gap_in_the_order()
    {
        var d = await CreateAsync("Board");
        var svc = Admin();
        foreach (var key in new[] { "actions.status", "actions.by-age", "actions.by-due" })
            await As(Me, () => svc.AddWidgetAsync(d.Id, new AddDashboardWidgetDto { WidgetKey = key }, Me));
        var middle = (await As(Me, () => svc.GetAsync(d.Id, Me))).Widgets[1].Id;
        await As(Me, () => svc.SetWidgetAudienceAsync(d.Id, middle,
            new DashboardTargetsDto { Targets = [new() { TargetType = DashboardTargetType.User, TargetId = "u-vic" }] }, Me));

        var after = await As(Me, () => svc.DeleteWidgetAsync(d.Id, middle, Me));

        after.Widgets.Select(w => (w.WidgetKey, w.SortOrder)).Should().Equal(("actions.status", 1), ("actions.by-due", 2));
        (await Db.DashboardWidgetAudiences.CountAsync()).Should().Be(0);
    }

    // ── Targets ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_new_target_must_be_an_existing_role_id_an_active_user_or_a_live_group()
    {
        var d = await CreateAsync("Board");
        User("u-gone", false);
        var deleted = Group("Old");
        Db.UserGroups.Find(deleted)!.IsDeleted = true;
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        async Task Refused(DashboardTargetType type, string id, string message)
        {
            var act = () => As(Me, () => Admin().SetAssignmentsAsync(d.Id,
                new DashboardTargetsDto { Targets = [new() { TargetType = type, TargetId = id }] }, Me));
            await act.Should().ThrowAsync<ArgumentException>().WithMessage(message);
        }

        await Refused(DashboardTargetType.Role, "Team Member", "*does not exist*");   // a name, not an id
        await Refused(DashboardTargetType.User, "u-nobody", "*does not exist*");
        await Refused(DashboardTargetType.User, "u-gone", "*inactive*");
        await Refused(DashboardTargetType.Group, deleted.ToString(), "*does not exist or is deleted*");
        await Refused(DashboardTargetType.Group, "not-a-guid", "*not a valid group id*");
    }

    [Fact]
    public async Task Targets_that_went_dead_stay_when_the_list_is_saved_again_and_are_flagged()
    {
        var d = Dashboard("Board");
        User("u-later");
        AssignUser(d, "u-later");
        SetActive("u-later", false);
        var ghostRole = Guid.NewGuid().ToString();
        Assign(d, DashboardTargetType.Role, ghostRole);

        var saved = await As(Me, () => Admin().SetAssignmentsAsync(d, new DashboardTargetsDto
        {
            Targets = [new() { TargetType = DashboardTargetType.User, TargetId = "u-later" },
                       new() { TargetType = DashboardTargetType.Role, TargetId = ghostRole }],
        }, Me));

        saved.Assignments.Should().HaveCount(2).And.OnlyContain(a => !a.IsAvailable);
        saved.Assignments.Single(a => a.TargetType == DashboardTargetType.Role).Note.Should().Be("This role no longer exists.");
        saved.Assignments.Single(a => a.TargetType == DashboardTargetType.User).Note.Should().Be("This user is inactive.");
    }

    // ── Workspace links ──────────────────────────────────────────────────────

    [Fact]
    public async Task Workspace_links_name_only_visible_workspaces_and_a_save_keeps_the_hidden_ones()
    {
        var d = Dashboard("Board");
        LinkDashboard(d, _vault);   // linked by someone who can see Vault

        var detail = await As(Me, () => Admin().GetAsync(d, Me));
        detail.Workspaces.Should().BeEmpty();
        detail.HiddenWorkspaceCount.Should().Be(1);

        var saved = await As(Me, () => Admin().SetWorkspacesAsync(d, new DashboardWorkspacesDto { WorkspaceIds = [_alpha] }, Me));
        saved.Workspaces.Select(w => w.WorkspaceId).Should().Equal(_alpha);
        (await Db.DashboardWorkspaces.Where(x => x.DashboardId == d).Select(x => x.WorkspaceId).ToListAsync())
            .Should().BeEquivalentTo([_alpha, _vault], "Me cannot remove a narrowing Me cannot see");

        var cleared = await As(Me, () => Admin().SetWorkspacesAsync(d, new DashboardWorkspacesDto(), Me));
        cleared.HiddenWorkspaceCount.Should().Be(1);
        (await Db.DashboardWorkspaces.CountAsync(x => x.DashboardId == d)).Should().Be(1);
    }

    [Fact]
    public async Task A_new_link_must_be_to_a_visible_live_workspace_and_a_widget_only_narrows_its_dashboard()
    {
        var d = await CreateAsync("Board");
        var archived = Workspace("Old", isActive: false);
        var beta = Workspace("Beta");

        var hidden = () => As(Me, () => Admin().SetWorkspacesAsync(d.Id, new DashboardWorkspacesDto { WorkspaceIds = [_vault] }, Me));
        await hidden.Should().ThrowAsync<ArgumentException>().WithMessage("*does not exist or you cannot see it*");
        var unknown = () => As(Me, () => Admin().SetWorkspacesAsync(d.Id, new DashboardWorkspacesDto { WorkspaceIds = [Guid.NewGuid()] }, Me));
        await unknown.Should().ThrowAsync<ArgumentException>().WithMessage("*does not exist or you cannot see it*");
        var old = () => As(Me, () => Admin().SetWorkspacesAsync(d.Id, new DashboardWorkspacesDto { WorkspaceIds = [archived] }, Me));
        await old.Should().ThrowAsync<ArgumentException>().WithMessage("*Archived*");

        await As(Me, () => Admin().SetWorkspacesAsync(d.Id, new DashboardWorkspacesDto { WorkspaceIds = [_alpha] }, Me));
        var withWidget = await As(Me, () => Admin().AddWidgetAsync(d.Id, new AddDashboardWidgetDto { WidgetKey = "actions.status" }, Me));
        var widgetId = withWidget.Widgets[0].Id;
        var outside = () => As(Me, () => Admin().SetWidgetWorkspacesAsync(d.Id, widgetId, new DashboardWorkspacesDto { WorkspaceIds = [beta] }, Me));
        await outside.Should().ThrowAsync<ArgumentException>().WithMessage("*only be limited to workspaces the dashboard is limited to*");
        var inside = await As(Me, () => Admin().SetWidgetWorkspacesAsync(d.Id, widgetId, new DashboardWorkspacesDto { WorkspaceIds = [_alpha] }, Me));
        inside.Widgets[0].Workspaces.Select(w => w.WorkspaceId).Should().Equal(_alpha);
    }

    [Fact]
    public async Task Unknown_or_deleted_dashboards_and_widgets_are_not_found()
    {
        var d = await CreateAsync("Board");
        await As(Me, () => Admin().DeleteAsync(d.Id, Me));

        var get = () => As(Me, () => Admin().GetAsync(d.Id, Me));
        await get.Should().ThrowAsync<KeyNotFoundException>();
        var widget = () => As(Me, () => Admin().AddWidgetAsync(d.Id, new AddDashboardWidgetDto { WidgetKey = "actions.status" }, Me));
        await widget.Should().ThrowAsync<KeyNotFoundException>();
        var other = await CreateAsync("Other");
        var foreignWidget = () => As(Me, () => Admin().DeleteWidgetAsync(other.Id, Guid.NewGuid(), Me));
        await foreignWidget.Should().ThrowAsync<KeyNotFoundException>();

        (await As(Me, () => Admin().GetAllAsync(false, Me))).Select(x => x.Name).Should().Equal("Other");
        (await As(Me, () => Admin().GetAllAsync(true, Me))).Should().HaveCount(2);
    }
}
