using System.Text.Json;
using System.Text.Json.Serialization;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Validators;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-12 F-8 — a dashboard's context settings (filter-bar controls, required parameter, drill targets, paper):
/// on the viewer's answers only when one is set, drill targets limited to the viewer's own dashboards with a widget for
/// them; the data routes' setup only for a dashboard that shows a control or requires a parameter; the builder's one save
/// (missing keeps, a change needs Edit, a system dashboard refuses, a changed target must be a live dashboard) and clone.
/// </summary>
public class DashboardContextSettingsTests : DashboardTestBase
{
    private const string Me = "u-admin", Assigner = "u-assigner", Ann = "u-ann";

    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public DashboardContextSettingsTests()
    {
        foreach (var action in new[] { "View", "Create", "Edit", "Delete", "Assign" }) Grant("Admin", "DashboardManagement", action);
        Grant("Team Member", "Dashboard");
        User(Me, "Admin");
        User(Assigner, "Admin", "DM Assigner");
        foreach (var action in new[] { "Create", "Delete", "Edit" }) Revoke(Assigner, "DashboardManagement", action);
        User(Ann, "Team Member");
    }

    private void Store(Guid id, Action<Domain.Entities.Dashboard> edit)
    {
        edit(Db.Dashboards.IgnoreQueryFilters().Single(d => d.Id == id));
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    /// <summary>A dashboard Ann has, with a widget she sees.</summary>
    private Guid Board(string name, bool active = true, bool deleted = false, bool withWidget = true, bool assigned = true)
    {
        var id = Dashboard(name, active: active, deleted: deleted);
        if (withWidget) Widget(id, "actions.status");
        if (assigned) AssignUser(id, Ann);
        return id;
    }

    // ── The viewer ───────────────────────────────────────────────────────────

    [Fact]
    public async Task A_dashboard_with_every_setting_at_its_default_answers_without_the_block()
    {
        var id = Board("Plain");

        var mine = await As(Ann, () => Viewer().GetMineAsync());
        var one  = await As(Ann, () => Viewer().GetAsync(id));

        mine.Single().Context.Should().BeNull();
        one.Context.Should().BeNull();
        JsonSerializer.Serialize(mine, ApiJson).Should().NotContain("context");
        (await As(Ann, () => Viewer().GetContextSetupAsync(id))).Should().BeNull();
    }

    [Fact]
    public async Task The_settings_reach_the_viewer_and_the_data_routes_only_when_they_use_the_context()
    {
        var bar = Board("Bar");
        var paper = Board("Paper only");
        Store(bar, d => { d.FilterDepartments = true; d.FilterRag = true; d.RequiredParameter = DashboardParameter.Department; });
        Store(paper, d => d.PrintPaperSize = DashboardPaperSize.A3Landscape);

        var view = await As(Ann, () => Viewer().GetAsync(bar));
        var paperView = await As(Ann, () => Viewer().GetAsync(paper));
        var setup = await As(Ann, () => Viewer().GetContextSetupAsync(bar));

        (view.Context!.FilterBar.Departments, view.Context.FilterBar.ProjectType, view.Context.FilterBar.Rag, view.Context.FilterBar.Period,
            view.Context.Requires, view.Context.PaperSize)
            .Should().Be((true, false, true, false, DashboardParameter.Department, DashboardPaperSize.A4Landscape));
        paperView.Context!.PaperSize.Should().Be(DashboardPaperSize.A3Landscape);
        (await As(Ann, () => Viewer().GetContextSetupAsync(paper))).Should().BeNull("printing on A3 asks for no context");
        setup!.Settings.Requires.Should().Be(DashboardParameter.Department);
        setup.Covered.IsLinked.Should().BeFalse();
        JsonSerializer.Serialize(view, ApiJson).Should().Contain("\"requires\":\"department\"").And.Contain("\"paperSize\":\"a4Landscape\"")
            .And.NotContain("isDefault").And.NotContain("usesContext");
    }

    [Fact]
    public async Task A_drill_target_stays_only_when_it_is_one_of_the_viewers_dashboards_with_a_widget_for_them()
    {
        var source   = Board("Source");
        var mineToo  = Board("Department board");
        var notMine  = Board("Not assigned", assigned: false);
        var empty    = Board("No widget for Ann", withWidget: false);
        var inactive = Board("Inactive", active: false);
        var deleted  = Board("Deleted", deleted: true);
        Widget(empty, "staff.scorecard");   // ManagementDashboard.View — Ann lacks it
        Store(source, d =>
        {
            d.FilterDepartments = true;
            d.DepartmentDashboardId = mineToo; d.ProjectDashboardId = notMine; d.TrackerDashboardId = empty; d.RoadmapDashboardId = source;
        });
        var other = Board("Second source");
        Store(other, d => { d.DepartmentDashboardId = inactive; d.ProjectDashboardId = deleted; d.TrackerDashboardId = mineToo; });

        var one = await As(Ann, () => Viewer().GetAsync(source));
        var mine = await As(Ann, () => Viewer().GetMineAsync());

        one.Context!.DrillTargets.Should().BeEquivalentTo(new DashboardDrillTargetsDto { Department = mineToo, Roadmap = source });
        mine.Single(d => d.Id == source).Context!.DrillTargets.Should().BeEquivalentTo(one.Context.DrillTargets);
        mine.Single(d => d.Id == other).Context!.DrillTargets.Should().BeEquivalentTo(new DashboardDrillTargetsDto { Tracker = mineToo });
        JsonSerializer.Serialize(one, ApiJson).Should().NotContain(notMine.ToString()).And.NotContain(empty.ToString());
    }

    // ── The builder's save ───────────────────────────────────────────────────

    private static DashboardTargetInputDto T(DashboardTargetType type, string id) => new() { TargetType = type, TargetId = id };

    private static SaveDashboardDefinitionDto From(DashboardDetailDto d) => new()
    {
        Version = d.Version, Name = d.Name, Description = d.Description, SortOrder = d.SortOrder, IsActive = d.IsActive,
        WorkspaceIds = d.Workspaces.Select(w => w.WorkspaceId).ToList(),
        Assignments = d.Assignments.Select(a => T(a.TargetType, a.TargetId)).ToList(),
        Widgets = d.Widgets.Select(w => new DashboardDefinitionWidgetDto
        {
            Id = w.Id, WidgetKey = w.WidgetKey, Title = w.Title, ColSpan = w.ColSpan, Settings = w.Settings, IsVisible = w.IsVisible,
            WorkspaceIds = w.Workspaces.Select(x => x.WorkspaceId).ToList(),
            Audience = w.Audience.Select(a => T(a.TargetType, a.TargetId)).ToList(),
        }).ToList(),
    };

    private Task<DashboardDetailDto> SaveAsync(Guid id, Action<SaveDashboardDefinitionDto> edit, string who = Me) =>
        As(who, async () =>
        {
            var draft = From(await Admin().GetAsync(id, who));
            edit(draft);
            return await Admin().SaveDefinitionAsync(id, draft, who);
        });

    private static DashboardContextSettingsDto Settings(Guid? department = null, Guid? roadmap = null) => new()
    {
        FilterBar = new DashboardFilterBarDto { Departments = true, ProjectType = true, Rag = false, Period = true },
        Requires = DashboardParameter.Project,
        PaperSize = DashboardPaperSize.A3Landscape,
        DrillTargets = new DashboardDrillTargetsDto { Department = department, Roadmap = roadmap },
    };

    private DateTime? Stamp(Guid id) => Db.Dashboards.AsNoTracking().Single(d => d.Id == id).UpdatedAt;

    [Fact]
    public async Task The_settings_are_saved_shown_kept_when_missing_and_an_unchanged_copy_writes_nothing()
    {
        var id = Board("Board");
        var target = Board("Target");

        var saved = await SaveAsync(id, d => d.Context = Settings(target, id));
        var stamp = Stamp(id);
        var kept  = await SaveAsync(id, d => d.Description = "Still the same settings");
        var same  = await As(Me, async () =>
        {
            var draft = From(await Admin().GetAsync(id, Me));
            draft.Context = Settings(target, id);
            return await Admin().SaveDefinitionAsync(id, draft, Me);
        });

        saved.Context.Should().BeEquivalentTo(Settings(target, id));
        kept.Context.Should().BeEquivalentTo(Settings(target, id));
        same.Context.Should().BeEquivalentTo(Settings(target, id));
        var stored = Db.Dashboards.AsNoTracking().Single(d => d.Id == id);
        (stored.FilterDepartments, stored.FilterProjectType, stored.FilterRag, stored.FilterPeriod, stored.RequiredParameter,
            stored.PrintPaperSize, stored.DepartmentDashboardId, stored.RoadmapDashboardId, stored.ProjectDashboardId, stored.TrackerDashboardId)
            .Should().Be((true, true, false, true, DashboardParameter.Project, DashboardPaperSize.A3Landscape, target, id, (Guid?)null, (Guid?)null));
        stamp.Should().NotBeNull();
    }

    [Fact]
    public async Task Sending_the_stored_settings_back_changes_nothing_not_even_the_stamp()
    {
        var id = Board("Board");
        await SaveAsync(id, d => d.Context = Settings());
        var before = Stamp(id);

        await SaveAsync(id, d => d.Context = Settings());

        Stamp(id).Should().Be(before);
    }

    [Fact]
    public async Task A_change_needs_edit_and_a_system_dashboard_refuses_it()
    {
        var id = Board("Board");
        var system = Dashboard("Overview", system: true);

        var assigner = () => SaveAsync(id, d => d.Context = Settings(), Assigner);
        var onSystem = () => SaveAsync(system, d => d.Context = Settings());
        var keepOnSystem = await SaveAsync(system, d => d.Context = null);

        await assigner.Should().ThrowAsync<DashboardManagementForbiddenException>().WithMessage("*filter and print settings*Edit*");
        await onSystem.Should().ThrowAsync<DashboardConflictException>();
        keepOnSystem.Context.Should().BeEquivalentTo(new DashboardContextSettingsDto());
    }

    [Fact]
    public async Task A_changed_target_must_be_a_live_dashboard_and_a_refusal_changes_nothing()
    {
        var id = Board("Board");
        var deleted = Board("Deleted", deleted: true);
        var inactive = Board("Inactive", active: false);
        var before = Stamp(id);

        async Task Refused(Action<SaveDashboardDefinitionDto> edit, string message) =>
            (await FluentActions.Awaiting(() => SaveAsync(id, edit)).Should().ThrowAsync<ArgumentException>()).Which.Message.Should().Be(message);

        await Refused(d => d.Context = Settings(deleted), "The department drill target is not a dashboard (any more).");
        await Refused(d => d.Context = Settings(roadmap: Guid.NewGuid()), "The roadmap drill target is not a dashboard (any more).");
        await Refused(d => d.Context = Settings(Guid.Empty), "A drill target's dashboard id is empty.");
        await Refused(d => { d.Context = Settings(); d.Context.Requires = (DashboardParameter)7; },
            "A dashboard is opened with no parameter, a department or a project.");
        await Refused(d => { d.Context = Settings(); d.Context.PaperSize = (DashboardPaperSize)9; }, "A dashboard prints on A4 or A3 landscape.");
        await Refused(d => d.Context = new DashboardContextSettingsDto { FilterBar = null!, DrillTargets = new() },
            "Send the filter bar and the drill targets with the context settings.");
        Stamp(id).Should().Be(before);
        Db.Dashboards.AsNoTracking().Single(d => d.Id == id).RequiredParameter.Should().Be(DashboardParameter.None);

        (await SaveAsync(id, d => d.Context = Settings(inactive, id))).Context.DrillTargets.Department.Should().Be(inactive,
            "an inactive dashboard is live; the viewer leaves it out while it is inactive");
    }

    [Fact]
    public async Task A_stored_target_deleted_since_is_kept_while_the_save_leaves_it_as_it_is()
    {
        var id = Board("Board");
        var target = Board("Target");
        await SaveAsync(id, d => d.Context = Settings(target));
        Store(target, d => d.IsDeleted = true);

        var saved = await SaveAsync(id, d => { d.Context = Settings(target); d.Context.FilterBar.Rag = true; });

        (saved.Context.DrillTargets.Department, saved.Context.FilterBar.Rag).Should().Be((target, true));
    }

    [Fact]
    public async Task A_clone_copies_the_settings_and_a_target_to_itself_becomes_one_to_the_clone()
    {
        var id = Board("Board");
        var target = Board("Target");
        await SaveAsync(id, d => d.Context = Settings(target, id));

        var clone = await As(Me, () => Admin().CloneAsync(id, new CloneDashboardDto { Name = "Board copy" }, Me));

        clone.Context.Should().BeEquivalentTo(Settings(target, clone.Id));
    }

    [Fact]
    public void The_validator_refuses_a_value_that_is_not_one()
    {
        var validator = new SaveDashboardDefinitionDtoValidator();
        SaveDashboardDefinitionDto Draft(DashboardContextSettingsDto? context) => new()
        {
            Version = "1", Name = "Board", WorkspaceIds = [], Assignments = [], Widgets = [], Context = context,
        };

        validator.Validate(Draft(null)).IsValid.Should().BeTrue();
        validator.Validate(Draft(Settings())).IsValid.Should().BeTrue();
        validator.Validate(Draft(new DashboardContextSettingsDto { Requires = (DashboardParameter)3 })).Errors
            .Should().ContainSingle(e => e.PropertyName == "Context.Requires");
        validator.Validate(Draft(new DashboardContextSettingsDto { PaperSize = (DashboardPaperSize)2 })).Errors
            .Should().ContainSingle(e => e.PropertyName == "Context.PaperSize");
        validator.Validate(Draft(new DashboardContextSettingsDto { FilterBar = null! })).Errors
            .Should().ContainSingle(e => e.PropertyName == "Context.FilterBar");
        validator.Validate(Draft(new DashboardContextSettingsDto { DrillTargets = null! })).Errors
            .Should().ContainSingle(e => e.PropertyName == "Context.DrillTargets");
    }
}
