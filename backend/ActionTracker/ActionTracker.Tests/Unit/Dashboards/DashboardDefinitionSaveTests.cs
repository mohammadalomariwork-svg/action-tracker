using System.Text.Json;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-4 — the builder's save (<c>SaveDefinitionAsync</c>): the whole definition in one call with the
/// rules of the D-1 routes; what changed decides the permission (Edit: details, active flag, layout, settings,
/// links; Assign: assignments and widget audiences); a system dashboard accepts only assignments; the version must
/// still be the stored one; any refusal leaves every row as it was. (The conditional update that makes two saves
/// on the same version exclusive needs SQL Server; it was checked on LocalDB — the InMemory claim compares.)
/// </summary>
public class DashboardDefinitionSaveTests : DashboardTestBase
{
    private const string Me = "u-admin", Editor = "u-editor", Assigner = "u-assigner", Reader = "u-reader", Vic = "u-vic", Tom = "u-tom";
    private readonly Guid _alpha, _beta, _vault, _archived;

    public DashboardDefinitionSaveTests()
    {
        foreach (var action in new[] { "View", "Create", "Edit", "Delete", "Assign" }) Grant("Admin", "DashboardManagement", action);
        User(Me, "Admin");
        // The Admin role makes them see the same workspaces as Me; overrides take back every DashboardManagement
        // action but the one(s) of their test role.
        User(Editor, "Admin", "DM Editor");
        User(Assigner, "Admin", "DM Assigner");
        User(Reader, "Admin", "DM Reader");
        User(Vic, "Team Member");
        User(Tom, "Team Member");
        foreach (var action in new[] { "Create", "Delete", "Assign" }) Revoke(Editor, "DashboardManagement", action);
        foreach (var action in new[] { "Create", "Delete", "Edit" }) Revoke(Assigner, "DashboardManagement", action);
        foreach (var action in new[] { "Create", "Delete", "Edit", "Assign" }) Revoke(Reader, "DashboardManagement", action);
        _alpha    = Workspace("Alpha");
        _beta     = Workspace("Beta");
        _vault    = Workspace("Vault", isPrivate: true, members: [Vic]);   // nobody of the admins sees it
        _archived = Workspace("Old", isActive: false);
    }

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static DashboardTargetInputDto T(DashboardTargetType type, string id = "") => new() { TargetType = type, TargetId = id };

    /// <summary>The draft the builder starts from: exactly what the detail says (the client's own mapping).</summary>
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

    private static DashboardDefinitionWidgetDto New(string key, int colSpan = 1, string? settings = null, string? title = null) =>
        new() { WidgetKey = key, ColSpan = colSpan, Settings = settings is null ? null : Json(settings), Title = title };

    private Task<DashboardDetailDto> GetAsync(Guid id, string who = Me) => As(who, () => Admin().GetAsync(id, who));

    private Task<DashboardDetailDto> SaveAsync(Guid id, SaveDashboardDefinitionDto dto, string who = Me) =>
        As(who, () => Admin().SaveDefinitionAsync(id, dto, who));

    /// <summary>Every row of the dashboard, its widgets, audiences, links and assignments — to prove a refusal changed nothing.</summary>
    private string Snapshot(Guid id)
    {
        Db.ChangeTracker.Clear();
        var d = Db.Dashboards.IgnoreQueryFilters().AsNoTracking().Single(x => x.Id == id);
        var widgets = Db.DashboardWidgets.AsNoTracking().Where(w => w.DashboardId == id).OrderBy(w => w.Id).ToList();
        var ids = widgets.Select(w => w.Id).ToList();
        return JsonSerializer.Serialize(new
        {
            d.Name, d.Description, d.SortOrder, d.IsActive, d.IsDeleted, d.UpdatedAt,
            Widgets = widgets.Select(w => new { w.Id, w.WidgetKey, w.Title, w.ColSpan, w.ConfigJson, w.IsVisible, w.SortOrder, w.UpdatedAt }),
            Audience = Db.DashboardWidgetAudiences.AsNoTracking().Where(a => ids.Contains(a.DashboardWidgetId))
                .OrderBy(a => a.DashboardWidgetId).ThenBy(a => a.TargetId).Select(a => new { a.DashboardWidgetId, a.TargetType, a.TargetId }).ToList(),
            WidgetLinks = Db.DashboardWidgetWorkspaces.AsNoTracking().Where(x => ids.Contains(x.DashboardWidgetId))
                .OrderBy(x => x.DashboardWidgetId).ThenBy(x => x.WorkspaceId).Select(x => new { x.DashboardWidgetId, x.WorkspaceId }).ToList(),
            Links = Db.DashboardWorkspaces.AsNoTracking().Where(x => x.DashboardId == id).OrderBy(x => x.WorkspaceId).Select(x => x.WorkspaceId).ToList(),
            Assignments = Db.DashboardAssignments.AsNoTracking().Where(a => a.DashboardId == id)
                .OrderBy(a => a.TargetType).ThenBy(a => a.TargetId).Select(a => new { a.TargetType, a.TargetId }).ToList(),
        });
    }

    /// <summary>A dashboard with two widgets (one with an audience and a link), a link and an assignment.</summary>
    private async Task<(Guid Id, Guid First, Guid Second)> SeededAsync(string name = "Board")
    {
        var id = (await As(Me, () => Admin().CreateAsync(new CreateDashboardDto { Name = name }, Me))).Id;
        var first = Widget(id, "actions.stats", 1);
        var second = Widget(id, "actions.by-priority", 2, true, (DashboardTargetType.User, Vic));
        LinkDashboard(id, _alpha, _beta);
        LinkWidget(second, _alpha);
        AssignUser(id, Tom);
        return (id, first, second);
    }

    // ── One call ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_whole_builder_session_is_saved_in_one_call()
    {
        var id = (await As(Me, () => Admin().CreateAsync(new CreateDashboardDto { Name = "Draft" }, Me))).Id;
        var group = Group("Leads", Tom);
        var draft = From(await GetAsync(id));
        draft.Name = "  Team   board ";
        draft.Description = "For the leads";
        draft.SortOrder = 7;
        draft.IsActive = false;
        draft.WorkspaceIds = [_alpha, _beta];
        draft.Assignments = [T(DashboardTargetType.Role, Role("Team Member")), T(DashboardTargetType.User, Vic), T(DashboardTargetType.Group, group.ToString())];
        var hidden = New("actions.by-priority", 2);
        hidden.Audience = [T(DashboardTargetType.User, Vic)];
        var narrowed = New("actions.recent", 3, """{"topN": 9}""", "Latest");
        narrowed.WorkspaceIds = [_beta];
        draft.Widgets = [New("actions.stats", 3), hidden, narrowed];

        var saved = await SaveAsync(id, draft);

        saved.Name.Should().Be("Team board");
        saved.Description.Should().Be("For the leads");
        saved.SortOrder.Should().Be(7);
        saved.IsActive.Should().BeFalse();
        saved.Workspaces.Select(w => w.Title).Should().Equal("Alpha", "Beta");
        saved.Assignments.Select(a => (a.TargetType, a.Name)).Should().BeEquivalentTo(new[]
            { (DashboardTargetType.Role, "Team Member"), (DashboardTargetType.User, "u-vic Test"), (DashboardTargetType.Group, "Leads") });
        saved.Widgets.Select(w => (w.WidgetKey, w.ColSpan, w.SortOrder)).Should().Equal(
            ("actions.stats", 3, 1), ("actions.by-priority", 2, 2), ("actions.recent", 3, 3));
        saved.Widgets[1].Audience.Select(a => a.TargetId).Should().Equal(Vic);
        saved.Widgets[2].Title.Should().Be("Latest");
        saved.Widgets[2].Settings.GetRawText().Should().Be("""{"topN":9}""");
        saved.Widgets[2].Workspaces.Select(w => w.Title).Should().Equal("Beta");
        saved.Version.Should().NotBe(draft.Version);
    }

    [Fact]
    public async Task Kept_widgets_keep_their_ids_a_new_order_is_applied_and_removed_ones_go_with_their_audience_and_links()
    {
        var (id, first, second) = await SeededAsync();
        var draft = From(await GetAsync(id));
        draft.Widgets = [draft.Widgets[0].WithColSpan(3), New("risks.top-open", 2)];   // second removed, a new one after the first

        var saved = await SaveAsync(id, draft);

        saved.Widgets.Select(w => w.Id).First().Should().Be(first);
        saved.Widgets.Select(w => w.WidgetKey).Should().Equal("actions.stats", "risks.top-open");
        saved.Widgets[0].ColSpan.Should().Be(3);
        Db.DashboardWidgetAudiences.AsNoTracking().Any(a => a.DashboardWidgetId == second).Should().BeFalse();
        Db.DashboardWidgetWorkspaces.AsNoTracking().Any(x => x.DashboardWidgetId == second).Should().BeFalse();

        // Reorder only.
        var again = From(saved);
        again.Widgets.Reverse();
        (await SaveAsync(id, again)).Widgets.Select(w => w.WidgetKey).Should().Equal("risks.top-open", "actions.stats");
    }

    [Theory]
    [InlineData(Me)]
    [InlineData(Assigner)]
    [InlineData(Editor)]
    public async Task A_save_that_changes_nothing_writes_nothing(string who)
    {
        var (id, _, _) = await SeededAsync();
        var before = Snapshot(id);
        var draft = From(await GetAsync(id));
        draft.Name = "  " + draft.Name + "  ";   // cleans to the same name
        draft.Widgets[0].Settings = Json("{}");

        var saved = await SaveAsync(id, draft, who);

        Snapshot(id).Should().Be(before);
        saved.Version.Should().Be(draft.Version, "nothing was written, not even the stamp");
    }

    // ── Version ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_save_built_on_an_older_version_is_a_conflict_and_changes_nothing()
    {
        var (id, _, _) = await SeededAsync();
        var mine = From(await GetAsync(id));
        var theirs = From(await GetAsync(id));
        theirs.Description = "Changed by someone else";
        await SaveAsync(id, theirs);
        var before = Snapshot(id);

        mine.Name = "Mine";
        var act = () => SaveAsync(id, mine);

        await act.Should().ThrowAsync<DashboardConflictException>().WithMessage("*changed by someone else*Nothing was saved*");
        Snapshot(id).Should().Be(before);
    }

    [Fact]
    public async Task Another_write_through_the_single_routes_also_makes_an_open_draft_stale()
    {
        var (id, _, _) = await SeededAsync();
        var draft = From(await GetAsync(id));
        await As(Me, () => Admin().SetActiveAsync(id, new SetDashboardActiveDto { IsActive = false }, Me));

        draft.Name = "Mine";
        var act = () => SaveAsync(id, draft);
        await act.Should().ThrowAsync<DashboardConflictException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("-5")]
    public async Task A_missing_or_broken_version_is_refused(string version)
    {
        var (id, _, _) = await SeededAsync();
        var draft = From(await GetAsync(id));
        draft.Version = version;
        var act = () => SaveAsync(id, draft);
        await act.Should().ThrowAsync<ArgumentException>().WithMessage(DashboardVersion.Missing);
    }

    [Fact]
    public async Task A_deleted_dashboard_is_not_found()
    {
        var (id, _, _) = await SeededAsync();
        var draft = From(await GetAsync(id));
        await As(Me, () => Admin().DeleteAsync(id, Me));
        var act = () => SaveAsync(id, draft);
        await act.Should().ThrowAsync<KeyNotFoundException>();
    }

    // ── All or nothing ───────────────────────────────────────────────────────

    public static TheoryData<string, string> Breaks() => new()
    {
        { "setting",          "Widget 3 (*must be a whole number from 1 to 50*" },
        { "span",             "Widget 3 (*spans 1 to 3 columns*" },
        { "key",              "Widget 3 (*not a widget of the catalogue*" },
        { "inactive user",    "*inactive and cannot be chosen*" },
        { "hidden link",      "*does not exist or you cannot see it*" },
        { "archived link",    "*Archived workspaces cannot be linked*" },
        { "widget link",      "Widget 3 (*only be limited to workspaces the dashboard is limited to*" },
        { "everyone audience","Widget 3 (*leave the audience empty*" },
        { "unknown widget",   "Widget 3 is not on this dashboard*" },
        { "kind",             "Widget 1 (*kind cannot change*" },
    };

    [Theory]
    [MemberData(nameof(Breaks))]
    public async Task A_broken_rule_anywhere_leaves_every_row_as_it_was(string what, string message)
    {
        var (id, _, _) = await SeededAsync();
        User("u-gone", false, "Team Member");
        var before = Snapshot(id);
        var draft = From(await GetAsync(id));
        // Valid changes first — none of them may land.
        draft.Name = "Renamed";
        draft.Assignments.Add(T(DashboardTargetType.User, Vic));
        draft.Widgets[0].ColSpan = 2;
        var third = New("actions.recent", 1);
        draft.Widgets.Add(third);
        switch (what)
        {
            case "setting":           third.Settings = Json("""{"topN": 99}"""); break;
            case "span":              third.ColSpan = 4; break;
            case "key":               third.WidgetKey = "actions.nope"; break;
            case "inactive user":     draft.Assignments.Add(T(DashboardTargetType.User, "u-gone")); break;
            case "hidden link":       draft.WorkspaceIds.Add(_vault); break;
            case "archived link":     draft.WorkspaceIds.Add(_archived); break;
            case "widget link":       draft.WorkspaceIds = [_alpha]; third.WorkspaceIds = [_beta]; break;
            case "everyone audience": third.Audience = [T(DashboardTargetType.Everyone)]; break;
            case "unknown widget":    third.Id = Guid.NewGuid(); break;
            case "kind":              draft.Widgets[0].WidgetKey = "actions.status"; break;
        }

        var act = () => SaveAsync(id, draft);

        await act.Should().ThrowAsync<ArgumentException>().WithMessage(message);
        Snapshot(id).Should().Be(before, $"a broken {what} must leave everything as it was");
    }

    [Fact]
    public async Task A_taken_name_is_a_conflict_and_nothing_else_lands()
    {
        await As(Me, () => Admin().CreateAsync(new CreateDashboardDto { Name = "Taken" }, Me));
        var (id, _, _) = await SeededAsync();
        var before = Snapshot(id);
        var draft = From(await GetAsync(id));
        draft.Widgets.Add(New("actions.status"));
        draft.Name = "TAKEN";

        var act = () => SaveAsync(id, draft);
        await act.Should().ThrowAsync<DashboardConflictException>().WithMessage("*already exists*");
        Snapshot(id).Should().Be(before);
    }

    // ── Permissions ──────────────────────────────────────────────────────────

    [Fact]
    public async Task A_holder_of_neither_Edit_nor_Assign_can_save_nothing()
    {
        var (id, _, _) = await SeededAsync();
        var draft = From(await GetAsync(id));
        var act = () => SaveAsync(id, draft, Reader);
        await act.Should().ThrowAsync<DashboardManagementForbiddenException>().WithMessage("*Edit or DashboardManagement.Assign*");
    }

    [Theory]
    [InlineData("assignments")]
    [InlineData("audience")]
    [InlineData("new widget with an audience")]
    public async Task Without_Assign_who_sees_what_cannot_change(string change)
    {
        var (id, _, _) = await SeededAsync();
        var before = Snapshot(id);
        var draft = From(await GetAsync(id));
        draft.Widgets[0].ColSpan = 3;   // an Edit change alongside
        switch (change)
        {
            case "assignments": draft.Assignments.Add(T(DashboardTargetType.User, Vic)); break;
            case "audience":    draft.Widgets[1].Audience = []; break;
            default:
                var w = New("actions.status");
                w.Audience = [T(DashboardTargetType.User, Tom)];
                draft.Widgets.Add(w);
                break;
        }
        var act = () => SaveAsync(id, draft, Editor);
        await act.Should().ThrowAsync<DashboardManagementForbiddenException>().WithMessage("*DashboardManagement.Assign*");
        Snapshot(id).Should().Be(before);
    }

    [Fact]
    public async Task Edit_without_Assign_changes_the_layout_and_may_remove_a_widget_with_its_audience()
    {
        var (id, _, _) = await SeededAsync();
        var draft = From(await GetAsync(id));
        draft.Name = "Edited";
        draft.Widgets = [draft.Widgets[0]];
        draft.Widgets[0].ColSpan = 2;
        (await SaveAsync(id, draft, Editor)).Widgets.Select(w => (w.WidgetKey, w.ColSpan)).Should().Equal(("actions.stats", 2));
    }

    [Theory]
    [InlineData("name")]
    [InlineData("active")]
    [InlineData("new widget")]
    [InlineData("settings")]
    [InlineData("title")]
    [InlineData("visible")]
    [InlineData("links")]
    [InlineData("widget link")]
    [InlineData("order")]
    [InlineData("remove widget")]
    public async Task Without_Edit_the_details_layout_and_links_cannot_change(string change)
    {
        var (id, _, _) = await SeededAsync();
        if (change == "settings") Widget(id, "actions.recent", 3);
        var before = Snapshot(id);
        var draft = From(await GetAsync(id));
        draft.Assignments.Add(T(DashboardTargetType.User, Vic));   // an Assign change alongside
        switch (change)
        {
            case "name":        draft.Name = "Other"; break;
            case "active":      draft.IsActive = false; break;
            case "new widget":  draft.Widgets.Add(New("actions.status")); break;
            case "settings":    draft.Widgets[2].Settings = Json("""{"topN": 3}"""); break;
            case "title":       draft.Widgets[1].Title = "Mine"; break;
            case "visible":     draft.Widgets[1].IsVisible = false; break;
            case "remove widget": draft.Widgets.RemoveAt(0); break;
            case "links":       draft.WorkspaceIds = [_alpha]; break;
            case "widget link": draft.Widgets[1].WorkspaceIds = []; break;
            case "order":       draft.Widgets.Reverse(); break;
        }
        var act = () => SaveAsync(id, draft, Assigner);
        await act.Should().ThrowAsync<DashboardManagementForbiddenException>().WithMessage("*DashboardManagement.Edit*");
        Snapshot(id).Should().Be(before);
    }

    [Fact]
    public async Task Assign_without_Edit_changes_assignments_and_audiences()
    {
        var (id, _, second) = await SeededAsync();
        var draft = From(await GetAsync(id));
        draft.Assignments = [T(DashboardTargetType.Everyone)];
        draft.Widgets[1].Audience = [T(DashboardTargetType.Role, Role("Team Member"))];

        var saved = await SaveAsync(id, draft, Assigner);

        saved.IsForEveryone.Should().BeTrue();
        saved.Widgets.Single(w => w.Id == second).Audience.Select(a => a.Name).Should().Equal("Team Member");
    }

    // ── System dashboards ────────────────────────────────────────────────────

    [Theory]
    [InlineData("name")]
    [InlineData("active")]
    [InlineData("widget")]
    [InlineData("audience")]
    [InlineData("links")]
    [InlineData("remove widget")]
    public async Task A_system_dashboard_accepts_nothing_but_its_assignments(string change)
    {
        var id = Dashboard("Overview", system: true);
        var w = Widget(id, "actions.stats", 1, true, (DashboardTargetType.Role, Role("Admin")));
        Widget(id, "actions.status", 2);
        var before = Snapshot(id);
        var draft = From(await GetAsync(id));
        switch (change)
        {
            case "name":          draft.Name = "Mine"; break;
            case "active":        draft.IsActive = false; break;
            case "widget":        draft.Widgets[1].ColSpan = 3; break;
            case "audience":      draft.Widgets[0].Audience = []; break;
            case "links":         draft.WorkspaceIds = [_alpha]; break;
            case "remove widget": draft.Widgets.RemoveAt(1); break;
        }
        var act = () => SaveAsync(id, draft);
        await act.Should().ThrowAsync<DashboardConflictException>().WithMessage("*system dashboard*Only its assignments can change*");
        Snapshot(id).Should().Be(before);

        var assign = From(await GetAsync(id));
        assign.Assignments = [T(DashboardTargetType.User, Vic)];
        (await SaveAsync(id, assign)).Assignments.Select(a => a.TargetId).Should().Equal(Vic);
        Db.DashboardWidgetAudiences.AsNoTracking().Count(a => a.DashboardWidgetId == w).Should().Be(1);
    }

    [Fact]
    public async Task Settings_stored_with_other_spacing_are_not_a_change()
    {
        var id = Dashboard("Overview", system: true);
        var widget = Widget(id, "actions.recent", 1);
        var row = Db.DashboardWidgets.Single(x => x.Id == widget);
        row.ConfigJson = "{ \"topN\" :  7 }";   // the same value, written by another writer
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        var draft = From(await GetAsync(id));
        draft.Assignments = [T(DashboardTargetType.User, Vic)];

        // A system dashboard takes assignments only: a "settings change" here would be a 409.
        (await SaveAsync(id, draft)).Assignments.Select(a => a.TargetId).Should().Equal(Vic);
    }

    // ── Hidden workspaces ────────────────────────────────────────────────────

    [Fact]
    public async Task Links_the_caller_cannot_see_are_kept_by_a_save_and_a_clone_and_never_named()
    {
        var (id, _, second) = await SeededAsync();
        LinkDashboard(id, _vault);
        LinkWidget(second, _vault);

        var draft = From(await GetAsync(id));
        draft.WorkspaceIds.Should().BeEquivalentTo(new[] { _alpha, _beta }, "the hidden link is never handed to the caller");
        draft.WorkspaceIds = [_alpha];
        draft.Widgets[1].WorkspaceIds = [];
        var saved = await SaveAsync(id, draft);

        saved.Workspaces.Select(w => w.WorkspaceId).Should().Equal(_alpha);
        saved.HiddenWorkspaceCount.Should().Be(1);
        saved.Widgets[1].Workspaces.Should().BeEmpty();
        saved.Widgets[1].HiddenWorkspaceCount.Should().Be(1);
        Db.DashboardWorkspaces.AsNoTracking().Where(x => x.DashboardId == id).Select(x => x.WorkspaceId)
            .Should().BeEquivalentTo(new[] { _alpha, _vault });
        Db.DashboardWidgetWorkspaces.AsNoTracking().Where(x => x.DashboardWidgetId == second).Select(x => x.WorkspaceId)
            .Should().Equal(_vault);
        JsonSerializer.Serialize(saved).Should().NotContain("Vault").And.NotContain(_vault.ToString());

        var clone = await As(Me, () => Admin().CloneAsync(id, new CloneDashboardDto(), Me));
        Db.DashboardWorkspaces.AsNoTracking().Where(x => x.DashboardId == clone.Id).Select(x => x.WorkspaceId)
            .Should().BeEquivalentTo(new[] { _alpha, _vault });
        var cloneWidget = Db.DashboardWidgets.AsNoTracking().Single(w => w.DashboardId == clone.Id && w.WidgetKey == "actions.by-priority").Id;
        Db.DashboardWidgetWorkspaces.AsNoTracking().Where(x => x.DashboardWidgetId == cloneWidget).Select(x => x.WorkspaceId)
            .Should().Equal(_vault);
        JsonSerializer.Serialize(clone).Should().NotContain("Vault").And.NotContain(_vault.ToString());
    }

    // ── Out of the catalogue ─────────────────────────────────────────────────

    [Fact]
    public async Task A_widget_out_of_the_catalogue_can_stay_as_it_is_or_go_but_not_change()
    {
        var (id, _, _) = await SeededAsync();
        Widget(id, "retired.widget", 3);
        var draft = From(await GetAsync(id));
        draft.Name = "Still fine";
        (await SaveAsync(id, draft)).Widgets.Should().Contain(w => w.WidgetKey == "retired.widget");

        var change = From(await GetAsync(id));
        change.Widgets[2].ColSpan = 2;
        var act = () => SaveAsync(id, change);
        await act.Should().ThrowAsync<ArgumentException>().WithMessage("*no longer in the widget catalogue*");

        var remove = From(await GetAsync(id));
        remove.Widgets.RemoveAt(2);
        (await SaveAsync(id, remove)).Widgets.Should().NotContain(w => w.WidgetKey == "retired.widget");
    }
}

file static class DraftWidgetExtensions
{
    /// <summary>The widget with another span (a test helper; the DTO is a mutable class).</summary>
    public static DashboardDefinitionWidgetDto WithColSpan(this DashboardDefinitionWidgetDto w, int colSpan)
    {
        w.ColSpan = colSpan;
        return w;
    }
}
