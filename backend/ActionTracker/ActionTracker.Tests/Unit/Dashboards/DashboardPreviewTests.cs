using System.Text.Json;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Services;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-4 — the builder's preview. A draft is drawn with the <b>caller's</b> figures (their access narrowed
/// by the draft's links and by stored links they cannot see); "preview as" a role or user makes only the layout
/// theirs — tabs, widgets and why not — and nothing is computed for them. Decision 3 (b): as a role needs Roles.View,
/// as a user UserManagement.View, and a user's missing permission is named only to a PermissionsManagement.View holder.
/// A recording data service shows exactly which scopes the figures were asked for.
/// </summary>
public class DashboardPreviewTests : DashboardTestBase
{
    private const string Me = "u-admin", Plain = "u-plain", Vic = "u-vic", Tom = "u-tom", Gone = "u-gone";
    private readonly Guid _alpha, _vault;

    /// <summary>Records every widget the preview asks data for; answers with its scope.</summary>
    private sealed class RecordingData : IWidgetDataService
    {
        public readonly List<ShownWidget> Asked = new();
        public ActionTracker.Application.Features.Dashboards.Portfolio.PortfolioOfficeChoice? Office;

        public Task<List<WidgetDataDto>> GetDataAsync(
            IReadOnlyList<ShownWidget> widgets, int? year,
            ActionTracker.Application.Features.Dashboards.Portfolio.PortfolioOfficeChoice? office = null, CancellationToken ct = default)
        {
            Asked.AddRange(widgets);
            Office = office;
            return Task.FromResult(widgets.Select(w => new WidgetDataDto
            {
                WidgetId = w.Id, WidgetKey = w.WidgetKey, Data = new { workspaces = w.Scope.WorkspaceIds, linked = w.Scope.IsLinked },
            }).ToList());
        }

        public Task<WidgetDataDto> GetWidgetDataAsync(Guid d, Guid w, int? y, Guid? ws = null, DashboardContextQuery? c = null, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<DashboardDataDto> GetDashboardDataAsync(Guid d, int? y, Guid? ws = null, DashboardContextQuery? c = null, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<PagedResult<ActionItemResponseDto>> GetDrilldownItemsAsync(Guid d, Guid w, ActionItemFilterDto f, bool m, string? measure = null, DashboardContextQuery? c = null, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<List<ActionItemStatusCountDto>> GetDrilldownStatusCountsAsync(Guid d, Guid w, ActionItemFilterDto f, bool m, string? measure = null, DashboardContextQuery? c = null, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<RoadmapScenarioDto> GetScenarioDataAsync(Guid d, Guid w, IReadOnlyList<(Guid? ProjectId, Guid? MilestoneId, DateOnly? NewDate)>? moves, Guid? ws = null, DashboardContextQuery? c = null, CancellationToken ct = default) => throw new NotSupportedException();   // W-7
    }

    private readonly RecordingData _data = new();

    public DashboardPreviewTests()
    {
        foreach (var action in new[] { "View", "Create", "Edit", "Delete", "Assign" }) Grant("Admin", "DashboardManagement", action);
        foreach (var area in new[] { "Dashboard", "StrategicPlans", "Projects", "Workspaces", "Roles", "UserManagement", "PermissionsManagement" })
            Grant("Admin", area);
        Grant("Team Member", "Dashboard");
        Grant("Team Member", "Projects");
        User(Me, "Admin");
        User(Plain, "Admin");   // an admin without PermissionsManagement.View
        Revoke(Plain, "PermissionsManagement");
        User(Vic, "Team Member");
        User(Tom, "Team Member");
        User(Gone, false, "Team Member");
        _alpha = Workspace("Alpha", members: [Tom]);
        _vault = Workspace("Vault", isPrivate: true, members: [Vic]);   // the admins cannot see it
    }

    private DashboardPreviewService Preview() => new(Db, Viewer(), _data, Permissions(), Access());

    private Task<DashboardPreviewDto> RunAsync(DashboardPreviewRequestDto request, string who = Me) =>
        As(who, () => Preview().PreviewAsync(request, null, null));

    private static DashboardTargetInputDto T(DashboardTargetType type, string id = "") => new() { TargetType = type, TargetId = id };

    private static DashboardDefinitionWidgetDto W(string key, bool visible = true, params DashboardTargetInputDto[] audience) =>
        new() { WidgetKey = key, ColSpan = 1, IsVisible = visible, Audience = audience.ToList() };

    private DashboardPreviewRequestDto Draft(params DashboardDefinitionWidgetDto[] widgets) => new()
    {
        Name = "Draft board", IsActive = true, Widgets = widgets.ToList(),
        Assignments = [T(DashboardTargetType.Role, Role("Team Member"))],
    };

    // ── The office of the portfolio widgets (WO-2026-12 F-6) ──────────────────

    [Fact]
    public async Task The_preview_pins_the_drafts_office_else_keeps_the_stored_one_and_a_clear_removes_it()
    {
        var beta = Workspace("Beta");
        var stored = Dashboard("Stored board");
        Db.Dashboards.Single(d => d.Id == stored).OfficeWorkspaceId = _alpha;
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        async Task<ActionTracker.Application.Features.Dashboards.Portfolio.PortfolioOfficeDecision> Decided(Action<DashboardPreviewRequestDto> edit)
        {
            var draft = Draft(W("actions.stats"));
            draft.DashboardId = stored;
            edit(draft);
            await RunAsync(draft);
            return await As(Me, () => _data.Office!.DecideAsync(default));
        }

        (await Decided(_ => { })).Should().Be(new ActionTracker.Application.Features.Dashboards.Portfolio.PortfolioOfficeDecision(
            ActionTracker.Application.Features.Dashboards.Portfolio.PortfolioStates.Ready, _alpha, true));
        (await Decided(d => d.OfficeWorkspaceId = beta)).WorkspaceId.Should().Be(beta);
        // Cleared: no pin, nothing chosen, Alpha and Beta offered (Vault is private) — the dashboard asks for a choice.
        (await Decided(d => d.ClearOfficeWorkspace = true)).State
            .Should().Be(ActionTracker.Application.Features.Dashboards.Portfolio.PortfolioStates.ChooseWorkspace);
    }

    // ── Without a person ─────────────────────────────────────────────────────

    [Fact]
    public async Task Without_a_person_every_switched_on_widget_is_drawn_with_the_callers_own_figures()
    {
        var result = await RunAsync(Draft(
            W("actions.stats"),
            W("actions.status", visible: false),
            W("retired.widget"),
            W("actions.by-priority", true, T(DashboardTargetType.User, Vic))));   // an audience does not hide it here

        result.As.Should().BeNull();
        result.Tabs.Should().BeEmpty();
        result.Widgets.Select(w => (w.WidgetKey, w.Shown, w.HiddenReason)).Should().Equal(
            ("actions.stats", true, null), ("actions.status", false, DashboardPreviewHiddenReason.SwitchedOff),
            ("retired.widget", false, DashboardPreviewHiddenReason.NotInCatalog), ("actions.by-priority", true, null));
        result.Widgets.Where(w => w.Shown).Should().OnlyContain(w => w.DataShown);
        _data.Asked.Select(w => w.WidgetKey).Should().Equal("actions.stats", "actions.by-priority");
        _data.Asked.Should().OnlyContain(w => w.Scope.WorkspaceIds == null && !w.Scope.IsLinked, "an Admin's own scope: not narrowed");
    }

    [Fact]
    public async Task WO_2026_15_DB1_each_widget_says_how_it_follows_a_chosen_workspace_as_on_the_dashboard()
    {
        var result = await RunAsync(Draft(W("actions.stats"), W("strategy.stats"), W("strategy.kpi-health"), W("retired.widget")));

        result.Widgets.Select(w => (w.WidgetKey, w.WorkspaceFilter)).Should().Equal(
            ("actions.stats", WidgetWorkspaceFilter.Follows), ("strategy.stats", WidgetWorkspaceFilter.Follows),
            ("strategy.kpi-health", WidgetWorkspaceFilter.Follows), ("retired.widget", (WidgetWorkspaceFilter?)null));
    }

    [Fact]
    public async Task A_widget_whose_permission_the_caller_lacks_is_drawn_without_figures()
    {
        Revoke(Me, "StrategicPlans");
        var result = await RunAsync(Draft(W("strategy.stats"), W("actions.stats")));

        var strategy = result.Widgets[0];
        strategy.Shown.Should().BeTrue();
        strategy.DataShown.Should().BeFalse();
        strategy.Data.Should().BeNull();
        strategy.Note.Should().Contain("StrategicPlans.View");
        _data.Asked.Select(w => w.WidgetKey).Should().Equal("actions.stats");
    }

    [Fact]
    public async Task The_draft_links_narrow_the_callers_figures_and_stored_links_the_caller_cannot_see_still_narrow()
    {
        var id = Dashboard("Stored");
        var widget = Widget(id, "actions.stats");
        LinkDashboard(id, _vault);   // hidden from the admins

        var request = Draft(new DashboardDefinitionWidgetDto { Id = widget, WidgetKey = "actions.stats", ColSpan = 1 });
        request.DashboardId = id;
        var result = await RunAsync(request);

        var scope = _data.Asked.Single().Scope;
        scope.IsLinked.Should().BeTrue("the stored link to Vault still narrows, as a save keeps it");
        scope.WorkspaceIds.Should().BeEmpty("the admin sees nothing of Vault — never everything");
        JsonSerializer.Serialize(result).Should().NotContain("Vault").And.NotContain(_vault.ToString());

        _data.Asked.Clear();
        request.WorkspaceIds = [_alpha];
        await RunAsync(request);
        _data.Asked.Single().Scope.WorkspaceIds.Should().Equal(new[] { _alpha }, "limited to Alpha or Vault: of those the admin sees Alpha");

        _data.Asked.Clear();
        var fresh = Draft(W("actions.stats"));
        fresh.WorkspaceIds = [_alpha];
        await RunAsync(fresh);
        _data.Asked.Single().Scope.WorkspaceIds.Should().Equal(_alpha);
    }

    // ── As a role ────────────────────────────────────────────────────────────

    [Fact]
    public async Task As_a_role_the_layout_is_theirs_with_the_reason_for_each_missing_widget()
    {
        var other = Dashboard("Their other board", sortOrder: 1);
        Widget(other, "actions.stats");
        AssignRole(other, "Team Member");
        var stranger = Dashboard("Not theirs");
        Widget(stranger, "actions.stats");
        AssignRole(stranger, "Admin");

        var request = Draft(
            W("actions.stats"),
            W("actions.by-priority", true, T(DashboardTargetType.User, Vic)),
            W("strategy.stats"),
            W("actions.status", visible: false));
        request.As = T(DashboardTargetType.Role, Role("Team Member"));
        var result = await RunAsync(request);

        result.As!.Name.Should().Be("Team Member");
        result.Widgets.Select(w => (w.Shown, w.HiddenReason, w.RequiredPermission)).Should().Equal(
            (true, null, null), (false, DashboardPreviewHiddenReason.Audience, null),
            (false, DashboardPreviewHiddenReason.Permission, "StrategicPlans.View"),
            (false, DashboardPreviewHiddenReason.SwitchedOff, null));
        result.GetsThisDashboard.Should().BeTrue();
        result.Tabs.Should().Contain(t => t.IsThis && t.Name == "Draft board" && t.WidgetCount == 1 && t.AssignedVia == DashboardTargetType.Role);
        result.Tabs.Should().Contain(t => t.DashboardId == other).And.NotContain(t => t.DashboardId == stranger);
        _data.Asked.Select(w => w.WidgetKey).Should().Equal(new[] { "actions.stats" }, "figures only for what they would see — and they are the caller's");
        _data.Asked.Single().Scope.WorkspaceIds.Should().BeNull("the Admin's own scope, not a Team Member's");
    }

    [Fact]
    public async Task The_draft_replaces_the_stored_dashboard_in_their_tabs()
    {
        var id = Dashboard("Stored board");
        Widget(id, "actions.stats");
        AssignRole(id, "Team Member");

        var request = Draft(W("actions.stats"));
        request.DashboardId = id;
        request.Name = "Renamed board";
        request.As = T(DashboardTargetType.Role, Role("Team Member"));
        (await RunAsync(request)).Tabs.Where(t => t.DashboardId == id).Select(t => (t.Name, t.IsThis)).Should().Equal(("Renamed board", true));

        request.Assignments = [];
        var unassigned = await RunAsync(request);
        unassigned.Tabs.Should().NotContain(t => t.DashboardId == id);
        unassigned.GetsThisDashboard.Should().BeFalse();
        unassigned.NotShownReason.Should().Contain("not assigned to them");

        request.Assignments = [T(DashboardTargetType.Role, Role("Team Member"))];
        request.IsActive = false;
        (await RunAsync(request)).NotShownReason.Should().Contain("switched off");
    }

    // ── As a user ────────────────────────────────────────────────────────────

    [Fact]
    public async Task As_a_user_the_figures_are_still_the_callers_and_never_theirs()
    {
        var group = Group("Leads", Vic);
        var request = Draft(W("actions.stats"), W("actions.by-priority", true, T(DashboardTargetType.Group, group.ToString())));
        request.Assignments = [T(DashboardTargetType.Group, group.ToString())];
        request.As = T(DashboardTargetType.User, Vic);   // Vic sees only Vault

        var result = await RunAsync(request);

        result.As!.Name.Should().Be("u-vic Test");
        result.GetsThisDashboard.Should().BeTrue();
        result.Tabs.Single(t => t.IsThis).AssignedVia.Should().Be(DashboardTargetType.Group);
        result.Widgets.Should().OnlyContain(w => w.Shown);
        _data.Asked.Should().HaveCount(2);
        _data.Asked.Should().OnlyContain(w => w.Scope.WorkspaceIds == null, "the Admin's scope, never Vic's (Vault)");
        JsonSerializer.Serialize(result).Should().NotContain(_vault.ToString());
    }

    [Fact]
    public async Task Without_PermissionsManagement_View_a_users_missing_permission_reads_not_shown()
    {
        var request = Draft(W("strategy.stats"), W("actions.stats"));
        request.As = T(DashboardTargetType.User, Tom);

        (await RunAsync(request, Me)).Widgets[0].HiddenReason.Should().Be(DashboardPreviewHiddenReason.Permission);
        var masked = (await RunAsync(request, Plain)).Widgets[0];
        masked.HiddenReason.Should().Be(DashboardPreviewHiddenReason.NotShown);
        masked.RequiredPermission.Should().BeNull();
    }

    [Fact]
    public async Task An_inactive_user_gets_nothing_and_is_marked_so()
    {
        var request = Draft(W("actions.stats"));
        request.As = T(DashboardTargetType.User, Gone);
        var result = await RunAsync(request);

        result.As!.IsAvailable.Should().BeFalse();
        result.GetsThisDashboard.Should().BeFalse();
        result.NotShownReason.Should().Contain("inactive");
        result.Tabs.Should().BeEmpty();
        result.Widgets.Should().OnlyContain(w => !w.Shown && w.HiddenReason == DashboardPreviewHiddenReason.NotShown);
        _data.Asked.Should().BeEmpty();
    }

    // ── Who may preview as whom ──────────────────────────────────────────────

    [Theory]
    [InlineData("role", "Roles", "Roles.View")]
    [InlineData("user", "UserManagement", "UserManagement.View")]
    public async Task Previewing_as_someone_needs_the_permission_of_their_picker(string kind, string area, string permission)
    {
        Revoke(Me, area);
        var request = Draft(W("actions.stats"));
        request.As = kind == "role" ? T(DashboardTargetType.Role, Role("Team Member")) : T(DashboardTargetType.User, Tom);

        var act = () => RunAsync(request);
        await act.Should().ThrowAsync<DashboardManagementForbiddenException>().WithMessage($"*{permission}*");
        _data.Asked.Should().BeEmpty();
    }

    [Theory]
    [InlineData(DashboardTargetType.Group)]
    [InlineData(DashboardTargetType.Everyone)]
    public async Task Only_a_role_or_a_user_can_be_previewed(DashboardTargetType type)
    {
        var request = Draft(W("actions.stats"));
        request.As = T(type, Guid.NewGuid().ToString());
        var act = () => RunAsync(request);
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task An_unknown_role_user_or_dashboard_is_not_found()
    {
        var role = Draft(W("actions.stats"));
        role.As = T(DashboardTargetType.Role, "nope");
        await ((Func<Task>)(() => RunAsync(role))).Should().ThrowAsync<KeyNotFoundException>();

        var user = Draft(W("actions.stats"));
        user.As = T(DashboardTargetType.User, "nope");
        await ((Func<Task>)(() => RunAsync(user))).Should().ThrowAsync<KeyNotFoundException>();

        var board = Draft(W("actions.stats"));
        board.DashboardId = Guid.NewGuid();
        await ((Func<Task>)(() => RunAsync(board))).Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task A_broken_widget_is_refused_naming_it()
    {
        var request = Draft(W("actions.stats"), new DashboardDefinitionWidgetDto { WidgetKey = "actions.recent", ColSpan = 1, Settings = JsonDocument.Parse("""{"topN":0}""").RootElement.Clone() });
        var act = () => RunAsync(request);
        await act.Should().ThrowAsync<ArgumentException>().WithMessage("Widget 2 (*");
    }
}
