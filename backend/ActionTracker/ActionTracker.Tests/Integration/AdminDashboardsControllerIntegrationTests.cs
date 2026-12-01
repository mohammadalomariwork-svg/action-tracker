using System.Net;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-1 — <c>/api/admin/dashboards</c> through the real pipeline, as an Admin:
/// build a dashboard, assign it to a role by id and see it reach a holder of that role;
/// the 400 / 404 / 409 answers carry their reason in <c>message</c>; a system dashboard
/// cannot be deleted (409) but its clone can.
/// </summary>
public class AdminDashboardsControllerIntegrationTests : DashboardsIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public AdminDashboardsControllerIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    [Fact]
    public async Task An_admin_builds_and_assigns_a_dashboard_and_a_role_holder_sees_it()
    {
        var n = Unique();
        var admin = await SignInAsync($"d1.adm.admin.{n}", AppRoles.Admin);
        var team  = await SignInAsync($"d1.adm.team.{n}", AppRoles.TeamMember);

        var created = await SendAsync(HttpMethod.Post, "/api/admin/dashboards", admin, new { name = $"Ops {n}", description = "For ops" });
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await ReadAsync<DashboardDetailDto>(created)).Id;

        var badKey = await SendAsync(HttpMethod.Post, $"/api/admin/dashboards/{id}/widgets", admin, new { widgetKey = "actions.nope" });
        badKey.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(badKey)).Should().Contain("not a widget of the catalogue");

        var badSetting = await SendAsync(HttpMethod.Post, $"/api/admin/dashboards/{id}/widgets", admin,
            new { widgetKey = "actions.recent", settings = new { topN = 99 } });
        badSetting.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(badSetting)).Should().Contain("1 to 50");

        var added = await SendAsync(HttpMethod.Post, $"/api/admin/dashboards/{id}/widgets", admin,
            new { widgetKey = "actions.recent", settings = new { topN = 6 } });
        added.StatusCode.Should().Be(HttpStatusCode.Created);
        (await ReadAsync<DashboardDetailDto>(added)).Widgets.Single().Settings.GetProperty("topN").GetInt32().Should().Be(6);

        (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{id}", team)).Should().Be(HttpStatusCode.NotFound, "not assigned yet");

        var byName = await SendAsync(HttpMethod.Put, $"/api/admin/dashboards/{id}/assignments", admin,
            new { targets = new[] { new { targetType = "role", targetId = AppRoles.TeamMember } } });
        byName.StatusCode.Should().Be(HttpStatusCode.BadRequest, "roles are named by id, not by name");

        var assigned = await SendAsync(HttpMethod.Put, $"/api/admin/dashboards/{id}/assignments", admin,
            new { targets = new[] { new { targetType = "role", targetId = await RoleIdAsync(AppRoles.TeamMember) } } });
        assigned.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync<DashboardDetailDto>(assigned)).Assignments.Should().ContainSingle(a => a.Name == AppRoles.TeamMember && a.IsAvailable);

        var seen = await ReadAsync<DashboardViewDto>(await SendAsync(HttpMethod.Get, $"/api/dashboards/{id}", team));
        seen.Widgets.Select(w => w.WidgetKey).Should().Equal("actions.recent");

        var off = await SendAsync(HttpMethod.Put, $"/api/admin/dashboards/{id}/active", admin, new { isActive = false });
        off.StatusCode.Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{id}", team)).Should().Be(HttpStatusCode.NotFound, "inactive");
    }

    [Fact]
    public async Task A_system_dashboard_cannot_be_deleted_its_clone_can_and_names_clash_with_409()
    {
        var n = Unique();
        var admin = await SignInAsync($"d1.sys.admin.{n}", AppRoles.Admin);
        var system = await SeedDashboardAsync($"System {n}", system: true, widgets: ["actions.status"]);

        var delete = await SendAsync(HttpMethod.Delete, $"/api/admin/dashboards/{system}", admin);
        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(delete)).Should().Contain("is a system dashboard").And.Contain("cannot be deleted");

        var widgets = await SendAsync(HttpMethod.Delete, $"/api/admin/dashboards/{system}/widgets/{Guid.NewGuid()}", admin);
        widgets.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var assign = await SendAsync(HttpMethod.Put, $"/api/admin/dashboards/{system}/assignments", admin,
            new { targets = new[] { new { targetType = "user", targetId = admin.UserId } } });
        assign.StatusCode.Should().Be(HttpStatusCode.OK, "assignments of a system dashboard can change");

        var clone = await SendAsync(HttpMethod.Post, $"/api/admin/dashboards/{system}/clone", admin, new { });
        clone.StatusCode.Should().Be(HttpStatusCode.Created);
        var copy = await ReadAsync<DashboardDetailDto>(clone);
        copy.Name.Should().Be($"Copy of System {n}");
        copy.IsSystem.Should().BeFalse();
        copy.Widgets.Should().ContainSingle(w => w.WidgetKey == "actions.status");
        copy.Assignments.Should().BeEmpty();

        var duplicate = await SendAsync(HttpMethod.Post, "/api/admin/dashboards", admin, new { name = $"copy of system {n}" });
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await StatusAsync(HttpMethod.Delete, $"/api/admin/dashboards/{copy.Id}", admin)).Should().Be(HttpStatusCode.NoContent);
        (await StatusAsync(HttpMethod.Get, $"/api/admin/dashboards/{copy.Id}", admin)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Patch, $"/api/admin/dashboards/{copy.Id}/restore", admin)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_blank_name_is_a_validation_400()
    {
        var admin = await SignInAsync($"d1.val.admin.{Unique()}", AppRoles.Admin);
        (await StatusAsync(HttpMethod.Post, "/api/admin/dashboards", admin, new { name = "   " }))
            .Should().Be(HttpStatusCode.BadRequest);
    }
}
