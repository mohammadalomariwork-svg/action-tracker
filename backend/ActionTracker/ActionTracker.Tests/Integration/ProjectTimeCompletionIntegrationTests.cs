using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-15 PC-1 — the same project shows the same Completion on every screen: one end-to-end test over the response
/// fields each screen reads — the project page and its header (<c>GET /api/projects/{id}</c>), the project lists and the
/// workspace page (<c>GET /api/projects?workspaceId=</c>), My Projects (<c>?mine=true</c>) and the dashboards' project
/// widgets and their drill-downs (the rows of <c>projects.attention</c>, <c>projects.stats</c> and <c>strategy.projects</c>).
/// Each value equals <see cref="ProjectRules.TimeCompletion"/> over the project's own workspace calendar. A project in a
/// private workspace the viewer cannot see appears nowhere.
/// </summary>
public class ProjectTimeCompletionIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public ProjectTimeCompletionIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly string[] ProjectWidgets = ["projects.attention", "projects.stats", "strategy.projects"];

    private async Task<JsonNode> DataAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url}: {body}");
        return JsonNode.Parse(body)!["data"]!;
    }

    /// <summary>Every object of the answer with an id and a Completion: project id → its Completion.</summary>
    private static void Collect(JsonNode? node, string screen, List<(string Screen, Guid Id, decimal Completion)> into)
    {
        switch (node)
        {
            case JsonObject o:
                if (o["id"] is JsonValue id && o["timeCompletion"] is JsonValue tc)
                    into.Add((screen, id.GetValue<Guid>(), tc.GetValue<decimal>()));
                foreach (var (_, child) in o) Collect(child, screen, into);
                break;
            case JsonArray a:
                foreach (var child in a) Collect(child, screen, into);
                break;
        }
    }

    /// <summary>What the rule gives for <paramref name="projectId"/> today, with the calendar of its workspace.</summary>
    private async Task<decimal> ExpectedAsync(Guid projectId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var calendars = scope.ServiceProvider.GetRequiredService<IWorkCalendarService>();
        var p = await db.Projects.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == projectId);
        var calendar = await calendars.GetForWorkspaceAsync(p.WorkspaceId);
        return ProjectRules.TimeCompletion(p.Status, calendar.IsWorkingDay, DateTime.UtcNow, p.PlannedStartDate, p.PlannedEndDate);
    }

    private async Task<List<(string Screen, Guid Id, decimal Completion)>> ScreensAsync(Session viewer, Guid[] projectIds, Guid[] workspaceIds)
    {
        var seen = new List<(string, Guid, decimal)>();
        foreach (var id in projectIds)
            Collect(await DataAsync($"/api/projects/{id}", viewer), "project page", seen);
        foreach (var ws in workspaceIds)
            Collect(await DataAsync($"/api/projects?workspaceId={ws}&pageSize=100", viewer), "project list", seen);
        Collect(await DataAsync("/api/projects?mine=true&pageSize=100", viewer), "My Projects", seen);

        var (dashboard, _) = await DashboardForAsync(viewer.UserId, ProjectWidgets);
        Collect(await DataAsync($"/api/dashboards/{dashboard}/data", viewer), "dashboards", seen);
        return seen;
    }

    [Fact]
    public async Task Every_screen_shows_the_same_Completion_for_the_same_project()
    {
        var w = await BuildWorldAsync();
        var expected = new Dictionary<Guid, decimal>();
        foreach (var id in new[] { w.ProjA, w.ProjA2, w.ProjB, w.ProjP }) expected[id] = await ExpectedAsync(id);

        // The world's projects as the rule reads them: A1 Active mid-window, A2 Completed, B1 Active past its end.
        expected[w.ProjA].Should().BeInRange(1m, 99m);
        expected[w.ProjA2].Should().Be(100m);
        expected[w.ProjB].Should().Be(100m);

        var cases = new (Session Viewer, Guid[] Projects, Guid[] Workspaces)[]
        {
            (w.Admin, [w.ProjA, w.ProjA2, w.ProjB], [w.A, w.B]),
            (w.WsAdmin, [w.ProjA, w.ProjA2], [w.A]),
            (w.LeadPm, [w.ProjB], [w.B]),
            (w.ProjectOnly, [w.ProjP], []),
        };
        foreach (var (viewer, projects, workspaces) in cases)
        {
            var seen = await ScreensAsync(viewer, projects, workspaces);
            foreach (var project in projects)
            {
                var shown = seen.Where(s => s.Id == project).ToList();
                shown.Select(s => s.Screen).Should().Contain(["project page", "dashboards"], $"{viewer.UserId} sees {project}");
                shown.Should().OnlyContain(s => s.Completion == expected[project], $"{viewer.UserId}: every screen shows {expected[project]} for {project}");
            }
        }

        // My Projects lists the lead PM's and the project-only viewer's project with the same figure.
        (await ScreensAsync(w.LeadPm, [], [])).Where(s => s.Screen == "My Projects").Select(s => (s.Id, s.Completion))
            .Should().Contain((w.ProjB, expected[w.ProjB]));
        (await ScreensAsync(w.ProjectOnly, [], [])).Where(s => s.Screen == "My Projects").Select(s => (s.Id, s.Completion))
            .Should().Contain((w.ProjP, expected[w.ProjP]));
    }

    [Fact]
    public async Task A_private_workspaces_project_appears_on_no_screen_for_a_viewer_who_cannot_see_it()
    {
        var w = await BuildWorldAsync();

        var seen = await ScreensAsync(w.Admin, [w.ProjA], [w.A, w.B]);
        seen.Should().NotContain(s => s.Id == w.ProjP);
        (await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjP}", w.Admin)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        var list = await SendAsync(HttpMethod.Get, $"/api/projects?workspaceId={w.P}&pageSize=100", w.Admin);
        (await list.Content.ReadAsStringAsync()).Should().NotContain(w.ProjP.ToString());
    }
}
