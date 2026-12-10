using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 W-4 — the office action tracker widgets (<c>office.actions-stats</c>, <c>-tracker</c>, <c>-by-owner</c>,
/// <c>-by-source</c>, <c>-closed-per-week</c>) through the real pipeline, on an office with two departments and a private
/// workspace:
/// <list type="bullet">
/// <item>every figure equals the list its drill-down opens (<see cref="OfficeTrackerFigureChecks"/>) — the action-item list
/// with <c>createdByOfficeOf</c> and the F-5 filters or a measure — for a viewer of the whole office and of part of it, with
/// and without a department chosen;</item>
/// <item>office actions are the row set's (AM-2 / AM-9): an item created by someone else is in none, an item the viewer
/// cannot see is in none, and a hidden workspace or department is answered exactly like one that does not exist;</item>
/// <item>the settings of Appendix A, and the W-4 measures only on the W-4 widgets.</item>
/// </list>
/// </summary>
public class OfficeTrackerWidgetsIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public OfficeTrackerWidgetsIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly string[] Keys = OfficeTrackerFigureChecks.Keys;

    private sealed class Office
    {
        public string N = "";
        public Session Exec = null!, Dept = null!, Vp = null!, Staff = null!;
        public Guid O, W1, W2, Vault, D1, D2;
        public Guid A1, A2, A3, A4, DoneOnTime, DoneLate, DoneNobody, DoneEarly, Cancelled, Outsider, InVault;
        public DateTime ReliableFrom;
    }

    private async Task<Office> BuildOfficeAsync()
    {
        var n = Unique();
        var o = new Office { N = n };
        o.Exec  = await SignInAsync($"w4.exec.{n}", AppRoles.Admin);
        o.Dept  = await SignInAsync($"w4.dept.{n}", AppRoles.ProjectManager);
        o.Vp    = await SignInAsync($"w4.vp.{n}", AppRoles.VP);
        o.Staff = await SignInAsync($"w4.staff.{n}", AppRoles.TeamMember);
        var outsider    = await SignInAsync($"w4.out.{n}", AppRoles.TeamMember);
        var vaultMember = await SignInAsync($"w4.vault.{n}", AppRoles.TeamMember);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = DateTime.UtcNow.Date;
        o.ReliableFrom = (scope.ServiceProvider.GetRequiredService<IOptions<StaffPerformanceOptions>>().Value.ActualDatesReliableFrom
                          ?? today.AddDays(-30)).Date;

        var root = new OrgUnit { Id = Guid.NewGuid(), Name = $"Office unit {n}", Level = 2, CreatedAt = DateTime.UtcNow };
        var d1   = new OrgUnit { Id = Guid.NewGuid(), Name = $"Dept One {n}", Level = 3, ParentId = root.Id, CreatedAt = DateTime.UtcNow };
        var d2   = new OrgUnit { Id = Guid.NewGuid(), Name = $"Dept Two {n}", Level = 3, ParentId = root.Id, CreatedAt = DateTime.UtcNow };
        db.OrgUnits.AddRange(root, d1, d2);
        o.D1 = d1.Id; o.D2 = d2.Id;

        Workspace Ws(string title, Guid unit, bool isPrivate, string[] members, string[]? admins = null)
        {
            var ws = new Workspace
            {
                Id = Guid.NewGuid(), Title = $"{title} {n}", OrganizationUnit = "W4", OrgUnitId = unit, IsPrivate = isPrivate,
                CreatedAt = DateTime.UtcNow,
            };
            foreach (var a in admins ?? []) ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = ws.Id, AdminUserId = a, AdminUserName = a });
            foreach (var m in members) ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = m, UserName = m });
            db.Workspaces.Add(ws);
            return ws;
        }
        o.O     = Ws("Office", root.Id, false, [o.Vp.UserId, o.Staff.UserId, o.Dept.UserId], [o.Exec.UserId]).Id;
        o.W1    = Ws("One", d1.Id, false, [o.Dept.UserId, outsider.UserId]).Id;
        o.W2    = Ws("Two", d2.Id, false, []).Id;
        o.Vault = Ws("Vault", d2.Id, true, [vaultMember.UserId]).Id;
        db.WorkspaceOfficeStaff.Add(new WorkspaceOfficeStaff { WorkspaceId = o.O, UserId = o.Staff.UserId, AddedAt = DateTime.UtcNow });

        Project Proj(Guid ws, string name, string? lead = null)
        {
            var p = new Project
            {
                Id = Guid.NewGuid(), ProjectCode = $"PRJ-W4-{n}-{name}", Name = $"{name} {n}", WorkspaceId = ws,
                ProjectType = ProjectType.Operational, Status = ProjectStatus.Active, Priority = ActionPriority.Medium,
                ProjectManagerUserId = lead ?? o.Exec.UserId, PlannedStartDate = today.AddDays(-60), PlannedEndDate = today.AddDays(60),
                CreatedAt = DateTime.UtcNow,
            };
            db.Projects.Add(p);
            return p;
        }
        var p1 = Proj(o.W1, "One");
        var p2 = Proj(o.W1, "Other");
        var p3 = Proj(o.W2, "Two");
        var pv = Proj(o.Vault, "Secret", vaultMember.UserId);   // its lead sees it in the private workspace (P-2)

        var minute = 0;
        Guid Item(Guid ws, Project? project, string title, string creator, ActionStatus status, DateTime due, ActionSource source,
            string[]? assignees = null, DateTime? actualEnd = null)
        {
            var created = today.AddDays(-30).AddMinutes(++minute);
            var a = new ActionItem
            {
                Id = Guid.NewGuid(), ActionId = $"ACT-W4-{n}-{minute}", Title = $"{title} {n}", Description = "",
                WorkspaceId = ws, ProjectId = project?.Id, IsStandalone = project is null, Status = status,
                Priority = ActionPriority.Medium, DueDate = due, CreatedAt = created, UpdatedAt = created,
                CreatedByUserId = creator, Progress = status == ActionStatus.Done ? 100 : 0, Source = source,
                ActualEndDate = actualEnd,
            };
            foreach (var u in assignees ?? []) a.Assignees.Add(new ActionItemAssignee { ActionItemId = a.Id, UserId = u });
            db.ActionItems.Add(a);
            return a.Id;
        }
        string[] both = [o.Staff.UserId, o.Dept.UserId];
        o.A1 = Item(o.W1, p1, "VP overdue in One", o.Vp.UserId, ActionStatus.ToDo, today.AddDays(-3), ActionSource.Meeting, both);
        o.A2 = Item(o.W2, p3, "Staff overdue on Two", o.Staff.UserId, ActionStatus.ToDo, today.AddDays(-2), ActionSource.Email, [o.Staff.UserId]);
        o.A3 = Item(o.W2, null, "Staff this week in Two", o.Staff.UserId, ActionStatus.InProgress, today.AddDays(3), ActionSource.Manual, [o.Dept.UserId]);
        o.A4 = Item(o.O, null, "VP later in the office", o.Vp.UserId, ActionStatus.ToDo, today.AddDays(20), ActionSource.Manual);
        o.DoneOnTime = Item(o.W1, p1, "Closed on time", o.Vp.UserId, ActionStatus.Done, today.AddDays(1), ActionSource.Meeting,
            [o.Staff.UserId], today);
        o.DoneLate   = Item(o.O, null, "Closed late", o.Staff.UserId, ActionStatus.Done, today.AddDays(-5), ActionSource.Email,
            [o.Dept.UserId], today.AddDays(-1));
        o.DoneNobody = Item(o.O, null, "Closed, nobody assigned", o.Vp.UserId, ActionStatus.Done, today, ActionSource.Manual,
            actualEnd: today.AddDays(-1));
        o.DoneEarly  = Item(o.W1, null, "Closed before reliable dates", o.Vp.UserId, ActionStatus.Done, o.ReliableFrom.AddDays(-5),
            ActionSource.ProjectMilestone, [o.Staff.UserId], o.ReliableFrom.AddDays(-1));
        o.Cancelled  = Item(o.W1, null, "Cancelled", o.Vp.UserId, ActionStatus.Cancelled, today.AddDays(-10), ActionSource.Meeting);
        o.Outsider   = Item(o.W1, p2, "Not an office action", outsider.UserId, ActionStatus.ToDo, today.AddDays(-4), ActionSource.Meeting,
            [o.Staff.UserId]);
        o.InVault    = Item(o.Vault, pv, "VP in the vault", o.Vp.UserId, ActionStatus.ToDo, today.AddDays(-9), ActionSource.Meeting,
            [o.Staff.UserId]);

        // A pending extension request on A1 counts; a rejected one on A3 and a pending earlier date on A2 do not.
        WorkflowRequest(o.A1, WorkflowRequestStatus.Pending, today.AddDays(10));
        WorkflowRequest(o.A3, WorkflowRequestStatus.Rejected, today.AddDays(10));
        WorkflowRequest(o.A2, WorkflowRequestStatus.Pending, today.AddDays(-4));
        void WorkflowRequest(Guid item, WorkflowRequestStatus status, DateTime newDue) => db.ActionItemWorkflowRequests.Add(new ActionItemWorkflowRequest
        {
            Id = Guid.NewGuid(), ActionItemId = item, RequestType = WorkflowRequestType.DateChangeRequest, Status = status,
            RequestedByUserId = o.Staff.UserId, RequestedByDisplayName = "Staff", RequestedNewDueDate = newDue, Reason = "W-4",
        });

        // A submitted update on A1 is its last update; a draft on A3 is not.
        db.ActionItemUpdates.Add(new ActionItemUpdate
        {
            Id = Guid.NewGuid(), ActionItemId = o.A1, Content = "Submitted", AuthorUserId = o.Staff.UserId,
            Status = ActionItemUpdateStatus.Submitted, SubmittedAt = DateTime.UtcNow.AddHours(-2), CreatedAt = DateTime.UtcNow.AddHours(-2),
        });
        db.ActionItemUpdates.Add(new ActionItemUpdate
        {
            Id = Guid.NewGuid(), ActionItemId = o.A3, Content = "Draft", AuthorUserId = o.Dept.UserId,
            Status = ActionItemUpdateStatus.Draft, CreatedAt = DateTime.UtcNow.AddHours(-1),
        });

        await db.SaveChangesAsync();
        return o;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<JsonNode> GetAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url}: {body}");
        return JsonNode.Parse(body)!["data"]!;
    }

    private static JsonNode? DataOf(JsonNode batch, string key) =>
        batch["widgets"]!.AsArray().Single(e => e!["widgetKey"]!.GetValue<string>() == key)!["data"];

    private static int Int(JsonNode? node, string property) => node![property]!.GetValue<int>();
    private static string? Str(JsonNode? node, string property) => node![property]?.GetValue<string>();
    private static JsonArray Arr(JsonNode? node, string property) => node![property]!.AsArray();
    private static Guid Id(JsonNode? node) => node!["id"]!.GetValue<Guid>();

    private async Task<int> CheckAllAsync(Guid dashboard, Dictionary<string, Guid> ids, Session s, JsonNode batch, Guid office, string context = "")
    {
        var n = 0;
        foreach (var key in Keys)
            n += await OfficeTrackerFigureChecks.CheckAsync(key, DataOf(batch, key), async (k, query) =>
                Int(await GetAsync($"/api/dashboards/{dashboard}/widgets/{ids[k]}/items?pageSize=1&workspaceId={office}{context}&{query}", s),
                    "totalCount"));
        return n;
    }

    /// <summary>The configs that put every test closure inside the period (the reliable day lies a few days back).</summary>
    private static Dictionary<string, string> Periods(Office o)
    {
        var days = (DateTime.UtcNow.Date - o.ReliableFrom).Days + 10;
        var weeks = Math.Clamp(days / 7 + 2, 4, 26);
        return new()
        {
            ["office.actions-stats"] = $$"""{"periodDays":{{Math.Min(days, 730)}}}""",
            ["office.actions-closed-per-week"] = $$"""{"weeks":{{weeks}}}""",
        };
    }

    // ── Figure = list, and only what the viewer sees ─────────────────────────

    [Fact]
    public async Task For_a_viewer_of_the_whole_office_every_figure_equals_its_list_and_hidden_rows_are_in_none()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, Keys, configs: Periods(o));
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);

        (await CheckAllAsync(dash, ids, o.Exec, batch, o.O)).Should().BeGreaterThan(30);

        var stats = DataOf(batch, "office.actions-stats")!;
        Str(stats, "state").Should().Be("Ready");
        (Int(stats, "open"), Int(stats, "overdue"), Int(stats, "dueThisWeek")).Should().Be((4, 2, 1),
            "A1–A4 open, A1 and A2 overdue, A3 due in 3 days; not the outsider's, not the vault's");
        stats["overduePercent"]!.GetValue<decimal>().Should().Be(50.0m);
        (Int(stats, "closedOnTime"), Int(stats, "closedLate")).Should().Be((1, 1), "an item nobody was assigned is not judged");
        stats["onTimePercent"]!.GetValue<decimal>().Should().Be(50.0m);
        stats["onTimeMeetsTarget"]!.GetValue<bool>().Should().BeFalse("50 % is below the default 80 %");
        Int(stats, "daysToCloseCount").Should().Be(3, "every closure with a reliable actual end, assigned or not; not the earlier one");
        stats["averageDaysToClose"]!.GetValue<decimal>().Should().Be(29.3m, "created 30 days ago, closed today and yesterday (twice)");
        stats["daysMeetsTarget"]!.GetValue<bool>().Should().BeFalse("29.3 days is more than the default 14");
        Int(stats, "extensionRequests").Should().Be(1, "only A1's request is pending and for a later date");
        Arr(stats, "tiles").Select(t => t!.GetValue<string>()).Should().Equal("open", "overdue", "dueThisWeek", "onTime", "daysToClose", "extensions");

        var owners = DataOf(batch, "office.actions-by-owner")!;
        var rows = Arr(owners, "owners");
        rows.Select(r => Str(r, "userId")).Should().Equal(new[] { o.Staff.UserId, o.Dept.UserId }, "two open each; Staff's are both overdue");
        Int(owners, "openActions").Should().Be(4, "A1 once, though it has two owners");
        (Int(rows[0], "open"), Int(rows[0], "overdue"), Int(rows[1], "open"), Int(rows[1], "overdue")).Should().Be((2, 2, 2, 1),
            "A1 is shared and counts for each");
        (Str(rows[0], "departmentKey"), Int(rows[0], "otherDepartments")).Should().Be((o.D1.ToString(), 1),
            "one in each department: the first by name, and one more");
        Int(owners, "maxOpen").Should().Be(2);

        var sources = DataOf(batch, "office.actions-by-source")!;
        Arr(sources, "bars").Select(b => Int(b, "count")).Should().Equal([1, 1, 2, 0], "open: A1 meeting, A2 e-mail, A3 and A4 manual");

        var weeks = DataOf(batch, "office.actions-closed-per-week")!;
        (Int(weeks, "onTime"), Int(weeks, "late"), Int(weeks, "notJudged")).Should().Be((1, 1, 1),
            "the closure before the reliable day is named, not judged");
        var current = Arr(weeks, "rows").Last()!;
        current["isCurrent"]!.GetValue<bool>().Should().BeTrue();
        Int(current, "onTime").Should().Be(1, "closed today, this week");

        var tracker = DataOf(batch, "office.actions-tracker")!;
        (Int(tracker, "total"), Int(tracker, "open"), Int(tracker, "overdue")).Should().Be((9, 4, 2),
            "every office action the viewer sees, any status");
        (Str(tracker, "defaultView"), Int(tracker, "pageSize")).Should().Be(("table", 10));
        Arr(tracker, "owners").Select(x => Str(x, "userId")).Should().BeEquivalentTo([o.Staff.UserId, o.Dept.UserId]);
        var facts = Arr(tracker, "items").ToDictionary(Id);
        facts.Keys.Should().BeEquivalentTo([o.A1, o.A2, o.A3, o.A4, o.DoneOnTime, o.DoneLate, o.DoneNobody, o.DoneEarly, o.Cancelled]);
        (Int(facts[o.A1], "daysOverdue"), Str(facts[o.A1], "departmentKey")).Should().Be((3, o.D1.ToString()));
        facts[o.A1]!["lastUpdateAt"].Should().NotBeNull("a submitted update");
        facts[o.A3]!["lastUpdateAt"].Should().BeNull("a draft is no update");
        facts[o.A1]!["hasExtensionRequest"]!.GetValue<bool>().Should().BeTrue();
        Str(facts[o.A4], "departmentKey").Should().Be("other", "the office's own standalone item");

        var body = batch.ToJsonString();
        foreach (var hidden in new[] { $"Secret {o.N}", $"Vault {o.N}", o.InVault.ToString(), o.Vault.ToString(), o.Outsider.ToString() })
            body.Should().NotContain(hidden);
    }

    [Fact]
    public async Task For_a_viewer_of_part_of_the_office_the_figures_cover_only_that_part()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Dept.UserId, Keys, configs: Periods(o));
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Dept);

        (await CheckAllAsync(dash, ids, o.Dept, batch, o.O)).Should().BeGreaterThan(20);

        Arr(DataOf(batch, "office.actions-tracker"), "items").Select(Id).Should().BeEquivalentTo(
            [o.A1, o.A4, o.DoneOnTime, o.DoneLate, o.DoneNobody, o.DoneEarly, o.Cancelled], "workspace Two is not theirs");
        Int(DataOf(batch, "office.actions-stats"), "extensionRequests").Should().Be(1);
        batch.ToJsonString().Should().NotContain(o.W2.ToString()).And.NotContain(o.D2.ToString()).And.NotContain(o.A2.ToString());
    }

    [Fact]
    public async Task Under_a_department_every_figure_equals_its_list()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, Keys, configs: Periods(o));

        foreach (var (dept, expected) in new[] { (o.D1, new[] { o.A1, o.DoneOnTime, o.DoneEarly, o.Cancelled }), (o.D2, new[] { o.A2, o.A3 }) })
        {
            var context = $"&departmentId={dept}";
            var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}{context}", o.Exec);
            (await CheckAllAsync(dash, ids, o.Exec, batch, o.O, context)).Should().BeGreaterThan(15, $"department {dept}");
            Arr(DataOf(batch, "office.actions-tracker"), "items").Select(Id).Should().BeEquivalentTo(expected, $"department {dept}");
        }
    }

    // ── Hidden = unknown ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_hidden_department_or_office_is_answered_exactly_like_one_that_does_not_exist()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Dept.UserId, Keys);

        async Task<string> Widgets(string query) =>
            (await GetAsync($"/api/dashboards/{dash}/data?{query}", o.Dept))["widgets"]!.ToJsonString();

        (await Widgets($"workspaceId={o.O}&departmentId={o.D2}")).Should().Be(await Widgets($"workspaceId={o.O}&departmentId={Guid.NewGuid()}"));
        (await Widgets($"workspaceId={o.Vault}")).Should().Be(await Widgets($"workspaceId={Guid.NewGuid()}"));
        (await Widgets($"workspaceId={o.W2}")).Should().Be(await Widgets($"workspaceId={Guid.NewGuid()}"));

        foreach (var key in Keys)
        {
            var url = $"/api/dashboards/{dash}/widgets/{ids[key]}";
            (await GetAsync($"{url}/data?workspaceId={o.Vault}", o.Dept)).ToJsonString()
                .Should().Be((await GetAsync($"{url}/data?workspaceId={Guid.NewGuid()}", o.Dept)).ToJsonString(), key);
            (await GetAsync($"{url}/items?workspaceId={o.Vault}&createdByOfficeOf={o.Vault}", o.Dept)).ToJsonString()
                .Should().Be((await GetAsync($"{url}/items?workspaceId={o.W2}&createdByOfficeOf={o.W2}", o.Dept)).ToJsonString(), key);
            (await GetAsync($"{url}/items?workspaceId={o.O}&createdByOfficeOf={o.O}&assigneeId={o.Staff.UserId}&departmentId={o.D2}", o.Dept))
                .ToJsonString().Should().Be((await GetAsync(
                    $"{url}/items?workspaceId={o.O}&createdByOfficeOf={o.O}&assigneeId={o.Staff.UserId}&departmentId={Guid.NewGuid()}", o.Dept))
                    .ToJsonString(), key);
        }
    }

    [Fact]
    public async Task Several_workspaces_offered_and_none_chosen_ask_for_a_choice_with_no_figures()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Exec.UserId, Keys);
        var batch = await GetAsync($"/api/dashboards/{dash}/data", o.Exec);

        foreach (var key in Keys)
        {
            var data = DataOf(batch, key)!;
            Str(data, "state").Should().Be("ChooseWorkspace", key);
            data["officeWorkspaceId"].Should().BeNull(key);
        }
        Arr(DataOf(batch, "office.actions-tracker"), "items").Should().BeEmpty();
        Arr(DataOf(batch, "office.actions-by-owner"), "owners").Should().BeEmpty();
    }

    // ── Settings and measures ────────────────────────────────────────────────

    [Fact]
    public async Task The_settings_of_Appendix_A_shape_each_widget()
    {
        var o = await BuildOfficeAsync();
        var configs = Periods(o);
        var days = (DateTime.UtcNow.Date - o.ReliableFrom).Days + 10;
        configs["office.actions-stats"] = $$"""{"tiles":["extensions","open"],"onTimeTarget":50,"daysTarget":30,"periodDays":{{days}}}""";
        configs["office.actions-tracker"] = """{"view":"board","columns":["status","id"],"pageSize":5,"showNew":false,"showExport":false}""";
        configs["office.actions-by-owner"] = """{"topN":1}""";
        configs["office.actions-by-source"] = """{"count":"period","periodDays":7}""";
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, Keys, configs: configs);
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);
        (await CheckAllAsync(dash, ids, o.Exec, batch, o.O)).Should().BeGreaterThan(20);

        var stats = DataOf(batch, "office.actions-stats")!;
        Arr(stats, "tiles").Select(t => t!.GetValue<string>()).Should().Equal("extensions", "open");
        stats["onTimeMeetsTarget"]!.GetValue<bool>().Should().BeTrue("50 % meets a 50 % target");
        stats["daysMeetsTarget"]!.GetValue<bool>().Should().BeTrue("29.3 days meets 30");

        var tracker = DataOf(batch, "office.actions-tracker")!;
        (Str(tracker, "defaultView"), Int(tracker, "pageSize")).Should().Be(("board", 5));
        Arr(tracker, "columns").Select(c => c!.GetValue<string>()).Should().Equal("status", "id");
        (tracker["showNewAction"]!.GetValue<bool>(), tracker["showExport"]!.GetValue<bool>()).Should().Be((false, false));

        var owners = DataOf(batch, "office.actions-by-owner")!;
        (Arr(owners, "owners").Count, Int(owners, "ownerCount")).Should().Be((1, 2));

        var sources = DataOf(batch, "office.actions-by-source")!;
        Str(sources, "count").Should().Be("period");
        Int(sources, "total").Should().Be(0, "every office action was created 30 days ago, before a 7-day period");
    }

    [Fact]
    public async Task The_W4_measures_are_only_for_the_W4_widgets_and_closed_per_week_lists_over_its_weeks()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, [.. Keys, "office.actions-by-department"]);
        async Task<(HttpStatusCode, string?)> Ask(string key, string query)
        {
            var response = await SendAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{ids[key]}/items?workspaceId={o.O}&{query}", o.Exec);
            var body = await response.Content.ReadAsStringAsync();
            return (response.StatusCode, JsonNode.Parse(body)?["message"]?.GetValue<string>());
        }

        var other = await Ask("office.actions-by-department", "measure=extensionRequest");
        other.Item1.Should().Be(HttpStatusCode.BadRequest);
        other.Item2.Should().StartWith("\"extensionRequest\" is not a measure.").And.NotContain("created");
        var noPeriod = await Ask("office.actions-tracker", "measure=created");
        noPeriod.Should().Be((HttpStatusCode.BadRequest, "Widget \"office.actions-tracker\" has no period, so it lists no measure."));
        (await Ask("office.actions-by-owner", "measure=onTime")).Item2.Should().Be(
            "Widget \"office.actions-by-owner\" has no period, so it lists no measure.");
        var unknown = await Ask("office.actions-stats", "measure=Created");
        unknown.Item1.Should().Be(HttpStatusCode.BadRequest);
        unknown.Item2.Should().StartWith("\"Created\" is not a measure.").And.Contain("extensionRequest");

        (await Ask("office.actions-closed-per-week", "measure=onTime")).Item1.Should().Be(HttpStatusCode.OK);
        (await Ask("office.actions-stats", "measure=extensionRequest")).Item1.Should().Be(HttpStatusCode.OK);
        (await Ask("office.actions-by-source", "measure=created")).Item1.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task The_trackers_last_update_is_the_latest_submitted_and_an_actual_end_window_holds_both_its_days()
    {
        var o = await BuildOfficeAsync();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ActionItemUpdates.Add(new ActionItemUpdate   // an earlier submitted update on A1: not its last
            {
                Id = Guid.NewGuid(), ActionItemId = o.A1, Content = "Earlier", AuthorUserId = o.Staff.UserId,
                Status = ActionItemUpdateStatus.Submitted, SubmittedAt = DateTime.UtcNow.AddDays(-3), CreatedAt = DateTime.UtcNow.AddDays(-3),
            });
            await db.SaveChangesAsync();
        }
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, Keys, configs: Periods(o));
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);

        var a1 = Arr(DataOf(batch, "office.actions-tracker"), "items").Single(i => Id(i) == o.A1)!;
        a1["lastUpdateAt"]!.GetValue<DateTime>().Should().BeCloseTo(DateTime.UtcNow.AddHours(-2), TimeSpan.FromMinutes(5),
            "the update submitted two hours ago, not the one three days ago");

        var today = DateTime.UtcNow.Date;
        async Task<Guid[]> Closed(DateTime from, DateTime to) =>
            Arr(await GetAsync($"/api/dashboards/{dash}/widgets/{ids["office.actions-closed-per-week"]}/items?pageSize=50"
                    + $"&workspaceId={o.O}&createdByOfficeOf={o.O}&actualEndFrom={from:yyyy-MM-dd}&actualEndTo={to:yyyy-MM-dd}", o.Exec),
                "items").Select(Id).ToArray();

        (await Closed(today, today)).Should().BeEquivalentTo([o.DoneOnTime], "closed today: the window's first and last day");
        (await Closed(today.AddDays(-1), today.AddDays(-1))).Should().BeEquivalentTo([o.DoneLate, o.DoneNobody]);
        (await Closed(today.AddDays(-1), today)).Should().BeEquivalentTo([o.DoneOnTime, o.DoneLate, o.DoneNobody]);
        (await Closed(today.AddDays(1), today.AddDays(7))).Should().BeEmpty();
    }

    [Fact]
    public async Task The_trackers_sort_due_is_planned_end_then_id_across_pages()
    {
        var o = await BuildOfficeAsync();
        var day = DateTime.UtcNow.Date.AddDays(40);
        // Three office actions due the same day, made in the reverse order of their ids: the largest id made first.
        var tied = Enumerable.Range(0, 3).Select(_ => Guid.NewGuid()).OrderByDescending(g => g).ToArray();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var made = DateTime.UtcNow.AddDays(-1);
            for (var i = 0; i < tied.Length; i++)
            {
                db.ActionItems.Add(new ActionItem
                {
                    Id = tied[i], ActionId = $"ACT-W4-{o.N}-T{i}", Title = $"Tied {i} {o.N}", Description = "", WorkspaceId = o.O,
                    IsStandalone = true, Status = ActionStatus.ToDo, Priority = ActionPriority.Medium, DueDate = day,
                    CreatedAt = made.AddMinutes(i), UpdatedAt = made.AddMinutes(i), CreatedByUserId = o.Vp.UserId, Source = ActionSource.Manual,
                });
                await db.SaveChangesAsync();
            }
        }
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, Keys);
        var url = $"/api/dashboards/{dash}/widgets/{ids["office.actions-tracker"]}/items?workspaceId={o.O}&createdByOfficeOf={o.O}"
                  + "&openOnly=true&sortBy=due&sortDescending=false";

        var rows = Arr(await GetAsync($"{url}&pageSize=50", o.Exec), "items").Select(Id).ToList();
        Guid[] expected = [o.A1, o.A2, o.A3, o.A4, .. tied.OrderBy(g => g)];
        rows.Should().Equal(expected,
            "A1 (due 3 days ago), A2 (2 days ago), A3 (in 3 days), A4 (in 20), then the three due the same day by id — not by creation");

        var paged = new List<Guid>();
        for (var page = 1; page <= 4; page++)
            paged.AddRange(Arr(await GetAsync($"{url}&pageSize=2&pageNumber={page}", o.Exec), "items").Select(Id));
        paged.Should().Equal(expected, "pages of two give the same order, every row once");
    }

    [Fact]
    public async Task The_W4_widgets_are_on_no_system_dashboard()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.DashboardWidgets.AsNoTracking()
                .Where(w => Keys.Contains(w.WidgetKey) && w.Dashboard.IsSystem).CountAsync())
            .Should().Be(0, "W-6 places them");
        SystemDashboards.All.SelectMany(d => d.Widgets).Select(w => w.Key).Should().NotIntersectWith(Keys);
    }
}
