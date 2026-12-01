using System.Net;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-1 — <c>/api/admin/user-groups</c> through the real pipeline: a group
/// gets a member, a dashboard assigned to the group reaches them; removing the member,
/// deleting the group (dormant) and restoring it change what they see on the next request.
/// </summary>
public class AdminUserGroupsControllerIntegrationTests : DashboardsIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public AdminUserGroupsControllerIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private async Task<bool> SeesAsync(Session user, Guid dashboardId) =>
        (await ReadAsync<List<MyDashboardDto>>(await SendAsync(HttpMethod.Get, "/api/dashboards/mine", user)))
        .Any(d => d.Id == dashboardId);

    [Fact]
    public async Task Group_membership_decides_who_sees_a_group_dashboard()
    {
        var n = Unique();
        var admin = await SignInAsync($"d1.grp.admin.{n}", AppRoles.Admin);
        var ann   = await SignInAsync($"d1.grp.ann.{n}", AppRoles.TeamMember);

        var created = await SendAsync(HttpMethod.Post, "/api/admin/user-groups", admin, new { name = $"Office {n}" });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var groupId = (await ReadAsync<UserGroupDetailDto>(created)).Id;

        (await StatusAsync(HttpMethod.Post, "/api/admin/user-groups", admin, new { name = $"OFFICE {n}" }))
            .Should().Be(HttpStatusCode.Conflict);

        var added = await SendAsync(HttpMethod.Post, $"/api/admin/user-groups/{groupId}/members", admin, new { userIds = new[] { ann.UserId } });
        added.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync<UserGroupDetailDto>(added)).Members.Should().ContainSingle(m => m.UserId == ann.UserId);

        var board = await SeedDashboardAsync($"Group board {n}", assignments: [(DashboardTargetType.Group, groupId.ToString())]);
        (await SeesAsync(ann, board)).Should().BeTrue();

        (await StatusAsync(HttpMethod.Delete, $"/api/admin/user-groups/{groupId}", admin)).Should().Be(HttpStatusCode.NoContent);
        (await SeesAsync(ann, board)).Should().BeFalse("a deleted group matches nobody");
        (await StatusAsync(HttpMethod.Get, $"/api/admin/user-groups/{groupId}", admin)).Should().Be(HttpStatusCode.NotFound);

        (await StatusAsync(HttpMethod.Patch, $"/api/admin/user-groups/{groupId}/restore", admin)).Should().Be(HttpStatusCode.OK);
        (await SeesAsync(ann, board)).Should().BeTrue("restoring the group revives its assignment");

        (await StatusAsync(HttpMethod.Delete, $"/api/admin/user-groups/{groupId}/members/{ann.UserId}", admin)).Should().Be(HttpStatusCode.OK);
        (await SeesAsync(ann, board)).Should().BeFalse();
        (await StatusAsync(HttpMethod.Delete, $"/api/admin/user-groups/{groupId}/members/{ann.UserId}", admin)).Should().Be(HttpStatusCode.NotFound);
    }
}
