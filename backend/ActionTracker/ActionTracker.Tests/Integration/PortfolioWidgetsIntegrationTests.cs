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
/// WO-2026-12 W-1 — the six portfolio overview widgets through the real pipeline, on an office with departments:
/// <list type="bullet">
/// <item>every figure equals the list its drill-down opens (<see cref="PortfolioFigureChecks"/>), for a viewer who sees the
/// whole office and one who sees part of it, with and without a department chosen;</item>
/// <item>a project, item or workspace the viewer cannot see is in no figure, and a hidden workspace or department is answered
/// exactly like one that does not exist;</item>
/// <item>office actions = items created by a VP holder or listed office staff who is an admin / member of the office (AM-2);</item>
/// <item>the settings of Appendix A; "vs plan" = Actions done against the planned % (AM-11); the trend from F-7's snapshots.</item>
/// </list>
/// </summary>
public class PortfolioWidgetsIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public PortfolioWidgetsIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private sealed class Office
    {
        public string N = "";
        public Session Exec = null!, Dept = null!, Vp = null!, Staff = null!, Outsider = null!;
        public Guid O, W1, W2, Vault, D1, D2;
        public Guid P1, P2, P3, P4, PVault, PDone, Decision, Gate, Key, Plain;
    }

    private async Task<Office> BuildOfficeAsync()
    {
        var n = Unique();
        var o = new Office { N = n };
        o.Exec     = await SignInAsync($"w1.exec.{n}", AppRoles.Admin);
        o.Dept     = await SignInAsync($"w1.dept.{n}", AppRoles.ProjectManager);
        o.Vp       = await SignInAsync($"w1.vp.{n}", AppRoles.VP);
        o.Staff    = await SignInAsync($"w1.staff.{n}", AppRoles.TeamMember);
        o.Outsider = await SignInAsync($"w1.out.{n}", AppRoles.TeamMember);
        var vaultMember = await SignInAsync($"w1.vault.{n}", AppRoles.TeamMember);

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
                Id = Guid.NewGuid(), Title = $"{title} {n}", OrganizationUnit = "W1", OrgUnitId = unit, IsPrivate = isPrivate,
                CreatedAt = DateTime.UtcNow,
            };
            foreach (var a in admins ?? []) ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = ws.Id, AdminUserId = a, AdminUserName = a });
            foreach (var m in members) ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = m, UserName = m });
            db.Workspaces.Add(ws);
            return ws;
        }
        o.O     = Ws("Office", root.Id, false, [o.Vp.UserId, o.Staff.UserId, o.Dept.UserId], [o.Exec.UserId]).Id;
        o.W1    = Ws("One", d1.Id, false, [o.Dept.UserId, o.Outsider.UserId]).Id;
        o.W2    = Ws("Two", d2.Id, false, []).Id;
        o.Vault = Ws("Vault", d2.Id, true, [vaultMember.UserId]).Id;
        db.WorkspaceOfficeStaff.Add(new WorkspaceOfficeStaff { WorkspaceId = o.O, UserId = o.Staff.UserId, AddedAt = DateTime.UtcNow });

        Project Proj(Guid ws, string name, ProjectType type, ProjectStatus status, DateTime end, DateTime? baselineEnd, string? lead = null)
        {
            var p = new Project
            {
                Id = Guid.NewGuid(), ProjectCode = $"PRJ-W1-{n}-{name}", Name = $"{name} {n}", WorkspaceId = ws, ProjectType = type,
                Status = status, Priority = ActionPriority.Medium, ProjectManagerUserId = lead ?? o.Exec.UserId,
                PlannedStartDate = today.AddDays(-60), PlannedEndDate = end,
                BaselinePlannedStartDate = baselineEnd is null ? null : today.AddDays(-60), BaselinePlannedEndDate = baselineEnd,
                IsBaselined = baselineEnd != null, CreatedAt = DateTime.UtcNow,
            };
            db.Projects.Add(p);
            return p;
        }
        var p1 = Proj(o.W1, "Red", ProjectType.Strategic, ProjectStatus.Active, today.AddDays(40), today.AddDays(20));   // weeks behind: Red
        var p2 = Proj(o.W1, "Even", ProjectType.Operational, ProjectStatus.Active, today.AddDays(30), today.AddDays(30));
        var p3 = Proj(o.W2, "Two", ProjectType.Operational, ProjectStatus.OnHold, today.AddDays(30), today.AddDays(25));
        var p4 = Proj(o.O, "Own", ProjectType.Strategic, ProjectStatus.Active, today.AddDays(50), null);                 // no baseline
        // The vault's project is led by its member: a lead PM sees their project even in a private workspace (P-2).
        var pv = Proj(o.Vault, "Secret", ProjectType.Strategic, ProjectStatus.Active, today.AddDays(40), today.AddDays(10), vaultMember.UserId);
        var pd = Proj(o.W2, "Finished", ProjectType.Operational, ProjectStatus.Completed, today.AddDays(-5), today.AddDays(-5));
        (o.P1, o.P2, o.P3, o.P4, o.PVault, o.PDone) = (p1.Id, p2.Id, p3.Id, p4.Id, pv.Id, pd.Id);

        Milestone Ms(Project p, string name, MilestoneStatus status, int dueInDays, bool gate = false, bool key = false)
        {
            var m = new Milestone
            {
                Id = Guid.NewGuid(), MilestoneCode = $"MS-W1-{n}-{name}", Name = $"{name} {n}", ProjectId = p.Id, Status = status,
                PlannedStartDate = today.AddDays(-30), PlannedDueDate = today.AddDays(dueInDays),
                BaselinePlannedDueDate = p.IsBaselined ? today.AddDays(dueInDays) : null, IsGate = gate, IsKeyMilestone = key,
            };
            db.Milestones.Add(m);
            return m;
        }
        o.Gate  = Ms(p1, "gate", MilestoneStatus.NotStarted, 10, gate: true).Id;
        o.Key   = Ms(p1, "key", MilestoneStatus.InProgress, -5, key: true).Id;
        o.Plain = Ms(p2, "plain", MilestoneStatus.NotStarted, 15).Id;
        Ms(p3, "two-gate", MilestoneStatus.NotStarted, 20, gate: true);
        Ms(pv, "secret-gate", MilestoneStatus.NotStarted, 5, gate: true);

        var decision = new ProjectDecision
        {
            Id = Guid.NewGuid(), ProjectId = p1.Id, DecisionCode = "DEC-001", Title = $"Choose the vendor {n}",
            DecisionOwnerUserId = o.Exec.UserId, RaisedByUserId = o.Exec.UserId, RaisedAt = today.AddDays(-20),
        };
        db.ProjectDecisions.Add(decision);
        db.ProjectDecisions.Add(new ProjectDecision
        {
            Id = Guid.NewGuid(), ProjectId = pv.Id, DecisionCode = "DEC-001", Title = $"Vault decision {n}",
            DecisionOwnerUserId = vaultMember.UserId, RaisedByUserId = vaultMember.UserId, RaisedAt = today.AddDays(-30),
        });
        // A decision still pending on the completed project: the project has no RAG, so it counts in no tile.
        db.ProjectDecisions.Add(new ProjectDecision
        {
            Id = Guid.NewGuid(), ProjectId = pd.Id, DecisionCode = "DEC-001", Title = $"Finished decision {n}",
            DecisionOwnerUserId = o.Exec.UserId, RaisedByUserId = o.Exec.UserId, RaisedAt = today.AddDays(-1),
        });
        o.Decision = decision.Id;
        db.ProjectStatusUpdates.Add(new ProjectStatusUpdate
        {
            Id = Guid.NewGuid(), ProjectId = p1.Id, ReportDate = today.AddDays(-2), HeadlineIssue = $"Vendor slipped {n}",
            AskOfSponsor = $"Approve the budget {n}", Status = ProjectStatusUpdateStatus.Submitted, SubmittedAt = today.AddDays(-2),
            AuthorUserId = o.Exec.UserId,
        });
        db.ProjectRisks.AddRange(
            new ProjectRisk { Id = Guid.NewGuid(), RiskCode = "RISK-001", Title = $"Supplier {n}", ProjectId = p1.Id, Status = RiskStatus.Open, RiskRating = RiskRating.High, RiskScore = 12 },
            new ProjectRisk { Id = Guid.NewGuid(), RiskCode = "RISK-001", Title = $"Vault risk {n}", ProjectId = pv.Id, Status = RiskStatus.Open, RiskRating = RiskRating.Critical, RiskScore = 25 });

        // Last week P1 was Green and on its baseline: its department is worse now (F-7).
        db.ProjectSnapshots.Add(new ProjectSnapshot
        {
            Id = Guid.NewGuid(), ProjectId = p1.Id, SnapshotDate = SnapshotRules.PreviousWeekEnding(today), PercentComplete = 10,
            Rag = PortfolioRules.RagGreen, PlannedEndDate = today.AddDays(20), VarianceWorkingDays = 0,
        });

        var minute = 0;
        void Item(Guid ws, Project? project, string title, string creator, ActionStatus status, int dueInDays, int createdDaysAgo,
            int? actualEndDaysAgo = null, bool assigned = true)
        {
            var created = today.AddDays(-createdDaysAgo).AddMinutes(++minute);
            var a = new ActionItem
            {
                Id = Guid.NewGuid(), ActionId = $"ACT-W1-{n}-{minute}", Title = $"{title} {n}", Description = "",
                WorkspaceId = ws, ProjectId = project?.Id, IsStandalone = project is null, Status = status,
                Priority = ActionPriority.Medium, DueDate = today.AddDays(dueInDays), CreatedAt = created, UpdatedAt = created,
                CreatedByUserId = creator, ActualEndDate = actualEndDaysAgo is { } e ? today.AddDays(-e) : null,
                Progress = status == ActionStatus.Done ? 100 : 0,
            };
            if (assigned) a.Assignees.Add(new ActionItemAssignee { ActionItemId = a.Id, UserId = o.Dept.UserId });
            db.ActionItems.Add(a);
        }
        Item(o.W1, null, "VP overdue in One",      o.Vp.UserId,       ActionStatus.ToDo,       -3, 40);
        Item(o.W2, null, "Staff this week in Two", o.Staff.UserId,    ActionStatus.InProgress,  3,  2);
        Item(o.O,  null, "VP old in the office",   o.Vp.UserId,       ActionStatus.ToDo,       20, 70);
        Item(o.W2, p3,   "Staff overdue on Two",   o.Staff.UserId,    ActionStatus.ToDo,       -2, 10);
        Item(o.W1, p1,   "VP closed late",         o.Vp.UserId,       ActionStatus.Done,       -2, 20, actualEndDaysAgo: 1);
        Item(o.W1, p2,   "VP closed on time",      o.Vp.UserId,       ActionStatus.Done,        1, 20, actualEndDaysAgo: 5);
        Item(o.W1, null, "VP closed unassigned",   o.Vp.UserId,       ActionStatus.Done,       -1, 20, actualEndDaysAgo: 2, assigned: false);
        Item(o.W1, null, "Not an office action",   o.Outsider.UserId, ActionStatus.ToDo,       -4,  5);
        Item(o.Vault, pv, "VP in the vault",       o.Vp.UserId,       ActionStatus.ToDo,       -6,  6);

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

    private async Task<int> CheckAllAsync(Guid dashboard, Dictionary<string, Guid> ids, Session s, JsonNode batch, Guid office, string context = "")
    {
        var n = 0;
        foreach (var key in PortfolioFigureChecks.Keys)
            n += await PortfolioFigureChecks.CheckAsync(key, DataOf(batch, key), async (k, query) =>
                Int(await GetAsync($"/api/dashboards/{dashboard}/widgets/{ids[k]}/items?pageSize=1&workspaceId={office}{context}&{query}", s),
                    "totalCount"));
        return n;
    }

    // ── Figure = list, and only what the viewer sees ─────────────────────────

    [Fact]
    public async Task For_a_viewer_of_the_whole_office_every_figure_equals_its_list_and_hidden_rows_count_nowhere()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, PortfolioFigureChecks.Keys);
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);

        (await CheckAllAsync(dash, ids, o.Exec, batch, o.O)).Should().BeGreaterThan(40);

        var stats = DataOf(batch, "portfolio.stats")!;
        Str(stats, "state").Should().Be("Ready");
        stats["officeWorkspaceId"]!.GetValue<Guid>().Should().Be(o.O);
        Arr(stats, "projects").Select(p => p!["id"]!.GetValue<Guid>()).Should().BeEquivalentTo([o.P1, o.P2, o.P3, o.P4],
            "the projects with a RAG: not the completed one, not the private workspace's");
        (Int(stats, "strategic"), Int(stats, "operational")).Should().Be((2, 2));
        Int(stats, "red").Should().BeGreaterThanOrEqualTo(1, "P1 is weeks behind its baseline");
        (Int(stats, "officeActionsOpen"), Int(stats, "officeActionsOverdue"), Int(stats, "officeActionsDueThisWeek")).Should().Be((4, 2, 1),
            "VP and listed staff of the office; not the outsider's item, not the vault's");
        (Int(stats, "decisionsPending"), Int(stats, "decisionsOld"), Int(stats, "highRisks")).Should().Be((1, 1, 1),
            "P1's decision and risk — not the completed project's decision, not the vault's");
        (Int(stats, "compared"), Int(stats, "withoutBaseline")).Should().Be((3, 1), "P4 has no baseline");

        var office = DataOf(batch, "office.actions-by-department")!;
        var total = office["total"]!;
        (Int(total, "open"), Int(total, "overdue"), Int(total, "closedOnTime"), Int(total, "closedLate")).Should().Be((4, 2, 1, 1),
            "the unassigned closed item is completed but not judged (D-5)");
        Arr(office, "departments").Select(d => (Str(d, "name"), Int(d, "open"))).Should().Equal(
            ($"Dept One {o.N}", 1), ($"Dept Two {o.N}", 2), ($"Office {o.N}", 1));
        Arr(office, "ageing").Select(b => Int(b, "count")).Should().Equal(1, 1, 1, 1);

        var gates = DataOf(batch, "portfolio.upcoming-gates")!;
        Arr(gates, "milestones").Select(m => m!["id"]!.GetValue<Guid>()).Take(2).Should().Equal([o.Key, o.Gate], "overdue first");
        Int(gates, "overdue").Should().Be(1);

        var body = batch.ToJsonString();
        foreach (var hidden in new[] { $"Secret {o.N}", $"Vault {o.N}", $"Vault decision {o.N}", $"Vault risk {o.N}", $"secret-gate {o.N}",
                                       o.Vault.ToString(), o.PVault.ToString() })
            body.Should().NotContain(hidden);
        body.Should().NotContain("timeCompletion", "Completion is never compared with plan (AM-11)");
    }

    [Fact]
    public async Task For_a_viewer_of_part_of_the_office_the_figures_cover_only_that_part()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Dept.UserId, PortfolioFigureChecks.Keys);
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Dept);

        (await CheckAllAsync(dash, ids, o.Dept, batch, o.O)).Should().BeGreaterThan(20);

        var stats = DataOf(batch, "portfolio.stats")!;
        Arr(stats, "projects").Select(p => p!["id"]!.GetValue<Guid>()).Should().BeEquivalentTo([o.P1, o.P2, o.P4], "workspace Two is not theirs");
        Int(stats, "officeActionsOpen").Should().Be(2, "the office's own item and the one in workspace One");
        Arr(DataOf(batch, "portfolio.department-health"), "departments").Select(d => Str(d, "name"))
            .Should().Equal($"Dept One {o.N}", $"Office {o.N}");
        batch.ToJsonString().Should().NotContain($"Two {o.N}").And.NotContain(o.W2.ToString()).And.NotContain(o.D2.ToString());
    }

    [Fact]
    public async Task A_department_chosen_narrows_every_figure_and_its_list_alike()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, PortfolioFigureChecks.Keys);
        var context = $"&departmentId={o.D2}";
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}{context}", o.Exec);

        var stats = DataOf(batch, "portfolio.stats")!;
        Arr(stats, "projects").Select(p => p!["id"]!.GetValue<Guid>()).Should().Equal(o.P3);
        (Int(stats, "officeActionsOpen"), Int(stats, "officeActionsOverdue")).Should().Be((2, 1));
        foreach (var key in new[] { "portfolio.stats", "portfolio.attention", "portfolio.type-split", "portfolio.upcoming-gates" })
            await PortfolioFigureChecks.CheckAsync(key, DataOf(batch, key), async (k, query) =>
                Int(await GetAsync($"/api/dashboards/{dash}/widgets/{ids[k]}/items?pageSize=1&workspaceId={o.O}{context}&{query}", o.Exec),
                    "totalCount"));
    }

    // ── Hidden = unknown ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_hidden_department_or_office_is_answered_exactly_like_one_that_does_not_exist()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Dept.UserId, PortfolioFigureChecks.Keys);

        async Task<string> Widgets(string query) =>
            (await GetAsync($"/api/dashboards/{dash}/data?{query}", o.Dept))["widgets"]!.ToJsonString();

        // Department Two holds no project the viewer sees; the private vault is not theirs.
        (await Widgets($"workspaceId={o.O}&departmentId={o.D2}")).Should().Be(await Widgets($"workspaceId={o.O}&departmentId={Guid.NewGuid()}"));
        (await Widgets($"workspaceId={o.Vault}")).Should().Be(await Widgets($"workspaceId={Guid.NewGuid()}"));
        (await Widgets($"workspaceId={o.W2}")).Should().Be(await Widgets($"workspaceId={Guid.NewGuid()}"));

        foreach (var key in PortfolioFigureChecks.Keys)
        {
            var url = $"/api/dashboards/{dash}/widgets/{ids[key]}";
            (await GetAsync($"{url}/data?workspaceId={o.Vault}", o.Dept)).ToJsonString()
                .Should().Be((await GetAsync($"{url}/data?workspaceId={Guid.NewGuid()}", o.Dept)).ToJsonString(), key);
            (await GetAsync($"{url}/items?workspaceId={o.Vault}&createdByOfficeOf={o.Vault}", o.Dept)).ToJsonString()
                .Should().Be((await GetAsync($"{url}/items?workspaceId={o.W2}&createdByOfficeOf={o.W2}", o.Dept)).ToJsonString(), key);
        }
    }

    [Fact]
    public async Task Several_workspaces_offered_and_none_chosen_ask_for_a_choice_with_no_figures()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Exec.UserId, PortfolioFigureChecks.Keys);
        var batch = await GetAsync($"/api/dashboards/{dash}/data", o.Exec);

        foreach (var key in PortfolioFigureChecks.Keys)
        {
            var data = DataOf(batch, key)!;
            Str(data, "state").Should().Be("ChooseWorkspace", key);
            Str(data, "message").Should().NotBeNullOrEmpty(key);
            data["officeWorkspaceId"].Should().BeNull(key);
        }
        Int(DataOf(batch, "portfolio.stats"), "activeProjects").Should().Be(0);
    }

    // ── Settings, trend, attention ───────────────────────────────────────────

    [Fact]
    public async Task The_settings_of_Appendix_A_shape_each_widget()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Exec.UserId, PortfolioFigureChecks.Keys, configs: new()
        {
            ["portfolio.stats"]              = """{"tiles":["doneVsPlan","active"]}""",
            ["portfolio.department-health"]  = """{"columns":["trend","rag"],"showOther":false}""",
            ["portfolio.attention"]          = """{"includeAmber":false}""",
            ["portfolio.type-split"]         = """{"groupBy":"classification"}""",
            ["portfolio.upcoming-gates"]     = """{"daysAhead":7,"allMilestones":true}""",
            ["office.actions-by-department"] = """{"periodDays":7,"showAgeing":false}""",
        });
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);

        Arr(DataOf(batch, "portfolio.stats"), "tiles").Select(t => t!.GetValue<string>()).Should().Equal("doneVsPlan", "active");
        var health = DataOf(batch, "portfolio.department-health")!;
        Arr(health, "columns").Select(t => t!.GetValue<string>()).Should().Equal("trend", "rag");
        Arr(health, "departments").Should().OnlyContain(d => d!["isOther"]!.GetValue<bool>() == false);
        Arr(DataOf(batch, "portfolio.attention"), "rows").Should().OnlyContain(r => Str(r!["project"], "rag") == "Red");
        var split = DataOf(batch, "portfolio.type-split")!;
        Str(split, "groupBy").Should().Be("classification");
        Arr(split, "rows").Select(r => Str(r, "key")).Should().Equal("none");
        var gates = DataOf(batch, "portfolio.upcoming-gates")!;
        Arr(gates, "milestones").Select(m => m!["id"]!.GetValue<Guid>()).Should().Equal([o.Key],
            "seven days ahead: only the overdue key milestone; the gate in ten days and the plain one in fifteen are later");
        var office = DataOf(batch, "office.actions-by-department")!;
        (Int(office, "periodDays"), office["showAgeing"]!.GetValue<bool>()).Should().Be((7, false));
        Int(office["total"], "closedLate").Should().Be(1, "closed a day ago, inside seven days");
        Int(office["total"], "closedOnTime").Should().Be(1, "closed five days ago, inside seven days");
    }

    [Fact]
    public async Task The_trend_compares_with_last_weeks_snapshot_and_the_attention_row_names_its_issue_and_ask()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Exec.UserId, PortfolioFigureChecks.Keys);
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);

        var rows = Arr(DataOf(batch, "portfolio.department-health"), "departments");
        Str(rows.Single(r => Str(r, "key") == o.D1.ToString()), "trend").Should().Be(PortfolioWidgetRules.TrendWorse,
            "P1 was Green last week and is Red now");
        Str(rows.Single(r => Str(r, "key") == o.D2.ToString()), "trend").Should().Be(PortfolioRules.TrendNone, "no snapshot last week");

        var p1 = Arr(DataOf(batch, "portfolio.attention"), "rows").Single(r => r!["project"]!["id"]!.GetValue<Guid>() == o.P1)!;
        (Str(p1, "issueSource"), Str(p1, "issue")).Should().Be(("update", $"Vendor slipped {o.N}"));
        (Str(p1, "askSource"), Str(p1, "ask")).Should().Be(("decision", $"Choose the vendor {o.N}"));
        p1["askDecisionId"]!.GetValue<Guid>().Should().Be(o.Decision);
    }

    [Fact]
    public async Task A_trend_compares_the_same_projects_on_both_weeks()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Exec.UserId, PortfolioFigureChecks.Keys);
        var url = $"/api/dashboards/{dash}/data?workspaceId={o.O}";
        var p1 = Arr(DataOf(await GetAsync(url, o.Exec), "portfolio.stats"), "projects").Single(p => p!["id"]!.GetValue<Guid>() == o.P1)!;
        Str(p1, "rag").Should().Be(PortfolioRules.RagRed);
        var variance = p1["varianceWorkingDays"]!.GetValue<int>();

        // Last week P1 was exactly as it is now; a second red project in the same department has no last week.
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var today = DateTime.UtcNow.Date;
            var snapshot = await db.ProjectSnapshots.SingleAsync(x => x.ProjectId == o.P1);
            snapshot.Rag = PortfolioRules.RagRed;
            snapshot.VarianceWorkingDays = variance;
            db.Projects.Add(new Project
            {
                Id = Guid.NewGuid(), ProjectCode = $"PRJ-W1-{o.N}-New", Name = $"New red {o.N}", WorkspaceId = o.W1,
                ProjectType = ProjectType.Operational, Status = ProjectStatus.Active, Priority = ActionPriority.Medium,
                ProjectManagerUserId = o.Exec.UserId, PlannedStartDate = today.AddDays(-60), PlannedEndDate = today.AddDays(45),
                BaselinePlannedStartDate = today.AddDays(-60), BaselinePlannedEndDate = today.AddDays(5), IsBaselined = true,
                CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }

        var row = Arr(DataOf(await GetAsync(url, o.Exec), "portfolio.department-health"), "departments")
            .Single(r => Str(r, "key") == o.D1.ToString())!;
        Int(row, "red").Should().Be(2);
        Str(row, "trend").Should().Be(PortfolioWidgetRules.TrendSame,
            "P1 is as it was last week; the new red project has no last week to compare with");
    }

    [Fact]
    public async Task The_W1_widgets_are_on_no_system_dashboard()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.DashboardWidgets.AsNoTracking()
                .Where(w => PortfolioFigureChecks.Keys.Contains(w.WidgetKey) && w.Dashboard.IsSystem).CountAsync())
            .Should().Be(0, "W-6 places them");
        SystemDashboards.All.SelectMany(d => d.Widgets).Select(w => w.Key).Should().NotIntersectWith(PortfolioFigureChecks.Keys);
    }
}
