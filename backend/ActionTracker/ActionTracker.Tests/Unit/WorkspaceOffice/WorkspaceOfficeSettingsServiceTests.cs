using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.WorkspaceOffice.DTOs;
using ActionTracker.Application.Features.WorkspaceOffice.Interfaces;
using ActionTracker.Application.Features.WorkspaceOffice.Services;
using ActionTracker.Domain.Entities;
using ActionTracker.Tests.Unit.Dashboards;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ActionTracker.Tests.Unit.WorkspaceOffice;

/// <summary>
/// WO-2026-12 F-6 — a workspace's RAG thresholds (AM-3) and its office staff list (owner decision of 2026-12-08):
/// read by whoever sees the workspace at workspace level, written by its admins and Admin; both values or neither,
/// 0–365, amber below red; office staff must be active admins or members, once each.
/// </summary>
public class WorkspaceOfficeSettingsServiceTests : DashboardTestBase
{
    private const string AdminUser = "u-admin", WsAdmin = "u-ws-admin", Member = "u-member", Other = "u-other",
        Outsider = "u-outsider", Inactive = "u-inactive";

    private static readonly DateTime Now = new(2031, 2, 12, 9, 0, 0, DateTimeKind.Utc);
    private readonly Guid _ws, _private;

    private sealed class FixedClock(DateTime utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);
    }

    public WorkspaceOfficeSettingsServiceTests()
    {
        User(AdminUser, "Admin");
        User(WsAdmin);
        User(Member);
        User(Other);
        User(Outsider);
        User(Inactive, false);
        _ws = Workspace("TEST — Office", admins: [WsAdmin], members: [Member, Other, Inactive]);
        _private = Workspace("TEST — Private office", isPrivate: true, admins: [WsAdmin]);
    }

    private WorkspaceOfficeSettingsService Service(PortfolioOptions? options = null) =>
        new(Db, Access(), new ProjectAccessService(Db), Options.Create(options ?? new PortfolioOptions()), new FixedClock(Now));

    private static SetWorkspaceHealthThresholdsDto Pair(int? amber, int? red) => new() { AmberFromWorkingDays = amber, RedAboveWorkingDays = red };

    // ── Thresholds ───────────────────────────────────────────────────────────

    [Fact]
    public async Task A_workspace_without_its_own_pair_uses_the_system_defaults()
    {
        var dto = await As(Member, () => Service().GetHealthThresholdsAsync(_ws));

        dto.Should().BeEquivalentTo(new WorkspaceHealthThresholdsDto
        {
            WorkspaceId = _ws, AmberFromWorkingDays = null, RedAboveWorkingDays = null, UsesSystemDefaults = true,
            SystemAmberFromWorkingDays = 1, SystemRedAboveWorkingDays = 10,
            EffectiveAmberFromWorkingDays = 1, EffectiveRedAboveWorkingDays = 10, MinWorkingDays = 0, MaxWorkingDays = 365,
        });
    }

    [Fact]
    public async Task The_system_defaults_come_from_the_options()
    {
        var dto = await As(Member, () => Service(new PortfolioOptions { AmberFromWorkingDays = 2, RedAboveWorkingDays = 4 })
            .GetHealthThresholdsAsync(_ws));

        (dto.SystemAmberFromWorkingDays, dto.SystemRedAboveWorkingDays, dto.EffectiveRedAboveWorkingDays).Should().Be((2, 4, 4));
    }

    [Fact]
    public async Task A_workspace_admin_sets_and_clears_the_pair()
    {
        var set = await As(WsAdmin, () => Service().SetHealthThresholdsAsync(_ws, Pair(3, 15)));
        var stored = Db.Workspaces.AsNoTracking().Single(w => w.Id == _ws);
        var cleared = await As(WsAdmin, () => Service().SetHealthThresholdsAsync(_ws, Pair(null, null)));

        (set.AmberFromWorkingDays, set.RedAboveWorkingDays, set.UsesSystemDefaults).Should().Be((3, 15, false));
        (set.EffectiveAmberFromWorkingDays, set.EffectiveRedAboveWorkingDays).Should().Be((3, 15));
        (stored.HealthAmberFromWorkingDays, stored.HealthRedAboveWorkingDays, stored.UpdatedAt).Should().Be((3, 15, Now));
        (cleared.UsesSystemDefaults, cleared.EffectiveAmberFromWorkingDays, cleared.EffectiveRedAboveWorkingDays).Should().Be((true, 1, 10));
    }

    [Fact]
    public async Task The_Admin_role_sets_the_pair_and_an_unchanged_save_writes_nothing()
    {
        await As(AdminUser, () => Service().SetHealthThresholdsAsync(_ws, Pair(0, 365)));
        var ws = Db.Workspaces.Single(w => w.Id == _ws);
        ws.UpdatedAt = null;
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        await As(AdminUser, () => Service().SetHealthThresholdsAsync(_ws, Pair(0, 365)));

        Db.Workspaces.AsNoTracking().Single(w => w.Id == _ws).UpdatedAt.Should().BeNull();
    }

    [Theory]
    [InlineData(3, null, "Set both thresholds, or neither to use the system defaults.")]
    [InlineData(null, 3, "Set both thresholds, or neither to use the system defaults.")]
    [InlineData(-1, 3, "Each threshold must be between 0 and 365 working days.")]
    [InlineData(1, 366, "Each threshold must be between 0 and 365 working days.")]
    [InlineData(366, 365, "Each threshold must be between 0 and 365 working days.")]
    [InlineData(5, 5,"The amber threshold must be lower than the red threshold.")]
    [InlineData(6, 5, "The amber threshold must be lower than the red threshold.")]
    public async Task A_pair_that_breaks_a_rule_is_refused_with_the_reason_and_changes_nothing(int? amber, int? red, string reason)
    {
        var act = () => As(WsAdmin, () => Service().SetHealthThresholdsAsync(_ws, Pair(amber, red)));

        (await act.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().Be(reason);
        Db.Workspaces.AsNoTracking().Single(w => w.Id == _ws).HealthAmberFromWorkingDays.Should().BeNull();
    }

    [Fact]
    public async Task A_member_reads_but_cannot_set_and_an_outsider_finds_nothing_to_read()
    {
        var member = () => As(Member, () => Service().SetHealthThresholdsAsync(_ws, Pair(3, 15)));
        var outsiderRead = () => As(Outsider, () => Service().GetHealthThresholdsAsync(_ws));
        var outsiderWrite = () => As(Outsider, () => Service().SetHealthThresholdsAsync(_ws, Pair(3, 15)));
        var hidden = () => As(Member, () => Service().GetHealthThresholdsAsync(_private));
        var hiddenWrite = () => As(Member, () => Service().SetHealthThresholdsAsync(_private, Pair(3, 15)));
        var missing = () => As(AdminUser, () => Service().GetHealthThresholdsAsync(Guid.NewGuid()));

        await member.Should().ThrowAsync<ProjectAccessDeniedException>();
        await outsiderRead.Should().ThrowAsync<KeyNotFoundException>();
        // The workspace-settings guard (P-2b): a public workspace is seen at workspace level, so a write is 403, not 404.
        await outsiderWrite.Should().ThrowAsync<ProjectAccessDeniedException>();
        await hidden.Should().ThrowAsync<KeyNotFoundException>();
        await hiddenWrite.Should().ThrowAsync<KeyNotFoundException>();
        await missing.Should().ThrowAsync<KeyNotFoundException>();
    }

    // ── Office staff ─────────────────────────────────────────────────────────

    [Fact]
    public async Task A_workspace_admin_adds_a_member_and_the_list_says_who_added_them()
    {
        var added = await As(WsAdmin, () => Service().AddOfficeStaffAsync(_ws, new AddWorkspaceOfficeStaffDto { UserId = Member }));
        var list = await As(Member, () => Service().GetOfficeStaffAsync(_ws));

        added.Should().BeEquivalentTo(new WorkspaceOfficeStaffDto
        {
            UserId = Member, FullName = Member + " Test", Email = Member + "@t.test", IsActive = true, IsAdminOrMember = true,
            Counts = true, AddedAt = Now, AddedByName = WsAdmin + " Test",
        });
        list.Should().ContainSingle().Which.UserId.Should().Be(Member);
        Db.WorkspaceOfficeStaff.AsNoTracking().Single().AddedByUserId.Should().Be(WsAdmin);
    }

    [Fact]
    public async Task The_list_is_by_name_and_someone_who_left_the_workspace_is_listed_without_counting()
    {
        await As(WsAdmin, () => Service().AddOfficeStaffAsync(_ws, new AddWorkspaceOfficeStaffDto { UserId = Other }));
        await As(WsAdmin, () => Service().AddOfficeStaffAsync(_ws, new AddWorkspaceOfficeStaffDto { UserId = Member }));
        await As(WsAdmin, () => Service().AddOfficeStaffAsync(_ws, new AddWorkspaceOfficeStaffDto { UserId = WsAdmin }));
        Db.WorkspaceMembers.RemoveRange(Db.WorkspaceMembers.Where(m => m.UserId == Other));
        Db.SaveChanges();

        var list = await As(Member, () => Service().GetOfficeStaffAsync(_ws));

        list.Select(s => (s.UserId, s.Counts)).Should().Equal((Member, true), (Other, false), (WsAdmin, true));
    }

    [Fact]
    public async Task Only_an_active_admin_or_member_can_be_added_and_only_once()
    {
        Task Add(string user) => As(WsAdmin, () => Service().AddOfficeStaffAsync(_ws, new AddWorkspaceOfficeStaffDto { UserId = user }));
        await Add(Member);

        (await FluentActions.Awaiting(() => Add(Member)).Should().ThrowAsync<WorkspaceOfficeStaffConflictException>())
            .Which.Message.Should().Be("This person is already on the office staff list.");
        (await FluentActions.Awaiting(() => Add(Outsider)).Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should().Be("Office staff must be an admin or member of this workspace. Add them as a member first.");
        (await FluentActions.Awaiting(() => Add(Inactive)).Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should().Contain("not active");
        (await FluentActions.Awaiting(() => Add(" ")).Should().ThrowAsync<ArgumentException>())
            .Which.Message.Should().Be("Choose a person.");
        await FluentActions.Awaiting(() => Add("u-nobody")).Should().ThrowAsync<KeyNotFoundException>();
        Db.WorkspaceOfficeStaff.Count().Should().Be(1);
    }

    [Fact]
    public async Task Removing_deletes_the_row_and_a_second_remove_finds_nothing()
    {
        await As(WsAdmin, () => Service().AddOfficeStaffAsync(_ws, new AddWorkspaceOfficeStaffDto { UserId = Member }));

        await As(WsAdmin, () => Service().RemoveOfficeStaffAsync(_ws, Member));
        var again = () => As(WsAdmin, () => Service().RemoveOfficeStaffAsync(_ws, Member));

        Db.WorkspaceOfficeStaff.Should().BeEmpty();
        (await again.Should().ThrowAsync<KeyNotFoundException>()).Which.Message.Should().Be("This person is not on the office staff list.");
    }

    [Fact]
    public async Task A_member_cannot_change_the_list_and_an_outsider_cannot_read_it()
    {
        var add = () => As(Member, () => Service().AddOfficeStaffAsync(_ws, new AddWorkspaceOfficeStaffDto { UserId = Other }));
        var remove = () => As(Member, () => Service().RemoveOfficeStaffAsync(_ws, Other));
        var read = () => As(Outsider, () => Service().GetOfficeStaffAsync(_ws));
        var hidden = () => As(Member, () => Service().GetOfficeStaffAsync(_private));

        await add.Should().ThrowAsync<ProjectAccessDeniedException>();
        await remove.Should().ThrowAsync<ProjectAccessDeniedException>();
        await read.Should().ThrowAsync<KeyNotFoundException>();
        await hidden.Should().ThrowAsync<KeyNotFoundException>();
        Db.WorkspaceOfficeStaff.Should().BeEmpty();
    }
}
