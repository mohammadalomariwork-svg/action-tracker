using System.Net;
using System.Text.Json;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Features.Workflow.DTOs;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 P-4b (AM-6) through the real pipeline: an operational submit takes the baseline;
/// on the Active project the lead PM changes planned dates directly (a later project end needs a
/// reason — D3), each change is listed by <c>GET /api/projects/{id}/schedule-changes</c> and the new
/// end is e-mailed to the sponsors and the additional PM, not to the lead (D4); a team member who
/// does not manage the project gets 403 with the reason and raises a request; the response flags
/// say the same; the endpoint answers 404 for a hidden project and 403 without <c>Projects.View</c>;
/// the re-baselining route is gone (D6).
/// </summary>
public class ScheduleBaselineIntegrationTests
    : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public ScheduleBaselineIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly DateTime Wed19 = new(2030, 6, 19), LaterEnd = new(2030, 7, 5);

    private object ActiveProjectPut(World w, DateTime end, string? reason) => new
    {
        name = "P-4b project", projectType = "operational", status = "active", priority = "medium",
        projectManagerUserId = w.Lead.UserId, sponsorUserIds = new[] { w.Sponsor.UserId },
        plannedStartDate = Start, plannedEndDate = end, scheduleChangeReason = reason,
    };

    private async Task<string> EmailOfAsync(Session s)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.Users.AsNoTracking().FirstAsync(u => u.Id == s.UserId)).Email!;
    }

    private async Task SubmitAsync(World w)
    {
        var submit = await SendAsync(HttpMethod.Post, "/api/projects/workflow/submit", w.Lead, new { projectId = w.ProjectId, reason = "Start" });
        submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task After_the_baseline_the_lead_changes_dates_each_change_is_listed_and_notified_and_a_team_member_raises_a_request()
    {
        var w = await BuildWorldAsync(AppRoles.ProjectManager, isPrivate: false);
        await SubmitAsync(w);   // operational: Active at once, with its baseline

        var asLead = await ReadAsync<ProjectResponseDto>(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}", w.Lead));
        (asLead.Status, asLead.HasBaseline, asLead.BaselinePlannedEndDate!.Value.Date, asLead.PlannedDatesFrozen)
            .Should().Be((ProjectStatus.Active, true, End, false));
        (await ReadAsync<ProjectResponseDto>(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}", w.Viewer)))
            .PlannedDatesFrozen.Should().BeTrue("a viewer cannot change them");

        // D3: a later end needs a reason (400 with it in `message`); with one it saves.
        var noReason = await SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}", w.Lead, ActiveProjectPut(w, LaterEnd, null));
        noReason.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(noReason)).Should().Be(ScheduleChangeLog.ReasonRequiredForLaterEnd);
        var saved = await SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}", w.Lead, ActiveProjectPut(w, LaterEnd, "Supplier <late>"));
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var after = await ReadAsync<ProjectResponseDto>(saved);
        (after.PlannedEndDate.Date, after.BaselinePlannedEndDate!.Value.Date, after.PlannedEndBaselineVarianceDays).Should().Be((LaterEnd, End, 7));

        // D4: sponsors and additional PMs, never the person who changed it.
        var mails = await Factory.Emails.WaitForAsync(e => e.TemplateKey == "Project.PlannedEndChanged" && e.RelatedEntityId == w.ProjectId, count: 2);
        mails.SelectMany(m => m.Recipients).Should().BeEquivalentTo(new[] { await EmailOfAsync(w.Sponsor), await EmailOfAsync(w.AdditionalPm) });
        mails[0].Placeholders["Reason"].Should().Be("Supplier &lt;late&gt;");

        // The team member assigned to an item does not manage the project: 403 with the reason, then a request.
        var teamItem = await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Get, $"/api/action-items/{w.ItemTeamId}", w.Team));
        (teamItem.PlannedDatesFrozen, teamItem.CanRequestDateChange, teamItem.BaselineDueDate!.Value.Date).Should().Be((true, true, End));
        var put = await SendAsync(HttpMethod.Put, $"/api/action-items/{w.ItemTeamId}", w.Team, new { id = w.ItemTeamId, dueDate = Wed19 });
        put.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(put)).Should().Be(ProjectAccessDeniedException.PlannedDatesManagersOnly);
        var request = await SendAsync(HttpMethod.Post, "/api/action-items/workflow/date-change-request", w.Team,
            new { actionItemId = w.ItemTeamId, newStartDate = Start, newDueDate = Wed19, reason = "Waiting for parts" });
        request.StatusCode.Should().Be(HttpStatusCode.OK, await request.Content.ReadAsStringAsync());

        // The lead changes an item directly; the flag says so.
        (await ReadAsync<ActionItemResponseDto>(await SendAsync(HttpMethod.Get, $"/api/action-items/{w.ItemOtherId}", w.Lead)))
            .PlannedDatesFrozen.Should().BeFalse();
        var leadPut = await SendAsync(HttpMethod.Put, $"/api/action-items/{w.ItemOtherId}", w.Lead,
            new { id = w.ItemOtherId, dueDate = Wed19, scheduleChangeReason = "Earlier hand-over" });
        leadPut.StatusCode.Should().Be(HttpStatusCode.OK, await leadPut.Content.ReadAsStringAsync());
        (await ReadAsync<ActionItemResponseDto>(leadPut)).PlannedEndBaselineVarianceDays.Should().Be(-9);

        // Everyone who sees the project reads the list, newest first.
        var list = await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/schedule-changes", w.Viewer);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var changes = (await ReadAsync<ProjectScheduleChangesDto>(list)).Changes;
        changes.Select(c => (c.RecordType, c.Reason)).Should().Equal(
            (ScheduleChangeRecordType.ActionItem, "Earlier hand-over"),
            (ScheduleChangeRecordType.Project, "Supplier <late>"));
        changes.Should().OnlyContain(c => c.ChangedByUserId == w.Lead.UserId && c.Cause == ScheduleChangeCause.Direct);

        // 404 for an unknown project, 403 without Projects.View (the legacy Viewer role lacks it).
        (await StatusAsync(HttpMethod.Get, $"/api/projects/{Guid.NewGuid()}/schedule-changes", w.Lead)).Should().Be(HttpStatusCode.NotFound);
        var noProjectsView = await SignInAsync("p4b-no-projects-view", "Viewer");
        (await StatusAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/schedule-changes", noProjectsView)).Should().Be(HttpStatusCode.Forbidden);

        // D6: the re-baselining route is gone.
        var baseline = await SendAsync(HttpMethod.Post, $"/api/projects/{w.ProjectId}/milestones/baseline", w.Lead);
        ((int)baseline.StatusCode).Should().BeOneOf(404, 405);
    }

    [Fact]
    public async Task The_schedule_changes_of_a_private_project_are_hidden_from_outsiders()
    {
        var w = await BuildWorldAsync();   // private workspace: the project's people only
        await SubmitAsync(w);
        var put = await SendAsync(HttpMethod.Put, $"/api/action-items/{w.ItemOtherId}", w.Lead, new { id = w.ItemOtherId, dueDate = Wed19 });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());

        var asViewer = await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/schedule-changes", w.Viewer);
        asViewer.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync<ProjectScheduleChangesDto>(asViewer)).Changes.Should().ContainSingle();
        (await StatusAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/schedule-changes", w.Outsider)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, $"/api/projects/{w.SiblingId}/schedule-changes", w.Viewer)).Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Swagger_lists_the_schedule_changes_route_and_no_longer_the_baseline_route()
    {
        var response = await Factory.CreateClient().GetAsync("/swagger/v1/swagger.json");
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var paths = document.RootElement.GetProperty("paths");

        paths.GetProperty("/api/projects/{id}/schedule-changes").EnumerateObject().Select(p => p.Name)
            .Should().Equal("get");
        paths.TryGetProperty("/api/projects/{projectId}/milestones/baseline", out _).Should().BeFalse();
    }
}
