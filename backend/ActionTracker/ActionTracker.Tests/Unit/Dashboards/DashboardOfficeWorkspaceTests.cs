using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-12 F-6 (R8) — a dashboard's optional office workspace (<c>Dashboards.OfficeWorkspaceId</c>), saved with the
/// builder's one save: missing keeps it, <c>clearOfficeWorkspace</c> removes it, a new one must be an active workspace the
/// caller sees; a stored one the caller cannot see is never named and cannot be changed by them. It is a detail of the
/// dashboard (Edit), so a system dashboard refuses it (409); a clone copies it.
/// </summary>
public class DashboardOfficeWorkspaceTests : DashboardTestBase
{
    private const string Me = "u-admin", Assigner = "u-assigner", Vic = "u-vic";
    private readonly Guid _alpha, _beta, _vault, _archived;

    public DashboardOfficeWorkspaceTests()
    {
        foreach (var action in new[] { "View", "Create", "Edit", "Delete", "Assign" }) Grant("Admin", "DashboardManagement", action);
        User(Me, "Admin");
        User(Assigner, "Admin", "DM Assigner");
        foreach (var action in new[] { "Create", "Delete", "Edit" }) Revoke(Assigner, "DashboardManagement", action);
        User(Vic, "Team Member");
        _alpha    = Workspace("Alpha");
        _beta     = Workspace("Beta");
        _vault    = Workspace("Vault", isPrivate: true, members: [Vic]);   // the admins cannot see it
        _archived = Workspace("Old", isActive: false);
    }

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

    private Task<DashboardDetailDto> GetAsync(Guid id) => As(Me, () => Admin().GetAsync(id, Me));

    private Task<DashboardDetailDto> SaveAsync(Guid id, Action<SaveDashboardDefinitionDto> edit, string who = Me) =>
        As(who, async () =>
        {
            var draft = From(await Admin().GetAsync(id, who));
            edit(draft);
            return await Admin().SaveDefinitionAsync(id, draft, who);
        });

    private async Task<Guid> BoardAsync(string name = "Board")
    {
        var id = (await As(Me, () => Admin().CreateAsync(new CreateDashboardDto { Name = name }, Me))).Id;
        Widget(id, "actions.stats");
        return id;
    }

    private Guid? Stored(Guid id) => Db.Dashboards.AsNoTracking().Single(d => d.Id == id).OfficeWorkspaceId;

    private void StoreDirectly(Guid id, Guid? office)
    {
        Db.Dashboards.Single(d => d.Id == id).OfficeWorkspaceId = office;
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task A_pin_is_saved_named_kept_when_missing_and_cleared_on_request()
    {
        var id = await BoardAsync();

        var pinned = await SaveAsync(id, d => d.OfficeWorkspaceId = _alpha);
        var kept   = await SaveAsync(id, d => d.Description = "Still Alpha");
        var moved  = await SaveAsync(id, d => d.OfficeWorkspaceId = _beta);
        var clear  = await SaveAsync(id, d => d.ClearOfficeWorkspace = true);

        (pinned.OfficeWorkspaceId, pinned.OfficeWorkspaceTitle, pinned.OfficeWorkspaceHidden).Should().Be((_alpha, "Alpha", false));
        (kept.OfficeWorkspaceId, kept.Description).Should().Be((_alpha, "Still Alpha"));
        moved.OfficeWorkspaceId.Should().Be(_beta);
        (clear.OfficeWorkspaceId, clear.OfficeWorkspaceTitle, clear.OfficeWorkspaceHidden).Should().Be(((Guid?)null, (string?)null, false));
        Stored(id).Should().BeNull();
    }

    [Fact]
    public async Task A_pin_must_be_an_active_workspace_the_caller_sees_and_a_refusal_changes_nothing()
    {
        var id = await BoardAsync();
        var before = Db.Dashboards.AsNoTracking().Single(d => d.Id == id).UpdatedAt;

        async Task Refused(Action<SaveDashboardDefinitionDto> edit, string message) =>
            (await FluentActions.Awaiting(() => SaveAsync(id, edit)).Should().ThrowAsync<ArgumentException>())
                .Which.Message.Should().Be(message);

        await Refused(d => d.OfficeWorkspaceId = _vault, "The office workspace does not exist or you cannot see it.");
        await Refused(d => d.OfficeWorkspaceId = Guid.NewGuid(), "The office workspace does not exist or you cannot see it.");
        await Refused(d => d.OfficeWorkspaceId = _archived, "An archived workspace cannot be the office workspace.");
        await Refused(d => d.OfficeWorkspaceId = Guid.Empty, "The office workspace id is empty.");
        await Refused(d => { d.OfficeWorkspaceId = _alpha; d.ClearOfficeWorkspace = true; },
            "Choose an office workspace or clear it, not both.");
        Stored(id).Should().BeNull();
        Db.Dashboards.AsNoTracking().Single(d => d.Id == id).UpdatedAt.Should().Be(before);
    }

    [Fact]
    public async Task A_stored_pin_the_caller_cannot_see_is_never_named_and_stays_unless_they_try_to_change_it()
    {
        var id = await BoardAsync();
        StoreDirectly(id, _vault);

        var detail = await GetAsync(id);
        var saved = await SaveAsync(id, d => d.Description = "Edited by an admin who cannot see the office");
        var change = () => SaveAsync(id, d => d.OfficeWorkspaceId = _alpha);
        var clear  = () => SaveAsync(id, d => d.ClearOfficeWorkspace = true);

        (detail.OfficeWorkspaceId, detail.OfficeWorkspaceTitle, detail.OfficeWorkspaceHidden).Should().Be(((Guid?)null, (string?)null, true));
        saved.OfficeWorkspaceHidden.Should().BeTrue();
        await change.Should().ThrowAsync<ArgumentException>().WithMessage("*office workspace is one you cannot see*");
        await clear.Should().ThrowAsync<ArgumentException>().WithMessage("*office workspace is one you cannot see*");
        Stored(id).Should().Be(_vault);
    }

    [Fact]
    public async Task Changing_the_pin_needs_the_Edit_permission()
    {
        var id = await BoardAsync();

        var act = () => SaveAsync(id, d => d.OfficeWorkspaceId = _alpha, Assigner);
        var assign = await SaveAsync(id, d => d.Assignments = [T(DashboardTargetType.User, Vic)], Assigner);

        await act.Should().ThrowAsync<DashboardManagementForbiddenException>().WithMessage("*office workspace*");
        assign.Assignments.Select(a => a.TargetId).Should().Equal(Vic);
        Stored(id).Should().BeNull();
    }

    [Fact]
    public async Task A_system_dashboard_refuses_a_pin()
    {
        var id = Dashboard("Overview", system: true);
        Widget(id, "actions.stats");

        var act = () => SaveAsync(id, d => d.OfficeWorkspaceId = _alpha);

        await act.Should().ThrowAsync<DashboardConflictException>().WithMessage("*system dashboard*");
        Stored(id).Should().BeNull();
    }

    [Fact]
    public async Task A_clone_copies_the_pin()
    {
        var id = await BoardAsync();
        await SaveAsync(id, d => d.OfficeWorkspaceId = _beta);

        var copy = await As(Me, () => Admin().CloneAsync(id, new CloneDashboardDto(), Me));

        (copy.OfficeWorkspaceId, copy.OfficeWorkspaceTitle).Should().Be((_beta, "Beta"));
        Stored(copy.Id).Should().Be(_beta);
    }
}
