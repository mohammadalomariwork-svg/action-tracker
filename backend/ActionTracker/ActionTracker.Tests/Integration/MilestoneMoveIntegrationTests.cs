using System.Net;
using System.Text.Json;
using ActionTracker.API.Controllers;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 P-3 (item 7) through the real pipeline: <c>PUT /api/projects/{id}/milestones/{mid}</c> with
/// <c>moveActionItems: true</c> moves the milestone's items and sub-items by the same working days in one
/// save; on a baselined project each moved item is listed under schedule changes as <c>followsMilestone</c>;
/// the option needs <c>ActionItems.Edit</c> (403 with the reason) while the PUT itself still has no policy;
/// Swagger lists the new field.
/// </summary>
public class MilestoneMoveIntegrationTests
    : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public MilestoneMoveIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly DateTime ProjectEnd = new(2030, 7, 19), MovedStart = new(2030, 6, 10), MovedDue = new(2030, 7, 5);

    /// <summary>The world's project ends on 28 June like its milestone; give the milestone room to move.</summary>
    private async Task WidenProjectAsync(World w, string? leadPm = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var p = await db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == w.ProjectId);
        p.PlannedEndDate = ProjectEnd;
        if (leadPm != null) p.ProjectManagerUserId = leadPm;
        await db.SaveChangesAsync();
    }

    private static object MovePut(string name, DateTime start, DateTime due, bool move, string? reason = null) => new
    {
        name, sequenceOrder = 1, phase = "planning", plannedStartDate = start, plannedDueDate = due, status = "notStarted",
        scheduleChangeReason = reason, moveActionItems = move,
    };

    private async Task<(DateTime? Start, DateTime Due)> ItemDatesAsync(Guid id)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var i = await db.ActionItems.IgnoreQueryFilters().AsNoTracking().FirstAsync(a => a.Id == id);
        return (i.StartDate, i.DueDate);
    }

    private async Task<DateTime> SubEndAsync(Guid id)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.ActionItemSubItems.IgnoreQueryFilters().AsNoTracking().FirstAsync(s => s.Id == id)).EndDate;
    }

    [Fact]
    public async Task The_lead_moves_a_milestone_with_its_items_and_each_item_is_listed_as_following_it()
    {
        var w = await BuildWorldAsync(AppRoles.ProjectManager, isPrivate: false);
        await WidenProjectAsync(w);
        var submit = await SendAsync(HttpMethod.Post, "/api/projects/workflow/submit", w.Lead, new { projectId = w.ProjectId, reason = "Start" });
        submit.StatusCode.Should().Be(HttpStatusCode.OK, await submit.Content.ReadAsStringAsync());   // operational: Active, with its baseline

        // A change that is not the same number of working days at both ends: 400 with the reason.
        var resize = await SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/milestones/{w.MilestoneId}", w.Lead,
            MovePut("M", MovedStart, new DateTime(2030, 7, 4), move: true));
        resize.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(resize)).Should().Be(ActionTracker.Application.Features.Milestones.Services.MilestoneService.MoveNotAShift);

        // +5 working days: 3 Jun – 28 Jun → 10 Jun – 5 Jul; the items and their sub-items follow.
        var put = await SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/milestones/{w.MilestoneId}", w.Lead,
            MovePut("M", MovedStart, MovedDue, move: true, reason: "Supplier late"));
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        (await ItemDatesAsync(w.ItemTeamId)).Should().Be(((DateTime?)MovedStart, MovedDue));
        (await ItemDatesAsync(w.ItemOtherId)).Should().Be(((DateTime?)MovedStart, MovedDue));
        (await SubEndAsync(w.SubTeamId)).Should().Be(MovedDue);
        (await ItemDatesAsync(w.SiblingItemId)).Should().Be(((DateTime?)Start, End), "another project's item stays");

        // The schedule changes as the browser receives them: the items with the cause "followsMilestone".
        var list = await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/schedule-changes", w.Viewer);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await list.Content.ReadAsStringAsync());
        var changes = json.RootElement.GetProperty("data").GetProperty("changes").EnumerateArray()
            .Select(c => (Type: c.GetProperty("recordType").GetString(), Cause: c.GetProperty("cause").GetString(), Reason: c.GetProperty("reason").GetString()))
            .ToList();
        changes.Should().HaveCount(3);
        changes.Count(c => c.Type == "actionItem" && c.Cause == "followsMilestone" && c.Reason == "Supplier late").Should().Be(2);
        changes.Should().ContainSingle(c => c.Type == "milestone" && c.Cause == "direct");
    }

    [Fact]
    public async Task Moving_the_items_needs_the_permission_to_edit_action_items_while_the_plain_put_needs_none()
    {
        var w = await BuildWorldAsync(AppRoles.ProjectManager, isPrivate: false);
        var legacyLead = await SignInAsync("p3.viewer-role-lead." + Guid.NewGuid().ToString("N")[..6], "Viewer");   // no ActionItems.Edit
        await WidenProjectAsync(w, legacyLead.UserId);

        var move = await SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/milestones/{w.MilestoneId}", legacyLead,
            MovePut("M", MovedStart, MovedDue, move: true));
        move.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(move)).Should().Be(MilestonesController.MoveItemsNeedsEdit);
        (await ItemDatesAsync(w.ItemTeamId)).Should().Be(((DateTime?)Start, End), "nothing moved");

        // The same lead may still edit the milestone without moving its items (the PUT has no policy — P-2, D11).
        var rename = await SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/milestones/{w.MilestoneId}", legacyLead,
            MovePut("M renamed", Start, End, move: false));
        rename.StatusCode.Should().Be(HttpStatusCode.OK, await rename.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Swagger_lists_the_move_option_on_the_milestone_update()
    {
        var response = await Factory.CreateClient().GetAsync("/swagger/v1/swagger.json");
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        // The schema of the milestone PUT body (schema ids may carry the namespace).
        var schema = document.RootElement.GetProperty("components").GetProperty("schemas").EnumerateObject()
            .Single(s => s.Name == "MilestoneUpdateDto" || s.Name.EndsWith(".MilestoneUpdateDto"));
        schema.Value.GetProperty("properties").TryGetProperty("moveActionItems", out _).Should().BeTrue();
    }
}
