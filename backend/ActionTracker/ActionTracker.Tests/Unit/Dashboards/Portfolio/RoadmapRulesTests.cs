using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Xunit;
using static ActionTracker.Application.Features.Dashboard.RoadmapRules;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>WO-2026-12 W-5 — the boundaries of every roadmap rule (<see cref="RoadmapRules"/>), pure.</summary>
public class RoadmapRulesTests
{
    private static readonly DateOnly Today = new(2031, 2, 12);   // a Wednesday
    private static readonly DateOnly Horizon = new(2031, 7, 31);
    private static readonly Guid CalendarA = Guid.NewGuid(), CalendarB = Guid.NewGuid();
    private static DateTime T(DateOnly d) => d.ToDateTime(TimeOnly.MinValue);
    private static DateTime T(int month, int day) => new(2031, month, day);

    // ── Rows ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ProjectStatus.Active, true)]
    [InlineData(ProjectStatus.OnHold, true)]
    [InlineData(ProjectStatus.Draft, false)]
    [InlineData(ProjectStatus.PendingApproval, false)]
    [InlineData(ProjectStatus.Completed, false)]
    [InlineData(ProjectStatus.Cancelled, false)]
    public void The_roadmap_holds_the_projects_with_a_RAG(ProjectStatus status, bool expected) =>
        IsOnRoadmap(status).Should().Be(expected);

    [Fact]
    public void Rows_are_in_plan_order_with_every_tie_broken()
    {
        var a = (Id: new Guid("00000000-0000-0000-0000-000000000002"), Code: "B", Start: T(1, 1), End: T(3, 1));
        var b = (Id: new Guid("00000000-0000-0000-0000-000000000001"), Code: "B", Start: T(1, 1), End: T(3, 1));
        var c = (Id: Guid.NewGuid(), Code: "A", Start: T(1, 1), End: T(3, 1));
        var d = (Id: Guid.NewGuid(), Code: "Z", Start: T(1, 1), End: T(2, 1));
        var e = (Id: Guid.NewGuid(), Code: "Y", Start: T(1, 1).AddDays(-1), End: T(9, 1));
        InPlanOrder(new[] { a, b, c, d, e }, x => x).Should().Equal(e, d, c, b, a);
    }

    [Fact]
    public void Months_are_the_first_days_of_the_range()
    {
        MonthsOf(new PortfolioPeriod(new DateOnly(2031, 2, 1), new DateOnly(2031, 4, 30))).Should()
            .Equal(new DateOnly(2031, 2, 1), new DateOnly(2031, 3, 1), new DateOnly(2031, 4, 1));
        MonthOf(T(2, 28)).Should().Be(new DateOnly(2031, 2, 1));
    }

    [Fact]
    public void A_gate_or_key_milestone_inside_the_range_is_marked_never_the_General_or_a_Cancelled_one()
    {
        var range = new PortfolioPeriod(new DateOnly(2031, 2, 1), new DateOnly(2031, 2, 28));
        IsMarked(MilestoneStatus.NotStarted, true, false, false, T(2, 1), range).Should().BeTrue("the first day counts");
        IsMarked(MilestoneStatus.NotStarted, false, true, false, T(2, 28), range).Should().BeTrue("the last day counts");
        IsMarked(MilestoneStatus.Completed, true, false, false, T(2, 10), range).Should().BeTrue("a done gate stays on the bar");
        IsMarked(MilestoneStatus.NotStarted, true, false, false, T(1, 31), range).Should().BeFalse();
        IsMarked(MilestoneStatus.NotStarted, true, false, false, T(3, 1), range).Should().BeFalse();
        IsMarked(MilestoneStatus.NotStarted, false, false, false, T(2, 10), range).Should().BeFalse("a plain milestone");
        IsMarked(MilestoneStatus.Cancelled, true, true, false, T(2, 10), range).Should().BeFalse();
        IsMarked(MilestoneStatus.NotStarted, true, true, true, T(2, 10), range).Should().BeFalse("the General milestone");
    }

    // ── Groups ───────────────────────────────────────────────────────────────

    [Fact]
    public void A_row_is_grouped_by_department_type_workspace_or_not_at_all()
    {
        var ws = Guid.NewGuid();
        var row = new GroupInput("dept-1", "Academic", 2, (int)ProjectType.Strategic, "Strategic", ws, "Workspace A");
        GroupOf(GroupDepartment, row, "Office").Should().Be(new Group("department:dept-1", "Academic", 2));
        GroupOf("unknown", row, "Office").Should().Be(new Group("department:dept-1", "Academic", 2), "an unknown value is department");
        GroupOf(GroupType, row, "Office").Should().Be(new Group("type:2", "Strategic", 0));
        GroupOf(GroupType, row with { ProjectType = (int)ProjectType.Operational, TypeLabel = "Operational" }, "Office")
            .Should().Be(new Group("type:1", "Operational", 1), "Strategic first");
        GroupOf(GroupWorkspace, row, "Office").Should().Be(new Group($"workspace:{ws}", "Workspace A", 0));
        GroupOf(GroupNone, row, "Office").Should().Be(new Group("all", "All projects", 0));
        GroupOf(GroupDepartment, row with { DepartmentKey = null, DepartmentName = null }, "Office")
            .Should().Be(new Group("all", "Office", 0), "an office without an org unit is one group");

        DepartmentKeyOf(new Group("department:other", "Office", 3)).Should().Be("other");
        DepartmentKeyOf(new Group("type:2", "Strategic", 0)).Should().BeNull();
        Ordered([new Group("b", "Beta", 1), new Group("a", "alpha", 1), new Group("z", "Zed", 0), new Group("a", "alpha", 1)])
            .Select(g => g.Key).Should().Equal("z", "a", "b");
    }

    // ── Load ─────────────────────────────────────────────────────────────────

    [Fact]
    public void The_threshold_is_the_widgets_own_from_one_else_the_systems_and_a_peak_is_above_it()
    {
        Threshold(0, 8).Should().Be(8);
        Threshold(1, 8).Should().Be(1);
        Threshold(12, 8).Should().Be(12);
        IsOver(8, 8).Should().BeFalse();
        IsOver(9, 8).Should().BeTrue();
    }

    [Fact]
    public void The_load_counts_gates_and_key_milestones_or_all_never_the_General_or_a_Cancelled_one()
    {
        CountsForLoad(MilestoneStatus.NotStarted, true, false, false, false).Should().BeTrue();
        CountsForLoad(MilestoneStatus.Completed, false, true, false, false).Should().BeTrue("by its planned month, done or not");
        CountsForLoad(MilestoneStatus.NotStarted, false, false, false, false).Should().BeFalse();
        CountsForLoad(MilestoneStatus.NotStarted, false, false, false, true).Should().BeTrue("all milestones");
        CountsForLoad(MilestoneStatus.Cancelled, true, true, false, true).Should().BeFalse();
        CountsForLoad(MilestoneStatus.NotStarted, true, true, true, true).Should().BeFalse();
    }

    [Fact]
    public void Each_cell_lists_its_milestones_and_a_milestone_outside_the_months_is_in_none()
    {
        var (m1, m2, m3, m4) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var months = new[] { new DateOnly(2031, 2, 1), new DateOnly(2031, 3, 1) };
        var cells = LoadCells(
        [
            new LoadInput(m1, "A", T(2, 1)), new LoadInput(m2, "A", T(2, 28)), new LoadInput(m3, null, T(3, 31)),
            new LoadInput(m4, "A", T(4, 1)),
        ], months);
        cells.Should().HaveCount(2);
        cells[("A", months[0])].Should().Equal(m1, m2);
        cells[(null, months[1])].Should().Equal(m3);
    }

    // ── Watch-list ───────────────────────────────────────────────────────────

    [Fact]
    public void A_peak_month_is_a_department_month_above_the_threshold_with_a_freeze_starting_within_14_days_after()
    {
        var month = new DateOnly(2031, 3, 1);
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        PeriodInput Freeze(int startDay, Guid? calendar = null, PlanningPeriodKind kind = PlanningPeriodKind.Freeze, int month0 = 4) =>
            new(Guid.NewGuid(), new DateOnly(2031, month0, startDay), new DateOnly(2031, month0, startDay).AddDays(2), kind, calendar);
        var cell = new PeakCell("A", month, ids, new[] { CalendarA });

        PeakMonths([cell], 2, []).Should().BeEmpty("two is not above two");
        var peak = PeakMonths([cell], 1, []).Should().ContainSingle().Subject;
        (peak.Rule, peak.Severity, peak.DepartmentKey, peak.From, peak.To, peak.Count, peak.Limit, peak.PeriodId)
            .Should().Be((RulePeakMonth, SeverityWatch, "A", month, new DateOnly(2031, 3, 31), 2, 1, (Guid?)null));

        var onTheFirst = Freeze(1);
        PeakMonths([cell], 1, [onTheFirst]).Single().PeriodId.Should().Be(onTheFirst.Id, "the day after the month");
        var on14th = Freeze(14);
        PeakMonths([cell], 1, [on14th]).Single().PeriodId.Should().Be(on14th.Id, "14 days after the month ends");
        PeakMonths([cell], 1, [Freeze(15)]).Single().PeriodId.Should().BeNull("15 days after is not right after");
        PeakMonths([cell], 1, [Freeze(30, month0: 3)]).Single().PeriodId.Should().BeNull("inside the month is not after it");
        PeakMonths([cell], 1, [Freeze(1, CalendarB)]).Single().PeriodId.Should().BeNull("another calendar's freeze");
        PeakMonths([cell], 1, [Freeze(1, kind: PlanningPeriodKind.Information)]).Single().PeriodId.Should().BeNull("not a freeze");
        var mine = Freeze(1, CalendarA);
        PeakMonths([cell], 1, [Freeze(5), mine]).Single().PeriodId.Should().Be(mine.Id, "the first that starts");
    }

    [Theory]
    [InlineData(-3, 5, true)]
    [InlineData(-1, 0, true)]
    [InlineData(0, 0, false)]
    [InlineData(4, 5, true)]
    [InlineData(5, 5, false)]
    public void A_dependency_is_tight_below_the_slack_days_and_always_when_in_conflict(int slack, int slackDays, bool expected) =>
        IsTight(slack, slackDays).Should().Be(expected);

    [Fact]
    public void A_tight_dependency_counts_while_its_predecessor_is_open_and_its_successor_starts_inside_the_window()
    {
        DependencyInput Dep(int slack, DateOnly successor, MilestoneStatus? predecessor = MilestoneStatus.InProgress) =>
            new(Guid.NewGuid(), Guid.NewGuid(), predecessor is null ? null : Guid.NewGuid(), predecessor, Guid.NewGuid(), null, successor, slack);

        var conflict = TightDependencies([Dep(-2, Today)], 5, Today, Horizon).Should().ContainSingle().Subject;
        (conflict.Severity, conflict.IsConflict, conflict.SlackWorkingDays, conflict.Limit).Should().Be((SeverityHigh, true, -2, 5));
        TightDependencies([Dep(3, Horizon)], 5, Today, Horizon).Single().Severity.Should().Be(SeverityWatch);
        TightDependencies([Dep(3, Horizon, predecessor: null)], 5, Today, Horizon).Should().ContainSingle("a project predecessor");
        TightDependencies([Dep(3, Today.AddDays(-1))], 5, Today, Horizon).Should().BeEmpty("the successor started already");
        TightDependencies([Dep(3, Horizon.AddDays(1))], 5, Today, Horizon).Should().BeEmpty("after the window");
        TightDependencies([Dep(-1, Today, MilestoneStatus.Completed)], 5, Today, Horizon).Should().BeEmpty("done");
        TightDependencies([Dep(-1, Today, MilestoneStatus.Cancelled)], 5, Today, Horizon).Should().BeEmpty("cancelled");
        TightDependencies([Dep(5, Today)], 5, Today, Horizon).Should().BeEmpty("not under five");
    }

    private static GateInput Gate(string? dept, DateOnly due, Guid? calendar = null, bool gate = true, bool general = false,
        MilestoneStatus status = MilestoneStatus.NotStarted, Guid? project = null) =>
        new(Guid.NewGuid(), project ?? Guid.NewGuid(), dept, calendar ?? CalendarA, status, gate, general, T(due));

    [Fact]
    public void A_watched_gate_is_an_open_gate_due_from_today_to_the_horizon()
    {
        IsWatchedGate(Gate("A", Today), Today, Horizon).Should().BeTrue();
        IsWatchedGate(Gate("A", Horizon), Today, Horizon).Should().BeTrue();
        IsWatchedGate(Gate("A", Today.AddDays(-1)), Today, Horizon).Should().BeFalse();
        IsWatchedGate(Gate("A", Horizon.AddDays(1)), Today, Horizon).Should().BeFalse();
        IsWatchedGate(Gate("A", Today, gate: false), Today, Horizon).Should().BeFalse("a key milestone only");
        IsWatchedGate(Gate("A", Today, general: true), Today, Horizon).Should().BeFalse();
        IsWatchedGate(Gate("A", Today, status: MilestoneStatus.Completed), Today, Horizon).Should().BeFalse();
        IsWatchedGate(Gate("A", Today, status: MilestoneStatus.Delayed), Today, Horizon).Should().BeTrue();
    }

    [Fact]
    public void Two_gates_of_one_department_within_fourteen_days_are_a_cluster()
    {
        var day = new DateOnly(2031, 3, 2);
        GateClusters([Gate("A", day), Gate("A", day.AddDays(13))], Today, Horizon).Should().ContainSingle()
            .Which.Should().Match<Finding>(f => f.Count == 2 && f.From == day && f.To == day.AddDays(13) && f.DepartmentKey == "A");
        GateClusters([Gate("A", day), Gate("A", day.AddDays(14))], Today, Horizon).Should().BeEmpty("15 days counted");
        GateClusters([Gate("A", day), Gate("B", day)], Today, Horizon).Should().BeEmpty("two departments");
        GateClusters([Gate("A", day), Gate("A", day.AddDays(5)), Gate("A", day.AddDays(20)), Gate("A", day.AddDays(25))], Today, Horizon)
            .Select(f => (f.From, f.Count)).Should().Equal((day, 2), (day.AddDays(20), 2));
        GateClusters([Gate("A", day), Gate("A", day.AddDays(1), status: MilestoneStatus.Completed)], Today, Horizon).Should().BeEmpty();
        var project = Guid.NewGuid();
        GateClusters([Gate("A", day, project: project), Gate("A", day, project: project)], Today, Horizon).Single().ProjectIds
            .Should().Equal(project);
    }

    [Fact]
    public void A_gate_inside_a_freeze_of_its_calendar_or_of_every_calendar_is_high()
    {
        var freeze = new PeriodInput(Guid.NewGuid(), new DateOnly(2031, 3, 10), new DateOnly(2031, 3, 14), PlanningPeriodKind.Freeze, CalendarA);
        var everywhere = freeze with { Id = Guid.NewGuid(), CalendarId = null };
        var info = freeze with { Id = Guid.NewGuid(), Kind = PlanningPeriodKind.Information };
        var start = GatesInFreeze([Gate("A", freeze.Start)], [freeze], Today, Horizon).Should().ContainSingle().Subject;
        (start.Severity, start.PeriodId, start.From, start.To).Should().Be((SeverityHigh, freeze.Id, freeze.Start, freeze.End));
        GatesInFreeze([Gate("A", freeze.End)], [freeze], Today, Horizon).Should().ContainSingle();
        GatesInFreeze([Gate("A", freeze.End.AddDays(1))], [freeze], Today, Horizon).Should().BeEmpty();
        GatesInFreeze([Gate("A", freeze.Start.AddDays(-1))], [freeze], Today, Horizon).Should().BeEmpty();
        GatesInFreeze([Gate("A", freeze.Start, CalendarB)], [freeze], Today, Horizon).Should().BeEmpty("another calendar");
        GatesInFreeze([Gate("A", freeze.Start, CalendarB)], [everywhere], Today, Horizon).Should().ContainSingle();
        GatesInFreeze([Gate("A", freeze.Start)], [info], Today, Horizon).Should().BeEmpty("information only");
    }

    [Fact]
    public void Department_load_counts_Active_projects_overlapping_each_quarter_above_the_maximum()
    {
        CountsForDepartmentLoad(ProjectStatus.Active).Should().BeTrue();
        CountsForDepartmentLoad(ProjectStatus.OnHold).Should().BeFalse();
        var quarters = QuartersOf(T(Today), Horizon);
        quarters.Select(q => q.Key).Should().Equal("2031-01-01..2031-03-31", "2031-04-01..2031-06-30", "2031-07-01..2031-09-30");

        ProjectSpanInput Span(string dept, DateTime from, DateTime to) => new(Guid.NewGuid(), dept, from, to);
        var spans = new[]
        {
            Span("A", T(1, 1), T(3, 31)), Span("A", T(3, 31), T(4, 1)), Span("A", T(4, 1), T(6, 30)), Span("B", T(1, 1), T(9, 30)),
        };
        DepartmentLoad(spans, quarters, 2).Should().BeEmpty("two is not above two");
        DepartmentLoad(spans, quarters, 1).Select(f => (f.DepartmentKey, f.From, f.Count)).Should().Equal(
            ("A", quarters[0].From, 2), ("A", quarters[1].From, 2));
    }

    [Fact]
    public void Findings_are_ordered_high_first_then_by_day_then_rule()
    {
        var day = new DateOnly(2031, 3, 1);
        var findings = new[]
        {
            new Finding(RuleGateCluster, SeverityWatch, day),
            new Finding(RulePeakMonth, SeverityWatch, day),
            new Finding(RuleGateInFreeze, SeverityHigh, day.AddDays(10)),
            new Finding(RuleDepartmentLoad, SeverityWatch, day.AddDays(-1)),
            new Finding(RuleTightDependency, SeverityHigh, day.AddDays(1)),
        };
        Ordered(findings).Select(f => f.Rule).Should().Equal(
            RuleTightDependency, RuleGateInFreeze, RuleDepartmentLoad, RulePeakMonth, RuleGateCluster);
    }
}
