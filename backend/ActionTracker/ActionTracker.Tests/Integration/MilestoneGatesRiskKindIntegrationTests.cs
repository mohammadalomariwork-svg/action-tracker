using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Milestones;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectRisks;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 F-1 over HTTP, in a private workspace with project-role people (P-2 world):
/// the flags and the kind as the API writes them, the 403 with the reason for a viewer and a
/// team member, 400 for the General milestone and for a kind that names none, and nothing of
/// the project for someone outside it.
/// </summary>
public class MilestoneGatesRiskKindIntegrationTests
    : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public MilestoneGatesRiskKindIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static object FlagPut(string name, bool? isGate, bool? isKey) => new
    {
        name, sequenceOrder = 1, phase = "initiation", plannedStartDate = Start, plannedDueDate = End, status = "notStarted",
        isGate, isKeyMilestone = isKey,
    };

    private async Task<JsonNode> JsonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(text);
        return JsonNode.Parse(text)!["data"]!;
    }

    private async Task<(bool Gate, bool Key)> StoredAsync(Guid milestoneId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var m = await db.Milestones.IgnoreQueryFilters().AsNoTracking().FirstAsync(x => x.Id == milestoneId);
        return (m.IsGate, m.IsKeyMilestone);
    }

    [Fact]
    public async Task A_viewer_or_team_member_gets_403_with_the_reason_and_nothing_changes()
    {
        var w = await BuildWorldAsync();
        foreach (var who in new[] { w.Viewer, w.Team, w.Sponsor })
        {
            var put = await SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/milestones/{w.MilestoneId}", who, FlagPut("M", true, true));
            put.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await MessageAsync(put)).Should().BeOneOf(ProjectAccessDeniedException.ManagersOnly, ProjectAccessDeniedException.ReadOnly);
        }
        (await StoredAsync(w.MilestoneId)).Should().Be((false, false));

        // Someone outside the private workspace learns nothing (404, as before F-1).
        (await StatusAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/milestones/{w.MilestoneId}", w.Outsider, FlagPut("M", true, true)))
            .Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_manager_sets_the_flags_and_every_milestone_response_carries_them()
    {
        var w = await BuildWorldAsync();
        var saved = await JsonAsync(await SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/milestones/{w.MilestoneId}", w.AdditionalPm, FlagPut("M", true, null)));
        saved["isGate"]!.GetValue<bool>().Should().BeTrue();
        saved["isKeyMilestone"]!.GetValue<bool>().Should().BeFalse("left out = kept (false), and always written");

        var list = (await JsonAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/milestones", w.Viewer))).AsArray();
        var row = list.Single(m => m!["id"]!.GetValue<Guid>() == w.MilestoneId)!;
        (row["isGate"]!.GetValue<bool>(), row["isKeyMilestone"]!.GetValue<bool>()).Should().Be((true, false));

        var created = await JsonAsync(await SendAsync(HttpMethod.Post, $"/api/projects/{w.ProjectId}/milestones", w.Lead, new
        {
            name = "Go-live", sequenceOrder = 2, plannedStartDate = Start, plannedDueDate = End, isKeyMilestone = true,
        }));
        (created["isGate"]!.GetValue<bool>(), created["isKeyMilestone"]!.GetValue<bool>()).Should().Be((false, true));
    }

    [Fact]
    public async Task The_General_milestone_answers_400_with_the_reason()
    {
        var w = await BuildWorldAsync();
        Guid general;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var g = NewMilestone(w.ProjectId, "General");
            g.IsGeneral = true;
            db.Milestones.Add(g);
            await db.SaveChangesAsync();
            general = g.Id;
        }

        var put = await SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/milestones/{general}", w.Lead, FlagPut("General", null, true));
        put.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(put)).Should().Be(MilestoneFlagRules.GeneralCannotBeFlagged);
        (await StoredAsync(general)).Should().Be((false, false));
    }

    [Fact]
    public async Task Risks_carry_their_kind_filter_by_it_and_count_it()
    {
        var w = await BuildWorldAsync();
        var created = await JsonAsync(await SendAsync(HttpMethod.Post, $"/api/projects/{w.ProjectId}/risks", w.Lead, new
        {
            projectId = w.ProjectId, title = "Supplier missed delivery", description = "It happened", category = "External", probabilityScore = 5, impactScore = 4, kind = "Issue",
        }));
        created["kind"]!.GetValue<string>().Should().Be("Issue");

        var existing = await JsonAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/risks/{w.RiskId}", w.Viewer));
        existing["kind"]!.GetValue<string>().Should().Be("Risk", "a row from before F-1 is a Risk");

        var issues = await JsonAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/risks?kind=Issue", w.Viewer));
        issues["items"]!.AsArray().Select(i => (i!["title"]!.GetValue<string>(), i["kind"]!.GetValue<string>()))
            .Should().Equal(("Supplier missed delivery", "Issue"));

        var stats = await JsonAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/risks/stats", w.Viewer));
        (stats["riskCount"]!.GetValue<int>(), stats["issueCount"]!.GetValue<int>(), stats["totalRisks"]!.GetValue<int>()).Should().Be((1, 1, 2));

        var badFilter = await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/risks?kind=Problem", w.Viewer);
        badFilter.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(badFilter)).Should().Be(ProjectRiskKinds.Message);

        (await StatusAsync(HttpMethod.Post, $"/api/projects/{w.ProjectId}/risks", w.Lead, new
        {
            projectId = w.ProjectId, title = "X", description = "X", category = "External", probabilityScore = 1, impactScore = 1, kind = "1",
        })).Should().Be(HttpStatusCode.BadRequest);

        // A team member cannot change the kind; the outsider sees no row and no count.
        (await StatusAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}/risks/{w.RiskId}", w.Team, new
        {
            title = "R", description = "R", category = "General", probabilityScore = 2, impactScore = 2, status = "Open", kind = "Issue",
        })).Should().Be(HttpStatusCode.Forbidden);
        var outsiderList = await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/risks?kind=Issue", w.Outsider);
        if (outsiderList.IsSuccessStatusCode)
            (await JsonAsync(outsiderList))["totalCount"]!.GetValue<int>().Should().Be(0);
        var outsiderStats = await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}/risks/stats", w.Outsider);
        if (outsiderStats.IsSuccessStatusCode)
            (await JsonAsync(outsiderStats))["issueCount"]!.GetValue<int>().Should().Be(0);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.ProjectRisks.IgnoreQueryFilters().AsNoTracking().FirstAsync(r => r.Id == w.RiskId)).Kind.Should().Be(RiskKind.Risk);
    }
}
