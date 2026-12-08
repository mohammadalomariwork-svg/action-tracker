using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.PlanningPeriods;
using ActionTracker.Application.Features.ProjectDependencies;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 F-4 over HTTP, in a private workspace (P-2 world): the lead reaches the project only as
/// its lead and cannot see the sibling project, which the workspace's admin leads. The acceptance
/// points: A → B → A is refused (409 naming the loop); a user who cannot see B gets no sign of A → B
/// from any route — the list, the candidates, a create naming B, a delete by the dependency's id, B's
/// own routes, the planning periods of B. Also 401 / 403 / 404 on every route, the open-project rule,
/// the cascade of a project delete / restore, no notification, the planning-period routes and Swagger.
/// </summary>
public class ProjectDependenciesIntegrationTests
    : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public ProjectDependenciesIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static string Url(Guid projectId, string rest = "") => $"/api/projects/{projectId}/dependencies{rest}";

    private static async Task<JsonNode> DataAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(text);
        return JsonNode.Parse(text)!["data"]!;
    }

    private async Task<T> InDbAsync<T>(Func<AppDbContext, Task<T>> read)
    {
        using var scope = Factory.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task SetProjectStatusAsync(Guid projectId, ProjectStatus status)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == projectId)).Status = status;
        await db.SaveChangesAsync();
    }

    private async Task<string> CodeOfAsync(Guid projectId) =>
        await InDbAsync(db => db.Projects.IgnoreQueryFilters().Where(p => p.Id == projectId).Select(p => p.ProjectCode).FirstAsync());

    /// <summary>The workspace admin (who sees and manages both projects) records "the project needs the sibling".</summary>
    private async Task<Guid> ProjectNeedsSiblingAsync(World w)
    {
        var response = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.WsAdmin, new { predecessorProjectId = w.SiblingId, note = "Hand-over" });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response))["id"]!.GetValue<Guid>();
    }

    // ── Acceptance 1: A → B → A is refused ────────────────────────────────────

    [Fact]
    public async Task A_needs_B_and_B_needs_A_is_refused_naming_the_loop()
    {
        var w = await BuildWorldAsync();
        await ProjectNeedsSiblingAsync(w);

        var loop = await SendAsync(HttpMethod.Post, Url(w.SiblingId), w.WsAdmin, new { predecessorProjectId = w.ProjectId });
        loop.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var project = await CodeOfAsync(w.ProjectId);
        var sibling = await CodeOfAsync(w.SiblingId);
        (await MessageAsync(loop)).Should().Be(ProjectDependencyRules.CycleMessage($"{project} → {sibling} → {project}"));

        var duplicate = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.WsAdmin, new { predecessorProjectId = w.SiblingId });
        duplicate.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(duplicate)).Should().Be(ProjectDependencyRules.Duplicate);
        (await InDbAsync(db => db.ProjectDependencies.IgnoreQueryFilters().CountAsync(d => d.SuccessorProjectId == w.SiblingId || d.SuccessorProjectId == w.ProjectId)))
            .Should().Be(1);
    }

    // ── Acceptance 2: a user who cannot see B gets no sign of A → B ───────────

    [Fact]
    public async Task A_user_who_cannot_see_the_other_project_gets_no_sign_of_the_dependency_from_any_route()
    {
        var w = await BuildWorldAsync();
        var id = await ProjectNeedsSiblingAsync(w);
        var siblingCode = await CodeOfAsync(w.SiblingId);
        var secrets = new[] { id.ToString(), w.SiblingId.ToString(), w.SiblingMilestoneId.ToString(), siblingCode, w.SiblingTitle, "Hand-over" };

        // The workspace's admin sees it on both projects.
        var forAdmin = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.WsAdmin));
        forAdmin["needs"]!.AsArray().Select(d => d!["id"]!.GetValue<Guid>()).Should().Equal(id);
        (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.SiblingId), w.WsAdmin)))["neededBy"]!.AsArray().Should().ContainSingle();

        // The project's own people do not: nothing in any field, on any route they can call.
        foreach (var user in new[] { w.Lead, w.AdditionalPm, w.Sponsor, w.Viewer, w.Team })
        {
            var list = await SendAsync(HttpMethod.Get, Url(w.ProjectId), user);
            list.StatusCode.Should().Be(HttpStatusCode.OK);
            var text = await list.Content.ReadAsStringAsync();
            var data = JsonNode.Parse(text)!["data"]!;
            data["needs"]!.AsArray().Should().BeEmpty();
            data["neededBy"]!.AsArray().Should().BeEmpty();
            data["inside"]!.AsArray().Should().BeEmpty();
            foreach (var secret in secrets) text.Should().NotContain(secret);

            // The other project's routes: exactly the answer to a project that does not exist.
            foreach (var route in new[] { Url(w.SiblingId), Url(w.SiblingId, "/candidates"), $"/api/projects/{w.SiblingId}/planning-periods" })
            {
                var hidden = await SendAsync(HttpMethod.Get, route, user);
                var unknown = await SendAsync(HttpMethod.Get, route.Replace(w.SiblingId.ToString(), Guid.NewGuid().ToString()), user);
                hidden.StatusCode.Should().Be(unknown.StatusCode, route);
                hidden.StatusCode.Should().BeOneOf(HttpStatusCode.NotFound, HttpStatusCode.Forbidden);   // 403: Projects.Edit routes for Team Members
                // (The answer may repeat the id the caller sent; it names nothing else.)
                foreach (var secret in new[] { id.ToString(), siblingCode, w.SiblingTitle, "Hand-over" })
                    (await hidden.Content.ReadAsStringAsync()).Should().NotContain(secret);
            }
        }

        foreach (var user in new[] { w.Lead, w.AdditionalPm })
        {
            // Candidates: never the sibling.
            var candidates = await SendAsync(HttpMethod.Get, Url(w.ProjectId, "/candidates"), user);
            candidates.StatusCode.Should().Be(HttpStatusCode.OK);
            var candidatesText = await candidates.Content.ReadAsStringAsync();
            foreach (var secret in secrets) candidatesText.Should().NotContain(secret);
            (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId, "/candidates?search=" + Uri.EscapeDataString(w.SiblingTitle)), user)))
                ["items"]!.AsArray().Select(c => c!["projectId"]!.GetValue<Guid>()).Should().Equal(w.ProjectId);

            // Delete by the dependency's id: the answer to an id that does not exist.
            var delete = await SendAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{id}"), user);
            var deleteUnknown = await SendAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{Guid.NewGuid()}"), user);
            delete.StatusCode.Should().Be(HttpStatusCode.NotFound);
            deleteUnknown.StatusCode.Should().Be(HttpStatusCode.NotFound);

            // Naming the sibling (or its milestone) in a create: the answer to a project that does not exist.
            var create = await SendAsync(HttpMethod.Post, Url(w.ProjectId), user, new { predecessorProjectId = w.SiblingId });
            var createUnknown = await SendAsync(HttpMethod.Post, Url(w.ProjectId), user, new { predecessorProjectId = Guid.NewGuid() });
            create.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await MessageAsync(create)).Should().Be(ProjectDependencyRules.PredecessorNotFound).And.Be(await MessageAsync(createUnknown));
            var milestone = await SendAsync(HttpMethod.Post, Url(w.ProjectId), user,
                new { predecessorProjectId = w.ProjectId, predecessorMilestoneId = w.SiblingMilestoneId, successorMilestoneId = w.MilestoneId });
            milestone.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await MessageAsync(milestone)).Should().NotContain(siblingCode);
        }
        (await InDbAsync(db => db.ProjectDependencies.IgnoreQueryFilters().SingleAsync(d => d.Id == id))).IsDeleted.Should().BeFalse();

        // Someone outside the workspace: not even the project.
        (await StatusAsync(HttpMethod.Get, Url(w.ProjectId), w.Outsider)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, Url(w.ProjectId, "/candidates"), w.Outsider)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId), w.Outsider, new { predecessorProjectId = w.SiblingId })).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{id}"), w.Outsider)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/planning-periods", w.Outsider)).Should().Be(HttpStatusCode.NotFound);
    }

    // ── Who, when ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Managers_add_and_delete_on_an_open_project_others_get_403_and_closed_projects_409()
    {
        var w = await BuildWorldAsync();

        // The lead adds a dependency between two milestones of the project.
        var milestone2 = NewMilestone(w.ProjectId, "Second");
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Milestones.Add(milestone2);
            await db.SaveChangesAsync();
        }
        var inside = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead,
            new { predecessorProjectId = w.ProjectId, predecessorMilestoneId = w.MilestoneId, successorMilestoneId = milestone2.Id });
        inside.StatusCode.Should().Be(HttpStatusCode.Created, await inside.Content.ReadAsStringAsync());
        var created = await DataAsync(inside);
        created["canDelete"]!.GetValue<bool>().Should().BeTrue();
        created["slackWorkingDays"]!.GetValue<int>().Should().Be(-20, "both milestones run 3–28 June 2030: twenty working days overlap");
        created["isConflict"]!.GetValue<bool>().Should().BeTrue();
        var id = created["id"]!.GetValue<Guid>();

        var list = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Lead));
        list["canAdd"]!.GetValue<bool>().Should().BeTrue();
        list["inside"]!.AsArray().Should().ContainSingle();
        list["closedReason"].Should().BeNull("null properties are left out");

        // Team members, viewers and sponsors (Team Member role): policy 403 on every write and on the candidates.
        foreach (var user in new[] { w.Team, w.Viewer, w.Sponsor })
        {
            (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), user)))["canAdd"]!.GetValue<bool>().Should().BeFalse();
            (await StatusAsync(HttpMethod.Post, Url(w.ProjectId), user, new { predecessorProjectId = w.ProjectId })).Should().Be(HttpStatusCode.Forbidden);
            (await StatusAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{id}"), user)).Should().Be(HttpStatusCode.Forbidden);
            (await StatusAsync(HttpMethod.Get, Url(w.ProjectId, "/candidates"), user)).Should().Be(HttpStatusCode.Forbidden);
        }
        // With Projects.Edit the guard still refuses a team member, with the reason.
        await AddRoleAsync(w.Team, AppRoles.ProjectManager);
        var team = await SendAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{id}"), w.Team);
        team.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(team)).Should().NotBeNullOrWhiteSpace();

        // Closed: 409 with the reason, for add and delete.
        await SetProjectStatusAsync(w.ProjectId, ProjectStatus.Completed);
        var add = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead,
            new { predecessorProjectId = w.ProjectId, predecessorMilestoneId = milestone2.Id, successorMilestoneId = w.MilestoneId });
        add.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(add)).Should().Be(ProjectDependencyRules.CompletedLocked);
        var delete = await SendAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{id}"), w.Lead);
        delete.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(delete)).Should().Be(ProjectDependencyRules.CompletedLocked);
        var closed = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Lead));
        closed["canAdd"]!.GetValue<bool>().Should().BeFalse();
        closed["closedReason"]!.GetValue<string>().Should().Be(ProjectDependencyRules.CompletedLocked);
        closed["inside"]![0]!["canDelete"]!.GetValue<bool>().Should().BeFalse();

        await SetProjectStatusAsync(w.ProjectId, ProjectStatus.OnHold);
        (await StatusAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{id}"), w.Lead)).Should().Be(HttpStatusCode.NoContent);
        (await StatusAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{id}"), w.Lead)).Should().Be(HttpStatusCode.NotFound);
        (await InDbAsync(db => db.ProjectDependencies.IgnoreQueryFilters().SingleAsync(d => d.Id == id)))
            .Should().Match<ProjectDependency>(d => d.IsDeleted && d.DeletedByUserId == w.Lead.UserId);

        // Nobody is told about dependencies.
        (await InDbAsync(db => db.AppNotifications.IgnoreQueryFilters().CountAsync(n => n.RelatedEntityId == id))).Should().Be(0);
        Factory.Emails.Sent.Should().NotContain(e => e.RelatedEntityId == id);
    }

    [Fact]
    public async Task The_values_are_checked_with_400()
    {
        var w = await BuildWorldAsync();
        async Task Refused(object body, string message)
        {
            var response = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, body);
            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
            (await MessageAsync(response)).Should().Be(message);
        }

        await Refused(new { predecessorProjectId = w.ProjectId }, ProjectDependencyRules.SelfLink);
        await Refused(new { predecessorProjectId = w.ProjectId, predecessorMilestoneId = w.MilestoneId }, ProjectDependencyRules.SelfLink);
        await Refused(new { predecessorProjectId = Guid.Empty }, ProjectDependencyRules.PredecessorRequired);
        await Refused(new { predecessorProjectId = Guid.NewGuid(), note = new string('n', 501) }, ProjectDependencyRules.NoteTooLong);
        await Refused(new { predecessorProjectId = Guid.NewGuid(), successorMilestoneId = Guid.NewGuid() }, ProjectDependencyRules.PredecessorNotFound);
    }

    // ── Cascade ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_project_delete_takes_its_dependencies_and_restore_brings_them_back()
    {
        var w = await BuildWorldAsync();
        var id = await ProjectNeedsSiblingAsync(w);

        (await StatusAsync(HttpMethod.Delete, $"/api/projects/{w.SiblingId}", w.WsAdmin)).Should().Be(HttpStatusCode.NoContent);
        (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.WsAdmin)))["needs"]!.AsArray().Should().BeEmpty();
        var stored = await InDbAsync(db => db.ProjectDependencies.IgnoreQueryFilters().SingleAsync(d => d.Id == id));
        var stamp = await InDbAsync(db => db.Projects.IgnoreQueryFilters().Where(p => p.Id == w.SiblingId).Select(p => p.UpdatedAt).FirstAsync());
        stored.Should().Match<ProjectDependency>(d => d.IsDeleted && d.UpdatedAt == stamp && d.DeletedByUserId == w.WsAdmin.UserId);

        (await StatusAsync(HttpMethod.Patch, $"/api/projects/{w.SiblingId}/restore", w.WsAdmin)).Should().Be(HttpStatusCode.NoContent);
        (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.WsAdmin)))["needs"]!.AsArray()
            .Select(d => d!["id"]!.GetValue<Guid>()).Should().Equal(id);
    }

    [Fact]
    public async Task A_milestone_delete_takes_its_dependencies()
    {
        var w = await BuildWorldAsync();
        var milestone = NewMilestone(w.SiblingId, "End of the sibling");
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Milestones.Add(milestone);
            await db.SaveChangesAsync();
        }
        var response = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.WsAdmin,
            new { predecessorProjectId = w.SiblingId, predecessorMilestoneId = milestone.Id });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var id = (await DataAsync(response))["id"]!.GetValue<Guid>();

        (await StatusAsync(HttpMethod.Delete, $"/api/projects/{w.SiblingId}/milestones/{milestone.Id}", w.WsAdmin)).Should().Be(HttpStatusCode.NoContent);
        (await InDbAsync(db => db.ProjectDependencies.IgnoreQueryFilters().SingleAsync(d => d.Id == id))).IsDeleted.Should().BeTrue();
    }

    // ── Policies ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Every_route_answers_401_without_a_token()
    {
        var w = await BuildWorldAsync();
        var periodId = Guid.NewGuid();
        foreach (var (method, url) in new[]
                 {
                     (HttpMethod.Get, Url(w.ProjectId)), (HttpMethod.Get, Url(w.ProjectId, "/candidates")), (HttpMethod.Post, Url(w.ProjectId)),
                     (HttpMethod.Delete, Url(w.ProjectId, $"/{Guid.NewGuid()}")),
                     (HttpMethod.Get, "/api/planning-periods"), (HttpMethod.Get, $"/api/planning-periods/{periodId}"),
                     (HttpMethod.Post, "/api/planning-periods"), (HttpMethod.Put, $"/api/planning-periods/{periodId}"),
                     (HttpMethod.Delete, $"/api/planning-periods/{periodId}"), (HttpMethod.Patch, $"/api/planning-periods/{periodId}/restore"),
                     (HttpMethod.Get, $"/api/projects/{w.ProjectId}/planning-periods"),
                 })
            (await StatusAsync(method, url, null!)).Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");
    }

    // ── Planning periods ─────────────────────────────────────────────────────

    [Fact]
    public async Task Planning_periods_are_managed_under_Calendars_and_read_through_the_project()
    {
        var w = await BuildWorldAsync();
        var admin = await SignInAsync($"f4.admin.{Guid.NewGuid():N}"[..20], AppRoles.Admin);
        var wsAdminRole = await SignInAsync($"f4.wsa.{Guid.NewGuid():N}"[..18], AppRoles.WorkspaceAdmin);
        var name = $"TEST freeze {Guid.NewGuid():N}"[..24];
        var body = new { name, startDate = "2030-06-10", endDate = "2030-06-14", kind = "freeze" };

        // Calendars.Create / Edit / Delete: Admin only; Workspace Admin reads; a Project Manager has none.
        (await StatusAsync(HttpMethod.Post, "/api/planning-periods", w.Lead, body)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Post, "/api/planning-periods", wsAdminRole, body)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Get, "/api/planning-periods", w.Lead)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Get, "/api/planning-periods", wsAdminRole)).Should().Be(HttpStatusCode.OK);

        var created = await SendAsync(HttpMethod.Post, "/api/planning-periods", admin, body);
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var period = await DataAsync(created);
        var id = period["id"]!.GetValue<Guid>();
        period["kind"]!.GetValue<string>().Should().Be("freeze");
        period["startDate"]!.GetValue<string>().Should().Be("2030-06-10");

        (await StatusAsync(HttpMethod.Put, $"/api/planning-periods/{id}", wsAdminRole, body)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Delete, $"/api/planning-periods/{id}", wsAdminRole)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Patch, $"/api/planning-periods/{id}/restore", wsAdminRole)).Should().Be(HttpStatusCode.Forbidden);

        var bad = await SendAsync(HttpMethod.Post, "/api/planning-periods", admin, new { name, startDate = "2030-06-14", endDate = "2030-06-10" });
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(bad)).Should().Be(PlanningPeriodRules.EndBeforeStart);
        (await StatusAsync(HttpMethod.Get, $"/api/planning-periods/{Guid.NewGuid()}", admin)).Should().Be(HttpStatusCode.NotFound);

        // Anyone who sees the project reads the periods of its calendar (Projects.View), the Team Member role too.
        foreach (var user in new[] { w.Lead, w.Team, w.Viewer })
        {
            var periods = (await DataAsync(await SendAsync(HttpMethod.Get,
                $"/api/projects/{w.ProjectId}/planning-periods?from=2030-06-01&to=2030-06-30", user))).AsArray();
            periods.Select(p => p!["id"]!.GetValue<Guid>()).Should().Contain(id);
            periods.Single(p => p!["id"]!.GetValue<Guid>() == id)!["name"]!.GetValue<string>().Should().Be(name);
        }
        (await StatusAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/planning-periods?from=2030-06-30&to=2030-06-01", w.Lead))
            .Should().Be(HttpStatusCode.BadRequest);

        (await StatusAsync(HttpMethod.Delete, $"/api/planning-periods/{id}", admin)).Should().Be(HttpStatusCode.NoContent);
        (await DataAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/planning-periods?from=2030-06-01&to=2030-06-30", w.Lead)))
            .AsArray().Select(p => p!["id"]!.GetValue<Guid>()).Should().NotContain(id);
        (await StatusAsync(HttpMethod.Patch, $"/api/planning-periods/{id}/restore", admin)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Delete, $"/api/planning-periods/{id}", admin)).Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Swagger_lists_the_routes()
    {
        var json = await Client.GetStringAsync("/swagger/v1/swagger.json");
        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths").EnumerateObject().ToDictionary(p => p.Name.ToLowerInvariant(), p => p.Value);

        var root = "/api/projects/{projectid}/dependencies";
        paths[root].TryGetProperty("get", out _).Should().BeTrue();
        paths[root].TryGetProperty("post", out _).Should().BeTrue();
        paths.Should().ContainKey(root + "/candidates");
        paths[root + "/{dependencyid}"].TryGetProperty("delete", out _).Should().BeTrue();
        paths["/api/planning-periods"].TryGetProperty("get", out _).Should().BeTrue();
        paths["/api/planning-periods"].TryGetProperty("post", out _).Should().BeTrue();
        paths["/api/planning-periods/{id}"].TryGetProperty("put", out _).Should().BeTrue();
        paths["/api/planning-periods/{id}"].TryGetProperty("delete", out _).Should().BeTrue();
        paths["/api/planning-periods/{id}/restore"].TryGetProperty("patch", out _).Should().BeTrue();
        paths.Should().ContainKey("/api/projects/{projectid}/planning-periods");
    }
}
