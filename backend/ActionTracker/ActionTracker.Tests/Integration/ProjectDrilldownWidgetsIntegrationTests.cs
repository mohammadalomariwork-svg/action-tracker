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
/// WO-2026-12 W-3 — the seven project drill-down widgets through the real pipeline, on an office with a department:
/// <list type="bullet">
/// <item>with a project in the context, every figure equals the list its drill-down opens (<see cref="ProjectFigureChecks"/>),
/// and the widgets agree with each other (milestones, risks and issues);</item>
/// <item>a project in a private workspace the viewer is not in — and one outside the office — is answered exactly like a
/// made-up id on the batch, the single routes and the list route; its decisions, risks and history count nowhere;</item>
/// <item>the header's flags equal what the request route answers; the settings of Appendix A; history with and without
/// snapshots; on no system dashboard (W-6).</item>
/// </list>
/// </summary>
public class ProjectDrilldownWidgetsIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public ProjectDrilldownWidgetsIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly string[] Keys = ProjectFigureChecks.Keys;

    private sealed class Office
    {
        public string N = "";
        public Session Exec = null!, Member = null!, Owner = null!, Lead = null!;
        public Guid O, W1, Vault, Elsewhere;
        public Guid P1, P2, PVault, POutside;
    }

    private async Task<Office> BuildOfficeAsync()
    {
        var n = Unique();
        var o = new Office { N = n };
        o.Exec   = await SignInAsync($"w3.exec.{n}", AppRoles.Admin);          // admin of the office: manages its projects
        o.Member = await SignInAsync($"w3.member.{n}", AppRoles.TeamMember);   // sees the office, manages nothing
        o.Owner  = await SignInAsync($"w3.owner.{n}", AppRoles.TeamMember);    // owns a decision of P1
        o.Lead   = await SignInAsync($"w3.lead.{n}", AppRoles.ProjectManager);  // P1's lead: the one a request asks
        var vaultMember = await SignInAsync($"w3.vault.{n}", AppRoles.TeamMember);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = DateTime.UtcNow.Date;

        var root = new OrgUnit { Id = Guid.NewGuid(), Name = $"W3 office unit {n}", Level = 2, CreatedAt = DateTime.UtcNow };
        var d1   = new OrgUnit { Id = Guid.NewGuid(), Name = $"W3 dept {n}", Level = 3, ParentId = root.Id, CreatedAt = DateTime.UtcNow };
        var away = new OrgUnit { Id = Guid.NewGuid(), Name = $"W3 elsewhere {n}", Level = 2, CreatedAt = DateTime.UtcNow };
        db.OrgUnits.AddRange(root, d1, away);

        Workspace Ws(string title, Guid unit, bool isPrivate, string[] members, string[]? admins = null)
        {
            var ws = new Workspace
            {
                Id = Guid.NewGuid(), Title = $"{title} {n}", OrganizationUnit = "W3", OrgUnitId = unit, IsPrivate = isPrivate,
                CreatedAt = DateTime.UtcNow,
            };
            foreach (var a in admins ?? []) ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = ws.Id, AdminUserId = a, AdminUserName = a });
            foreach (var m in members) ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = m, UserName = m });
            db.Workspaces.Add(ws);
            return ws;
        }
        o.O         = Ws("W3 Office", root.Id, false, [o.Member.UserId, o.Owner.UserId], [o.Exec.UserId]).Id;
        o.W1        = Ws("W3 One", d1.Id, false, [o.Member.UserId, o.Owner.UserId]).Id;
        o.Vault     = Ws("W3 Vault", d1.Id, true, [vaultMember.UserId]).Id;
        o.Elsewhere = Ws("W3 Elsewhere", away.Id, false, [o.Member.UserId, o.Exec.UserId]).Id;

        Project Proj(Guid ws, string name, DateTime end, DateTime? baselineEnd, string lead)
        {
            var p = new Project
            {
                Id = Guid.NewGuid(), ProjectCode = $"PRJ-W3-{n}-{name}", Name = $"{name} {n}", WorkspaceId = ws,
                ProjectType = ProjectType.Strategic, Status = ProjectStatus.Active, Priority = ActionPriority.Medium,
                ProjectManagerUserId = lead, PlannedStartDate = today.AddDays(-60), PlannedEndDate = end,
                BaselinePlannedStartDate = baselineEnd is null ? null : today.AddDays(-60), BaselinePlannedEndDate = baselineEnd,
                IsBaselined = baselineEnd != null, ActualStartDate = today.AddDays(-60), CreatedAt = DateTime.UtcNow.AddDays(-61),
            };
            db.Projects.Add(p);
            return p;
        }
        var p1 = Proj(o.W1, "Main", today.AddDays(40), today.AddDays(20), o.Lead.UserId);
        var p2 = Proj(o.O, "Fresh", today.AddDays(30), null, o.Exec.UserId);
        var pv = Proj(o.Vault, "Secret", today.AddDays(40), today.AddDays(10), vaultMember.UserId);   // P-2: its lead sees it
        var px = Proj(o.Elsewhere, "Outside", today.AddDays(40), today.AddDays(40), o.Exec.UserId);
        (o.P1, o.P2, o.PVault, o.POutside) = (p1.Id, p2.Id, pv.Id, px.Id);

        Milestone Ms(Project p, string name, MilestoneStatus status, int dueInDays, bool gate = false, bool key = false,
            bool baseline = true, bool general = false)
        {
            var m = new Milestone
            {
                Id = Guid.NewGuid(), MilestoneCode = $"MS-W3-{n}-{name}", Name = $"{name} {n}", ProjectId = p.Id, Status = status,
                PlannedStartDate = today.AddDays(-30), PlannedDueDate = today.AddDays(dueInDays),
                BaselinePlannedDueDate = baseline ? today.AddDays(dueInDays - 3) : null, IsGate = gate, IsKeyMilestone = key,
                IsGeneral = general, CompletionPercentage = status == MilestoneStatus.Completed ? 100 : 30,
                ActualCompletionDate = status == MilestoneStatus.Completed ? today.AddDays(-4) : null,
            };
            db.Milestones.Add(m);
            return m;
        }
        Ms(p1, "gate", MilestoneStatus.NotStarted, 10, gate: true);
        Ms(p1, "key", MilestoneStatus.InProgress, -5, key: true);
        Ms(p1, "done", MilestoneStatus.Completed, -6);
        Ms(p1, "added", MilestoneStatus.NotStarted, 25, baseline: false);
        Ms(p1, "general", MilestoneStatus.NotStarted, 35, general: true);
        Ms(p1, "cancelled", MilestoneStatus.Cancelled, 12);
        Ms(pv, "secret-gate", MilestoneStatus.NotStarted, 5, gate: true);

        ProjectDecision Decision(Project p, string code, string owner, int raisedDaysAgo, int? neededInDays) => new()
        {
            Id = Guid.NewGuid(), ProjectId = p.Id, DecisionCode = code, Title = $"{code} of {p.Name}",
            DecisionOwnerUserId = owner, RaisedByUserId = o.Exec.UserId, RaisedAt = today.AddDays(-raisedDaysAgo),
            NeededByDate = neededInDays is { } d ? today.AddDays(d) : null, ImpactIfLate = $"Impact {code} {n}",
        };
        db.ProjectDecisions.AddRange(
            Decision(p1, "DEC-001", o.Exec.UserId, 20, -2),       // old and overdue
            Decision(p1, "DEC-002", o.Owner.UserId, 2, 10),
            Decision(p2, "DEC-001", o.Exec.UserId, 1, null),
            Decision(pv, "DEC-001", vaultMember.UserId, 30, null));
        db.ProjectDecisions.Add(new ProjectDecision
        {
            Id = Guid.NewGuid(), ProjectId = p1.Id, DecisionCode = "DEC-003", Title = $"Decided {n}", Status = ProjectDecisionStatus.Decided,
            DecisionOwnerUserId = o.Exec.UserId, RaisedByUserId = o.Exec.UserId, RaisedAt = today.AddDays(-30), DecisionText = "Done",
        });

        db.ProjectStatusUpdates.AddRange(
            new ProjectStatusUpdate
            {
                Id = Guid.NewGuid(), ProjectId = p1.Id, ReportDate = today.AddDays(-3), Done = $"Built the <b>API</b> {n}",
                Next = $"Test it {n}", Blockers = $"None {n}", HeadlineIssue = $"Vendor slipped {n}",
                Status = ProjectStatusUpdateStatus.Submitted, SubmittedAt = today.AddDays(-3), AuthorUserId = o.Exec.UserId,
            },
            new ProjectStatusUpdate
            {
                Id = Guid.NewGuid(), ProjectId = p1.Id, ReportDate = today, Done = $"A draft {n}",
                Status = ProjectStatusUpdateStatus.Draft, AuthorUserId = o.Exec.UserId,
            });

        db.ProjectRisks.AddRange(
            new ProjectRisk { Id = Guid.NewGuid(), RiskCode = "RISK-001", Title = $"Supplier {n}", ProjectId = p1.Id, Status = RiskStatus.Open, RiskRating = RiskRating.High, RiskScore = 12, Kind = RiskKind.Risk, MitigationPlan = $"Second supplier {n}" },
            new ProjectRisk { Id = Guid.NewGuid(), RiskCode = "RISK-002", Title = $"Outage {n}", ProjectId = p1.Id, Status = RiskStatus.Open, RiskRating = RiskRating.Critical, RiskScore = 20, Kind = RiskKind.Issue },
            new ProjectRisk { Id = Guid.NewGuid(), RiskCode = "RISK-003", Title = $"Closed {n}", ProjectId = p1.Id, Status = RiskStatus.Closed, RiskRating = RiskRating.Critical, RiskScore = 25 },
            new ProjectRisk { Id = Guid.NewGuid(), RiskCode = "RISK-001", Title = $"Vault risk {n}", ProjectId = pv.Id, Status = RiskStatus.Open, RiskRating = RiskRating.Critical, RiskScore = 25 });

        // Two weeks ago P1 was Amber; the vault project has a recorded week too.
        db.ProjectSnapshots.AddRange(
            new ProjectSnapshot
            {
                Id = Guid.NewGuid(), ProjectId = p1.Id, SnapshotDate = SnapshotRules.WeekEnding(today).AddDays(-14), PercentComplete = 10,
                PlannedPercent = 40, Rag = PortfolioRules.RagAmber, PlannedEndDate = today.AddDays(20),
            },
            new ProjectSnapshot
            {
                Id = Guid.NewGuid(), ProjectId = pv.Id, SnapshotDate = SnapshotRules.WeekEnding(today).AddDays(-7), PercentComplete = 5,
                Rag = PortfolioRules.RagRed, PlannedEndDate = today.AddDays(10),
            });

        var minute = 0;
        void Item(Guid ws, Project? project, string title, ActionStatus status, int dueInDays)
        {
            var created = today.AddDays(-10).AddMinutes(++minute);
            db.ActionItems.Add(new ActionItem
            {
                Id = Guid.NewGuid(), ActionId = $"ACT-W3-{n}-{minute}", Title = $"{title} {n}", Description = "",
                WorkspaceId = ws, ProjectId = project?.Id, IsStandalone = project is null, Status = status,
                Priority = ActionPriority.Medium, DueDate = today.AddDays(dueInDays), CreatedAt = created, UpdatedAt = created,
                CreatedByUserId = o.Exec.UserId, Progress = status == ActionStatus.Done ? 100 : 0,
            });
        }
        Item(o.W1, p1, "Open", ActionStatus.ToDo, 5);
        Item(o.W1, p1, "Overdue", ActionStatus.InProgress, -2);
        Item(o.W1, p1, "Done", ActionStatus.Done, -1);
        Item(o.W1, p1, "Deferred", ActionStatus.Deferred, -8);
        Item(o.W1, null, "Standalone in One", ActionStatus.ToDo, -3);   // in the department, not in the project
        Item(o.Vault, pv, "In the vault", ActionStatus.ToDo, -6);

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
    private static bool Bool(JsonNode? node, string property) => node![property]?.GetValue<bool>() == true;
    private static JsonArray Arr(JsonNode? node, string property) => node![property]!.AsArray();

    private async Task<int> CheckAllAsync(Guid dashboard, Dictionary<string, Guid> ids, Session s, JsonNode batch, Guid office)
    {
        var n = 0;
        foreach (var key in Keys)
            n += await ProjectFigureChecks.CheckAsync(key, DataOf(batch, key), async (k, query) =>
                Int(await GetAsync($"/api/dashboards/{dashboard}/widgets/{ids[k]}/items?pageSize=1&workspaceId={office}&{query}", s),
                    "totalCount"));
        return n;
    }

    // ── Figure = list ────────────────────────────────────────────────────────

    [Fact]
    public async Task With_a_project_chosen_every_figure_equals_its_list_and_the_widgets_agree()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, Keys);
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}&projectId={o.P1}", o.Exec);

        (await CheckAllAsync(dash, ids, o.Exec, batch, o.O)).Should().BeGreaterThan(15);
        foreach (var key in Keys)
        {
            Str(DataOf(batch, key), "projectState").Should().Be("Shown", key);
            DataOf(batch, key)!["project"]!["id"]!.GetValue<Guid>().Should().Be(o.P1, key);
        }

        var stats = DataOf(batch, "project.stats")!;
        (Int(stats, "milestonesTotal"), Int(stats, "milestonesDone")).Should().Be((5, 1),
            "gate, key, done, added after approval and General; not the cancelled one");
        (Int(stats, "actionsOpen"), Int(stats, "actionsOverdue")).Should().Be((2, 1), "not the done or deferred item, not the standalone one");
        (Int(stats, "activeRisks"), Int(stats, "activeIssues"), Int(stats, "highRisks")).Should().Be((1, 1, 2));
        stats["actionsDone"]!.GetValue<decimal>().Should().Be(25.0m, "1 of 4 items done (ProjectRules.Progress)");
        stats["completion"].Should().NotBeNull("Completion is its own figure");
        Bool(stats, "forecastIsActual").Should().BeFalse();

        var milestones = DataOf(batch, "project.milestones")!;
        Arr(milestones, "milestones").Count.Should().Be(Int(stats, "milestonesTotal"), "the table lists what the tile counts");
        var added = Arr(milestones, "milestones").Single(m => Str(m, "name") == $"added {o.N}")!;
        Bool(added, "addedAfterApproval").Should().BeTrue();
        added["varianceWorkingDays"].Should().BeNull();

        var risks = DataOf(batch, "project.risks-issues")!;
        Int(risks, "total").Should().Be(Int(stats, "activeRisks") + Int(stats, "activeIssues"), "the tile counts the rows listed");
        Arr(risks, "rows").Select(r => Str(r, "title")).Should().Equal($"Outage {o.N}", $"Supplier {o.N}");
        Str(Arr(risks, "rows")[1], "mitigation").Should().Be($"Second supplier {o.N}");

        var decisions = DataOf(batch, "project.decisions")!;
        Arr(decisions, "decisions").Select(d => Str(d, "code")).Should().Equal("DEC-001", "DEC-002");
        (Int(decisions, "old"), Int(decisions, "overdue")).Should().Be((1, 1));

        var latest = DataOf(batch, "project.latest-status")!;
        Str(latest, "done").Should().Be($"Built the <b>API</b> {o.N}", "the text as written — the client shows it as text");
        Str(latest, "headlineIssue").Should().Be($"Vendor slipped {o.N}", "the submitted update, never the newer draft");

        var history = DataOf(batch, "project.progress-history")!;
        Arr(history, "points").Count.Should().Be(8);
        Str(history, "historyStartsOn").Should().Be(SnapshotRules.WeekEnding(DateTime.UtcNow.Date).AddDays(-14).ToString("yyyy-MM-dd"));
        Arr(history, "points").Count(p => Bool(p, "recorded")).Should().Be(1);
    }

    [Fact]
    public async Task Without_a_project_they_ask_for_one_and_the_decisions_widget_lists_the_offices()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Exec.UserId, Keys);
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);

        (await CheckAllAsync(dash, ids, o.Exec, batch, o.O)).Should().BeGreaterThan(6);
        foreach (var key in Keys.Where(k => k != "project.decisions"))
        {
            Str(DataOf(batch, key), "projectState").Should().Be("ChooseProject", key);
            Str(DataOf(batch, key), "projectMessage").Should().Be("Choose a project.", key);
        }
        var decisions = DataOf(batch, "project.decisions")!;
        Bool(decisions, "acrossPortfolio").Should().BeTrue();
        Arr(decisions, "decisions").Select(d => (Str(d, "projectName"), Str(d, "code"))).Should().BeEquivalentTo(
            [($"Main {o.N}", "DEC-001"), ($"Main {o.N}", "DEC-002"), ($"Fresh {o.N}", "DEC-001")],
            "pending decisions of the office's projects with a RAG — not the decided one, not the vault's");
    }

    // ── Hidden = unknown ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_hidden_project_or_one_outside_the_office_is_answered_exactly_like_a_made_up_one()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Member.UserId, Keys);
        var madeUp = Guid.NewGuid();

        async Task<string> Body(string url) => (await GetAsync(url, o.Member)).ToJsonString();

        foreach (var asked in new[] { o.PVault, o.POutside })   // the vault is private; Elsewhere is the member's but outside the office
        {
            var batch = await Body($"/api/dashboards/{dash}/data?workspaceId={o.O}&projectId={asked}");
            batch.Replace(asked.ToString(), "ID").Should().Be(
                (await Body($"/api/dashboards/{dash}/data?workspaceId={o.O}&projectId={madeUp}")).Replace(madeUp.ToString(), "ID"));
            foreach (var hidden in new[] { $"Secret {o.N}", $"Vault risk {o.N}", $"DEC-001 of Secret {o.N}", $"secret-gate {o.N}",
                                           $"Outside {o.N}", o.Vault.ToString() })
                batch.Should().NotContain(hidden);
            foreach (var key in Keys)
            {
                var url = $"/api/dashboards/{dash}/widgets/{ids[key]}";
                (await Body($"{url}/data?workspaceId={o.O}&projectId={asked}")).Replace(asked.ToString(), "ID")
                    .Should().Be((await Body($"{url}/data?workspaceId={o.O}&projectId={madeUp}")).Replace(madeUp.ToString(), "ID"), key);
            }
            var stats = $"/api/dashboards/{dash}/widgets/{ids["project.stats"]}/items?workspaceId={o.O}";
            (await Body($"{stats}&projectId={asked}&openOnly=true")).Should().Be(await Body($"{stats}&projectId={madeUp}&openOnly=true"));
        }

        var decisions = DataOf(await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Member), "project.decisions")!;
        Arr(decisions, "decisions").Select(d => Str(d, "projectName")).Should().NotContain($"Secret {o.N}");
    }

    // ── Flags, settings ──────────────────────────────────────────────────────

    [Fact]
    public async Task The_headers_buttons_follow_the_server_flags_and_none_leads_to_a_403()
    {
        var o = await BuildOfficeAsync();
        foreach (var (who, manages) in new[] { (o.Exec, true), (o.Member, false) })
        {
            var (dash, _) = await DashboardForAsync(who.UserId, Keys);
            var header = DataOf(await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}&projectId={o.P1}", who), "project.header")!;
            Bool(header, "canManageItems").Should().Be(manages, who.UserId);
            Bool(header, "canRequestStatusUpdate").Should().Be(manages, who.UserId);

            var request = await StatusAsync(HttpMethod.Post, $"/api/projects/{o.P1}/status-updates/request", who);
            if (manages) request.Should().Be(HttpStatusCode.OK, "the flag was set: the request succeeds");
            else request.Should().Be(HttpStatusCode.Forbidden, "the flag was not set, and the route refuses");
        }

        // The request just made is the header's and the latest status's "last request".
        var (d, _) = await DashboardForAsync(o.Exec.UserId, Keys);
        var latest = DataOf(await GetAsync($"/api/dashboards/{d}/data?workspaceId={o.O}&projectId={o.P1}", o.Exec), "project.latest-status")!;
        latest["lastRequestAt"].Should().NotBeNull();
        Str(latest, "lastRequestedByName").Should().NotBeNullOrEmpty();

        // Decide follows canDecide: the owner of DEC-002 may, the member may not.
        var (ownerDash, _) = await DashboardForAsync(o.Owner.UserId, Keys);
        var forOwner = Arr(DataOf(await GetAsync($"/api/dashboards/{ownerDash}/data?workspaceId={o.O}&projectId={o.P1}", o.Owner),
            "project.decisions"), "decisions");
        forOwner.Select(x => (Str(x, "code"), Bool(x, "canDecide"), Bool(x, "isMine"))).Should().Equal(("DEC-001", false, false), ("DEC-002", true, true));
    }

    [Fact]
    public async Task The_settings_of_Appendix_A_shape_each_widget()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Owner.UserId, Keys, configs: new()
        {
            ["project.header"]           = """{"buttons":["assign","open"]}""",
            ["project.stats"]            = """{"tiles":["risks","doneVsPlan"]}""",
            ["project.milestones"]       = """{"keyOnly":true,"showPhase":true}""",
            ["project.progress-history"] = """{"weeks":4}""",
            ["project.decisions"]        = """{"onlyMine":true,"topN":1}""",
            ["project.risks-issues"]     = """{"kinds":["Risk"],"topN":2}""",
            ["project.latest-status"]    = """{"lines":7}""",
        });
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}&projectId={o.P1}", o.Owner);

        Arr(DataOf(batch, "project.header"), "buttons").Select(t => t!.GetValue<string>()).Should().Equal("assign", "open");
        Arr(DataOf(batch, "project.stats"), "tiles").Select(t => t!.GetValue<string>()).Should().Equal("risks", "doneVsPlan");
        Arr(DataOf(batch, "project.milestones"), "milestones").Select(m => Str(m, "name")).Should().Equal($"key {o.N}", $"gate {o.N}");
        Arr(DataOf(batch, "project.progress-history"), "points").Count.Should().Be(4);
        Arr(DataOf(batch, "project.decisions"), "decisions").Select(x => Str(x, "code")).Should().Equal("DEC-002");
        var risks = DataOf(batch, "project.risks-issues")!;
        Arr(risks, "rows").Select(r => Str(r, "kind")).Should().Equal("Risk");
        (Int(risks, "total"), Int(risks, "issues")).Should().Be((1, 0));
        Int(DataOf(batch, "project.latest-status"), "lines").Should().Be(7);

        var empty = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}&projectId={o.P2}", o.Owner);
        Str(DataOf(empty, "project.progress-history"), "historyStartsOn").Should().Be(
            SnapshotRules.WeekEnding(DateTime.UtcNow.Date).ToString("yyyy-MM-dd"), "no week recorded: the history starts this week");
    }

    [Fact]
    public async Task The_W3_widgets_are_on_no_system_dashboard()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.DashboardWidgets.AsNoTracking().Where(w => Keys.Contains(w.WidgetKey) && w.Dashboard.IsSystem).CountAsync())
            .Should().Be(0, "W-6 places them");
        SystemDashboards.All.SelectMany(d => d.Widgets).Select(w => w.Key).Should().NotIntersectWith(Keys);
    }
}
