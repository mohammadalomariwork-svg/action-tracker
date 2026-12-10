using System.Net;
using System.Text.Json.Nodes;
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
/// WO-2026-12 W-5 — the roadmap widgets (<c>roadmap.gantt</c>, <c>roadmap.load-by-month</c>, <c>roadmap.watch-list</c>) through
/// the real pipeline, on an office with two departments, an own-office project and a private workspace, gates, dependencies and
/// planning periods on calendars of the test's own (so no other test sees them):
/// <list type="bullet">
/// <item>every figure equals the list it carries (<see cref="RoadmapFigureChecks"/>), for a viewer of the whole office and one
/// of part of it;</item>
/// <item>a project the viewer cannot see is in no row, no dependency, no finding and no period: a dependency with a hidden end
/// is neither drawn nor mentioned, and a period of a hidden workspace's calendar is not shown;</item>
/// <item>each watch-list rule finds what it should, a hidden workspace or department is answered like one that does not exist,
/// and the settings of Appendix A shape each widget.</item>
/// </list>
/// </summary>
public class RoadmapWidgetsIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public RoadmapWidgetsIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly string[] Keys = RoadmapFigureChecks.Keys;

    private sealed class Office
    {
        public string N = "";
        public Session Exec = null!, Dept = null!;
        public Guid O, W1, W2, Vault, D1, D2;
        public Guid P1, P2, P3, P4, PDraft, PDone, PVault;
        public Guid G1, G2, K3, M5, General, CancelledGate, GVault;
        public Guid Dep1, Dep2, Dep3, DepVault, DepDraft;
        public Guid Freeze1, Info1, FreezeAfter, FreezeVault;
        public DateOnly NextMonth;
    }

    private async Task<Office> BuildOfficeAsync()
    {
        var n = Unique();
        var o = new Office { N = n };
        o.Exec = await SignInAsync($"w5.exec.{n}", AppRoles.Admin);
        o.Dept = await SignInAsync($"w5.dept.{n}", AppRoles.ProjectManager);
        var vaultMember = await SignInAsync($"w5.vault.{n}", AppRoles.TeamMember);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = DateTime.UtcNow.Date;
        var nm = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1);
        o.NextMonth = DateOnly.FromDateTime(nm);

        WorkCalendar Calendar(string name)
        {
            var calendar = new WorkCalendar
            {
                Id = Guid.NewGuid(), Name = $"{name} {n}", TimeZoneId = WorkCalendar.DefaultTimeZoneId, IsActive = true,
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
            return calendar;
        }
        var office = Calendar("W5 office");
        var vault = Calendar("W5 vault");

        var root = new OrgUnit { Id = Guid.NewGuid(), Name = $"Office unit {n}", Level = 2, CreatedAt = DateTime.UtcNow };
        var d1   = new OrgUnit { Id = Guid.NewGuid(), Name = $"Dept One {n}", Level = 3, ParentId = root.Id, CreatedAt = DateTime.UtcNow };
        var d2   = new OrgUnit { Id = Guid.NewGuid(), Name = $"Dept Two {n}", Level = 3, ParentId = root.Id, CreatedAt = DateTime.UtcNow };
        db.OrgUnits.AddRange(root, d1, d2);
        o.D1 = d1.Id; o.D2 = d2.Id;

        Workspace Ws(string title, Guid unit, bool isPrivate, Guid calendar, string[] members, string[]? admins = null)
        {
            var ws = new Workspace
            {
                Id = Guid.NewGuid(), Title = $"{title} {n}", OrganizationUnit = "W5", OrgUnitId = unit, IsPrivate = isPrivate,
                WorkCalendarId = calendar, CreatedAt = DateTime.UtcNow,
            };
            foreach (var a in admins ?? []) ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = ws.Id, AdminUserId = a, AdminUserName = a });
            foreach (var m in members) ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = m, UserName = m });
            db.Workspaces.Add(ws);
            return ws;
        }
        o.O     = Ws("Office", root.Id, false, office.Id, [o.Dept.UserId], [o.Exec.UserId]).Id;
        o.W1    = Ws("One", d1.Id, false, office.Id, [o.Dept.UserId]).Id;
        o.W2    = Ws("Two", d2.Id, false, office.Id, []).Id;
        o.Vault = Ws("Vault", d2.Id, true, vault.Id, [vaultMember.UserId]).Id;

        Project Proj(Guid ws, string name, ProjectType type, ProjectStatus status, DateTime start, DateTime end, DateTime? baselineEnd,
            string? lead = null)
        {
            var p = new Project
            {
                Id = Guid.NewGuid(), ProjectCode = $"PRJ-W5-{n}-{name}", Name = $"{name} {n}", WorkspaceId = ws, ProjectType = type,
                Status = status, Priority = ActionPriority.Medium, ProjectManagerUserId = lead ?? o.Exec.UserId,
                PlannedStartDate = start, PlannedEndDate = end,
                BaselinePlannedStartDate = baselineEnd is null ? null : start, BaselinePlannedEndDate = baselineEnd,
                IsBaselined = baselineEnd != null, CreatedAt = DateTime.UtcNow,
            };
            db.Projects.Add(p);
            return p;
        }
        var p1 = Proj(o.W1, "First", ProjectType.Strategic, ProjectStatus.Active, today.AddDays(-60), nm.AddDays(60), nm.AddDays(40));
        var p2 = Proj(o.W1, "Second", ProjectType.Operational, ProjectStatus.Active, today.AddDays(-30), nm.AddDays(50), nm.AddDays(50));
        var p3 = Proj(o.W2, "Paused", ProjectType.Operational, ProjectStatus.OnHold, today.AddDays(-20), nm.AddDays(30), nm.AddDays(30));
        var p4 = Proj(o.O, "Own", ProjectType.Strategic, ProjectStatus.Active, today.AddDays(-10), nm.AddDays(90), null);
        var pDraft = Proj(o.W1, "Draft", ProjectType.Operational, ProjectStatus.Draft, nm.AddDays(10), nm.AddDays(80), null);
        var pDone  = Proj(o.W2, "Finished", ProjectType.Operational, ProjectStatus.Completed, today.AddDays(-90), today.AddDays(-5), today.AddDays(-5));
        // The vault's project is led by its member: a lead PM sees their project even in a private workspace (P-2).
        var pv = Proj(o.Vault, "Secret", ProjectType.Strategic, ProjectStatus.Active, today.AddDays(-30), nm.AddDays(40), nm.AddDays(20), vaultMember.UserId);
        (o.P1, o.P2, o.P3, o.P4, o.PDraft, o.PDone, o.PVault) = (p1.Id, p2.Id, p3.Id, p4.Id, pDraft.Id, pDone.Id, pv.Id);

        Guid Ms(Project p, string code, DateTime start, DateTime due, bool gate = false, bool key = false, bool general = false,
            MilestoneStatus status = MilestoneStatus.NotStarted)
        {
            var m = new Milestone
            {
                Id = Guid.NewGuid(), MilestoneCode = $"MS-W5-{n}-{code}", Name = $"{code} {n}", ProjectId = p.Id, Status = status,
                PlannedStartDate = start, PlannedDueDate = due, BaselinePlannedDueDate = p.IsBaselined ? due : null,
                IsGate = gate, IsKeyMilestone = key, IsGeneral = general,
            };
            db.Milestones.Add(m);
            return m.Id;
        }
        o.G1 = Ms(p1, "gate1", today.AddDays(-5), nm.AddDays(2), gate: true);
        o.G2 = Ms(p2, "gate2", nm.AddDays(1), nm.AddDays(5), gate: true);
        o.K3 = Ms(p3, "key3", nm, nm.AddDays(8), key: true);
        o.M5 = Ms(p4, "plain5", nm, nm.AddDays(7));
        o.General = Ms(p1, "general", today.AddDays(-60), nm.AddDays(6), general: true);
        o.CancelledGate = Ms(p2, "cancelled", nm, nm.AddDays(4), gate: true, status: MilestoneStatus.Cancelled);
        o.GVault = Ms(pv, "vaultgate", nm, nm.AddDays(3), gate: true);

        Guid Dep(Guid pred, Guid? predMs, Guid succ, Guid? succMs)
        {
            var d = new ProjectDependency
            {
                Id = Guid.NewGuid(), PredecessorProjectId = pred, PredecessorMilestoneId = predMs, SuccessorProjectId = succ,
                SuccessorMilestoneId = succMs, CreatedByUserId = o.Exec.UserId, CreatedAt = DateTime.UtcNow,
            };
            db.ProjectDependencies.Add(d);
            return d.Id;
        }
        o.Dep1     = Dep(p1.Id, o.G1, p2.Id, o.G2);        // gate1 due nm+2, gate2 starts nm+1: a conflict
        o.Dep2     = Dep(p2.Id, null, p4.Id, null);        // P2 ends long after P4 starts: a conflict, but P4 started already
        o.Dep3     = Dep(p1.Id, null, p3.Id, null);        // into department Two: Dept cannot see it
        o.DepVault = Dep(pv.Id, o.GVault, p1.Id, null);    // a hidden end: nobody but the vault sees it
        o.DepDraft = Dep(p1.Id, null, pDraft.Id, null);    // a Draft project is not on the roadmap

        Guid Period(string name, Guid calendar, DateTime from, DateTime to, PlanningPeriodKind kind)
        {
            var p = new PlanningPeriod
            {
                Id = Guid.NewGuid(), Name = $"{name} {n}", StartDate = DateOnly.FromDateTime(from), EndDate = DateOnly.FromDateTime(to),
                Kind = kind, WorkCalendarId = calendar, IsActive = true, CreatedAt = DateTime.UtcNow,
            };
            db.PlanningPeriods.Add(p);
            return p.Id;
        }
        o.Freeze1     = Period("Freeze over gate1", office.Id, nm.AddDays(1), nm.AddDays(3), PlanningPeriodKind.Freeze);
        o.Info1       = Period("Info", office.Id, nm.AddDays(10), nm.AddDays(12), PlanningPeriodKind.Information);
        o.FreezeAfter = Period("Freeze after the peak", office.Id, nm.AddMonths(1).AddDays(3), nm.AddMonths(1).AddDays(5), PlanningPeriodKind.Freeze);
        o.FreezeVault = Period("Vault freeze", vault.Id, nm.AddDays(2), nm.AddDays(4), PlanningPeriodKind.Freeze);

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
    private static Guid IdOf(JsonNode? node) => node!["id"]!.GetValue<Guid>();
    private static Guid ProjectId(JsonNode? row) => row!["project"]!["id"]!.GetValue<Guid>();

    private static int CheckAll(JsonNode batch) => Keys.Sum(k => RoadmapFigureChecks.Check(k, DataOf(batch, k)));

    private static JsonNode Finding(JsonNode watch, string rule) => Arr(watch, "findings").Single(f => Str(f, "rule") == rule)!;

    /// <summary>Settings that let every rule fire on the test's small office.</summary>
    private static readonly Dictionary<string, string> Tight = new()
    {
        ["roadmap.load-by-month"] = """{"threshold":1}""",
        ["roadmap.watch-list"]    = """{"threshold":1,"maxProjects":1,"maxFindings":20}""",
    };

    // ── Figure = list, and only what the viewer sees ─────────────────────────

    [Fact]
    public async Task For_a_viewer_of_the_whole_office_every_figure_equals_its_list_and_nothing_hidden_is_named()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Exec.UserId, Keys, configs: Tight);
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);
        CheckAll(batch).Should().BeGreaterThan(20);

        // The roadmap: the projects with a RAG, by department in the office's order ("Other" last), in plan order.
        var gantt = DataOf(batch, "roadmap.gantt")!;
        Str(gantt, "state").Should().Be("Ready");
        var groups = Arr(gantt, "groups");
        groups.Select(g => Str(g, "label")).Should().Equal($"Dept One {o.N}", $"Dept Two {o.N}", $"Office {o.N}");
        groups.Select(g => Str(g, "departmentKey")).Should().Equal(o.D1.ToString(), o.D2.ToString(), "other");
        Arr(groups[0], "rows").Select(ProjectId).Should().Equal(o.P1, o.P2);
        Arr(groups[1], "rows").Select(ProjectId).Should().Equal(o.P3);
        Arr(groups[2], "rows").Select(ProjectId).Should().Equal(o.P4);
        Int(gantt, "total").Should().Be(4, "not the Draft or Completed project, not the private workspace's");
        var first = Arr(groups[0], "rows")[0]!;
        Arr(first, "milestones").Select(IdOf).Should().Equal([o.G1], "gates and key milestones; never the General one");
        Arr(Arr(groups[0], "rows")[1], "milestones").Select(IdOf).Should().Equal([o.G2], "a Cancelled gate is not marked");
        Arr(Arr(groups[1], "rows")[0], "milestones").Select(IdOf).Should().Equal([o.K3]);
        Arr(Arr(groups[2], "rows")[0], "milestones").Should().BeEmpty("a plain milestone is not marked");
        first["project"]!["actionsDone"].Should().NotBeNull("the bar fill is Actions done (AM-11)");
        first.ToJsonString().Should().NotContain("timeCompletion", "Completion is never the fill (AM-11)");
        Str(first, "baselineEndDate").Should().NotBeNull();

        var deps = Arr(gantt, "dependencies");
        deps.Select(IdOf).Should().BeEquivalentTo([o.Dep1, o.Dep2, o.Dep3],
            "only dependencies between two rows: not the vault's (hidden end), not the Draft project's (not on the roadmap)");
        var dep1 = deps.Single(d => IdOf(d) == o.Dep1)!;
        (Bool(dep1, "isConflict"), Int(dep1, "slackWorkingDays") < 0).Should().Be((true, true), "gate2 starts before gate1 is due");
        dep1["predecessor"]!["milestoneId"]!.GetValue<Guid>().Should().Be(o.G1);
        Str(dep1["predecessor"], "date").Should().Be(o.NextMonth.AddDays(2).ToString("yyyy-MM-dd"));
        Str(dep1["successor"], "date").Should().Be(o.NextMonth.AddDays(1).ToString("yyyy-MM-dd"));

        Arr(gantt, "periods").Select(IdOf).Should().BeEquivalentTo([o.Freeze1, o.Info1, o.FreezeAfter],
            "both kinds, of the rows' calendar; not the vault's calendar's");
        Arr(gantt, "periods").Single(p => IdOf(p) == o.Info1)!["kind"]!.GetValue<string>().Should().Be("information");

        // The load: the current month and five more; gates and key milestones by department; a peak above the threshold.
        var load = DataOf(batch, "roadmap.load-by-month")!;
        (Int(load, "threshold"), Bool(load, "usesSystemThreshold"), Arr(load, "months").Count).Should().Be((1, false, 6));
        Arr(load, "rows").Select(r => Str(r, "name")).Should().Equal($"Dept One {o.N}", $"Dept Two {o.N}", $"Office {o.N}");
        var one = Arr(load, "rows")[0]!;
        var cell = Arr(one, "cells")[1]!;
        (Str(cell, "month"), Int(cell, "count"), Bool(cell, "isOver")).Should().Be((o.NextMonth.ToString("yyyy-MM-dd"), 2, true));
        Arr(cell, "milestoneIds").Select(x => x!.GetValue<Guid>()).Should().Equal(o.G1, o.G2);
        Bool(Arr(load, "months")[1], "isOver").Should().BeTrue("the month holds a department over the threshold");
        Arr(load, "milestones").Select(IdOf).Should().BeEquivalentTo([o.G1, o.G2, o.K3],
            "not the General, the Cancelled, the plain or the vault's milestone");

        // The watch-list: each rule over the rows only.
        var watch = DataOf(batch, "roadmap.watch-list")!;
        var tight = Finding(watch, "tightDependency");
        (Str(tight, "severity"), tight["dependency"]!["id"]!.GetValue<Guid>()).Should().Be(("high", o.Dep1),
            "a conflict is high; Dep2's successor started already, Dep3 is not tight in the future window");
        var freeze = Finding(watch, "gateInFreeze");
        (Str(freeze, "severity"), IdOf(freeze["period"]), IdOf(Arr(freeze, "milestones")[0])).Should().Be(("high", o.Freeze1, o.G1));
        var cluster = Finding(watch, "gateCluster");
        (Str(cluster, "departmentKey"), Int(cluster, "count")).Should().Be((o.D1.ToString(), 2));
        Str(cluster, "departmentName").Should().Be($"Dept One {o.N}");
        var peak = Finding(watch, "peakMonth");
        (Str(peak, "departmentKey"), Str(peak, "from"), Int(peak, "count"), Int(peak, "limit"))
            .Should().Be((o.D1.ToString(), o.NextMonth.ToString("yyyy-MM-dd"), 2, 1));
        IdOf(peak["period"]).Should().Be(o.FreezeAfter, "the freeze right after the peak month");
        Arr(watch, "findings").Where(f => Str(f, "rule") == "departmentLoad").Should()
            .NotBeEmpty().And.OnlyContain(f => Str(f, "departmentKey") == o.D1.ToString() && Int(f, "count") == 2,
                "Department One has two Active projects; Two's project is On Hold");
        Str(Arr(watch, "findings")[0], "severity").Should().Be("high", "high findings first");

        var body = batch.ToJsonString();
        foreach (var hidden in new[] { $"Secret {o.N}", $"Vault {o.N}", $"vaultgate {o.N}", $"Vault freeze {o.N}", $"Draft {o.N}",
                                       o.Vault.ToString(), o.PVault.ToString(), o.GVault.ToString(), o.DepVault.ToString(),
                                       o.FreezeVault.ToString(), o.DepDraft.ToString() })
            body.Should().NotContain(hidden);
    }

    [Fact]
    public async Task For_a_viewer_of_part_of_the_office_a_dependency_into_the_rest_is_neither_drawn_nor_mentioned()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Dept.UserId, Keys, configs: Tight);
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Dept);
        CheckAll(batch).Should().BeGreaterThan(10);

        var gantt = DataOf(batch, "roadmap.gantt")!;
        Arr(gantt, "groups").SelectMany(g => Arr(g, "rows")).Select(ProjectId).Should().BeEquivalentTo([o.P1, o.P2, o.P4],
            "workspace Two is not theirs");
        Arr(gantt, "dependencies").Select(IdOf).Should().BeEquivalentTo([o.Dep1, o.Dep2]);
        Arr(DataOf(batch, "roadmap.load-by-month"), "milestones").Select(IdOf).Should().BeEquivalentTo([o.G1, o.G2]);
        Arr(DataOf(batch, "roadmap.load-by-month"), "rows").Select(r => Str(r, "name")).Should().Equal($"Dept One {o.N}", $"Office {o.N}");

        var body = batch.ToJsonString();
        foreach (var hidden in new[] { $"Paused {o.N}", $"key3 {o.N}", o.P3.ToString(), o.K3.ToString(), o.Dep3.ToString(),
                                       o.W2.ToString(), o.D2.ToString(), $"Secret {o.N}", o.DepVault.ToString() })
            body.Should().NotContain(hidden);
    }

    [Fact]
    public async Task Under_a_department_the_roadmap_holds_only_that_department()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Exec.UserId, Keys, configs: Tight);
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}&departmentId={o.D1}", o.Exec);
        CheckAll(batch).Should().BeGreaterThan(10);

        var gantt = DataOf(batch, "roadmap.gantt")!;
        Arr(gantt, "groups").Select(g => Str(g, "departmentKey")).Should().Equal(o.D1.ToString());
        Arr(gantt, "dependencies").Select(IdOf).Should().Equal([o.Dep1], "P4 and P3 are not in the department: their dependencies go too");
        Arr(DataOf(batch, "roadmap.load-by-month"), "rows").Select(r => Str(r, "key")).Should().Equal(o.D1.ToString());
        Arr(DataOf(batch, "roadmap.watch-list"), "findings").SelectMany(f => Arr(f, "projects")).Select(IdOf).Distinct()
            .Should().BeSubsetOf([o.P1, o.P2]);
    }

    // ── Hidden = unknown ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_hidden_department_or_office_is_answered_exactly_like_one_that_does_not_exist()
    {
        var o = await BuildOfficeAsync();
        var (dash, ids) = await DashboardForAsync(o.Dept.UserId, Keys, configs: Tight);

        async Task<string> Widgets(string query) =>
            (await GetAsync($"/api/dashboards/{dash}/data?{query}", o.Dept))["widgets"]!.ToJsonString();

        (await Widgets($"workspaceId={o.O}&departmentId={o.D2}")).Should().Be(await Widgets($"workspaceId={o.O}&departmentId={Guid.NewGuid()}"));
        (await Widgets($"workspaceId={o.Vault}")).Should().Be(await Widgets($"workspaceId={Guid.NewGuid()}"));
        (await Widgets($"workspaceId={o.W2}")).Should().Be(await Widgets($"workspaceId={Guid.NewGuid()}"));
        foreach (var key in Keys)
        {
            var url = $"/api/dashboards/{dash}/widgets/{ids[key]}/data";
            (await GetAsync($"{url}?workspaceId={o.Vault}", o.Dept)).ToJsonString()
                .Should().Be((await GetAsync($"{url}?workspaceId={Guid.NewGuid()}", o.Dept)).ToJsonString(), key);
        }
    }

    [Fact]
    public async Task Several_workspaces_offered_and_none_chosen_ask_for_a_choice_with_nothing_computed()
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
        Arr(DataOf(batch, "roadmap.gantt"), "groups").Should().BeEmpty();
        Arr(DataOf(batch, "roadmap.load-by-month"), "rows").Should().BeEmpty();
        Arr(DataOf(batch, "roadmap.watch-list"), "findings").Should().BeEmpty();
    }

    // ── Settings ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_settings_of_Appendix_A_shape_each_widget()
    {
        var o = await BuildOfficeAsync();
        var (dash, _) = await DashboardForAsync(o.Exec.UserId, Keys, configs: new()
        {
            ["roadmap.gantt"] = """{"zoom":"year","groupBy":"type","showBaseline":false,"showGates":false,"showDependencies":false,"showPeriods":false,"monthsBack":0,"monthsAhead":1}""",
            ["roadmap.load-by-month"] = """{"allMilestones":true}""",
            ["roadmap.watch-list"] = """{"rules":["gateCluster"],"maxFindings":1}""",
        });
        var batch = await GetAsync($"/api/dashboards/{dash}/data?workspaceId={o.O}", o.Exec);
        CheckAll(batch).Should().BeGreaterThan(10);

        var gantt = DataOf(batch, "roadmap.gantt")!;
        (Str(gantt, "zoom"), Str(gantt, "groupBy"), Int(gantt, "monthsBack"), Int(gantt, "monthsAhead")).Should().Be(("year", "type", 0, 1));
        Arr(gantt, "groups").Select(g => Str(g, "key")).Should().Equal(new[] { "type:2", "type:1" }, "Strategic first");
        Arr(gantt, "groups").Should().OnlyContain(g => g!["departmentKey"] == null);
        Arr(gantt, "dependencies").Should().BeEmpty();
        Arr(gantt, "periods").Should().BeEmpty();
        var today = DateOnly.FromDateTime(DateTime.UtcNow.Date);
        Str(gantt, "rangeFrom").Should().Be(new DateOnly(today.Year, today.Month, 1).ToString("yyyy-MM-dd"));
        Str(gantt, "rangeTo").Should().Be(o.NextMonth.AddMonths(1).AddDays(-1).ToString("yyyy-MM-dd"));

        var load = DataOf(batch, "roadmap.load-by-month")!;
        (Int(load, "threshold"), Bool(load, "usesSystemThreshold"), Bool(load, "allMilestones")).Should().Be((8, true, true),
            "0 = the system's Portfolio:MilestoneLoadThreshold");
        Arr(load, "milestones").Select(IdOf).Should().BeEquivalentTo([o.G1, o.G2, o.K3, o.M5],
            "every milestone with the switch; still never the General or a Cancelled one");

        var watch = DataOf(batch, "roadmap.watch-list")!;
        Arr(watch, "rules").Select(r => r!.GetValue<string>()).Should().Equal("gateCluster");
        (Arr(watch, "findings").Count, Int(watch, "total")).Should().Be((1, 1));
        Str(Arr(watch, "findings")[0], "rule").Should().Be("gateCluster");

        foreach (var groupBy in new[] { "workspace", "none" })
        {
            var (board, _) = await DashboardForAsync(o.Exec.UserId, ["roadmap.gantt"], configs: new()
            {
                ["roadmap.gantt"] = $$"""{"groupBy":"{{groupBy}}"}""",
            });
            var data = DataOf(await GetAsync($"/api/dashboards/{board}/data?workspaceId={o.O}", o.Exec), "roadmap.gantt")!;
            RoadmapFigureChecks.Check("roadmap.gantt", data);
            Arr(data, "groups").Select(g => Str(g, "label")).Should().Equal(groupBy == "none"
                ? ["All projects"]
                : [$"Office {o.N}", $"One {o.N}", $"Two {o.N}"], groupBy);
        }
    }

    [Fact]
    public async Task The_W5_widgets_are_on_no_system_dashboard()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.DashboardWidgets.AsNoTracking()
                .Where(w => RoadmapFigureChecks.Keys.Contains(w.WidgetKey) && w.Dashboard.IsSystem).CountAsync())
            .Should().Be(0, "W-6 places them");
        SystemDashboards.All.SelectMany(d => d.Widgets).Select(w => w.Key).Should().NotIntersectWith(RoadmapFigureChecks.Keys);
    }
}
