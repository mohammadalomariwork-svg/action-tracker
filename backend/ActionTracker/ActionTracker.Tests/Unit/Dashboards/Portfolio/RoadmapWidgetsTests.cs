using System.Text.Json;
using System.Text.Json.Serialization;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Dashboards.Widgets.Providers;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 W-5 — the three roadmap widgets on the F-6 fixture (viewer Exec, office = Office, 12 Feb 2031): the rows and
/// groups, the seeded dependency PF04-M2 (Fri 7 Mar) → PF14-M1 (Mon 10 Mar, slack 0 working days: tight), the load by
/// department and month, each watch-list rule, the settings, and what the viewer cannot see (PF-12 in the private Vault, PF-11
/// outside the office) in nothing.
/// </summary>
public class RoadmapWidgetsTests : PortfolioTestData
{
    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private IWidgetDataProvider Provider(string key) => key switch
    {
        "roadmap.gantt"         => new RoadmapGanttProvider(Calendars(), Options.Create(new PortfolioOptions())),
        "roadmap.load-by-month" => new RoadmapLoadByMonthProvider(Calendars(), Options.Create(new PortfolioOptions())),
        "roadmap.watch-list"    => new RoadmapWatchListProvider(Calendars(), Options.Create(new PortfolioOptions())),
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    private IWidgetSources Sources(PortfolioFilter? filter = null) =>
        new WidgetSourceFactory(Db, Mock.Of<IDashboardAnalyticsService>(), Access(), Mock.Of<IWorkspaceService>(),
                Mock.Of<IActionItemService>(), Mock.Of<ITagSchemaState>(), Options.Create(new StaffPerformanceOptions()), Source())
            .Create(null, null, new PortfolioInput(null, PortfolioOfficeChoice.Fixed(null, Office, [Office]),
                new PortfolioRequest(filter ?? new PortfolioFilter(null, null, null, null), null)));

    private Task<T> Run<T>(string key, string config = "{}", string user = Exec, PortfolioFilter? filter = null) where T : class =>
        As(user, async () => (T)await Provider(key).GetDataAsync(new WidgetDataContext
        {
            Sources = Sources(filter), Settings = new WidgetSettingValues(WidgetCatalog.Find(key)!, config),
        }, default));

    private static string Json(object data) => JsonSerializer.Serialize(data, data.GetType(), ApiJson);

    private void Change(Action change)
    {
        change();
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    private static DateOnly D(int month, int day) => new(2031, month, day);

    private Guid Period(string name, DateOnly from, DateOnly to, PlanningPeriodKind kind, Guid? calendar)
    {
        var id = Guid.NewGuid();
        Change(() => Db.PlanningPeriods.Add(new PlanningPeriod
        {
            Id = id, Name = name, StartDate = from, EndDate = to, Kind = kind, WorkCalendarId = calendar, IsActive = true,
        }));
        return id;
    }

    // ── roadmap.gantt ────────────────────────────────────────────────────────

    [Fact]
    public async Task The_roadmap_groups_the_projects_with_a_RAG_by_department_in_plan_order()
    {
        var data = await Run<RoadmapGanttData>("roadmap.gantt");
        data.State.Should().Be(PortfolioStates.Ready);
        (data.Zoom, data.GroupBy, data.MonthsBack, data.MonthsAhead).Should().Be(("quarter", "department", 2, 12));
        (data.RangeFrom, data.RangeTo).Should().Be((new DateOnly(2030, 12, 1), new DateOnly(2032, 2, 29)));

        data.Groups.Select(g => (g.Label, g.DepartmentKey)).Should().Equal(
            ("Academic Affairs", UnitA.ToString()), ("Business Services", UnitB.ToString()), (OfficeTitle, "other"));
        data.Groups.Select(g => g.Rows.Select(r => r.Project.Code)).Should().BeEquivalentTo(new[]
        {
            new[] { "PF-01", "PF-07", "PF-04", "PF-02" },   // PF-01 is owned by Academic Affairs; plan order (start, end, code)
            new[] { "PF-03", "PF-06", "PF-10" },            // PF-10 lies elsewhere but is owned by Business Services (AM-1)
            new[] { "PF-05", "PF-14" },
        }, o => o.WithStrictOrdering());
        data.Total.Should().Be(9, "Active and On Hold only: not PF-08 (Completed), PF-09 (Draft), PF-12 (hidden), PF-13 (deleted)");
        foreach (var g in data.Groups)
            (g.Count, g.Green + g.Amber + g.Red).Should().Be((g.Rows.Count, g.Rows.Count), g.Label);

        var pf04 = data.Groups[0].Rows.Single(r => r.Project.Code == "PF-04");
        pf04.Milestones.Select(m => m.Code).Should().Equal(["PF04-M1", "PF04-M2"], "gates and key milestones; not General, not Cancelled");
        pf04.Project.ActionsDone.Should().Be(ExpectedForExec.Single(e => e.Code == "PF-04").PercentComplete, "the bar fill is Actions done (AM-11)");
        (pf04.HasBaseline, pf04.BaselineEndDate, pf04.InRange).Should().Be((true, new DateTime(2031, 6, 30), true));
        data.Groups[2].Rows.Single(r => r.Project.Code == "PF-05").HasBaseline.Should().BeFalse();

        var dependency = data.Dependencies.Should().ContainSingle().Subject;
        (dependency.Predecessor.MilestoneCode, dependency.Predecessor.Date, dependency.Successor.MilestoneCode, dependency.Successor.Date)
            .Should().Be(("PF04-M2", D(3, 7), "PF14-M1", D(3, 10)));
        (dependency.SlackWorkingDays, dependency.IsConflict).Should().Be((0, false), "Friday to Monday over a weekend");
        data.Periods.Should().BeEmpty();
    }

    [Fact]
    public async Task A_dependency_with_an_end_off_the_roadmap_or_hidden_is_neither_drawn_nor_mentioned()
    {
        Change(() => Db.ProjectDependencies.AddRange(
            new ProjectDependency { Id = Guid.NewGuid(), PredecessorProjectId = P("PF-12"), SuccessorProjectId = P("PF-14"), CreatedByUserId = Pm },
            new ProjectDependency { Id = Guid.NewGuid(), PredecessorProjectId = P("PF-11"), SuccessorProjectId = P("PF-14"), CreatedByUserId = Pm },
            new ProjectDependency { Id = Guid.NewGuid(), PredecessorProjectId = P("PF-01"), SuccessorProjectId = P("PF-09"), CreatedByUserId = Pm }));

        foreach (var key in new[] { "roadmap.gantt", "roadmap.watch-list" })
        {
            var json = Json(await Run<object>(key));
            foreach (var hidden in new[] { "PF-12", "Vault project", P("PF-12").ToString(), "PF-11", "Outside scope", "PF-09", "Draft idea" })
                json.Should().NotContain(hidden, key);
        }
        (await Run<RoadmapGanttData>("roadmap.gantt")).Dependencies.Select(d => d.Successor.MilestoneCode).Should().Equal("PF14-M1");
    }

    [Fact]
    public async Task Planning_periods_of_both_kinds_are_drawn_when_they_apply_to_a_rows_calendar()
    {
        var everywhere = Period("TEST — Year-end freeze", D(3, 1), D(3, 9), PlanningPeriodKind.Freeze, null);
        var business = Period("TEST — Business review", D(4, 1), D(4, 3), PlanningPeriodKind.Information, BusinessCalendar);
        var other = Guid.NewGuid();
        Change(() => Db.WorkCalendars.Add(new WorkCalendar { Id = other, Name = "TEST — Unused", IsActive = true }));
        Period("TEST — Unused calendar's freeze", D(3, 1), D(3, 2), PlanningPeriodKind.Freeze, other);
        Period("TEST — Before the range", new DateOnly(2030, 11, 1), new DateOnly(2030, 11, 30), PlanningPeriodKind.Freeze, null);

        var data = await Run<RoadmapGanttData>("roadmap.gantt");
        data.Periods.Select(p => (p.Id, p.Kind)).Should().Equal((everywhere, PlanningPeriodKind.Freeze), (business, PlanningPeriodKind.Information));

        var off = await Run<RoadmapGanttData>("roadmap.gantt",
            """{"showPeriods":false,"showDependencies":false,"showGates":false,"showBaseline":false}""");
        (off.Periods.Count, off.Dependencies.Count).Should().Be((0, 0));
        off.Groups.SelectMany(g => g.Rows).Should().OnlyContain(r => r.Milestones.Count == 0 && r.BaselineEndDate == null && r.BaselineStartDate == null);
        off.Groups.SelectMany(g => g.Rows).Single(r => r.Project.Code == "PF-04").HasBaseline.Should().BeTrue("the flag stays");

        // Each switch on its own: the other keeps its part.
        var noArrows = await Run<RoadmapGanttData>("roadmap.gantt", """{"showDependencies":false}""");
        (noArrows.Dependencies.Count, noArrows.Periods.Count).Should().Be((0, 2));
        var noPeriods = await Run<RoadmapGanttData>("roadmap.gantt", """{"showPeriods":false}""");
        (noPeriods.Dependencies.Count, noPeriods.Periods.Count).Should().Be((1, 0));
    }

    [Fact]
    public async Task Slack_is_counted_in_working_days_of_the_successors_workspace_calendar()
    {
        // PF04-M2 (Academic Affairs, the standard calendar) finishes Fri 7 Mar; a new PF-06 milestone (Business Services, whose
        // calendar has a holiday on Wed 19 Mar) starts Mon 24 Mar: 10 working days between on the standard calendar, 9 on the
        // successor's.
        var next = Guid.NewGuid();
        Change(() =>
        {
            Db.Milestones.Add(new Milestone
            {
                Id = next, MilestoneCode = "PF06-M9", Name = "TEST — PF06-M9", ProjectId = P("PF-06"), Status = MilestoneStatus.NotStarted,
                PlannedStartDate = new DateTime(2031, 3, 24, 0, 0, 0, DateTimeKind.Utc),
                PlannedDueDate = new DateTime(2031, 3, 28, 0, 0, 0, DateTimeKind.Utc),
            });
            Db.ProjectDependencies.Add(new ProjectDependency
            {
                Id = Guid.NewGuid(), PredecessorProjectId = P("PF-04"), PredecessorMilestoneId = Milestones["PF04-M2"],
                SuccessorProjectId = P("PF-06"), SuccessorMilestoneId = next, CreatedByUserId = Pm,
            });
        });

        var dependency = (await Run<RoadmapGanttData>("roadmap.gantt")).Dependencies.Single(d => d.Successor.MilestoneId == next);
        (dependency.Predecessor.Date, dependency.Successor.Date).Should().Be((D(3, 7), D(3, 24)));
        (dependency.SlackWorkingDays, dependency.IsConflict).Should().Be((9, false), "10 to 21 March on Business Services' calendar, less the 19th");
    }

    [Fact]
    public async Task A_project_wholly_outside_the_months_stays_a_row_and_says_so()
    {
        Change(() =>
        {
            var p = Db.Projects.Single(x => x.Id == P("PF-05"));
            p.PlannedStartDate = new DateTime(2032, 6, 1, 0, 0, 0, DateTimeKind.Utc);
            p.PlannedEndDate = new DateTime(2032, 12, 31, 0, 0, 0, DateTimeKind.Utc);
        });

        var data = await Run<RoadmapGanttData>("roadmap.gantt");
        data.Total.Should().Be(9);
        var rows = data.Groups.SelectMany(g => g.Rows).ToList();
        rows.Single(r => r.Project.Code == "PF-05").InRange.Should().BeFalse("it starts after February 2032, the range's last month");
        rows.Where(r => r.Project.Code != "PF-05").Should().OnlyContain(r => r.InRange);
    }

    [Fact]
    public async Task Grouping_by_type_workspace_or_none_and_the_department_tab_narrow_nothing_else()
    {
        (await Run<RoadmapGanttData>("roadmap.gantt", """{"groupBy":"type"}""")).Groups
            .Select(g => (g.Key, g.Count, g.DepartmentKey)).Should().Equal(("type:2", 4, (string?)null), ("type:1", 5, null));
        (await Run<RoadmapGanttData>("roadmap.gantt", """{"groupBy":"none"}""")).Groups
            .Select(g => (g.Label, g.Count)).Should().Equal(("All projects", 9));
        (await Run<RoadmapGanttData>("roadmap.gantt", """{"groupBy":"workspace"}""")).Groups.Select(g => g.Label).Should().Equal(
            "TEST — Academic Affairs", "TEST — Business Services", "TEST — Elsewhere", OfficeTitle);

        var underA = await Run<RoadmapGanttData>("roadmap.gantt",
            filter: new PortfolioFilter(new DepartmentChoice(UnitA), null, null, null));
        underA.Groups.Should().ContainSingle().Which.DepartmentKey.Should().Be(UnitA.ToString());
        underA.Dependencies.Should().BeEmpty("PF-14 is not in Academic Affairs: the dependency has an end off this roadmap");
    }

    [Fact]
    public async Task The_VP_sees_only_the_rows_of_their_workspaces()
    {
        var data = await Run<RoadmapGanttData>("roadmap.gantt", user: Vp);
        data.Groups.SelectMany(g => g.Rows).Select(r => r.Project.Code).Should()
            .BeEquivalentTo(["PF-01", "PF-02", "PF-04", "PF-05", "PF-07", "PF-14"]);
        data.Dependencies.Should().ContainSingle();
    }

    // ── roadmap.load-by-month ────────────────────────────────────────────────

    [Fact]
    public async Task The_load_counts_gates_and_key_milestones_by_department_and_month_against_the_threshold()
    {
        var data = await Run<RoadmapLoadData>("roadmap.load-by-month");
        (data.Threshold, data.UsesSystemThreshold, data.AllMilestones).Should().Be((8, true, false));
        data.Months.Select(m => m.Month).Should().Equal(D(2, 1), D(3, 1), D(4, 1), D(5, 1), D(6, 1), D(7, 1));
        data.Rows.Select(r => (r.Name, r.Key, r.IsOther, r.Total)).Should().Equal(
            ("Academic Affairs", UnitA.ToString(), false, 3), ("Business Services", UnitB.ToString(), false, 0), (OfficeTitle, "other", true, 1));
        data.Rows[0].Cells.Select(c => c.Count).Should().Equal(2, 1, 0, 0, 0, 0);
        data.Rows[0].Cells[0].MilestoneIds.Should().Equal(Milestones["PF04-M1"], Milestones["PF02-M1"]);
        data.Months.Select(m => m.Total).Should().Equal(2, 2, 0, 0, 0, 0);
        data.Months.Should().OnlyContain(m => !m.IsOver);
        data.Milestones.Select(m => m.Code).Should().Equal("PF04-M1", "PF02-M1", "PF04-M2", "PF14-M1");
        data.Total.Should().Be(4);

        var tight = await Run<RoadmapLoadData>("roadmap.load-by-month", """{"threshold":1,"allMilestones":true}""");
        (tight.Threshold, tight.UsesSystemThreshold).Should().Be((1, false));
        tight.Milestones.Select(m => m.Code).Should().BeEquivalentTo(
            ["PF01-M2", "PF04-M1", "PF02-M1", "PF04-M2", "PF14-M1", "PF02-M2"], "every milestone but the General and the Cancelled one");
        tight.Rows[0].Cells[0].IsOver.Should().BeTrue();
        tight.Months[0].IsOver.Should().BeTrue();
        tight.Rows[2].Cells.Should().OnlyContain(c => !c.IsOver);

        // A month is a peak when one of its departments is, not by its total: March holds PF04-M2 (Academic Affairs) and
        // PF14-M1 (the office), one each — a total of 2 above a threshold of 1, and no peak.
        var one = await Run<RoadmapLoadData>("roadmap.load-by-month", """{"threshold":1}""");
        (one.Months[0].Total, one.Months[0].IsOver).Should().Be((2, true));
        (one.Months[1].Total, one.Months[1].IsOver).Should().Be((2, false));
    }

    [Fact]
    public async Task The_system_threshold_comes_from_the_options()
    {
        var provider = new RoadmapLoadByMonthProvider(Calendars(), Options.Create(new PortfolioOptions { MilestoneLoadThreshold = 1 }));
        var data = await As(Exec, async () => (RoadmapLoadData)await provider.GetDataAsync(new WidgetDataContext
        {
            Sources = Sources(), Settings = new WidgetSettingValues(WidgetCatalog.Find("roadmap.load-by-month")!, "{}"),
        }, default));
        (data.Threshold, data.UsesSystemThreshold, data.Months[0].IsOver).Should().Be((1, true, true));
    }

    // ── roadmap.watch-list ───────────────────────────────────────────────────

    [Fact]
    public async Task By_default_the_seeded_dependency_is_the_one_finding()
    {
        var data = await Run<RoadmapWatchListData>("roadmap.watch-list");
        (data.Threshold, data.UsesSystemThreshold, data.SlackDays, data.MaxProjects, data.MaxFindings).Should().Be((8, true, 5, 5, 6));
        (data.HorizonFrom, data.HorizonTo).Should().Be((D(2, 12), D(7, 31)));
        data.Rules.Should().Equal(RoadmapRules.AllRules);
        var finding = data.Findings.Should().ContainSingle().Subject;
        data.Total.Should().Be(1);
        (finding.Rule, finding.Severity, finding.Date, finding.Limit).Should().Be(("tightDependency", "watch", D(3, 10), 5));
        finding.Dependency!.SlackWorkingDays.Should().Be(0);
        finding.Projects.Select(p => p.Code).Should().Equal("PF-04", "PF-14");
        finding.Milestones.Select(m => (m.Code, m.ProjectCode)).Should().Equal(("PF04-M2", "PF-04"), ("PF14-M1", "PF-14"));
    }

    [Fact]
    public async Task Every_rule_finds_what_it_should_and_the_maximum_cuts_the_list()
    {
        var freeze = Period("TEST — Gate freeze", D(3, 6), D(3, 7), PlanningPeriodKind.Freeze, StandardCalendar);
        var after = Period("TEST — April freeze", D(3, 3), D(3, 4), PlanningPeriodKind.Freeze, null);
        Change(() =>
        {
            // A second gate of Academic Affairs a week after PF04-M2: a fortnight's cluster.
            var m = Db.Milestones.Single(x => x.Id == Milestones["PF02-M2"]);
            m.IsGate = true;
            m.PlannedDueDate = new DateTime(2031, 3, 14);
        });

        var data = await Run<RoadmapWatchListData>("roadmap.watch-list", """{"threshold":1,"maxProjects":2,"maxFindings":20}""");
        data.Findings.Should().HaveCount(data.Total);
        var byRule = data.Findings.ToLookup(f => f.Rule);

        var inFreeze = byRule["gateInFreeze"].Should().ContainSingle().Subject;
        (inFreeze.Severity, inFreeze.Period!.Id, inFreeze.Milestones.Single().Code).Should().Be(("high", freeze, "PF04-M2"));
        var cluster = byRule["gateCluster"].Should().ContainSingle().Subject;
        (cluster.DepartmentName, cluster.Count, cluster.From, cluster.To).Should().Be(("Academic Affairs", 2, D(3, 7), D(3, 20)));
        cluster.Milestones.Select(m => m.Code).Should().Equal("PF04-M2", "PF02-M2");
        byRule["peakMonth"].Select(f => (f.DepartmentName, f.From, f.Count)).Should().BeEquivalentTo(new[]
        {
            ("Academic Affairs", (DateOnly?)D(2, 1), (int?)2), ("Academic Affairs", D(3, 1), 2),
        });
        byRule["peakMonth"].Single(f => f.From == D(2, 1)).Period!.Id.Should().Be(after, "a freeze starting within 14 days after February");
        byRule["departmentLoad"].Select(f => (f.DepartmentName, f.From, f.Count)).Should().BeEquivalentTo(new[]
        {
            ("Academic Affairs", (DateOnly?)D(1, 1), (int?)3), ("Business Services", D(1, 1), 3),
        }, "more than two Active projects in a quarter: Academic Affairs and Business Services in Q1 (PF-07 is On Hold)");
        byRule["tightDependency"].Should().ContainSingle();
        data.Findings.Take(1).Single().Severity.Should().Be("high");

        var cut = await Run<RoadmapWatchListData>("roadmap.watch-list", """{"threshold":1,"maxProjects":2,"maxFindings":2}""");
        (cut.Findings.Count, cut.Total).Should().Be((2, data.Total));
        cut.Findings.Select(f => f.Rule).Should().Equal(data.Findings.Take(2).Select(f => f.Rule));

        var one = await Run<RoadmapWatchListData>("roadmap.watch-list", """{"rules":["gateCluster"],"threshold":1}""");
        one.Findings.Should().ContainSingle().Which.Rule.Should().Be("gateCluster");

        // A rule switched off finds nothing, and takes nothing else with it.
        foreach (var rule in RoadmapRules.AllRules)
        {
            var others = string.Join(",", RoadmapRules.AllRules.Where(r => r != rule).Select(r => $"\"{r}\""));
            var without = await Run<RoadmapWatchListData>("roadmap.watch-list",
                "{\"rules\":[" + others + "],\"threshold\":1,\"maxProjects\":2,\"maxFindings\":20}");
            without.Findings.Should().NotContain(f => f.Rule == rule, rule);
            without.Total.Should().Be(data.Total - byRule[rule].Count(), rule);
        }
    }

    [Fact]
    public async Task A_peak_in_the_last_month_names_a_freeze_starting_just_after_the_horizon()
    {
        var august = Period("TEST — August freeze", D(8, 4), D(8, 8), PlanningPeriodKind.Freeze, null);
        Change(() =>
        {
            foreach (var (code, day) in new[] { ("PF04-M2", 15), ("PF02-M1", 18) })
            {
                var m = Db.Milestones.Single(x => x.Id == Milestones[code]);
                m.PlannedStartDate = new DateTime(2031, 7, 1, 0, 0, 0, DateTimeKind.Utc);
                m.PlannedDueDate = new DateTime(2031, 7, day, 0, 0, 0, DateTimeKind.Utc);
            }
        });

        var data = await Run<RoadmapWatchListData>("roadmap.watch-list", """{"rules":["peakMonth"],"threshold":1}""");
        data.HorizonTo.Should().Be(D(7, 31));
        var july = data.Findings.Should().ContainSingle().Subject;
        (july.DepartmentName, july.From, july.Count, july.Period?.Id).Should().Be(("Academic Affairs", D(7, 1), 2, august));
    }

    [Fact]
    public async Task A_rule_that_would_need_a_hidden_project_yields_nothing()
    {
        // The Vault's PF-12 gets a gate inside a freeze and a dependency into the roadmap; neither may show up anywhere.
        Change(() =>
        {
            var gate = Db.Milestones.Single(x => x.Id == Milestones["PF12-M1"]);
            gate.PlannedDueDate = new DateTime(2031, 3, 5);
            Db.ProjectDependencies.Add(new ProjectDependency
            {
                Id = Guid.NewGuid(), PredecessorProjectId = P("PF-12"), PredecessorMilestoneId = Milestones["PF12-M1"],
                SuccessorProjectId = P("PF-04"), CreatedByUserId = Pm,
            });
        });
        Period("TEST — Freeze over the vault gate", D(3, 5), D(3, 5), PlanningPeriodKind.Freeze, null);

        var data = await Run<RoadmapWatchListData>("roadmap.watch-list", """{"threshold":1,"maxProjects":1,"maxFindings":20}""");
        Json(data).Should().NotContain("PF-12").And.NotContain("PF12-M1").And.NotContain(P("PF-12").ToString()).And.NotContain("Vault");
        data.Findings.Where(f => f.Rule == "gateInFreeze").Should().BeEmpty();
    }
}
