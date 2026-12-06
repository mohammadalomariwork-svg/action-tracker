using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-5: the D-2 world plus what the staff widgets and the deeper drill-down levels read —
/// items with actual ends on both sides of the reliable day, shared and private assignments, Deferred and
/// Cancelled items, items on milestones (one Cancelled milestone), KPI targets and actuals that do and do
/// not count, and sub-items (one deleted).
/// </summary>
public abstract class DashboardDrillTestBase : DashboardWidgetTestBase
{
    protected DashboardDrillTestBase(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    protected sealed class DrillWorld
    {
        public World W = null!;
        public DateTime ReliableFrom;
        public int PeriodDays;
        public Guid KpiX, ItemWithSubItems;
        public Guid PrivateStandalone, PrivateProjectItem;   // assigned to Admin and PMember, in the private workspace
        public Guid MemberInB;                               // assigned to Member, in a workspace he does not see
        public Guid CancelledMilestone;
        public HashSet<string> People = new();
    }

    protected static Session Persona(World w, string name) => name switch
    {
        "admin"       => w.Admin,
        "wsadmin"     => w.WsAdmin,
        "member"      => w.Member,
        "leadpm"      => w.LeadPm,
        "projectonly" => w.ProjectOnly,
        "pmember"     => w.PMember,
        "sein"        => w.SeIn,
        "seout"       => w.SeOut,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    protected async Task<DrillWorld> BuildDrillWorldAsync()
    {
        var w = await BuildWorldAsync();
        var d = new DrillWorld { W = w };
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = DateTime.UtcNow.Date;

        // The configured reliable day (appsettings or the 2026-11-24 default); the period covers a few days before it.
        d.ReliableFrom = (scope.ServiceProvider.GetRequiredService<IOptions<StaffPerformanceOptions>>().Value.ActualDatesReliableFrom
                          ?? today.AddDays(-30)).Date;
        today.Should().BeOnOrAfter(d.ReliableFrom, "these tests need actual ends on both sides of the reliable day");
        d.PeriodDays = (today - d.ReliableFrom).Days + 10;
        d.PeriodDays.Should().BeLessThanOrEqualTo(730, "the period setting's maximum");

        var n = w.Suffix;
        var projA = await db.Projects.SingleAsync(p => p.Id == w.ProjA);
        var msA = await db.Milestones.Where(m => m.ProjectId == w.ProjA).OrderBy(m => m.PlannedDueDate).ToListAsync();
        var msP = await db.Milestones.SingleAsync(m => m.ProjectId == w.ProjP);
        var cancelled = new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = $"MS-D5-{n}-x", Name = $"dropped {n}", ProjectId = w.ProjA,
            Status = MilestoneStatus.Cancelled, PlannedStartDate = today.AddDays(-30), PlannedDueDate = today.AddDays(9),
        };
        db.Milestones.Add(cancelled);
        d.CancelledMilestone = cancelled.Id;

        var minute = 0;
        Guid Item(Guid ws, Guid? project, Guid? milestone, string title, ActionStatus status, int dueInDays, DateTime? actualEnd,
            params string[] assignees)
        {
            var a = new ActionItem
            {
                Id = Guid.NewGuid(), ActionId = $"ACT-D5-{n}-{++minute}", Title = $"{title} {n}", Description = "",
                WorkspaceId = ws, ProjectId = project, MilestoneId = milestone, IsStandalone = project is null, Status = status,
                Priority = ActionPriority.Medium, DueDate = today.AddDays(dueInDays), CreatedAt = today.AddDays(-50).AddMinutes(minute),
                UpdatedAt = today.AddDays(-1), ActualEndDate = actualEnd, Progress = status == ActionStatus.Done ? 100 : 0,
            };
            foreach (var u in assignees) a.Assignees.Add(new ActionItemAssignee { ActionItemId = a.Id, UserId = u });
            db.ActionItems.Add(a);
            foreach (var u in assignees) d.People.Add(u);
            return a.Id;
        }

        var member = w.Member.UserId;
        Item(w.A, null, null, "S on time", ActionStatus.Done, 2, today, member);
        Item(w.A, null, null, "S due day", ActionStatus.Done, 0, today, member);
        Item(w.A, null, null, "S late", ActionStatus.Done, -3, today, member);
        Item(w.A, null, null, "S before reliable", ActionStatus.Done, -(today - d.ReliableFrom).Days - 3, d.ReliableFrom.AddDays(-1), member);
        Item(w.A, null, null, "S on reliable day", ActionStatus.Done, -(today - d.ReliableFrom).Days - 1, d.ReliableFrom, member);
        Item(w.A, null, null, "S shared late", ActionStatus.Done, -2, today, member, w.WsAdmin.UserId);
        Item(w.A, null, null, "S deferred", ActionStatus.Deferred, -2, null, member);
        Item(w.A, null, null, "S cancelled", ActionStatus.Cancelled, -2, null, member);
        Item(w.A, null, null, "S long ago", ActionStatus.Done, -900, today.AddDays(-800), member);
        d.MemberInB = Item(w.B, null, null, "S member in B", ActionStatus.Done, -5, today, member, w.Admin.UserId);
        d.PrivateStandalone = Item(w.P, null, null, "S private", ActionStatus.Done, -4, today, w.Admin.UserId, w.PMember.UserId);
        d.PrivateProjectItem = Item(w.P, w.ProjP, msP.Id, "S private project", ActionStatus.ToDo, -6, null, w.Admin.UserId, w.PMember.UserId);

        // Items on milestones (one on the Cancelled milestone — not counted under any milestone row).
        Item(w.A, w.ProjA, msA[0].Id, "M late one", ActionStatus.InProgress, -1, null, member);
        Item(w.A, w.ProjA, msA[0].Id, "M late two", ActionStatus.Done, -3, today, w.WsAdmin.UserId);
        Item(w.A, w.ProjA, msA[1].Id, "M soon", ActionStatus.ToDo, 8, null, w.Admin.UserId);
        Item(w.A, w.ProjA, cancelled.Id, "M on dropped", ActionStatus.ToDo, 9, null, member);
        Item(w.B, w.ProjB, (await db.Milestones.SingleAsync(m => m.ProjectId == w.ProjB)).Id, "M b", ActionStatus.ToDo, 1, null, w.LeadPm.UserId);

        // Sub-items: two live, one deleted.
        d.ItemWithSubItems = Item(w.A, null, null, "S with sub-items", ActionStatus.InProgress, 6, null, member);
        for (var i = 0; i < 3; i++)
            db.ActionItemSubItems.Add(new ActionItemSubItem
            {
                Id = Guid.NewGuid(), ActionItemId = d.ItemWithSubItems, Title = $"Step {i} {n}", EndDate = today.AddDays(5),
                SortOrder = i, IsDeleted = i == 2,
            });

        // KPI X: one more target with a value, one without, one draft; actuals approved, approved on a valueless
        // target (no achievement), pending and draft — only the first counts.
        var kpiX = await db.KpiTargets.Where(t => t.Kpi.Name == $"KPI X {n}").Select(t => t.KpiId).FirstAsync();
        d.KpiX = kpiX;
        var year = today.Year;
        var t2 = new KpiTarget { Id = Guid.NewGuid(), KpiId = kpiX, Year = year, Month = 6, Target = 50, Direction = KpiDirection.LowerIsBetter };
        var tNone = new KpiTarget { Id = Guid.NewGuid(), KpiId = kpiX, Year = year, Month = 9, Target = null };
        var tDraft = new KpiTarget { Id = Guid.NewGuid(), KpiId = kpiX, Year = year, Month = 12, Target = 70, IsDraft = true };
        var tOld = new KpiTarget { Id = Guid.NewGuid(), KpiId = kpiX, Year = year - 1, Month = 12, Target = 70 };
        db.KpiTargets.AddRange(t2, tNone, tDraft, tOld);
        db.KpiActuals.AddRange(
            new KpiActual { Id = Guid.NewGuid(), KpiTargetId = t2.Id, Year = year, PeriodType = KpiActualPeriodType.Quarter, PeriodIndex = 2, ActualValue = 40, Status = KpiActualStatus.Approved },
            new KpiActual { Id = Guid.NewGuid(), KpiTargetId = tNone.Id, Year = year, PeriodType = KpiActualPeriodType.Quarter, PeriodIndex = 3, ActualValue = 5, Status = KpiActualStatus.Approved },
            new KpiActual { Id = Guid.NewGuid(), KpiTargetId = t2.Id, Year = year, PeriodType = KpiActualPeriodType.Quarter, PeriodIndex = 3, ActualValue = 45, Status = KpiActualStatus.PendingApproval },
            new KpiActual { Id = Guid.NewGuid(), KpiTargetId = t2.Id, Year = year, PeriodType = KpiActualPeriodType.Quarter, PeriodIndex = 4, ActualValue = 45, Status = KpiActualStatus.Draft },
            new KpiActual { Id = Guid.NewGuid(), KpiTargetId = tOld.Id, Year = year - 1, PeriodType = KpiActualPeriodType.Annual, PeriodIndex = 1, ActualValue = 60, Status = KpiActualStatus.Approved });

        await db.SaveChangesAsync();
        foreach (var s in new[] { w.Admin, w.WsAdmin, w.Member, w.LeadPm, w.ProjectOnly, w.PMember, w.RefA }) d.People.Add(s.UserId);
        return d;
    }

    // ── Requests ─────────────────────────────────────────────────────────────

    protected async Task<JsonNode?> DataAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url}: {body}");
        return JsonNode.Parse(body)!["data"];
    }

    protected static int Int(JsonNode? node, string property) => node![property]!.GetValue<int>();

    protected static string Str(JsonNode? node, string property) => node![property]!.GetValue<string>();

    /// <summary>Every row of a widget's list (all pages, sorted by status then planned end).</summary>
    protected async Task<List<JsonNode>> AllRowsAsync(Guid dashboard, Guid widget, Session s, string query)
    {
        var rows = new List<JsonNode>();
        for (var page = 1; ; page++)
        {
            var data = await DataAsync($"/api/dashboards/{dashboard}/widgets/{widget}/items?pageSize=7&pageNumber={page}&sortBy=statusDue&{query}", s);
            rows.AddRange(data!["items"]!.AsArray().Select(x => x!));
            if (rows.Count >= Int(data, "totalCount") || data["items"]!.AsArray().Count == 0)
            {
                rows.Should().HaveCount(Int(data, "totalCount"), $"paging through {query} lists every row once");
                return rows;
            }
        }
    }

    /// <summary>
    /// The list behind a figure: its rows (all pages) and its status counts — which must add up to the rows,
    /// group by group, in status order — and every row opens on its own page for the caller.
    /// </summary>
    protected async Task<List<JsonNode>> ListBehindAsync(Guid dashboard, Guid widget, Session s, string query, bool openEach = true)
    {
        var rows = await AllRowsAsync(dashboard, widget, s, query);
        rows.Select(r => r["id"]!.GetValue<Guid>()).Should().OnlyHaveUniqueItems();

        var counts = (await DataAsync($"/api/dashboards/{dashboard}/widgets/{widget}/items/status-counts?{query}", s))!.AsArray();
        counts.Select(c => Int(c, "count")).Sum().Should().Be(rows.Count, $"status counts of {query}");
        counts.Where(c => Int(c, "count") <= 0).Should().BeEmpty("a status with no rows is left out");
        rows.Select(r => Str(r, "status")).Should().Equal(
            counts.SelectMany(c => Enumerable.Repeat(Str(c, "status"), Int(c, "count"))), $"{query}: grouped by status in the counts' order");

        if (openEach)
            foreach (var row in rows)
                (await StatusAsync(HttpMethod.Get, $"/api/action-items/{row["id"]}", s)).Should().Be(HttpStatusCode.OK,
                    $"{query} lists {Str(row, "title")}, which the caller must be able to open");
        return rows;
    }

    protected async Task GrantManagementAsync(params Session[] people)
    {
        foreach (var p in people)
            await GrantViewAsync(p, PermissionCatalogSeeder.AreaManagementDashboard, "ManagementDashboard");
    }
}
