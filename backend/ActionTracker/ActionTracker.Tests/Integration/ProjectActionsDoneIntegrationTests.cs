using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-15 PC-1 step 2 (owner, 2026-12-09): the project page's "Actions done" (<c>GET /api/projects/{id}/stats</c>,
/// <c>progress</c>) is the figure the dashboards show for the same project (<c>ProjectRules.Progress</c> — the
/// <c>progress</c> of the project rows), also where the share of items Done differs: a Completed project with an item
/// still open, and a project with no action items (the mean of its live, not Cancelled milestones). The old
/// <c>completionRate</c> keeps its name and value.
/// </summary>
public class ProjectActionsDoneIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public ProjectActionsDoneIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private async Task<JsonNode> DataAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url}: {body}");
        return JsonNode.Parse(body)!["data"]!;
    }

    /// <summary>Two projects of workspace A whose share of items Done is not their Actions done.</summary>
    private async Task<(Guid CompletedWithOpenItem, Guid NoItems)> AddEdgeProjectsAsync(World w)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = DateTime.UtcNow.Date;
        Project P(string name, ProjectStatus status) => new()
        {
            Id = Guid.NewGuid(), ProjectCode = $"PRJ-PC1-{w.Suffix}-{name}", Name = $"{name} {w.Suffix}", WorkspaceId = w.A,
            ProjectType = ProjectType.Operational, Status = status, Priority = ActionPriority.Medium,
            ProjectManagerUserId = w.WsAdmin.UserId, PlannedStartDate = today.AddDays(-40), PlannedEndDate = today.AddDays(-2),
            CreatedAt = DateTime.UtcNow,
        };
        var completed = P("closed", ProjectStatus.Completed);
        var noItems = P("plan", ProjectStatus.Active);
        noItems.PlannedEndDate = today.AddDays(60);
        db.Projects.AddRange(completed, noItems);

        var n = 0;
        void Item(Project p, ActionStatus status) => db.ActionItems.Add(new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = $"ACT-PC1-{w.Suffix}-{++n}", Title = $"PC1 item {n} {w.Suffix}", Description = "",
            WorkspaceId = w.A, ProjectId = p.Id, Status = status, Priority = ActionPriority.Medium,
            DueDate = today.AddDays(-5), CreatedAt = DateTime.UtcNow,
        });
        Item(completed, ActionStatus.Done);
        Item(completed, ActionStatus.ToDo);   // still open on a Completed project

        Milestone M(Project p, string code, MilestoneStatus status, decimal completion) => new()
        {
            Id = Guid.NewGuid(), MilestoneCode = $"MS-PC1-{w.Suffix}-{code}", Name = $"{code} {w.Suffix}", ProjectId = p.Id,
            Status = status, CompletionPercentage = completion, PlannedStartDate = today.AddDays(-10), PlannedDueDate = today.AddDays(20),
        };
        db.Milestones.AddRange(
            M(noItems, "m1", MilestoneStatus.InProgress, 40m),
            M(noItems, "m2", MilestoneStatus.InProgress, 20m),
            M(noItems, "m3", MilestoneStatus.Cancelled, 100m));   // a Cancelled milestone does not count
        await db.SaveChangesAsync();
        return (completed.Id, noItems.Id);
    }

    [Fact]
    public async Task The_project_page_shows_the_dashboards_Actions_done_and_keeps_the_share_of_items_Done()
    {
        var w = await BuildWorldAsync();
        var (completed, noItems) = await AddEdgeProjectsAsync(w);
        var (dashboard, _) = await DashboardForAsync(w.Admin.UserId, ["projects.stats"]);

        var rows = (await DataAsync($"/api/dashboards/{dashboard}/data", w.Admin))["widgets"]!.AsArray()
            .Single()!["data"]!["projects"]!.AsArray()
            .ToDictionary(r => r!["id"]!.GetValue<Guid>(), r => r!["progress"]!.GetValue<decimal>());

        foreach (var id in new[] { w.ProjA, w.ProjA2, w.ProjB, completed, noItems })
        {
            var stats = await DataAsync($"/api/projects/{id}/stats", w.Admin);
            stats["progress"]!.GetValue<decimal>().Should().Be(rows[id], $"the project page and the dashboards agree for {id}");
        }

        var closed = await DataAsync($"/api/projects/{completed}/stats", w.Admin);
        closed["progress"]!.GetValue<decimal>().Should().Be(100m, "a Completed project is 100 on the dashboards");
        closed["completionRate"]!.GetValue<decimal>().Should().Be(50m, "the share of items Done keeps its value");

        var plan = await DataAsync($"/api/projects/{noItems}/stats", w.Admin);
        plan["progress"]!.GetValue<decimal>().Should().Be(30m, "no action items: the mean of the live milestones (40, 20)");
        plan["completionRate"]!.GetValue<decimal>().Should().Be(0m);
    }

    [Fact]
    public async Task A_project_the_caller_cannot_see_reads_zero_as_before()
    {
        var w = await BuildWorldAsync();
        var stats = await DataAsync($"/api/projects/{w.ProjP}/stats", w.Admin);   // private workspace P, the Admin not in it
        stats["progress"]!.GetValue<decimal>().Should().Be(0m);
        stats["actionItemCount"]!.GetValue<int>().Should().Be(0);
        stats["milestoneCount"]!.GetValue<int>().Should().Be(0);
    }
}
