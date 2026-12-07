using System.Text.Json.Nodes;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 F-1 acceptance: the existing dashboards' numbers are unchanged. On the D-2 world,
/// every system dashboard and a dashboard holding every catalogue widget answer byte for byte the
/// same before and after every milestone becomes a gate and a key milestone and every risk an
/// Issue — the 38 existing widgets do not read the new columns (Section 7: they must not change).
/// </summary>
public class MilestoneGatesRiskKindDashboardsTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public MilestoneGatesRiskKindDashboardsTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private async Task<string> RawAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue($"{url}: {text}");
        return text;
    }

    [Fact]
    public async Task Every_dashboard_answers_the_same_before_and_after_flags_and_kinds_are_set()
    {
        var w = await BuildWorldAsync();
        var people = new[] { w.Admin, w.WsAdmin, w.Member, w.LeadPm, w.ProjectOnly };

        // url → answer, per person: their system dashboards (assigned to everyone) and one with every widget.
        var urls = new List<(Session Who, string Url)>();
        foreach (var who in people)
        {
            var mine = JsonNode.Parse(await RawAsync("/api/dashboards/mine", who))!["data"]!.AsArray();
            foreach (var d in mine.Where(d => d!["isSystem"]?.GetValue<bool>() == true))
                urls.Add((who, $"/api/dashboards/{d!["id"]!.GetValue<Guid>()}/data"));
            var (all, _) = await DashboardForAsync(who.UserId, ProviderKeys);
            urls.Add((who, $"/api/dashboards/{all}/data"));
        }
        urls.Should().HaveCountGreaterThan(people.Length, "system dashboards were found too");

        var before = new List<string>();
        foreach (var (who, url) in urls) before.Add(await RawAsync(url, who));

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var milestones = await db.Milestones.IgnoreQueryFilters().ToListAsync();
            var risks = await db.ProjectRisks.IgnoreQueryFilters().ToListAsync();
            milestones.Should().NotBeEmpty();
            risks.Should().NotBeEmpty();
            foreach (var m in milestones) (m.IsGate, m.IsKeyMilestone) = (true, true);
            foreach (var r in risks) r.Kind = RiskKind.Issue;
            await db.SaveChangesAsync();
        }

        for (var i = 0; i < urls.Count; i++)
            (await RawAsync(urls[i].Url, urls[i].Who)).Should().Be(before[i], urls[i].Url);
    }
}
