using System.Net;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Milestones.DTOs;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Features.Workflow.DTOs;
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
/// WO-2026-11 P-4 (project rules) through the real pipeline: managers change
/// milestones and items on Active / On Hold projects, readers cannot, nobody can on
/// a Pending Approval / Completed / Cancelled project — each refusal with its status
/// and its reason in <c>message</c> (shown in Production too); a frozen date still
/// changes only through the change request; Submit needs no phases and no minimum;
/// the General milestone; the read-only date-conflicts report.
/// Everyone holds a system role that passes every policy, so 403s are the ownership rule —
/// except the one user of the report test who lacks <c>Projects.View</c> (the policy's 403).
/// </summary>
public class ProjectRulesIntegrationTests
    : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public ProjectRulesIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly DateTime Mid = new(2030, 6, 14);   // Friday

    private async Task SetStatusAsync(Guid projectId, ProjectStatus status)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == projectId)).Status = status;
        await db.SaveChangesAsync();
    }

    private static object ItemBody(World w, Guid? milestoneId = null, DateTime? due = null) => new
    {
        title = "P-4 item", workspaceId = w.WorkspaceId, projectId = w.ProjectId, milestoneId,
        assigneeIds = new[] { w.Lead.UserId }, priority = "medium", status = "toDo", startDate = Start, dueDate = due ?? Mid,
    };

    private static object NoPhaseMilestone(string name) => new
    {
        name, sequenceOrder = 3, plannedStartDate = Start, plannedDueDate = End, status = "notStarted",
    };

    private async Task<Guid> AddEmptyMilestoneAsync(Guid projectId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var m = NewMilestone(projectId, "Empty");
        db.Milestones.Add(m);
        await db.SaveChangesAsync();
        return m.Id;
    }

    [Theory]
    [InlineData(ProjectStatus.Active)]
    [InlineData(ProjectStatus.OnHold)]
    public async Task On_an_open_project_a_manager_adds_edits_and_deletes_milestones_and_items_and_a_reader_cannot(ProjectStatus status)
    {
        var w = await BuildWorldAsync(AppRoles.ProjectManager, isPrivate: false);
        await SetStatusAsync(w.ProjectId, status);

        // Manager (lead PM): milestone without a phase, an item without a milestone, edits, deletes.
        var created = await SendAsync(HttpMethod.Post, $"/api/projects/{w.ProjectId}/milestones", w.Lead, NoPhaseMilestone("No phase yet"));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var json = await created.Content.ReadAsStringAsync();
        json.Should().Contain("\"phaseLabel\":\"No phase\"").And.NotContain("\"phase\":");
        var milestone = await ReadAsync<MilestoneResponseDto>(created);

        (await StatusAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/milestones/{milestone.Id}", w.Lead, NoPhaseMilestone("Renamed")))
            .Should().Be(HttpStatusCode.OK);

        var item = await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead, ItemBody(w));
        item.StatusCode.Should().Be(HttpStatusCode.Created, await item.Content.ReadAsStringAsync());
        var itemDto = await ReadAsync<ActionItemResponseDto>(item);
        itemDto.MilestoneName.Should().Be("General");

        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{itemDto.Id}", w.Lead, new { id = itemDto.Id, title = "Edited" }))
            .Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Delete, $"/api/action-items/{itemDto.Id}", w.Lead)).Should().Be(HttpStatusCode.NoContent);
        (await StatusAsync(HttpMethod.Delete, $"/api/projects/{w.ProjectId}/milestones/{milestone.Id}", w.Lead)).Should().Be(HttpStatusCode.NoContent);

        // The flags say the same.
        var project = await ReadAsync<ProjectResponseDto>(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}", w.Lead));
        project.CanManageItems.Should().BeTrue();
        project.ItemsLockedReason.Should().BeNull();
        project.PlannedDatesFrozen.Should().BeFalse("P-4b: the lead PM changes planned dates on an open project");
        (await ReadAsync<ProjectResponseDto>(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}", w.Viewer)))
            .PlannedDatesFrozen.Should().BeTrue("a viewer does not");

        // A reader of the project (viewer): refused with the ownership reason.
        (await StatusAsync(HttpMethod.Post, $"/api/projects/{w.ProjectId}/milestones", w.Viewer, NoPhaseMilestone("x"))).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Post, "/api/action-items", w.Viewer, ItemBody(w))).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Delete, $"/api/action-items/{w.ItemOtherId}", w.Viewer)).Should().Be(HttpStatusCode.Forbidden);
        (await ReadAsync<ProjectResponseDto>(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}", w.Viewer))).CanManageItems.Should().BeFalse();
    }

    [Theory]
    [InlineData(ProjectStatus.PendingApproval)]
    [InlineData(ProjectStatus.Completed)]
    [InlineData(ProjectStatus.Cancelled)]
    public async Task On_a_closed_project_nobody_changes_milestones_or_items_and_every_refusal_says_why(ProjectStatus status)
    {
        var w = await BuildWorldAsync(AppRoles.ProjectManager, isPrivate: false);
        var emptyMilestone = await AddEmptyMilestoneAsync(w.ProjectId);
        await SetStatusAsync(w.ProjectId, status);
        var reason = ProjectContentRules.ClosedReason(status)!;

        var calls = new (string What, Func<Task<HttpResponseMessage>> Call)[]
        {
            ("milestone POST",   () => SendAsync(HttpMethod.Post, $"/api/projects/{w.ProjectId}/milestones", w.Lead, NoPhaseMilestone("x"))),
            ("milestone PUT",    () => SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/milestones/{w.MilestoneId}", w.Lead, MilestoneBody("Renamed"))),
            ("milestone DELETE", () => SendAsync(HttpMethod.Delete, $"/api/projects/{w.ProjectId}/milestones/{emptyMilestone}", w.Lead)),
            ("item POST",        () => SendAsync(HttpMethod.Post, "/api/action-items", w.Lead, ItemBody(w))),
            ("item PUT",         () => SendAsync(HttpMethod.Put, $"/api/action-items/{w.ItemOtherId}", w.Lead, new { id = w.ItemOtherId, title = "Edited" })),
            ("item PATCH status", () => SendAsync(HttpMethod.Patch, $"/api/action-items/{w.ItemOtherId}/status", w.Lead, new { status = "inProgress" })),
            ("item DELETE",      () => SendAsync(HttpMethod.Delete, $"/api/action-items/{w.ItemOtherId}", w.Lead)),
            ("date request",     () => SendAsync(HttpMethod.Post, "/api/action-items/workflow/date-change-request", w.Lead,
                                       new { actionItemId = w.ItemOtherId, newStartDate = Start, newDueDate = Mid, reason = "r" })),
        };
        foreach (var (what, call) in calls)
        {
            var response = await call();
            response.StatusCode.Should().Be(HttpStatusCode.Conflict, what);
            (await MessageAsync(response)).Should().Be(reason, what + " carries its reason in `message`");
        }

        // Access first: a reader gets 403, not the 409.
        (await StatusAsync(HttpMethod.Post, "/api/action-items", w.Viewer, ItemBody(w))).Should().Be(HttpStatusCode.Forbidden);

        var project = await ReadAsync<ProjectResponseDto>(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}", w.Lead));
        project.CanManageItems.Should().BeFalse();
        project.ItemsLockedReason.Should().Be(reason);
        var item = await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Get, $"/api/action-items/{w.ItemOtherId}", w.Lead));
        item.CanEdit.Should().Be(status == ProjectStatus.Cancelled, "a Cancelled project's open item may still be closed");
        item.CanDelete.Should().BeFalse();
    }

    [Fact]
    public async Task On_a_cancelled_project_an_open_item_is_closed_through_the_edit_drawer()
    {
        var w = await BuildWorldAsync(AppRoles.ProjectManager, isPrivate: false);
        await SetStatusAsync(w.ProjectId, ProjectStatus.Cancelled);

        var drawer = new
        {
            id = w.ItemOtherId, title = (await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Get, $"/api/action-items/{w.ItemOtherId}", w.Lead))).Title,
            description = "", assigneeIds = new[] { w.WsAdmin.UserId }, priority = "medium", status = "cancelled",
            startDate = Start, dueDate = End, progress = 0,
        };
        var response = await SendAsync(HttpMethod.Put, $"/api/action-items/{w.ItemOtherId}", w.Lead, drawer);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        (await ReadAsync<ActionItemResponseDto>(response)).Status.Should().Be(ActionStatus.Cancelled);
    }

    [Fact]
    public async Task On_an_Active_project_the_lead_changes_a_date_directly_and_an_assignee_goes_through_the_change_request()
    {
        // WO-2026-11 P-4b (AM-6) replaced the freeze this test used to show.
        var w = await BuildWorldAsync(AppRoles.ProjectManager, isPrivate: false);
        var created = await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead, ItemBody(w)));
        await SetStatusAsync(w.ProjectId, ProjectStatus.Active);
        var newDue = new DateTime(2030, 6, 21);   // Friday, inside the General milestone

        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{created.Id}", w.Lead, new { id = created.Id, dueDate = newDue }))
            .Should().Be(HttpStatusCode.OK);

        // The team member assigned to ItemTeam does not manage the project: 403 with the reason, then a request.
        var put = await SendAsync(HttpMethod.Put, $"/api/action-items/{w.ItemTeamId}", w.Team, new { id = w.ItemTeamId, dueDate = newDue });
        put.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(put)).Should().Be(ActionTracker.Application.Features.ProjectPeople.ProjectAccessDeniedException.PlannedDatesManagersOnly);

        var request = await SendAsync(HttpMethod.Post, "/api/action-items/workflow/date-change-request", w.Team,
            new { actionItemId = w.ItemTeamId, newStartDate = Start, newDueDate = newDue, reason = "More time" });
        request.StatusCode.Should().Be(HttpStatusCode.OK, await request.Content.ReadAsStringAsync());
        var requestId = (await ReadAsync<WorkflowRequestResponseDto>(request)).Id;

        (await StatusAsync(HttpMethod.Put, $"/api/action-items/workflow/requests/{requestId}/review", w.Lead, new { isApproved = true }))
            .Should().Be(HttpStatusCode.OK);
        (await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Get, $"/api/action-items/{w.ItemTeamId}", w.Lead)))
            .DueDate.Date.Should().Be(newDue);
    }

    [Fact]
    public async Task A_project_with_no_milestones_is_submitted_and_validate_submit_says_valid()
    {
        var w = await BuildWorldAsync(AppRoles.ProjectManager, isPrivate: false);
        Guid projectId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var p = NewProject(w.WorkspaceId, "Bare project", w.Lead.UserId);
            p.Sponsors.Add(new ProjectSponsor { ProjectId = p.Id, UserId = w.Sponsor.UserId });
            db.Projects.Add(p);
            await db.SaveChangesAsync();
            projectId = p.Id;
        }

        var validate = await SendAsync(HttpMethod.Get, $"/api/projects/workflow/validate-submit/{projectId}", w.Lead);
        (await validate.Content.ReadAsStringAsync()).Should().Contain("\"isValid\":true");

        var submit = await SendAsync(HttpMethod.Post, "/api/projects/workflow/submit", w.Lead, new { projectId, reason = "Start" });
        submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());
        (await ReadAsync<ProjectResponseDto>(await SendAsync(HttpMethod.Get, $"/api/projects/{projectId}", w.Lead)))
            .Status.Should().Be(ProjectStatus.Active);
    }

    [Fact]
    public async Task Rule_5_refusals_name_the_milestone_and_carry_their_reason()
    {
        var w = await BuildWorldAsync(AppRoles.ProjectManager, isPrivate: false);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Milestones.FirstAsync(m => m.Id == w.MilestoneId)).PlannedDueDate = Mid;
            await db.SaveChangesAsync();
        }
        var outside = await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead, ItemBody(w, w.MilestoneId, due: End));
        outside.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(outside)).Should().Contain("after the end of milestone").And.Contain("\"M\"");

        var foreign = await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead, ItemBody(w, w.SiblingMilestoneId));
        foreign.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(foreign)).Should().Be("The milestone is not one of this project's milestones.");
    }

    [Fact]
    public async Task The_General_milestone_is_created_without_a_Milestone_Created_email()
    {
        var w = await BuildWorldAsync(AppRoles.ProjectManager, isPrivate: false);
        var created = await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead, ItemBody(w)));
        var again = await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Post, "/api/action-items", w.Lead, ItemBody(w)));
        again.MilestoneId.Should().Be(created.MilestoneId!.Value);

        var milestones = await ReadAsync<List<MilestoneResponseDto>>(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/milestones", w.Lead));
        var general = milestones.Should().ContainSingle(m => m.IsGeneral).Subject;
        general.Id.Should().Be(created.MilestoneId.Value);
        general.CanDelete.Should().BeFalse("it holds items");

        // The item e-mail is the sync point: both are sent in the background after the response.
        await Factory.Emails.WaitForAsync(e => e.TemplateKey == "ActionItem.Created" && e.RelatedEntityId == again.Id);
        Factory.Emails.Sent.Should().NotContain(e => e.TemplateKey == "Milestone.Created" && e.RelatedEntityId == general.Id);
    }

    [Fact]
    public async Task The_date_conflicts_report_is_read_only_and_hidden_from_outsiders()
    {
        var w = await BuildWorldAsync();   // private workspace: the project's people only
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Milestones.FirstAsync(m => m.Id == w.MilestoneId)).PlannedDueDate = Mid;   // its items now end after it
            await db.SaveChangesAsync();
        }

        var report = await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/date-conflicts", w.Viewer);
        report.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await ReadAsync<ProjectDateConflictsDto>(report);
        dto.ItemsOutsideMilestone.Select(i => i.ActionItemId).Should().BeEquivalentTo(new[] { w.ItemTeamId, w.ItemOtherId });
        dto.ItemsOutsideMilestone.Should().OnlyContain(i => i.EndAfterMilestone);

        (await StatusAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/date-conflicts", w.Outsider)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, $"/api/projects/{Guid.NewGuid()}/date-conflicts", w.Lead)).Should().Be(HttpStatusCode.NotFound);

        // The policy (Section 6.6, criterion 3): a signed-in user without Projects.View — the
        // legacy Viewer role holds only Risks.View and Notifications.View by default — gets 403.
        var noProjectsView = await SignInAsync("p4-no-projects-view", "Viewer");
        (await StatusAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/date-conflicts", noProjectsView))
            .Should().Be(HttpStatusCode.Forbidden);

        using var check = Factory.Services.CreateScope();
        var cdb = check.ServiceProvider.GetRequiredService<AppDbContext>();
        (await cdb.ActionItems.AsNoTracking().FirstAsync(a => a.Id == w.ItemOtherId)).DueDate.Should().Be(End, "nothing is changed");
        (await cdb.Milestones.AsNoTracking().CountAsync(m => m.ProjectId == w.ProjectId)).Should().Be(1, "no milestone is created");
    }
}
