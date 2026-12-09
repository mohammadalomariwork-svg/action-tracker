using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 W-2 — the department view widgets (<c>portfolio.project-table</c>, <c>portfolio.baseline-vs-forecast</c>,
/// <c>office.actions-list</c>, and <c>portfolio.stats</c> under a department) through the real pipeline, on an office with
/// two departments and a private workspace:
/// <list type="bullet">
/// <item>every figure equals the list its drill-down opens (<see cref="DepartmentViewFigureChecks"/>), for a viewer of the
/// whole office and one of part of it, with and without a department chosen;</item>
/// <item>a project or item the viewer cannot see is in no row, and a hidden workspace or department is answered exactly like
/// one that does not exist;</item>
/// <item>under a department, <c>portfolio.stats</c> equals that department's row of <c>portfolio.department-health</c>, and
/// the office actions list's total equals the stats tile;</item>
/// <item>the settings of Appendix A; Completion only as its own column of the table, never against plan (AM-11).</item>
/// </list>
/// </summary>
public class DepartmentViewWidgetsIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public DepartmentViewWidgetsIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly string[] Keys = [.. DepartmentViewFigureChecks.Keys, "portfolio.stats", "portfolio.department-health"];

    private sealed class Office
    {
        public string N = "";
        public Session Exec = null!, Dept = null!, Vp = null!, Staff = null!;
        public Guid O, W1, W2, Vault, D1, D2;
        public Guid P1, P2, P3, P4, PDraft, PPending, PDone, PVault;
        public Guid Overdue3, Overdue2, ThisWeek, Old;
    }

    private async Task<Office> BuildOfficeAsync()
    {
        var n = Unique();
        var o = new Office { N = n };
        o.Exec  = await SignInAsync($"w2.exec.{n}", AppRoles.Admin);
        o.Dept  = await SignInAsync($"w2.dept.{n}", AppRoles.ProjectManager);
        o.Vp    = await SignInAsync($"w2.vp.{n}", AppRoles.VP);
        o.Staff = await SignInAsync($"w2.staff.{n}", AppRoles.TeamMember);
        var outsider    = await SignInAsync($"w2.out.{n}", AppRoles.TeamMember);
        var vaultMember = await SignInAsync($"w2.vault.{n}", AppRoles.TeamMember);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = DateTime.UtcNow.Date;

        var root = new OrgUnit { Id = Guid.NewGuid(), Name = $"Office unit {n}", Level = 2, CreatedAt = DateTime.UtcNow };
        var d1   = new OrgUnit { Id = Guid.NewGuid(), Name = $"Dept One {n}", Level = 3, ParentId = root.Id, CreatedAt = DateTime.UtcNow };
        var d2   = new OrgUnit { Id = Guid.NewGuid(), Name = $"Dept Two {n}", Level = 3, ParentId = root.Id, CreatedAt = DateTime.UtcNow };
        db.OrgUnits.AddRange(root, d1, d2);
        o.D1 = d1.Id; o.D2 = d2.Id;

        Workspace Ws(string title, Guid unit, bool isPrivate, string[] members, string[]? admins = null)
        {
            var ws = new Workspace
            {
                Id = Guid.NewGuid(), Title = $"{title} {n}", OrganizationUnit = "W2", OrgUnitId = unit, IsPrivate = isPrivate,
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

        Project Proj(Guid ws, string name, ProjectType type, ProjectStatus status, int startDaysAgo, int endInDays, int? baselineEndInDays,
            string? lead = null)
        {
            var p = new Project
            {
                Id = Guid.NewGuid(), ProjectCode = $"PRJ-W2-{n}-{name}", Name = $"{name} {n}", WorkspaceId = ws, ProjectType = type,
                Status = status, Priority = ActionPriority.Medium, ProjectManagerUserId = lead ?? o.Exec.UserId,
                PlannedStartDate = today.AddDays(-startDaysAgo), PlannedEndDate = today.AddDays(endInDays),
                BaselinePlannedStartDate = baselineEndInDays is null ? null : today.AddDays(-startDaysAgo),
                BaselinePlannedEndDate = baselineEndInDays is { } b ? today.AddDays(b) : null,
                IsBaselined = baselineEndInDays != null, CreatedAt = DateTime.UtcNow,
            };
            db.Projects.Add(p);
            return p;
        }
        var p1 = Proj(o.W1, "Red", ProjectType.Strategic, ProjectStatus.Active, 60, 40, 20);           // weeks behind: Red
        var p2 = Proj(o.W1, "Even", ProjectType.Operational, ProjectStatus.Active, 60, 30, 30);
        var p3 = Proj(o.W2, "Two", ProjectType.Operational, ProjectStatus.OnHold, 60, 30, 25);
        var p4 = Proj(o.O, "Own", ProjectType.Strategic, ProjectStatus.Active, 60, 50, null);           // no baseline
        var pDraft   = Proj(o.W1, "Draft", ProjectType.Operational, ProjectStatus.Draft, 0, 90, null);
        var pPending = Proj(o.W2, "Pending", ProjectType.Strategic, ProjectStatus.PendingApproval, 0, 80, null);
        var pDone    = Proj(o.W2, "Finished", ProjectType.Operational, ProjectStatus.Completed, 90, -5, -5);
        // The vault's project is led by its member: a lead PM sees their project even in a private workspace (P-2).
        var pv = Proj(o.Vault, "Secret", ProjectType.Strategic, ProjectStatus.Active, 60, 40, 10, vaultMember.UserId);
        (o.P1, o.P2, o.P3, o.P4, o.PDraft, o.PPending, o.PDone, o.PVault) = (p1.Id, p2.Id, p3.Id, p4.Id, pDraft.Id, pPending.Id, pDone.Id, pv.Id);

        db.Milestones.Add(new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = $"MS-W2-{n}-gate", Name = $"gate {n}", ProjectId = p1.Id, Status = MilestoneStatus.NotStarted,
            PlannedStartDate = today.AddDays(-30), PlannedDueDate = today.AddDays(10), BaselinePlannedDueDate = today.AddDays(10), IsGate = true,
        });

        var minute = 0;
        Guid Item(Guid ws, Project? project, string title, string creator, ActionStatus status, int dueInDays, string[]? assignees = null)
        {
            var created = today.AddDays(-30).AddMinutes(++minute);
            var a = new ActionItem
            {
                Id = Guid.NewGuid(), ActionId = $"ACT-W2-{n}-{minute}", Title = $"{title} {n}", Description = "",
                WorkspaceId = ws, ProjectId = project?.Id, IsStandalone = project is null, Status = status,
                Priority = ActionPriority.Medium, DueDate = today.AddDays(dueInDays), CreatedAt = created, UpdatedAt = created,
                CreatedByUserId = creator, Progress = status == ActionStatus.Done ? 100 : 0,
            };
            foreach (var u in assignees ?? []) a.Assignees.Add(new ActionItemAssignee { ActionItemId = a.Id, UserId = u });
            db.ActionItems.Add(a);
            return a.Id;
        }
        o.Overdue3 = Item(o.W1, p1, "VP overdue in One", o.Vp.UserId, ActionStatus.ToDo, -3, [o.Staff.UserId, o.Dept.UserId]);
        o.Overdue2 = Item(o.W2, p3, "Staff overdue on Two", o.Staff.UserId, ActionStatus.ToDo, -2);
        o.ThisWeek = Item(o.W2, null, "Staff this week in Two", o.Staff.UserId, ActionStatus.InProgress, 3, [o.Dept.UserId]);
        o.Old      = Item(o.O, null, "VP later in the office", o.Vp.UserId, ActionStatus.ToDo, 20);
        Item(o.W1, p1, "VP closed", o.Vp.UserId, ActionStatus.Done, -1);
        Item(o.W1, p2, "Not an office action", outsider.UserId, ActionStatus.ToDo, -4);                 // P2: 1 open, 1 overdue
        Item(o.W1, pDraft, "Draft project item", o.Exec.UserId, ActionStatus.ToDo, 30);
        Item(o.Vault, pv, "VP in the vault", o.Vp.UserId, ActionStatus.ToDo, -9);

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
    private static Guid ProjectId(JsonNode? row) => row!["project"]!["id"]!.GetValue<Guid>();

    private async Task<int> CheckAllAsync(Guid dashboard, Dictionary<string, Guid> ids, Session s, JsonNode batch, Guid office, string context = "")
    {
        var n = 0;
        foreach (var key in DepartmentViewFigureChecks.Keys)
            n += await DepartmentViewFigureChecks.CheckAsync(key, DataOf(batch, key), async (k, query) =>
                Int(await GetAsync($"/api/dashboards/{dashboard}/widgets/{ids[k]}/items?pageSize=1&workspaceId={office}{context}&{query}", s),
                    "totalCount"));
        return n;
    }

    // ── Figure = list, and only what the viewer sees ─────────────────────────

    [Fact]
    public async Task For_a_viewer_of_the_whole_office_every_figure_equals_its_list_and_hidden_rows_are_in_none()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, Keys);
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);

        (await CheckAllAsync(dash, ids, o.Exec, batch, o.O)).Should().BeGreaterThan(10);

        var table = DataOf(batch, "portfolio.project-table")!;
        Str(table, "state").Should().Be("Ready");
        Arr(table, "rows").Select(ProjectId).Should().HaveCount(4).And.BeEquivalentTo([o.P1, o.P2, o.P3, o.P4],
            "the projects with a RAG: not the Draft, Pending Approval or Completed one, not the private workspace's");
        ProjectId(Arr(table, "rows")[0]).Should().Be(o.P1, "Red first (the default sort)");
        (Str(table, "sortBy"), Int(table, "pageSize")).Should().Be(("rag", 10));
        Arr(table, "columns").Select(c => c!.GetValue<string>()).Should().Equal(
            "type", "rag", "pm", "doneVsPlan", "nextMilestone", "due", "variance", "openActions", "lastUpdate");
        var red = Arr(table, "rows").Single(r => ProjectId(r) == o.P1)!;
        (Int(red, "actionsOpen"), Int(red, "actionsOverdue")).Should().Be((1, 1));
        Str(red["nextMilestone"], "name").Should().Be($"gate {o.N}");
        var even = Arr(table, "rows").Single(r => ProjectId(r) == o.P2)!;
        (Int(even, "actionsOpen"), Int(even, "actionsOverdue")).Should().Be((1, 1), "a project's actions are all its items, not only office actions");

        var chart = DataOf(batch, "portfolio.baseline-vs-forecast")!;
        (Int(chart, "total"), Int(chart, "pastBaselineCount"), Int(chart, "withoutBaseline")).Should().Be((4, 2, 1),
            "P1 and P3 end after their baseline; P4 has none");
        ProjectId(Arr(chart, "rows")[0]).Should().Be(o.P1, "the most working days behind first");
        var first = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        Str(chart, "rangeFrom").Should().Be(new DateOnly(first.Year, first.Month, 1).AddMonths(-1).ToString("yyyy-MM-dd"));
        Str(chart, "rangeTo").Should().Be(new DateOnly(first.Year, first.Month, 1).AddMonths(8).AddDays(-1).ToString("yyyy-MM-dd"));
        Arr(chart, "rows").Single(r => ProjectId(r) == o.P4)!["baselineEndDate"].Should().BeNull();

        var list = DataOf(batch, "office.actions-list")!;
        (Int(list, "total"), Int(list, "overdue")).Should().Be((4, 2), "VP and listed staff of the office; not the outsider's, not the vault's");
        Int(list, "total").Should().Be(Int(DataOf(batch, "portfolio.stats"), "officeActionsOpen"), "the list's total is the stats tile");
        Arr(list, "rows").Select(r => r!["id"]!.GetValue<Guid>()).Should().Equal([o.Overdue3, o.Overdue2, o.ThisWeek, o.Old],
            "most days overdue first, then the earliest planned end");
        var top = Arr(list, "rows")[0]!;
        (Int(top, "daysOverdue"), Str(top, "departmentKey"), Str(top, "projectName")).Should().Be((3, o.D1.ToString(), $"Red {o.N}"));
        Int(top, "otherOwners").Should().Be(1, "two assignees: the first by name, and one more");
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var names = (await db.Users.AsNoTracking().Where(u => u.Id == o.Staff.UserId || u.Id == o.Dept.UserId).ToListAsync())
                .Select(u => u.FullName).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            names.Should().HaveCount(2).And.OnlyHaveUniqueItems();
            Str(top, "ownerName").Should().Be(names[0], "the first assignee by name is the one named");
        }
        Arr(list, "rows")[3]!["ownerName"].Should().BeNull("nobody is assigned");

        var body = batch.ToJsonString();
        foreach (var hidden in new[] { $"Secret {o.N}", $"Vault {o.N}", $"VP in the vault {o.N}", o.Vault.ToString(), o.PVault.ToString() })
            body.Should().NotContain(hidden);
        foreach (var key in new[] { "portfolio.baseline-vs-forecast", "office.actions-list", "portfolio.stats" })
            DataOf(batch, key)!.ToJsonString().Should().NotContain("timeCompletion", $"{key}: Completion is never compared with plan (AM-11)");
        Arr(table, "rows").Should().OnlyContain(r => r!["timeCompletion"] != null && r["project"]!["actionsDone"] != null,
            "the table carries Completion as its own column beside Actions done");
    }

    [Fact]
    public async Task For_a_viewer_of_part_of_the_office_the_rows_cover_only_that_part()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Dept.UserId, Keys, configs: new()
        {
            ["portfolio.project-table"] = """{"includeDraft":true}""",
        });
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Dept);

        (await CheckAllAsync(dash, ids, o.Dept, batch, o.O)).Should().BeGreaterThan(8);

        Arr(DataOf(batch, "portfolio.project-table"), "rows").Select(ProjectId).Should().BeEquivalentTo([o.P1, o.P2, o.P4, o.PDraft],
            "workspace Two is not theirs, so neither P3 nor the Pending Approval project");
        Arr(DataOf(batch, "portfolio.baseline-vs-forecast"), "projects").Select(p => p!["id"]!.GetValue<Guid>())
            .Should().BeEquivalentTo([o.P1, o.P2, o.P4]);
        Arr(DataOf(batch, "office.actions-list"), "rows").Select(r => r!["id"]!.GetValue<Guid>()).Should().Equal(o.Overdue3, o.Old);
        batch.ToJsonString().Should().NotContain($"Two {o.N}").And.NotContain(o.W2.ToString()).And.NotContain(o.D2.ToString());
    }

    [Fact]
    public async Task Under_a_department_the_stats_equal_its_health_row_and_every_figure_equals_its_list()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, Keys);
        var all = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);

        foreach (var dept in new[] { o.D1, o.D2 })
        {
            var context = $"&departmentId={dept}";
            var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}{context}", o.Exec);
            (await CheckAllAsync(dash, ids, o.Exec, batch, o.O, context)).Should().BeGreaterThan(2);

            var row = Arr(DataOf(all, "portfolio.department-health"), "departments").Single(d => Str(d, "key") == dept.ToString())!;
            var stats = DataOf(batch, "portfolio.stats")!;
            (Int(stats, "activeProjects"), Int(stats, "strategic"), Int(stats, "operational"),
             Int(stats, "red"), Int(stats, "amber"), Int(stats, "green"),
             Int(stats, "milestonesNext30"), Int(stats, "milestonesOverdue"),
             Int(stats, "officeActionsOpen"), Int(stats, "officeActionsOverdue"))
                .Should().Be((Int(row, "underWay"), Int(row, "strategic"), Int(row, "operational"),
                              Int(row, "red"), Int(row, "amber"), Int(row, "green"),
                              Int(row, "milestonesNext30"), Int(row, "milestonesOverdue"),
                              Int(row, "officeActionsOpen"), Int(row, "officeActionsOverdue")), $"department {dept}");
            Int(DataOf(batch, "office.actions-list"), "total").Should().Be(Int(stats, "officeActionsOpen"));
            Arr(DataOf(batch, "portfolio.project-table"), "rows").Select(r => Str(r!["project"], "departmentKey"))
                .Should().OnlyContain(k => k == dept.ToString());
        }

        var two = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}&departmentId={o.D2}", o.Exec);
        Arr(DataOf(two, "portfolio.project-table"), "rows").Select(ProjectId).Should().Equal(o.P3);
        Arr(DataOf(two, "office.actions-list"), "rows").Select(r => r!["id"]!.GetValue<Guid>()).Should().Equal(o.Overdue2, o.ThisWeek);
    }

    // ── Hidden = unknown ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_hidden_department_or_office_is_answered_exactly_like_one_that_does_not_exist()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Dept.UserId, DepartmentViewFigureChecks.Keys);

        async Task<string> Widgets(string query) =>
            (await GetAsync($"/api/dashboards/{dash}/data?{query}", o.Dept))["widgets"]!.ToJsonString();

        (await Widgets($"workspaceId={o.O}&departmentId={o.D2}")).Should().Be(await Widgets($"workspaceId={o.O}&departmentId={Guid.NewGuid()}"));
        (await Widgets($"workspaceId={o.Vault}")).Should().Be(await Widgets($"workspaceId={Guid.NewGuid()}"));
        (await Widgets($"workspaceId={o.W2}")).Should().Be(await Widgets($"workspaceId={Guid.NewGuid()}"));

        foreach (var key in DepartmentViewFigureChecks.Keys)
        {
            var url = $"/api/dashboards/{dash}/widgets/{ids[key]}";
            (await GetAsync($"{url}/data?workspaceId={o.Vault}", o.Dept)).ToJsonString()
                .Should().Be((await GetAsync($"{url}/data?workspaceId={Guid.NewGuid()}", o.Dept)).ToJsonString(), key);
            (await GetAsync($"{url}/items?workspaceId={o.Vault}&createdByOfficeOf={o.Vault}", o.Dept)).ToJsonString()
                .Should().Be((await GetAsync($"{url}/items?workspaceId={o.W2}&createdByOfficeOf={o.W2}", o.Dept)).ToJsonString(), key);
            (await GetAsync($"{url}/items?workspaceId={o.O}&projectId={o.PVault}", o.Dept)).ToJsonString()
                .Should().Be((await GetAsync($"{url}/items?workspaceId={o.O}&projectId={Guid.NewGuid()}", o.Dept)).ToJsonString(), key);
        }
    }

    [Fact]
    public async Task Several_workspaces_offered_and_none_chosen_ask_for_a_choice_with_no_rows()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Exec.UserId, DepartmentViewFigureChecks.Keys);
        var batch = await GetAsync($"/api/dashboards/{dash}/data", o.Exec);

        foreach (var key in DepartmentViewFigureChecks.Keys)
        {
            var data = DataOf(batch, key)!;
            Str(data, "state").Should().Be("ChooseWorkspace", key);
            data["officeWorkspaceId"].Should().BeNull(key);
            Arr(data, "rows").Should().BeEmpty(key);
        }
    }

    // ── Settings ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_settings_of_Appendix_A_shape_each_widget()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, DepartmentViewFigureChecks.Keys, configs: new()
        {
            ["portfolio.project-table"]        = """{"columns":["completion","rag","department"],"sortBy":"name","includeDraft":true,"pageSize":5}""",
            ["portfolio.baseline-vs-forecast"] = """{"monthsBack":0,"monthsAhead":1,"topN":1}""",
            ["office.actions-list"]            = """{"topN":1}""",
        });
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);
        (await CheckAllAsync(dash, ids, o.Exec, batch, o.O)).Should().BeGreaterThan(10);

        var table = DataOf(batch, "portfolio.project-table")!;
        Arr(table, "columns").Select(c => c!.GetValue<string>()).Should().Equal("completion", "rag", "department");
        (Str(table, "sortBy"), Int(table, "pageSize"), table["includeNotStarted"]!.GetValue<bool>()).Should().Be(("name", 5, true));
        var rows = Arr(table, "rows");
        rows.Select(r => Str(r!["project"], "name")).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
        rows.Select(ProjectId).Should().BeEquivalentTo([o.P1, o.P2, o.P3, o.P4, o.PDraft, o.PPending],
            "Draft and Pending Approval with the switch; never Completed");
        rows.Where(r => ProjectId(r) == o.PDraft || ProjectId(r) == o.PPending).Should()
            .OnlyContain(r => Str(r!["project"], "rag") == "", "a project not yet started has no RAG");

        var chart = DataOf(batch, "portfolio.baseline-vs-forecast")!;
        (Int(chart, "monthsBack"), Int(chart, "monthsAhead"), Arr(chart, "rows").Count, Int(chart, "total")).Should().Be((0, 1, 1, 4));
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        Str(chart, "rangeFrom").Should().Be(new DateOnly(today.Year, today.Month, 1).ToString("yyyy-MM-dd"));
        Str(chart, "rangeTo").Should().Be(new DateOnly(today.Year, today.Month, 1).AddMonths(2).AddDays(-1).ToString("yyyy-MM-dd"));

        var list = DataOf(batch, "office.actions-list")!;
        (Arr(list, "rows").Count, Int(list, "total")).Should().Be((1, 4));
    }

    [Fact]
    public async Task The_chart_says_which_span_reaches_into_its_months()
    {
        var o = await BuildOfficeAsync();
        var later = Guid.NewGuid();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var today = DateTime.UtcNow.Date;
            // Active and on its baseline, but planned wholly after this month and the next.
            db.Projects.Add(new Project
            {
                Id = later, ProjectCode = $"PRJ-W2-{o.N}-Later", Name = $"Later {o.N}", WorkspaceId = o.W1,
                ProjectType = ProjectType.Operational, Status = ProjectStatus.Active, Priority = ActionPriority.Medium,
                ProjectManagerUserId = o.Exec.UserId, PlannedStartDate = today.AddDays(120), PlannedEndDate = today.AddDays(150),
                BaselinePlannedStartDate = today.AddDays(120), BaselinePlannedEndDate = today.AddDays(150), IsBaselined = true,
                CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        var (dash, _) = await DashboardForAsync(o.Exec.UserId, ["portfolio.baseline-vs-forecast"], configs: new()
        {
            ["portfolio.baseline-vs-forecast"] = """{"monthsBack":0,"monthsAhead":1,"topN":50}""",
        });
        var chart = DataOf(await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec), "portfolio.baseline-vs-forecast")!;
        var rows = Arr(chart, "rows");
        rows.Select(ProjectId).Should().BeEquivalentTo([o.P1, o.P2, o.P3, o.P4, later]);
        bool Flag(Guid id, string name) => rows.Single(r => ProjectId(r) == id)![name]!.GetValue<bool>();

        (Flag(later, "forecastInRange"), Flag(later, "baselineInRange")).Should().Be((false, false), "both spans start after the range");
        (Flag(o.P1, "forecastInRange"), Flag(o.P1, "baselineInRange")).Should().Be((true, true), "both spans cover today");
        (Flag(o.P4, "forecastInRange"), Flag(o.P4, "baselineInRange")).Should().Be((true, false), "no baseline, nothing to draw");
    }

    [Fact]
    public async Task The_W2_widgets_are_on_no_system_dashboard()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.DashboardWidgets.AsNoTracking()
                .Where(w => DepartmentViewFigureChecks.Keys.Contains(w.WidgetKey) && w.Dashboard.IsSystem).CountAsync())
            .Should().Be(0, "W-6 places them");
        SystemDashboards.All.SelectMany(d => d.Widgets).Select(w => w.Key).Should().NotIntersectWith(DepartmentViewFigureChecks.Keys);
    }
}
