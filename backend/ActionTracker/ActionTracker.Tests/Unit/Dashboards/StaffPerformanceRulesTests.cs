using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-5 — <see cref="StaffPerformanceRules"/> on hand-built cases, each on both sides of its
/// boundary, and every rule's function equal to its predicate (the drill-down lists use the predicates).
/// </summary>
public class StaffPerformanceRulesTests
{
    private static readonly DateTime Today = new(2026, 12, 6);
    private static readonly DateTime From  = Today.AddDays(-89);              // a 90-day period
    private static readonly DateTime Since = new(2026, 11, 24);               // actual dates reliable from

    [Fact]
    public void The_period_is_the_last_N_days_ending_today()
    {
        StaffPerformanceRules.PeriodStart(90, Today).Should().Be(new DateTime(2026, 9, 8));
        StaffPerformanceRules.PeriodStart(1, Today).Should().Be(Today);
        StaffPerformanceRules.PeriodStart(7, Today.AddHours(15)).Should().Be(new DateTime(2026, 11, 30));
    }

    [Theory]
    [InlineData(ActionStatus.ToDo,       0,   true)]    // planned end today
    [InlineData(ActionStatus.Done,       -89, true)]    // the period's first day
    [InlineData(ActionStatus.InProgress, -90, false)]   // the day before the period
    [InlineData(ActionStatus.ToDo,       1,   false)]   // tomorrow
    [InlineData(ActionStatus.Overdue,    -3,  true)]
    [InlineData(ActionStatus.InReview,   -3,  true)]
    [InlineData(ActionStatus.Deferred,   -3,  false)]   // Deferred is left out
    [InlineData(ActionStatus.Cancelled,  -3,  false)]   // Cancelled is left out
    public void Assigned_is_a_planned_end_in_the_period_without_Deferred_and_Cancelled(ActionStatus status, int dueInDays, bool expected)
    {
        StaffPerformanceRules.IsAssigned(status, Today.AddDays(dueInDays).AddHours(9), From, Today).Should().Be(expected);
    }

    [Theory]
    [InlineData(ActionStatus.Done,       -89, true)]    // actual end on the period's first day
    [InlineData(ActionStatus.Done,       -90, false)]   // the day before
    [InlineData(ActionStatus.Done,       0,   true)]    // today
    [InlineData(ActionStatus.InProgress, -5,  false)]   // not Done
    [InlineData(ActionStatus.Cancelled,  -5,  false)]
    public void Completed_is_Done_with_an_actual_end_in_the_period(ActionStatus status, int endInDays, bool expected)
    {
        StaffPerformanceRules.IsCompleted(status, Today.AddDays(endInDays), From).Should().Be(expected);
    }

    [Fact]
    public void Done_without_an_actual_end_is_completed_in_no_period_and_is_counted_on_its_own()
    {
        StaffPerformanceRules.IsCompleted(ActionStatus.Done, null, From).Should().BeFalse();
        StaffPerformanceRules.IsCompleted(ActionStatus.Done, null, DateTime.MinValue).Should().BeFalse();
        StaffPerformanceRules.IsDoneWithoutActualEnd(ActionStatus.Done, null).Should().BeTrue();
        StaffPerformanceRules.IsDoneWithoutActualEnd(ActionStatus.Done, Today).Should().BeFalse();
        StaffPerformanceRules.IsDoneWithoutActualEnd(ActionStatus.InProgress, null).Should().BeFalse();
    }

    [Fact]
    public void An_actual_end_is_judged_from_the_reliable_day_on_and_every_one_without_that_day()
    {
        StaffPerformanceRules.IsReliable(Since.AddDays(-1), Since).Should().BeFalse("the day before actual dates were recorded");
        StaffPerformanceRules.IsReliable(Since, Since).Should().BeTrue("the day actual dates began to be recorded");
        StaffPerformanceRules.IsReliable(Since.AddDays(1), Since.AddHours(13)).Should().BeTrue();
        StaffPerformanceRules.IsReliable(Since.AddDays(-400), null).Should().BeTrue("no reliable-from day = every actual end is judged");
    }

    [Theory]
    [InlineData(0,  0,  0, true)]     // on the due day — on time
    [InlineData(-1, 0,  0, true)]     // a day early
    [InlineData(1,  0,  0, false)]    // a day late
    [InlineData(1, 23,  0, false)]    // the times of day do not matter: the next day is late
    [InlineData(0, 23,  0, true)]     // ... and the same day is on time
    [InlineData(0,  0, 15, true)]     // an actual end later in the day than the planned end is still on time
    public void On_time_is_an_actual_end_not_after_the_planned_end_by_date(int endAfterDueDays, int dueHour, int endHour, bool onTime)
    {
        var due = Today.AddDays(-10).AddHours(dueHour);
        var end = Today.AddDays(-10 + endAfterDueDays).AddHours(endHour);
        StaffPerformanceRules.IsOnTime(end, due).Should().Be(onTime);
        StaffPerformanceRules.DaysLate(end, due).Should().Be(endAfterDueDays);
    }

    [Fact]
    public void The_rates_round_to_one_decimal_and_are_empty_without_anything_to_rate()
    {
        StaffPerformanceRules.OnTimeRate(2, 1).Should().Be(66.7m);
        StaffPerformanceRules.OnTimeRate(0, 3).Should().Be(0m);
        StaffPerformanceRules.OnTimeRate(0, 0).Should().BeNull();
        StaffPerformanceRules.AverageDaysLate([1, 2, 4]).Should().Be(2.3m);
        StaffPerformanceRules.AverageDaysLate([]).Should().BeNull();
        StaffPerformanceRules.DaysOverdue(Today.AddDays(-4).AddHours(10), Today).Should().Be(4);
        StaffPerformanceRules.DaysOverdue(Today.AddDays(3), Today).Should().Be(0, "an item flagged Overdue before its date is 0 days past it");
    }

    // ── Every function equals its predicate ──────────────────────────────────

    private static readonly ActionStatus[] Statuses = Enum.GetValues<ActionStatus>();

    /// <summary>Every status × planned end × actual end (none, and around the period, the reliable day and the due day), with and without assignees.</summary>
    private static List<ActionItem> Matrix()
    {
        var items = new List<ActionItem>();
        int[] dues = [-120, -91, -90, -89, -20, -12, -11, -10, 0, 1, 5];
        int?[] ends = [null, -91, -90, -89, -13, -12, -11, -10, -9, -1, 0];
        foreach (var status in Statuses)
        foreach (var due in dues)
        foreach (var end in ends)
        foreach (var assigned in new[] { true, false })
        {
            var item = new ActionItem
            {
                Id = Guid.NewGuid(), Status = status, DueDate = Today.AddDays(due).AddHours(9),
                ActualEndDate = end is { } e ? Today.AddDays(e) : null,
            };
            if (assigned) item.Assignees.Add(new ActionItemAssignee { ActionItemId = item.Id, UserId = "u" });
            items.Add(item);
        }
        return items;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Each_measure_predicate_selects_exactly_the_items_its_function_counts(bool withReliableDay)
    {
        DateTime? since = withReliableDay ? Today.AddDays(-11) : null;
        var items = Matrix();
        bool Judged(ActionItem a) => StaffPerformanceRules.IsReliable(a.ActualEndDate!.Value, since);
        bool Completed(ActionItem a) => a.Assignees.Count > 0 && StaffPerformanceRules.IsCompleted(a.Status, a.ActualEndDate, From);

        var expected = new Dictionary<string, Func<ActionItem, bool>>
        {
            [StaffPerformanceRules.Assigned]    = a => a.Assignees.Count > 0 && StaffPerformanceRules.IsAssigned(a.Status, a.DueDate, From, Today),
            [StaffPerformanceRules.Completed]   = Completed,
            [StaffPerformanceRules.OnTime]      = a => Completed(a) && Judged(a) && StaffPerformanceRules.IsOnTime(a.ActualEndDate!.Value, a.DueDate),
            [StaffPerformanceRules.Late]        = a => Completed(a) && Judged(a) && !StaffPerformanceRules.IsOnTime(a.ActualEndDate!.Value, a.DueDate),
            [StaffPerformanceRules.NotJudged]   = a => Completed(a) && !Judged(a),
            [StaffPerformanceRules.NoActualEnd] = a => a.Assignees.Count > 0 && StaffPerformanceRules.IsDoneWithoutActualEnd(a.Status, a.ActualEndDate),
        };
        expected.Keys.Should().BeEquivalentTo(StaffPerformanceRules.Measures);

        foreach (var (measure, function) in expected)
        {
            var predicate = StaffPerformanceRules.MeasurePredicate(measure, From, Today, since)!.Compile();
            var selected = items.Where(predicate).Select(a => a.Id).ToHashSet();
            selected.Should().BeEquivalentTo(items.Where(function).Select(a => a.Id), measure);
            if (measure != StaffPerformanceRules.NotJudged || withReliableDay) selected.Should().NotBeEmpty(measure);
        }

        StaffPerformanceRules.MeasurePredicate("ontime", From, Today, since).Should().BeNull("measures are exact names");
        StaffPerformanceRules.MeasurePredicate(null, From, Today, since).Should().BeNull();
    }

    [Fact]
    public void On_time_late_and_not_judged_split_the_completions_and_on_time_plus_late_is_what_was_judged()
    {
        var items = Matrix();
        int Count(string measure) => items.Count(StaffPerformanceRules.MeasurePredicate(measure, From, Today, Since)!.Compile());
        (Count(StaffPerformanceRules.OnTime) + Count(StaffPerformanceRules.Late) + Count(StaffPerformanceRules.NotJudged))
            .Should().Be(Count(StaffPerformanceRules.Completed));
    }
}
