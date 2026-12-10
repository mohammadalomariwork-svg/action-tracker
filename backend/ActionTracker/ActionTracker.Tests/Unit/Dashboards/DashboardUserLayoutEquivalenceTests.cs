using System.Text.Json;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Domain.Constants;
using ActionTracker.Infrastructure.Data.Seeders;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-15 DB-3 — with no saved order every dashboard answers byte for byte as before: for every role combination
/// held by production's active users (WO-2026-12 W-6's snapshot of 2026-12-10), alone, with the VP role (the five
/// executive dashboards) and with ManagementDashboard.View on top (Staff performance) — so all ten system dashboards —
/// "my dashboards", each dashboard and the widgets whose data is loaded are in the stored order (sort order, then id:
/// D-1's rule, read here from the rows), carry no <c>ownOrder</c>, and stay exactly the same while other people save
/// orders of their own and after this person saves one and resets it.
/// </summary>
public class DashboardUserLayoutEquivalenceTests : DashboardTestBase
{
    private const string StaffViewer = "Staff viewer (test)";

    private static readonly string[] TenSystemKeys =
    [
        "overview", "actions", "projects", "strategy", "staff",
        "exec-overview", "exec-department", "exec-project", "exec-actions", "exec-roadmap",
    ];

    public DashboardUserLayoutEquivalenceTests()
    {
        foreach (var (role, areas) in SystemDashboardEquivalenceTests.ProductionGrants)
        {
            Role(role);
            foreach (var area in areas) Grant(role, area);
        }
        Role(StaffViewer);
        Grant(StaffViewer, "Dashboard");
        Grant(StaffViewer, "ManagementDashboard");
        SystemDashboardSeeder.SeedAsync(Db, NullLogger.Instance).GetAwaiter().GetResult();
        Db.ChangeTracker.Clear();
    }

    /// <summary>What the routes answer this person: <c>/mine</c>, each <c>/{id}</c> and the order of each <c>/{id}/data</c>.</summary>
    private async Task<(string Mine, Dictionary<Guid, string> Each, Dictionary<Guid, Guid[]> Data)> AnswersAsync(string user)
    {
        var mine = await As(user, () => Viewer().GetMineAsync());
        var each = new Dictionary<Guid, string>();
        var data = new Dictionary<Guid, Guid[]>();
        foreach (var d in mine)
        {
            each[d.Id] = JsonSerializer.Serialize(await As(user, () => Viewer().GetAsync(d.Id)), DashboardUserLayoutTests.ApiJson);
            data[d.Id] = (await As(user, () => Viewer().GetShownWidgetsAsync(d.Id, null))).Select(w => w.Id).ToArray();
        }
        return (JsonSerializer.Serialize(mine, DashboardUserLayoutTests.ApiJson), each, data);
    }

    private static void ShouldBeSame(
        (string Mine, Dictionary<Guid, string> Each, Dictionary<Guid, Guid[]> Data) now,
        (string Mine, Dictionary<Guid, string> Each, Dictionary<Guid, Guid[]> Data) before, string because)
    {
        now.Mine.Should().Be(before.Mine, because);
        now.Each.Keys.Should().BeEquivalentTo(before.Each.Keys, because);
        foreach (var (id, json) in before.Each) now.Each[id].Should().Be(json, because);
        foreach (var (id, order) in before.Data) now.Data[id].Should().Equal(order, because);
    }

    private static IEnumerable<(string Label, string[] Roles)> Variants(string[] roles) =>
    [
        ("as held", roles),
        ("+ VP", [.. roles, AppRoles.VP]),
        ("+ VP + ManagementDashboard.View", [.. roles, AppRoles.VP, StaffViewer]),
    ];

    [Theory]
    [MemberData(nameof(SystemDashboardEquivalenceTests.ProductionCombinations), MemberType = typeof(SystemDashboardEquivalenceTests))]
    public async Task With_no_saved_order_every_system_dashboard_answers_exactly_as_before(int people, string[] roles)
    {
        var seen = new HashSet<string>();
        var n = 0;
        foreach (var (label, variant) in Variants(roles))
        {
            var who = $"{people} × {string.Join(" + ", roles)} ({label})";
            var user = User($"u-{n++}", variant);
            var other = User($"u-other-{n++}", variant);
            var before = await AnswersAsync(user);

            var mine = await As(user, () => Viewer().GetMineAsync());
            mine.Should().NotBeEmpty(who);
            before.Mine.Should().NotContain("ownOrder", who);
            foreach (var d in mine.Where(d => d.Widgets.Count > 0))
            {
                seen.Add(d.SystemKey!);
                d.OwnOrder.Should().BeNull(who);
                var shown = d.Widgets.Select(w => w.Id).ToHashSet();
                var stored = await Db.DashboardWidgets.AsNoTracking().Where(w => w.DashboardId == d.Id)
                    .OrderBy(w => w.SortOrder).ThenBy(w => w.Id).Select(w => w.Id).ToListAsync();
                d.Widgets.Select(w => w.Id).Should().Equal(stored.Where(shown.Contains), $"{who}, {d.Name}: the stored order");
                before.Data[d.Id].Should().Equal(d.Widgets.Select(w => w.Id), $"{who}, {d.Name}: data in the drawn order");
                before.Each[d.Id].Should().NotContain("ownOrder", who);
            }

            // Someone else with the same roles saves their own (reversed) order of every dashboard.
            foreach (var d in mine.Where(d => d.Widgets.Count > 1))
            {
                var reversed = d.Widgets.Select(w => w.Id).Reverse().ToArray();
                (await As(other, () => Viewer().SaveMyLayoutAsync(d.Id, reversed))).OwnOrder.Should().BeTrue();
            }
            ShouldBeSame(await AnswersAsync(user), before, $"{who}: another person's order");

            // This person saves one on every dashboard and resets it.
            foreach (var d in mine.Where(d => d.Widgets.Count > 1))
            {
                await As(user, () => Viewer().SaveMyLayoutAsync(d.Id, d.Widgets.Select(w => w.Id).Reverse().ToArray()));
                await As(user, () => Viewer().ResetMyLayoutAsync(d.Id));
            }
            ShouldBeSame(await AnswersAsync(user), before, $"{who}: saved and reset");
            Db.DashboardUserLayouts.AsNoTracking().Count(l => l.UserId == user).Should().Be(0, who);
        }

        seen.Should().BeEquivalentTo(TenSystemKeys, "the three variants reach all ten system dashboards");
    }
}
