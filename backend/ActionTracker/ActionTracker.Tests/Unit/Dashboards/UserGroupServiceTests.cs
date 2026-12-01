using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>WO-2026-11 D-1 — user groups: names, soft delete / restore, members (active users only).</summary>
public class UserGroupServiceTests : DashboardTestBase
{
    private const string Me = "u-admin";

    public UserGroupServiceTests()
    {
        User(Me, "Admin");
        User("u-ann"); User("u-ben"); User("u-gone", false);
    }

    private Task<UserGroupDetailDto> CreateAsync(string name, string? description = null) =>
        As(Me, () => Groups().CreateAsync(new CreateUserGroupDto { Name = name, Description = description }, Me));

    [Fact]
    public async Task A_group_is_created_with_a_clean_name_and_names_are_unique_ignoring_case()
    {
        var g = await CreateAsync("  Office   of the VP ", "  Senior team  ");
        g.Name.Should().Be("Office of the VP");
        g.Description.Should().Be("Senior team");

        var again = () => CreateAsync("OFFICE OF THE VP");
        await again.Should().ThrowAsync<DashboardConflictException>().WithMessage("*already exists*");
        var blank = () => CreateAsync("   ");
        await blank.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task Members_must_be_existing_active_users_and_repeats_are_skipped()
    {
        var g = await CreateAsync("Ops");
        var svc = Groups();

        var inactive = () => As(Me, () => svc.AddMembersAsync(g.Id, new AddUserGroupMembersDto { UserIds = ["u-gone"] }, Me));
        await inactive.Should().ThrowAsync<ArgumentException>().WithMessage("*inactive*");
        var unknown = () => As(Me, () => svc.AddMembersAsync(g.Id, new AddUserGroupMembersDto { UserIds = ["u-nobody"] }, Me));
        await unknown.Should().ThrowAsync<ArgumentException>().WithMessage("*does not exist*");

        await As(Me, () => svc.AddMembersAsync(g.Id, new AddUserGroupMembersDto { UserIds = ["u-ann"] }, Me));
        var both = await As(Me, () => svc.AddMembersAsync(g.Id, new AddUserGroupMembersDto { UserIds = ["u-ann", "u-ben", "u-ben"] }, Me));
        both.Members.Select(m => m.UserId).Should().BeEquivalentTo(["u-ann", "u-ben"]);
        both.MemberCount.Should().Be(2);

        var removed = await As(Me, () => svc.RemoveMemberAsync(g.Id, "u-ann", Me));
        removed.Members.Select(m => m.UserId).Should().Equal("u-ben");
        var notMember = () => As(Me, () => svc.RemoveMemberAsync(g.Id, "u-ann", Me));
        await notMember.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Delete_is_soft_keeps_members_and_counts_and_restore_refuses_a_taken_name()
    {
        var g = await CreateAsync("Ops");
        await As(Me, () => Groups().AddMembersAsync(g.Id, new AddUserGroupMembersDto { UserIds = ["u-ann"] }, Me));
        var d = Dashboard("Board");
        AssignGroup(d, g.Id);

        (await As(Me, () => Groups().GetAllAsync(false))).Single().DashboardCount.Should().Be(1);

        await As(Me, () => Groups().DeleteAsync(g.Id, Me));
        var get = () => As(Me, () => Groups().GetAsync(g.Id));
        await get.Should().ThrowAsync<KeyNotFoundException>();
        (await As(Me, () => Groups().GetAllAsync(false))).Should().BeEmpty();
        (await As(Me, () => Groups().GetAllAsync(true))).Single().IsDeleted.Should().BeTrue();
        (await Db.UserGroupMembers.CountAsync()).Should().Be(1, "members stay with a deleted group");

        await CreateAsync("ops");
        var restore = () => As(Me, () => Groups().RestoreAsync(g.Id, Me));
        await restore.Should().ThrowAsync<DashboardConflictException>();
    }
}
