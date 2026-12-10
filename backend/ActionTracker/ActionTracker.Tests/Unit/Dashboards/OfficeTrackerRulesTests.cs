using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-12 W-4 — <see cref="OfficeTrackerRules"/> and <see cref="OfficeTrackerMeasures"/>: hand-built cases on both sides
/// of each boundary, and every W-4 function equal to its list predicate over a status × date matrix (a list equals its
/// figure), the closures of "closed per week" equal to the D-5 measures they name.
/// </summary>
public class OfficeTrackerRulesTests
{
    private static readonly DateTime Today = new(2026, 12, 10);   // a Thursday
    private static readonly DateTime Since = new(2026, 11, 24);   // actual dates reliable from

    private static readonly ActionStatus[] Statuses = Enum.GetValues<ActionStatus>();

    private static IEnumerable<DateTime> Days(int from, int to)
    {
        for (var d = from; d <= to; d++)
            foreach (var hours in new[] { 0.0, 9.5, 23.99 })
                yield return Today.AddDays(d).AddHours(hours);
    }

    // ── Weeks ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("2026-12-07", "2026-12-07")]   // Monday
    [InlineData("2026-12-10", "2026-12-07")]   // Thursday
    [InlineData("2026-12-13", "2026-12-07")]   // Sunday ends the week
    [InlineData("2026-12-14", "2026-12-14")]
    public void A_week_runs_Monday_to_Sunday(string day, string monday)
    {
        OfficeTrackerRules.WeekStart(DateTime.Parse(day).AddHours(15)).Should().Be(DateTime.Parse(monday));
        OfficeTrackerRules.WeekStart(DateTime.Parse(day)).Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void The_weeks_shown_end_with_the_current_one_oldest_first()
    {
        OfficeTrackerRules.WeekStarts(4, Today).Should().Equal(
            new DateTime(2026, 11, 16), new DateTime(2026, 11, 23), new DateTime(2026, 11, 30), new DateTime(2026, 12, 7));
        OfficeTrackerRules.WeekStarts(0, Today).Should().Equal(new DateTime(2026, 12, 7));
        OfficeTrackerRules.IsInWeek(new DateTime(2026, 12, 13, 23, 0, 0), new DateTime(2026, 12, 7)).Should().BeTrue();
        OfficeTrackerRules.IsInWeek(new DateTime(2026, 12, 14), new DateTime(2026, 12, 7)).Should().BeFalse();
        OfficeTrackerRules.IsInWeek(new DateTime(2026, 12, 6, 23, 0, 0), new DateTime(2026, 12, 7)).Should().BeFalse();
    }

    [Fact]
    public void The_period_of_a_widgets_measures_is_its_days_else_the_weeks_of_closed_per_week()
    {
        OfficeTrackerRules.PeriodStart(30, null, Today).Should().Be(Today.AddDays(-29));
        OfficeTrackerRules.PeriodStart(null, 4, Today).Should().Be(new DateTime(2026, 11, 16));
        OfficeTrackerRules.PeriodStart(null, null, Today).Should().BeNull();
    }

    // ── Closures: the D-5 measures by week ───────────────────────────────────

    [Fact]
    public void A_closure_is_on_time_late_or_not_judged_exactly_as_the_D5_measure_of_the_same_name()
    {
        var from = new DateTime(2026, 11, 16);
        var count = 0;
        string[] measures = [OfficeTrackerRules.ClosedOnTime, OfficeTrackerRules.ClosedLate, OfficeTrackerRules.ClosedNotJudged];
        foreach (var reliable in new DateTime?[] { Since, null })
        {
            var predicates = measures.ToDictionary(m => m, m => StaffPerformanceRules.MeasurePredicate(m, from, Today, reliable)!.Compile());
            foreach (var status in Statuses)
            foreach (var due in Days(-30, 2))
            foreach (var end in Days(-30, 0).Select(d => (DateTime?)d).Append(null).Where((_, i) => i % 2 == 0))
            foreach (var assigned in new[] { true, false })
            {
                var item = new ActionItem { Status = status, DueDate = due, ActualEndDate = end };
                if (assigned) item.Assignees.Add(new ActionItemAssignee { UserId = "u" });
                var kind = OfficeTrackerRules.ClosureOf(status, due, end, assigned, from, reliable);
                foreach (var measure in measures)
                {
                    predicates[measure](item).Should().Be(kind == measure,
                        $"{measure}: {status}, due {due:s}, end {end:s}, assigned {assigned}, reliable {reliable:d}");
                    count++;
                }
            }
        }
        count.Should().BeGreaterThan(10_000);
    }

    [Fact]
    public void Hand_built_closures()
    {
        var from = new DateTime(2026, 11, 16);
        OfficeTrackerRules.ClosureOf(ActionStatus.Done, Today, Today.AddHours(20), true, from, Since).Should().Be("onTime", "the due day is on time");
        OfficeTrackerRules.ClosureOf(ActionStatus.Done, Today.AddDays(-1), Today, true, from, Since).Should().Be("late");
        OfficeTrackerRules.ClosureOf(ActionStatus.Done, Today, Since.AddDays(-1), true, from, Since).Should().Be("notJudged");
        OfficeTrackerRules.ClosureOf(ActionStatus.Done, Today, Since.AddDays(-1), true, from, null).Should().Be("onTime", "every date is reliable");
        OfficeTrackerRules.ClosureOf(ActionStatus.Done, Today, Today, false, from, Since).Should().BeNull("no assignee: the measures judge none");
        OfficeTrackerRules.ClosureOf(ActionStatus.Done, Today, from.AddDays(-1), true, from, Since).Should().BeNull("before the weeks shown");
        OfficeTrackerRules.ClosureOf(ActionStatus.Cancelled, Today, Today, true, from, Since).Should().BeNull();
        OfficeTrackerRules.ClosureOf(ActionStatus.Done, Today, null, true, from, Since).Should().BeNull("no actual end");
    }

    // ── The W-4 list measures: function = predicate ──────────────────────────

    [Fact]
    public void Created_in_the_period_is_its_list_predicate()
    {
        var from = Today.AddDays(-6).AddHours(13);   // the period's first day, whatever the time
        var predicate = OfficeTrackerRules.MeasurePredicate(OfficeTrackerRules.MeasureCreated, from, Since)!.Compile();
        foreach (var created in Days(-10, 0))
        {
            var item = new ActionItem { CreatedAt = created };
            predicate(item).Should().Be(OfficeTrackerRules.IsCreatedIn(created, from), $"created {created:s}");
        }
        OfficeTrackerRules.IsCreatedIn(Today.AddDays(-6), from).Should().BeTrue("the first day counts whole");
        OfficeTrackerRules.IsCreatedIn(Today.AddDays(-7).AddHours(23.9), from).Should().BeFalse();
    }

    [Fact]
    public void Days_to_close_lists_the_closures_its_average_is_taken_over()
    {
        var from = Today.AddDays(-20);
        foreach (var reliable in new DateTime?[] { Since, null })
        {
            var predicate = OfficeTrackerRules.MeasurePredicate(OfficeTrackerRules.MeasureDaysToClose, from, reliable)!.Compile();
            foreach (var status in Statuses)
            foreach (var end in Days(-30, 0).Select(d => (DateTime?)d).Append(null))
                predicate(new ActionItem { Status = status, ActualEndDate = end })
                    .Should().Be(ActionItemRules.CountsForDaysToClose(status, end, from, reliable), $"{status}, end {end:s}");
        }
    }

    [Fact]
    public void Extension_requests_list_the_items_with_one_pending()
    {
        var predicate = OfficeTrackerRules.MeasurePredicate(OfficeTrackerRules.MeasureExtensionRequest, Today, Since)!.Compile();
        foreach (var type in Enum.GetValues<WorkflowRequestType>())
        foreach (var status in Enum.GetValues<WorkflowRequestStatus>())
        foreach (var deleted in new[] { false, true })
        foreach (var newDue in new DateTime?[] { null, Today.AddDays(-1), Today.AddHours(20), Today.AddDays(1) })
        {
            var item = new ActionItem { DueDate = Today };
            item.WorkflowRequests.Add(new ActionItemWorkflowRequest
            {
                RequestType = type, Status = status, IsDeleted = deleted, RequestedNewDueDate = newDue, ActionItem = item,
            });
            predicate(item).Should().Be(ActionItemRules.IsExtensionRequest(type, status, deleted, newDue, item.DueDate),
                $"{type} {status} deleted {deleted} new {newDue:s}");
        }
        predicate(new ActionItem { DueDate = Today }).Should().BeFalse("no request");
    }

    [Fact]
    public void An_unknown_measure_has_no_W4_predicate()
    {
        OfficeTrackerRules.MeasurePredicate("onTime", Today, Since).Should().BeNull("a D-5 measure is not W-4's");
        OfficeTrackerRules.MeasurePredicate("Created", Today, Since).Should().BeNull("keys are exact");
        OfficeTrackerRules.MeasurePredicate(null, Today, Since).Should().BeNull();
    }

    // ── Tiles, targets, sources, owners ─────────────────────────────────────

    [Fact]
    public void Averages_and_targets()
    {
        OfficeTrackerRules.AverageDaysToClose([]).Should().BeNull();
        OfficeTrackerRules.AverageDaysToClose([30, 29, 29]).Should().Be(29.3m);
        OfficeTrackerRules.AverageDaysToClose([1, 2]).Should().Be(1.5m);

        OfficeTrackerRules.MeetsOnTimeTarget(null, 80).Should().BeNull("nothing judged");
        OfficeTrackerRules.MeetsOnTimeTarget(80m, 80).Should().BeTrue("at least the target");
        OfficeTrackerRules.MeetsOnTimeTarget(79.9m, 80).Should().BeFalse();
        OfficeTrackerRules.MeetsDaysTarget(null, 14).Should().BeNull("nothing closed");
        OfficeTrackerRules.MeetsDaysTarget(14m, 14).Should().BeTrue("at most the target");
        OfficeTrackerRules.MeetsDaysTarget(14.1m, 14).Should().BeFalse();
    }

    [Fact]
    public void A_source_bar_counts_open_items_or_those_created_in_the_period()
    {
        var from = Today.AddDays(-9);
        foreach (var status in Statuses)
        foreach (var created in Days(-20, 0))
        {
            OfficeTrackerRules.CountsForSource(OfficeTrackerRules.CountOpen, status, created, from).Should().Be(ActionItemRules.IsOpen(status));
            OfficeTrackerRules.CountsForSource(OfficeTrackerRules.CountPeriod, status, created, from).Should().Be(created >= from.Date);
        }
        OfficeTrackerRules.SourceOrder.Should().Equal(ActionSource.Meeting, ActionSource.Email, ActionSource.Manual, ActionSource.ProjectMilestone);
        OfficeTrackerRules.SourceOrder.Should().BeEquivalentTo(Enum.GetValues<ActionSource>(), "every source has its bar");
    }

    [Fact]
    public void Owners_most_open_first_then_most_overdue_then_by_name()
    {
        var owners = new[]
        {
            (Open: 2, Overdue: 0, Name: "Bea", Id: "1"), (Open: 3, Overdue: 0, Name: "Cy", Id: "2"),
            (Open: 2, Overdue: 1, Name: "Al", Id: "3"), (Open: 2, Overdue: 0, Name: "al", Id: "4"),
        };
        OfficeTrackerRules.OwnersFirst(owners, o => (o.Open, o.Overdue, o.Name, o.Id)).Select(o => o.Id)
            .Should().Equal("2", "3", "4", "1");
    }

    [Theory]
    [InlineData("office.actions-tracker", "pageSize", 5, 50, 10)]
    [InlineData("office.actions-stats", "onTimeTarget", 0, 100, 80)]
    [InlineData("office.actions-stats", "daysTarget", 1, 365, 14)]
    [InlineData("office.actions-by-owner", "topN", 1, 50, 6)]
    [InlineData("office.actions-closed-per-week", "weeks", 4, 26, 4)]
    public void The_whole_number_settings_take_their_range_and_default(string key, string name, int min, int max, int fallback)
    {
        var widget = WidgetCatalog.Find(key)!;
        string Saved(int n) => WidgetSettings.Normalize(widget, WidgetSettings.ToElement($$"""{"{{name}}":{{n}}}"""));

        Saved(min).Should().Be($$"""{"{{name}}":{{min}}}""");
        Saved(max).Should().Be($$"""{"{{name}}":{{max}}}""");
        FluentActions.Invoking(() => Saved(min - 1)).Should().Throw<ArgumentException>().WithMessage($"*from {min} to {max}*");
        FluentActions.Invoking(() => Saved(max + 1)).Should().Throw<ArgumentException>().WithMessage($"*from {min} to {max}*");
        new WidgetSettingValues(widget, null).Int(name).Should().Be(fallback);
    }

    [Fact]
    public void The_board_shows_every_status()
    {
        OfficeTrackerRules.BoardStatuses.Should().BeEquivalentTo(Statuses);
        OfficeTrackerRules.BoardStatuses.Should().OnlyHaveUniqueItems();
    }

    // ── Which widgets take which measures ────────────────────────────────────

    [Fact]
    public void The_W4_measures_are_only_for_the_W4_widgets()
    {
        OfficeTrackerMeasures.Keys.Should().BeEquivalentTo(
            WidgetCatalog.All.Where(w => w.Key.StartsWith("office.actions-") && w.Key is not "office.actions-by-department" and not "office.actions-list")
                .Select(w => w.Key));
        foreach (var w in WidgetCatalog.All)
        {
            var w4 = OfficeTrackerMeasures.Keys.Contains(w.Key);
            (OfficeTrackerMeasures.Predicate(w, OfficeTrackerRules.MeasureCreated, Today, Since) != null).Should().Be(w4, w.Key);
            OfficeTrackerMeasures.Predicate(w, "onTime", Today, Since).Should().BeNull(w.Key);
            OfficeTrackerMeasures.MeasuresOf(w).Should().Equal(
                w4 ? StaffPerformanceRules.Measures.Concat(OfficeTrackerRules.Measures) : StaffPerformanceRules.Measures, w.Key);

            var start = OfficeTrackerMeasures.PeriodStart(w, null, Today);
            if (w.Settings.Any(s => s.Name == "periodDays")) start.Should().Be(Today.AddDays(-89), w.Key);
            else if (w.Key == "office.actions-closed-per-week") start.Should().Be(new DateTime(2026, 11, 16), w.Key);
            else start.Should().BeNull(w.Key);
        }
        OfficeTrackerMeasures.PeriodStart(WidgetCatalog.Find("office.actions-closed-per-week")!, """{"weeks":6}""", Today)
            .Should().Be(new DateTime(2026, 11, 2), "the stored setting");
    }
}
