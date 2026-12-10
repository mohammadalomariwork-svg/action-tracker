using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 W-7 — roadmap scenario mode through the real pipeline (<c>POST /api/dashboards/{id}/widgets/{widgetId}/scenario</c>):
/// the answer holds every roadmap widget of the dashboard on the moves; <b>every table is identical before and after</b> a run of
/// scenarios and <c>/data</c> answers byte for byte as before; a viewer without any edit right runs one; a record the viewer
/// cannot see is answered exactly like a made-up id; each refusal has its status and reason; the answer is never cached.
/// </summary>
public class RoadmapScenarioIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public RoadmapScenarioIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly string[] Roadmap = ["roadmap.gantt", "roadmap.load-by-month", "roadmap.watch-list"];

    private sealed class Office
    {
        public string N = "";
        public Session Exec = null!, Vp = null!;
        public Guid O, W1, Vault;
        public Guid P1, P2, PDone, PVault;
        public Guid G1, K2, Plain, GVault;
        public DateOnly NextMonth;
    }

    private async Task<Office> BuildOfficeAsync()
    {
        var n = Unique();
        var o = new Office { N = n };
        o.Exec = await SignInAsync($"w7.exec.{n}", AppRoles.Admin);
        o.Vp = await SignInAsync($"w7.vp.{n}", AppRoles.VP);
        var vaultMember = await SignInAsync($"w7.vault.{n}", AppRoles.TeamMember);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = DateTime.UtcNow.Date;
        var nm = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);
        o.NextMonth = DateOnly.FromDateTime(nm);

        var calendar = new WorkCalendar
        {
            Id = Guid.NewGuid(), Name = $"W7 office {n}", TimeZoneId = WorkCalendar.DefaultTimeZoneId, IsActive = true,
            CreatedAt = DateTime.UtcNow,
        };
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var working = day is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            calendar.Days.Add(new WorkCalendarDay
            {
                WorkCalendarId = calendar.Id, DayOfWeek = day, IsWorkingDay = working,
                StartTime = working ? new TimeOnly(8, 0) : null, EndTime = working ? new TimeOnly(17, 0) : null,
            });
        }
        db.WorkCalendars.Add(calendar);

        var root = new OrgUnit { Id = Guid.NewGuid(), Name = $"W7 office unit {n}", Level = 2, CreatedAt = DateTime.UtcNow };
        var d1 = new OrgUnit { Id = Guid.NewGuid(), Name = $"W7 dept {n}", Level = 3, ParentId = root.Id, CreatedAt = DateTime.UtcNow };
        db.OrgUnits.AddRange(root, d1);

        Workspace Ws(string title, Guid unit, bool isPrivate, string[] members, string[]? admins = null)
        {
            var ws = new Workspace
            {
                Id = Guid.NewGuid(), Title = $"{title} {n}", OrganizationUnit = "W7", OrgUnitId = unit, IsPrivate = isPrivate,
                WorkCalendarId = calendar.Id, CreatedAt = DateTime.UtcNow,
            };
            foreach (var a in admins ?? []) ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = ws.Id, AdminUserId = a, AdminUserName = a });
            foreach (var m in members) ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = m, UserName = m });
            db.Workspaces.Add(ws);
            return ws;
        }
        o.O = Ws("Office", root.Id, false, [o.Vp.UserId], [o.Exec.UserId]).Id;
        o.W1 = Ws("One", d1.Id, false, [o.Vp.UserId, o.Exec.UserId]).Id;
        o.Vault = Ws("Vault", d1.Id, true, [vaultMember.UserId]).Id;

        Project Proj(Guid ws, string name, ProjectStatus status, DateTime start, DateTime end, DateTime? baselineEnd, string? lead = null)
        {
            var p = new Project
            {
                Id = Guid.NewGuid(), ProjectCode = $"PRJ-W7-{n}-{name}", Name = $"{name} {n}", WorkspaceId = ws,
                ProjectType = ProjectType.Strategic, Status = status, Priority = ActionPriority.Medium,
                ProjectManagerUserId = lead ?? o.Exec.UserId, PlannedStartDate = start, PlannedEndDate = end,
                BaselinePlannedStartDate = baselineEnd is null ? null : start, BaselinePlannedEndDate = baselineEnd,
                IsBaselined = baselineEnd != null, CreatedAt = DateTime.UtcNow,
            };
            db.Projects.Add(p);
            return p;
        }
        var p1 = Proj(o.W1, "First", ProjectStatus.Active, today.AddDays(-60), nm.AddDays(60), nm.AddDays(40));
        var p2 = Proj(o.O, "Own", ProjectStatus.Active, today.AddDays(-10), nm.AddDays(90), null);
        var pDone = Proj(o.W1, "Finished", ProjectStatus.Completed, today.AddDays(-90), today.AddDays(-5), today.AddDays(-5));
        var pv = Proj(o.Vault, "Secret", ProjectStatus.Active, today.AddDays(-30), nm.AddDays(40), nm.AddDays(20), vaultMember.UserId);
        (o.P1, o.P2, o.PDone, o.PVault) = (p1.Id, p2.Id, pDone.Id, pv.Id);

        Guid Ms(Project p, string code, DateTime start, DateTime due, bool gate = false, bool key = false)
        {
            var m = new Milestone
            {
                Id = Guid.NewGuid(), MilestoneCode = $"MS-W7-{n}-{code}", Name = $"{code} {n}", ProjectId = p.Id,
                Status = MilestoneStatus.NotStarted, PlannedStartDate = start, PlannedDueDate = due,
                BaselinePlannedDueDate = p.IsBaselined ? due : null, IsGate = gate, IsKeyMilestone = key,
            };
            db.Milestones.Add(m);
            return m.Id;
        }
        o.G1 = Ms(p1, "gate1", today.AddDays(-5), nm.AddDays(2), gate: true);
        o.K2 = Ms(p2, "key2", nm, nm.AddDays(8), key: true);
        o.Plain = Ms(p2, "plain", nm, nm.AddDays(7));
        o.GVault = Ms(pv, "vaultgate", nm, nm.AddDays(3), gate: true);

        await db.SaveChangesAsync();
        return o;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static object Body(params object[] moves) => new { moves };
    private static object End(Guid project, DateOnly day) => new { projectId = project, newDate = day.ToString("yyyy-MM-dd") };
    private static object Due(Guid milestone, DateOnly day) => new { milestoneId = milestone, newDate = day.ToString("yyyy-MM-dd") };

    private static string Url(Guid dashboard, Guid widget, Guid office) =>
        $"/api/dashboards/{dashboard}/widgets/{widget}/scenario?workspaceId={office}";

    private async Task<JsonNode> ScenarioAsync(string url, Session s, object body)
    {
        var response = await SendAsync(HttpMethod.Post, url, s, body);
        var text = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, text);
        response.Headers.CacheControl!.NoStore.Should().BeTrue("a scenario is never cached");
        return JsonNode.Parse(text)!["data"]!;
    }

    private async Task<string> RawAsync(HttpMethod method, string url, Session s)
    {
        var response = await SendAsync(method, url, s);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadAsStringAsync();
    }

    private static JsonNode DataOf(JsonNode answer, string key) =>
        answer["widgets"]!.AsArray().Single(w => w!["widgetKey"]!.GetValue<string>() == key)!["data"]!;

    /// <summary>The widgets of an answer without its time stamp — what two answers must share to be "alike".</summary>
    private static string Widgets(JsonNode answer) => answer["widgets"]!.ToJsonString();

    private static IEnumerable<JsonNode> Rows(JsonNode gantt) =>
        gantt["groups"]!.AsArray().SelectMany(g => g!["rows"]!.AsArray()).Select(r => r!);

    private static DateOnly Day(DateTime value) => DateOnly.FromDateTime(value);

    private static DateOnly WorkingDay(DateOnly day)
    {
        while (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) day = day.AddDays(1);
        return day;
    }

    /// <summary>Every row of every table of the test database (all entity types with a key, query filters off).</summary>
    private async Task<SortedDictionary<string, List<string>>> TablesAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var result = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        var rowsOf = typeof(RoadmapScenarioIntegrationTests).GetMethod(nameof(RowsAsync),
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        foreach (var type in db.Model.GetEntityTypes()
                     .Where(t => t.FindPrimaryKey() is not null && !t.IsOwned() && !t.HasSharedClrType && t.ClrType is { IsClass: true }))
            result[type.Name] = await (Task<List<string>>)rowsOf.MakeGenericMethod(type.ClrType).Invoke(null, [db])!;
        return result;
    }

    private static async Task<List<string>> RowsAsync<T>(AppDbContext db) where T : class
    {
        var rows = await db.Set<T>().IgnoreQueryFilters().ToListAsync();
        return rows
            .Select(r => string.Join("|", db.Entry(r).Properties.Select(p => p.Metadata.Name + "=" + p.CurrentValue switch
            {
                null => "∅",
                byte[] bytes => Convert.ToBase64String(bytes),
                DateTime d => d.ToString("O", CultureInfo.InvariantCulture),
                IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                var v => v.ToString(),
            })))
            .OrderBy(s => s, StringComparer.Ordinal)
            .ToList();
    }

    // ── The answer, and nothing written ──────────────────────────────────────

    [Fact]
    public async Task A_scenario_answers_the_roadmap_widgets_on_the_moves_and_changes_no_table_and_no_other_answer()
    {
        var o = await BuildOfficeAsync();
        var (dash, widgets) = await DashboardForAsync(o.Exec.UserId, [.. Roadmap, "portfolio.stats"]);
        var url = Url(dash, widgets["roadmap.gantt"], o.O);
        var dataUrl = $"/api/dashboards/{dash}/data?workspaceId={o.O}";

        var tablesBefore = await TablesAsync();
        var dataBefore = await RawAsync(HttpMethod.Get, dataUrl, o.Exec);
        var widgetBefore = await RawAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{widgets["roadmap.gantt"]}/data?workspaceId={o.O}", o.Exec);

        var newEnd = WorkingDay(o.NextMonth.AddDays(75));
        var newDue = WorkingDay(o.NextMonth.AddDays(20));
        var answer = await ScenarioAsync(url, o.Exec, Body(End(o.P1, newEnd), Due(o.G1, newDue)));

        answer["widgets"]!.AsArray().Select(w => w!["widgetKey"]!.GetValue<string>()).Should().Equal(Roadmap,
            "every roadmap widget of the dashboard, in its order — and nothing else");
        answer["computedAt"].Should().NotBeNull();
        var gantt = DataOf(answer, "roadmap.gantt");
        var p1 = Rows(gantt).Single(r => r["project"]!["id"]!.GetValue<Guid>() == o.P1);
        p1["plannedEndDate"]!.GetValue<DateTime>().Should().Be(newEnd.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        p1["milestones"]!.AsArray().Single()!["plannedDueDate"]!.GetValue<DateTime>()
            .Should().Be(newDue.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        gantt["scenario"]!["applied"]!.AsArray().Should().HaveCount(2);
        gantt["scenario"]!["calendars"]!.AsArray().SelectMany(c => c!["projectIds"]!.AsArray()).Select(x => x!.GetValue<Guid>())
            .Should().BeEquivalentTo([o.P1, o.P2]);
        DataOf(answer, "roadmap.load-by-month")["milestones"]!.AsArray()
            .Single(m => m!["id"]!.GetValue<Guid>() == o.G1)!["plannedDueDate"]!.GetValue<DateTime>()
            .Should().Be(newDue.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));

        // More scenarios, refused ones too.
        await ScenarioAsync(url, o.Exec, Body(Due(o.K2, WorkingDay(o.NextMonth.AddDays(40)))));
        await ScenarioAsync(url, o.Exec, Body());
        (await StatusAsync(HttpMethod.Post, url, o.Exec, Body(End(o.P1, newEnd), End(o.P1, newEnd)))).Should().Be(HttpStatusCode.BadRequest);

        (await RawAsync(HttpMethod.Get, dataUrl, o.Exec)).Should().Be(dataBefore, "the live answer is byte for byte the same");
        (await RawAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{widgets["roadmap.gantt"]}/data?workspaceId={o.O}", o.Exec))
            .Should().Be(widgetBefore);
        dataBefore.Should().NotContain("\"scenario\"", "the live answer carries no scenario block");
        var tablesAfter = await TablesAsync();
        tablesAfter.Keys.Should().Equal(tablesBefore.Keys);
        foreach (var table in tablesBefore.Keys)
            tablesAfter[table].Should().Equal(tablesBefore[table], table);
        tablesBefore.Should().ContainKeys(typeof(ProjectSnapshot).FullName!, typeof(DashboardUserLayout).FullName!,
            typeof(ProjectScheduleChange).FullName!, typeof(Project).FullName!, typeof(Milestone).FullName!);
        tablesBefore[typeof(Project).FullName!].Should().Contain(r => r.Contains(o.P1.ToString()), "the dump reads the rows themselves");
    }

    [Fact]
    public async Task A_viewer_without_any_edit_right_runs_a_scenario()
    {
        var o = await BuildOfficeAsync();
        var (dash, widgets) = await DashboardForAsync(o.Vp.UserId, Roadmap);
        (await StatusAsync(HttpMethod.Put, $"/api/projects/{o.P1}", o.Vp, new { name = "x" }))
            .Should().Be(HttpStatusCode.Forbidden, "the VP role has no Projects.Edit");

        var day = WorkingDay(o.NextMonth.AddDays(30));
        var answer = await ScenarioAsync(Url(dash, widgets["roadmap.gantt"], o.O), o.Vp, Body(End(o.P2, day)));
        var applied = DataOf(answer, "roadmap.gantt")["scenario"]!["applied"]!.AsArray().Single()!;
        (applied["projectId"]!.GetValue<Guid>(), applied["newDate"]!.GetValue<string>()).Should().Be((o.P2, day.ToString("yyyy-MM-dd")));
    }

    [Fact]
    public async Task A_record_off_the_viewers_roadmap_is_answered_exactly_like_a_made_up_id()
    {
        var o = await BuildOfficeAsync();
        foreach (var viewer in new[] { o.Exec, o.Vp })
        {
            var (dash, widgets) = await DashboardForAsync(viewer.UserId, Roadmap);
            var url = Url(dash, widgets["roadmap.gantt"], o.O);
            var day = WorkingDay(o.NextMonth.AddDays(30));

            var none = Widgets(await ScenarioAsync(url, viewer, Body()));
            var hidden = await ScenarioAsync(url, viewer, Body(End(o.PVault, day), Due(o.GVault, day)));
            var offRoadmap = await ScenarioAsync(url, viewer, Body(End(o.PDone, day), Due(o.Plain, day)));
            var madeUp = await ScenarioAsync(url, viewer, Body(End(Guid.NewGuid(), day), Due(Guid.NewGuid(), day)));

            Widgets(hidden).Should().Be(none, "a hidden record changes nothing");
            Widgets(offRoadmap).Should().Be(none);
            Widgets(madeUp).Should().Be(none);
            var text = hidden.ToJsonString();
            foreach (var secret in new[] { o.PVault.ToString(), o.GVault.ToString(), o.Vault.ToString(), $"Secret {o.N}" })
                text.Should().NotContain(secret);
        }
    }

    // ── Refusals ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Each_refusal_has_its_status_and_reason()
    {
        var o = await BuildOfficeAsync();
        var (dash, widgets) = await DashboardForAsync(o.Exec.UserId, Roadmap);
        var url = Url(dash, widgets["roadmap.gantt"], o.O);
        var day = WorkingDay(o.NextMonth.AddDays(10));

        async Task Refused(HttpStatusCode status, string message, string target, object body, Session? who = null)
        {
            var response = await SendAsync(HttpMethod.Post, target, who ?? o.Exec, body);
            var text = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(status, text);
            if (message.Length > 0) JsonNode.Parse(text)!["message"]!.GetValue<string>().Should().Be(message);
        }

        await Refused(HttpStatusCode.BadRequest, RoadmapScenarioRules.OneRecordMessage, url, Body(new { projectId = o.P1, milestoneId = o.G1, newDate = day.ToString("yyyy-MM-dd") }));
        await Refused(HttpStatusCode.BadRequest, RoadmapScenarioRules.OneRecordMessage, url, Body(new { newDate = day.ToString("yyyy-MM-dd") }));
        await Refused(HttpStatusCode.BadRequest, RoadmapScenarioRules.NewDateMessage, url, Body(new { projectId = o.P1 }));
        await Refused(HttpStatusCode.BadRequest, RoadmapScenarioRules.DuplicateMessage, url, Body(Due(o.G1, day), Due(o.G1, day)));
        await Refused(HttpStatusCode.BadRequest, RoadmapScenarioRules.TooManyMessage, url,
            Body(Enumerable.Range(0, 201).Select(_ => End(Guid.NewGuid(), day)).ToArray()));
        (await StatusAsync(HttpMethod.Post, url, o.Exec, Body(Enumerable.Range(0, 200).Select(_ => End(Guid.NewGuid(), day)).ToArray())))
            .Should().Be(HttpStatusCode.OK, "200 moves are allowed");
        await Refused(HttpStatusCode.BadRequest, RoadmapScenarioRules.NotTheRoadmapMessage,
            Url(dash, widgets["roadmap.load-by-month"], o.O), Body());
        await Refused(HttpStatusCode.BadRequest, "", $"/api/dashboards/{dash}/widgets/{widgets["roadmap.gantt"]}/scenario?workspaceId={o.O}&period=someday", Body());

        // Not shown: another person's dashboard and a made-up widget are both 404; the widget's permission missing is 403.
        await Refused(HttpStatusCode.NotFound, "", url, Body(), o.Vp);
        await Refused(HttpStatusCode.NotFound, "", Url(dash, Guid.NewGuid(), o.O), Body());
        (await StatusAsync(HttpMethod.Post, url, null, Body())).Should().Be(HttpStatusCode.Unauthorized);
        await RevokeViewAsync(o.Exec, ActionTracker.Infrastructure.Data.PermissionCatalogSeeder.AreaProjects, "Projects");
        await Refused(HttpStatusCode.Forbidden, "", url, Body());
    }
}
