using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-1 — which dashboards a person gets: assigned directly, through a live
/// group or through a role (by <c>AspNetRoles.Id</c>), active and live only, each once,
/// ordered User → Group → Role → sort order → name; and what happens when the
/// dashboard, the group, the membership, the user or the role changes.
/// </summary>
public class DashboardResolutionTests : DashboardTestBase
{
    private async Task<List<DashboardViewDto>> MineAsync(string user) => await As(user, () => Viewer().GetMineAsync());

    private async Task<bool> CanOpenAsync(string user, Guid dashboardId)
    {
        try { await As(user, () => Viewer().GetAsync(dashboardId)); return true; }
        catch (KeyNotFoundException) { return false; }
    }

    [Fact]
    public async Task User_only_assignment_reaches_that_user_and_nobody_else()
    {
        User("u-ann"); User("u-ben");
        var d = Dashboard("Ann's board");
        AssignUser(d, "u-ann");

        (await MineAsync("u-ann")).Should().ContainSingle(x => x.Id == d && x.AssignedVia == DashboardTargetType.User);
        (await MineAsync("u-ben")).Should().BeEmpty();
        (await CanOpenAsync("u-ann", d)).Should().BeTrue();
        (await CanOpenAsync("u-ben", d)).Should().BeFalse("a dashboard the user is not assigned to is 404");
    }

    [Fact]
    public async Task Group_only_assignment_reaches_its_members_only()
    {
        User("u-ann"); User("u-ben");
        var ops = Group("Ops", "u-ann");
        var d = Dashboard("Ops board");
        AssignGroup(d, ops);

        (await MineAsync("u-ann")).Should().ContainSingle(x => x.Id == d && x.AssignedVia == DashboardTargetType.Group);
        (await MineAsync("u-ben")).Should().BeEmpty();
        (await CanOpenAsync("u-ben", d)).Should().BeFalse();
    }

    [Fact]
    public async Task Role_only_assignment_reaches_holders_of_that_role_including_a_role_the_seeder_does_not_know()
    {
        User("u-svp", "SVP");           // production-only role
        User("u-team", "Team Member");
        var d = Dashboard("SVP board");
        AssignRole(d, "SVP");

        (await MineAsync("u-svp")).Should().ContainSingle(x => x.Id == d && x.AssignedVia == DashboardTargetType.Role);
        (await MineAsync("u-team")).Should().BeEmpty();
    }

    [Fact]
    public async Task Overlapping_assignments_list_a_dashboard_once_at_its_best_rank_and_order_by_rank_then_sort_order_then_name()
    {
        User("u-ann", "Team Member");
        var ops = Group("Ops", "u-ann");

        var all    = Dashboard("All three", sortOrder: 9);   // user + group + role → User
        var byRole = Dashboard("Alpha by role", sortOrder: 0);
        var byGrpB = Dashboard("Beta by group", sortOrder: 2);
        var byGrpA = Dashboard("Zulu by group", sortOrder: 1);
        var byUser = Dashboard("Mike by user", sortOrder: 5);
        var byRoleSameOrderB = Dashboard("bravo by role", sortOrder: 0);

        AssignUser(all, "u-ann"); AssignGroup(all, ops); AssignRole(all, "Team Member");
        AssignRole(byRole, "Team Member");
        AssignRole(byRoleSameOrderB, "Team Member");
        AssignGroup(byGrpB, ops);
        AssignGroup(byGrpA, ops);
        AssignUser(byUser, "u-ann");

        var mine = await MineAsync("u-ann");

        mine.Select(x => x.Id).Should().OnlyHaveUniqueItems();
        mine.Single(x => x.Id == all).AssignedVia.Should().Be(DashboardTargetType.User);
        mine.Select(x => x.Name).Should().Equal(
            "Mike by user", "All three",          // User: sort order 5, then 9
            "Zulu by group", "Beta by group",     // Group: sort order 1, then 2 (sort order before name)
            "Alpha by role", "bravo by role");    // Role: same sort order → name, ignoring case
    }

    [Fact]
    public async Task An_inactive_or_deleted_dashboard_is_listed_for_nobody_and_cannot_be_opened()
    {
        User("u-ann");
        var off = Dashboard("Switched off", active: false);
        var gone = Dashboard("Deleted", deleted: true);
        AssignUser(off, "u-ann"); AssignUser(gone, "u-ann");

        (await MineAsync("u-ann")).Should().BeEmpty();
        (await CanOpenAsync("u-ann", off)).Should().BeFalse();
        (await CanOpenAsync("u-ann", gone)).Should().BeFalse();
    }

    [Fact]
    public async Task A_deleted_group_gives_nothing_and_its_assignment_comes_back_on_restore()
    {
        User("u-admin"); User("u-ann");
        var ops = Group("Ops", "u-ann");
        var d = Dashboard("Ops board");
        AssignGroup(d, ops);

        await As("u-admin", () => Groups().DeleteAsync(ops, "u-admin"));
        (await MineAsync("u-ann")).Should().BeEmpty("a deleted group matches nobody");
        (await CanOpenAsync("u-ann", d)).Should().BeFalse();
        (await Db.DashboardAssignments.CountAsync()).Should().Be(1, "the assignment stays, dormant");

        await As("u-admin", () => Groups().RestoreAsync(ops, "u-admin"));
        (await MineAsync("u-ann")).Should().ContainSingle(x => x.Id == d);
    }

    [Fact]
    public async Task A_user_removed_from_a_group_loses_the_groups_dashboards_on_the_next_request()
    {
        User("u-admin"); User("u-ann"); User("u-ben");
        var ops = Group("Ops", "u-ann", "u-ben");
        var d = Dashboard("Ops board");
        AssignGroup(d, ops);
        (await MineAsync("u-ann")).Should().ContainSingle();

        await As("u-admin", () => Groups().RemoveMemberAsync(ops, "u-ann", "u-admin"));

        (await MineAsync("u-ann")).Should().BeEmpty();
        (await MineAsync("u-ben")).Should().ContainSingle(x => x.Id == d, "the other member keeps it");
    }

    [Fact]
    public async Task A_deactivated_user_gets_no_dashboard_by_any_route_and_gets_them_back_when_reactivated()
    {
        User("u-ann", "Team Member");
        var ops = Group("Ops", "u-ann");
        var direct = Dashboard("Direct"); AssignUser(direct, "u-ann");
        var viaGroup = Dashboard("Via group"); AssignGroup(viaGroup, ops);
        var viaRole = Dashboard("Via role"); AssignRole(viaRole, "Team Member");

        SetActive("u-ann", false);
        (await MineAsync("u-ann")).Should().BeEmpty();
        (await CanOpenAsync("u-ann", direct)).Should().BeFalse();
        var scope = () => As("u-ann", () => Viewer().GetScopeAsync(direct, null));
        await scope.Should().ThrowAsync<KeyNotFoundException>();

        SetActive("u-ann", true);
        (await MineAsync("u-ann")).Should().HaveCount(3);
    }

    [Fact]
    public async Task A_deleted_role_matches_nobody_and_a_new_role_with_the_same_name_inherits_nothing()
    {
        User("u-ann", "Regional Lead");
        var d = Dashboard("Lead board");
        AssignRole(d, "Regional Lead");
        (await MineAsync("u-ann")).Should().ContainSingle();

        // The role UI deletes a role only when nobody holds it; then it is re-created by name.
        var oldRole = await Db.Roles.SingleAsync(r => r.Name == "Regional Lead");
        Db.UserRoles.RemoveRange(Db.UserRoles.Where(ur => ur.RoleId == oldRole.Id));
        Db.Roles.Remove(oldRole);
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        var newRole = new IdentityRole("Regional Lead") { NormalizedName = "REGIONAL LEAD" };
        Db.Roles.Add(newRole);
        Db.UserRoles.Add(new IdentityUserRole<string> { UserId = "u-ann", RoleId = newRole.Id });
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();

        (await MineAsync("u-ann")).Should().BeEmpty("the assignment names the deleted role's id");
    }

    [Fact]
    public async Task No_user_or_an_unknown_user_gets_nothing()
    {
        var d = Dashboard("Board");
        AssignUser(d, "u-ghost");
        (await MineAsync("u-ghost")).Should().BeEmpty();
    }
}
