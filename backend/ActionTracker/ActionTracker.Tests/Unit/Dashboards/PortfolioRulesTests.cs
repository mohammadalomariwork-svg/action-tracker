using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-12 F-6: <see cref="PortfolioRules"/> on both sides of every boundary — variance 0 / 1 / 10 / 11
/// with the default thresholds (and a workspace's own), no baseline, no milestones, Completed, On Hold —
/// plus the thresholds' save rule (AM-3), planned % (Q5), the milestone forecast, the period counts, the
/// department of a project (AM-1) and the trend. Working days: Monday to Friday.
/// </summary>
public class PortfolioRulesTests
{
    // 2031-01-06 is a Monday.
    private static readonly DateTime Mon = new(2031, 1, 6);
    private static DateTime Day(int offset) => Mon.AddDays(offset);
    private static readonly HealthThresholds Default = HealthThresholds.Default;

    private static bool MonToFri(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    [Fact]
    public void The_test_week_starts_on_a_Monday() => Mon.DayOfWeek.Should().Be(DayOfWeek.Monday);

    // ── Thresholds (AM-3) ────────────────────────────────────────────────────

    [Theory]
    [InlineData(null, null, true)]     // neither = the system defaults
    [InlineData(1, 10, true)]
    [InlineData(0, 1, true)]           // lowest pair
    [InlineData(364, 365, true)]       // highest pair
    [InlineData(1, null, false)]       // one without the other
    [InlineData(null, 10, false)]
    [InlineData(5, 5, false)]          // amber must be below red
    [InlineData(6, 5, false)]
    [InlineData(-1, 10, false)]
    [InlineData(1, 366, false)]
    public void A_threshold_pair_is_both_or_neither_within_0_to_365_with_amber_below_red(int? amber, int? red, bool valid) =>
        (PortfolioRules.ThresholdProblem(amber, red) is null).Should().Be(valid);

    [Fact]
    public void A_project_uses_its_workspace_thresholds_when_both_are_set_else_the_system_ones()
    {
        var system = new HealthThresholds(2, 8);
        PortfolioRules.ThresholdsFor(3, 5, system).Should().Be(new HealthThresholds(3, 5));
        PortfolioRules.ThresholdsFor(null, null, system).Should().Be(system);
        PortfolioRules.ThresholdsFor(3, null, system).Should().Be(system);
        PortfolioRules.ThresholdsFor(5, 3, system).Should().Be(system);   // stored nonsense never colours a project
    }

    [Theory]
    [InlineData(1, 10, 1, 10)]
    [InlineData(2, 7, 2, 7)]
    [InlineData(10, 10, 1, 10)]   // invalid configuration: the defaults
    [InlineData(-1, 10, 1, 10)]
    [InlineData(1, 400, 1, 10)]
    public void The_system_thresholds_fall_back_to_1_and_10_when_the_configuration_is_invalid(
        int amber, int red, int expectedAmber, int expectedRed) =>
        new PortfolioOptions { AmberFromWorkingDays = amber, RedAboveWorkingDays = red }.EffectiveThresholds
            .Should().Be(new HealthThresholds(expectedAmber, expectedRed));

    [Theory]
    [InlineData(8, 8)]
    [InlineData(3, 3)]
    [InlineData(0, 8)]
    [InlineData(-2, 8)]
    public void The_milestone_load_threshold_falls_back_to_8_below_1(int configured, int effective) =>
        new PortfolioOptions { MilestoneLoadThreshold = configured }.EffectiveMilestoneLoadThreshold.Should().Be(effective);

    // ── Variance in working days (Q3, R3) ────────────────────────────────────

    public static IEnumerable<object?[]> VarianceCases() => new[]
    {
        // baseline end, planned end, variance
        new object?[] { null, Day(0), null },            // no baseline
        new object?[] { Day(0), Day(0), 0 },             // same day
        new object?[] { Day(0), Day(1), 1 },             // Mon → Tue
        new object?[] { Day(4), Day(5), 0 },             // Fri → Sat: no working day after Fri up to Sat
        new object?[] { Day(4), Day(7), 1 },             // Fri → next Mon
        new object?[] { Day(0), Day(7), 5 },             // a week
        new object?[] { Day(0), Day(14), 10 },           // two weeks: amber with the defaults
        new object?[] { Day(0), Day(15), 11 },           // one more: red with the defaults
        new object?[] { Day(1), Day(0), -1 },            // earlier: Tue → Mon
        new object?[] { Day(7), Day(4), -1 },            // next Mon → Fri: only the Monday counts
        new object?[] { Day(5), Day(4), 0 },             // Sat → Fri: no working day after Fri up to Sat
        new object?[] { Day(0).AddHours(23), Day(1).AddHours(1), 1 },   // times are ignored
    };

    [Theory]
    [MemberData(nameof(VarianceCases))]
    public void Variance_counts_working_days_from_the_baseline_end_to_the_planned_end(
        DateTime? baselineEnd, DateTime plannedEnd, int? expected) =>
        PortfolioRules.VarianceWorkingDays(MonToFri, baselineEnd, plannedEnd).Should().Be(expected);

    [Fact]
    public void A_holiday_on_the_calendar_does_not_count()
    {
        var holiday = DateOnly.FromDateTime(Day(1));
        bool Calendar(DateOnly d) => MonToFri(d) && d != holiday;
        PortfolioRules.VarianceWorkingDays(Calendar, Day(0), Day(2)).Should().Be(1);
    }

    [Theory]
    [InlineData(ProjectStatus.Completed, 0, 0)]       // on the baseline day: on time
    [InlineData(ProjectStatus.Completed, 2, 2)]       // two working days late
    [InlineData(ProjectStatus.Completed, -1, -1)]     // early
    public void A_completed_project_finishes_against_its_baseline_end(ProjectStatus status, int offset, int expected) =>
        PortfolioRules.FinishVarianceWorkingDays(MonToFri, status, Day(0), Day(0).AddDays(offset)).Should().Be(expected);

    [Fact]
    public void Finish_variance_is_blank_without_an_actual_end_a_baseline_or_completion()
    {
        PortfolioRules.FinishVarianceWorkingDays(MonToFri, ProjectStatus.Completed, Day(0), null).Should().BeNull();
        PortfolioRules.FinishVarianceWorkingDays(MonToFri, ProjectStatus.Completed, null, Day(2)).Should().BeNull();
        PortfolioRules.FinishVarianceWorkingDays(MonToFri, ProjectStatus.Active, Day(0), Day(2)).Should().BeNull();
    }

    // ── RAG (Q4, AM-3, R2) ───────────────────────────────────────────────────

    [Theory]
    [InlineData(0, "Green")]
    [InlineData(-3, "Green")]   // ahead of the baseline
    [InlineData(1, "Amber")]
    [InlineData(10, "Amber")]
    [InlineData(11, "Red")]
    public void With_the_default_thresholds_variance_0_1_10_11_reads_green_amber_amber_red(int variance, string rag) =>
        PortfolioRules.Rag(ProjectStatus.Active, ProjectRules.HealthOnTrack, variance, Default).Should().Be(rag);

    [Theory]
    [InlineData(2, "Green")]
    [InlineData(3, "Amber")]
    [InlineData(5, "Amber")]
    [InlineData(6, "Red")]
    public void A_workspace_s_own_thresholds_move_the_boundaries(int variance, string rag) =>
        PortfolioRules.Rag(ProjectStatus.Active, ProjectRules.HealthOnTrack, variance, new HealthThresholds(3, 5))
            .Should().Be(rag);

    [Fact]
    public void An_amber_threshold_of_0_makes_a_project_on_its_baseline_amber_but_not_one_ahead_of_it()
    {
        var t = new HealthThresholds(0, 4);
        PortfolioRules.Rag(ProjectStatus.Active, ProjectRules.HealthOnTrack, 0, t).Should().Be(PortfolioRules.RagAmber);
        PortfolioRules.Rag(ProjectStatus.Active, ProjectRules.HealthOnTrack, -1, t).Should().Be(PortfolioRules.RagGreen);
    }

    [Fact]
    public void Health_decides_whatever_the_thresholds_and_alone_without_a_baseline()
    {
        PortfolioRules.Rag(ProjectStatus.Active, ProjectRules.HealthDelayed, 0, Default).Should().Be(PortfolioRules.RagRed);
        PortfolioRules.Rag(ProjectStatus.Active, ProjectRules.HealthDelayed, null, Default).Should().Be(PortfolioRules.RagRed);
        PortfolioRules.Rag(ProjectStatus.Active, ProjectRules.HealthAtRisk, 0, Default).Should().Be(PortfolioRules.RagAmber);
        PortfolioRules.Rag(ProjectStatus.Active, ProjectRules.HealthAtRisk, null, Default).Should().Be(PortfolioRules.RagAmber);
        PortfolioRules.Rag(ProjectStatus.Active, ProjectRules.HealthAtRisk, 11, Default).Should().Be(PortfolioRules.RagRed);
        PortfolioRules.Rag(ProjectStatus.Active, ProjectRules.HealthOnTrack, null, Default).Should().Be(PortfolioRules.RagGreen);
    }

    [Theory]
    [InlineData(ProjectStatus.Draft)]
    [InlineData(ProjectStatus.PendingApproval)]
    [InlineData(ProjectStatus.Completed)]
    [InlineData(ProjectStatus.Cancelled)]
    public void Only_active_and_on_hold_projects_have_a_RAG(ProjectStatus status)
    {
        PortfolioRules.HasRag(status).Should().BeFalse();
        PortfolioRules.Rag(status, ProjectRules.HealthDelayed, 20, Default).Should().BeNull();
        PortfolioRules.RagHealth(status, Day(-5), 3, 3, Day(0)).Should().BeNull();
    }

    [Fact]
    public void An_on_hold_project_is_judged_by_its_health_as_if_it_were_active()
    {
        var today = Day(10);
        ProjectRules.Health(ProjectStatus.OnHold, Day(5), 0, 0, today).Should().Be(ProjectRules.HealthOnHold);

        PortfolioRules.RagHealth(ProjectStatus.OnHold, Day(5), 0, 0, today).Should().Be(ProjectRules.HealthDelayed);
        PortfolioRules.RagHealth(ProjectStatus.OnHold, Day(20), 1, 0, today).Should().Be(ProjectRules.HealthAtRisk);
        PortfolioRules.RagHealth(ProjectStatus.OnHold, Day(20), 0, 0, today).Should().Be(ProjectRules.HealthOnTrack);

        var health = PortfolioRules.RagHealth(ProjectStatus.OnHold, Day(5), 0, 0, today);
        PortfolioRules.Rag(ProjectStatus.OnHold, health, 0, Default).Should().Be(PortfolioRules.RagRed);
    }

    [Theory]
    [InlineData(-5, 0, 0)]
    [InlineData(20, 1, 0)]
    [InlineData(20, 0, 2)]
    [InlineData(20, 0, 0)]
    public void An_active_project_s_RAG_health_is_its_own_health(int endOffset, int overdue, int lateMilestones)
    {
        var today = Day(10);
        PortfolioRules.RagHealth(ProjectStatus.Active, Day(endOffset), overdue, lateMilestones, today)
            .Should().Be(ProjectRules.Health(ProjectStatus.Active, Day(endOffset), overdue, lateMilestones, today));
    }

    // ── Planned % (Q5, R4) ───────────────────────────────────────────────────

    [Fact]
    public void Planned_percent_is_null_without_a_baseline() =>
        PortfolioRules.PlannedPercent(MonToFri, Day(3), Array.Empty<(DateTime?, DateTime)>(), null, null).Should().BeNull();

    [Theory]
    [InlineData(-1, 0)]      // before the start
    [InlineData(0, 0)]       // on the start day nothing has passed yet
    [InlineData(1, 10)]      // 1 of 10 working days (Mon 6 .. Fri 17)
    [InlineData(5, 50)]      // Sat: Mon–Fri have passed
    [InlineData(7, 50)]      // next Mon: the weekend adds nothing
    [InlineData(11, 90)]     // the due day itself: 9 of 10
    [InlineData(12, 100)]    // after the due day
    public void Without_milestones_planned_percent_follows_the_project_s_baseline_window(int asOf, decimal expected) =>
        PortfolioRules.PlannedPercent(MonToFri, Day(asOf), Array.Empty<(DateTime?, DateTime)>(), Day(0), Day(11))
            .Should().Be(expected);

    [Fact]
    public void Planned_percent_is_the_mean_over_the_baselined_milestones()
    {
        var milestones = new (DateTime?, DateTime)[]
        {
            (Day(0), Day(4)),     // a week: by Wed 2 of 5 = 40
            (Day(7), Day(11)),    // next week: 0
            (null, Day(1)),       // no baseline start = a one-day window on Tue: by Wed passed = 100
        };
        PortfolioRules.PlannedPercent(MonToFri, Day(2), milestones, Day(0), Day(30))
            .Should().Be(Math.Round((40m + 0m + 100m) / 3, 1));
    }

    [Fact]
    public void A_window_without_working_days_is_0_until_it_has_passed_and_a_due_day_before_the_start_is_one_day()
    {
        var sat = DateOnly.FromDateTime(Day(5));
        var sun = DateOnly.FromDateTime(Day(6));
        PortfolioRules.WindowPercent(MonToFri, sun, sat, sun).Should().Be(0m);
        PortfolioRules.WindowPercent(MonToFri, sun.AddDays(1), sat, sun).Should().Be(100m);

        var wed = DateOnly.FromDateTime(Day(2));
        var fri = DateOnly.FromDateTime(Day(4));
        PortfolioRules.WindowPercent(MonToFri, wed, fri, wed).Should().Be(0m);              // window = Wed only
        PortfolioRules.WindowPercent(MonToFri, wed.AddDays(1), fri, wed).Should().Be(100m);
    }

    // ── Milestone forecast (R5) ──────────────────────────────────────────────

    private static string? Forecast(
        MilestoneStatus status, int dueOffset, int? baselineDueOffset = null, int? completedOffset = null,
        bool projectHasBaseline = true, HealthThresholds? thresholds = null, int todayOffset = 10)
    {
        var due = Day(dueOffset);
        DateTime? baselineDue = baselineDueOffset is { } b ? Day(b) : null;
        DateTime? completed = completedOffset is { } c ? Day(c) : null;
        var variance = PortfolioRules.VarianceWorkingDays(MonToFri, baselineDue, due);
        return PortfolioRules.MilestoneForecastStatus(
            status, due, baselineDue, completed, projectHasBaseline, variance, thresholds ?? Default, Day(todayOffset));
    }

    [Fact]
    public void A_cancelled_milestone_has_no_forecast() =>
        Forecast(MilestoneStatus.Cancelled, 30, 30).Should().BeNull();

    [Fact]
    public void A_completed_milestone_is_done_or_done_late_against_its_baseline_due_day()
    {
        Forecast(MilestoneStatus.Completed, 8, 8, completedOffset: 8).Should().Be(PortfolioRules.ForecastDone);
        Forecast(MilestoneStatus.Completed, 9, 8, completedOffset: 9).Should().Be(PortfolioRules.ForecastDoneLate);
        Forecast(MilestoneStatus.Completed, 9, null, completedOffset: 9).Should().Be(PortfolioRules.ForecastDone);   // no baseline
        Forecast(MilestoneStatus.Completed, 9, 8, completedOffset: null).Should().Be(PortfolioRules.ForecastDone);   // no date
    }

    [Fact]
    public void An_open_milestone_past_its_due_day_or_flagged_delayed_is_overdue_before_anything_else()
    {
        Forecast(MilestoneStatus.InProgress, 9, 9).Should().Be(PortfolioRules.ForecastOverdue);                 // due yesterday
        Forecast(MilestoneStatus.InProgress, 10, 10).Should().Be(PortfolioRules.ForecastOnTrack);               // due today
        Forecast(MilestoneStatus.Delayed, 30, 30).Should().Be(PortfolioRules.ForecastOverdue);                  // flagged
        Forecast(MilestoneStatus.InProgress, 9, null).Should().Be(PortfolioRules.ForecastOverdue);              // beats "added after approval"
    }

    [Fact]
    public void An_open_milestone_without_a_baseline_in_a_baselined_project_was_added_after_approval()
    {
        Forecast(MilestoneStatus.NotStarted, 30, null).Should().Be(PortfolioRules.ForecastAddedAfterApproval);
        Forecast(MilestoneStatus.NotStarted, 30, null, projectHasBaseline: false).Should().Be(PortfolioRules.ForecastNotStarted);
        Forecast(MilestoneStatus.InProgress, 30, null, projectHasBaseline: false).Should().Be(PortfolioRules.ForecastOnTrack);
    }

    [Theory]
    [InlineData(28, MilestoneStatus.InProgress, "OnTrack")]      // variance 0
    [InlineData(28, MilestoneStatus.NotStarted, "NotStarted")]
    [InlineData(29, MilestoneStatus.InProgress, "AtRisk")]       // 1
    [InlineData(42, MilestoneStatus.InProgress, "AtRisk")]       // 10
    [InlineData(43, MilestoneStatus.NotStarted, "Late")]         // 11
    public void An_open_milestone_is_late_or_at_risk_by_its_variance(int dueOffset, MilestoneStatus status, string expected) =>
        Forecast(status, dueOffset, baselineDueOffset: 28).Should().Be(expected);

    [Fact]
    public void The_milestone_forecast_uses_the_thresholds_it_is_given()
    {
        var tight = new HealthThresholds(2, 3);
        Forecast(MilestoneStatus.InProgress, 29, 28, thresholds: tight).Should().Be(PortfolioRules.ForecastOnTrack);   // 1
        Forecast(MilestoneStatus.InProgress, 30, 28, thresholds: tight).Should().Be(PortfolioRules.ForecastAtRisk);    // 2
        Forecast(MilestoneStatus.InProgress, 32, 28, thresholds: tight).Should().Be(PortfolioRules.ForecastLate);      // 4
    }

    [Fact]
    public void The_forecast_labels_carry_the_variance()
    {
        PortfolioRules.ForecastLabel(PortfolioRules.ForecastLate, 12).Should().Be("Late +12");
        PortfolioRules.ForecastLabel(PortfolioRules.ForecastAtRisk, 1).Should().Be("At risk +1");
        PortfolioRules.ForecastLabel(PortfolioRules.ForecastDoneLate, 3).Should().Be("Done late");
        PortfolioRules.ForecastLabel(PortfolioRules.ForecastAddedAfterApproval, null).Should().Be("Added after approval");
        PortfolioRules.IsLateForecast(PortfolioRules.ForecastOverdue).Should().BeTrue();
        PortfolioRules.IsLateForecast(PortfolioRules.ForecastLate).Should().BeTrue();
        PortfolioRules.IsLateForecast(PortfolioRules.ForecastAtRisk).Should().BeFalse();
        PortfolioRules.IsLateForecast(null).Should().BeFalse();
    }

    // ── Milestone counts ─────────────────────────────────────────────────────

    [Theory]
    [InlineData(MilestoneStatus.InProgress, 10, true)]   // due today
    [InlineData(MilestoneStatus.InProgress, 39, true)]   // the 29th day after today
    [InlineData(MilestoneStatus.InProgress, 40, false)]  // the 30th
    [InlineData(MilestoneStatus.InProgress, 9, false)]   // late, not "soon"
    [InlineData(MilestoneStatus.Delayed, 20, false)]     // flagged late
    [InlineData(MilestoneStatus.Completed, 20, false)]
    [InlineData(MilestoneStatus.Cancelled, 20, false)]
    public void Due_soon_is_the_projects_dashboard_window(MilestoneStatus status, int dueOffset, bool expected) =>
        PortfolioRules.IsDueSoon(status, Day(dueOffset), Day(10)).Should().Be(expected);

    [Fact]
    public void Due_and_on_time_in_the_period_count_by_the_planned_due_day_and_the_completion_date()
    {
        var period = new PortfolioPeriod(DateOnly.FromDateTime(Day(0)), DateOnly.FromDateTime(Day(13)));

        PortfolioRules.IsDueIn(MilestoneStatus.NotStarted, Day(0), period).Should().BeTrue();
        PortfolioRules.IsDueIn(MilestoneStatus.NotStarted, Day(13).AddHours(23), period).Should().BeTrue();
        PortfolioRules.IsDueIn(MilestoneStatus.NotStarted, Day(14), period).Should().BeFalse();
        PortfolioRules.IsDueIn(MilestoneStatus.NotStarted, Day(-1), period).Should().BeFalse();
        PortfolioRules.IsDueIn(MilestoneStatus.Cancelled, Day(3), period).Should().BeFalse();

        PortfolioRules.IsOnTimeIn(MilestoneStatus.Completed, Day(5), Day(4), Day(4), period).Should().BeTrue();
        PortfolioRules.IsOnTimeIn(MilestoneStatus.Completed, Day(5), Day(4), Day(5), period).Should().BeFalse();   // after the baseline
        PortfolioRules.IsOnTimeIn(MilestoneStatus.Completed, Day(5), null, Day(5), period).Should().BeTrue();      // planned when no baseline
        PortfolioRules.IsOnTimeIn(MilestoneStatus.Completed, Day(5), Day(5), null, period).Should().BeFalse();     // no date: not judged
        PortfolioRules.IsOnTimeIn(MilestoneStatus.InProgress, Day(5), Day(5), Day(5), period).Should().BeFalse();
        PortfolioRules.IsOnTimeIn(MilestoneStatus.Completed, Day(20), Day(20), Day(5), period).Should().BeFalse(); // not due in it
    }

    [Theory]
    [InlineData(2031, 1, 15, "2031-01-01", "2031-03-31")]
    [InlineData(2031, 3, 31, "2031-01-01", "2031-03-31")]
    [InlineData(2031, 4, 1, "2031-04-01", "2031-06-30")]
    [InlineData(2031, 12, 31, "2031-10-01", "2031-12-31")]
    public void The_default_period_is_the_calendar_quarter_of_today(int y, int m, int d, string from, string to)
    {
        var period = PortfolioPeriod.QuarterOf(new DateTime(y, m, d, 23, 0, 0));
        period.From.Should().Be(DateOnly.Parse(from));
        period.To.Should().Be(DateOnly.Parse(to));
        period.Key.Should().Be($"{from}..{to}");
    }

    // ── Departments (AM-1) ───────────────────────────────────────────────────

    [Fact]
    public void A_project_belongs_to_the_department_of_its_owner_unit_else_of_its_workspace_unit_else_Other()
    {
        Guid root = Guid.NewGuid(), deptA = Guid.NewGuid(), deptB = Guid.NewGuid(), underA = Guid.NewGuid(), outside = Guid.NewGuid();
        var map = new Dictionary<Guid, Guid?> { [root] = null, [deptA] = deptA, [underA] = deptA, [deptB] = deptB };

        PortfolioRules.DepartmentOf(underA, deptB, map).Should().Be(deptA);     // owner under the root wins
        PortfolioRules.DepartmentOf(outside, deptB, map).Should().Be(deptB);    // owner outside: the workspace's unit
        PortfolioRules.DepartmentOf(null, underA, map).Should().Be(deptA);
        PortfolioRules.DepartmentOf(root, deptB, map).Should().BeNull();        // owner directly on the root: Other
        PortfolioRules.DepartmentOf(null, root, map).Should().BeNull();         // workspace on the root: Other
        PortfolioRules.DepartmentOf(null, outside, map).Should().BeNull();      // outside every child: Other
        PortfolioRules.DepartmentOf(null, null, map).Should().BeNull();
    }

    // ── Trend ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null, 5.0, "None")]
    [InlineData(5.0, null, "None")]
    [InlineData(4.0, 5.0, "Up")]
    [InlineData(5.0, 4.0, "Down")]
    [InlineData(5.0, 5.0, "Steady")]
    public void Trend_is_none_without_a_previous_figure(double? previous, double? current, string expected) =>
        PortfolioRules.Trend((decimal?)previous, (decimal?)current).Should().Be(expected);
}
