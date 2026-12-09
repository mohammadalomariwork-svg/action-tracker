using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>WO-2026-12 W-3 — the rules of the project drill-down widgets (<see cref="ProjectWidgetRules"/>).</summary>
public class ProjectWidgetRulesTests
{
    private static readonly DateTime Today = new(2031, 2, 12, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void The_project_state_asks_for_a_project_shows_one_of_the_rows_and_nothing_else()
    {
        ProjectWidgetRules.ProjectState(null, inRows: false).Should().Be(ProjectWidgetRules.ChooseProject);
        ProjectWidgetRules.ProjectState(Guid.NewGuid(), inRows: true).Should().Be(ProjectWidgetRules.ProjectShown);
        ProjectWidgetRules.ProjectState(Guid.NewGuid(), inRows: false).Should().Be(ProjectWidgetRules.ProjectUnavailable);
        ProjectWidgetRules.ProjectMessage(ProjectWidgetRules.ChooseProject).Should().Be("Choose a project.");
        ProjectWidgetRules.ProjectMessage(ProjectWidgetRules.ProjectUnavailable).Should().Be("This project is not available to you.");
        ProjectWidgetRules.ProjectMessage(ProjectWidgetRules.ProjectShown).Should().BeNull();
    }

    [Theory]
    [InlineData(MilestoneStatus.NotStarted, false, false, false, true)]
    [InlineData(MilestoneStatus.Completed, false, false, false, true)]
    [InlineData(MilestoneStatus.Cancelled, true, true, false, false)]
    [InlineData(MilestoneStatus.InProgress, false, false, true, false)]
    [InlineData(MilestoneStatus.InProgress, true, false, true, true)]
    [InlineData(MilestoneStatus.InProgress, false, true, true, true)]
    [InlineData(MilestoneStatus.Cancelled, true, false, true, false)]
    public void Listed_milestones_are_the_counted_ones_and_key_only_keeps_gates_and_key_milestones(
        MilestoneStatus status, bool gate, bool key, bool keyOnly, bool listed) =>
        ProjectWidgetRules.IsListed(status, gate, key, keyOnly).Should().Be(listed);

    [Fact]
    public void The_forecast_finish_is_the_planned_end_unless_the_project_is_completed()
    {
        var planned = new DateTime(2031, 3, 31);
        var actual = new DateTime(2031, 1, 22);
        ProjectWidgetRules.Forecast(ProjectStatus.Active, planned, 4, null, null)
            .Should().Be(new ProjectWidgetRules.ForecastFinish(planned, 4, false));
        ProjectWidgetRules.Forecast(ProjectStatus.OnHold, planned, -2, actual, 3)
            .Should().Be(new ProjectWidgetRules.ForecastFinish(planned, -2, false));
        ProjectWidgetRules.Forecast(ProjectStatus.Completed, planned, 4, actual, 3)
            .Should().Be(new ProjectWidgetRules.ForecastFinish(actual, 3, true));
        ProjectWidgetRules.Forecast(ProjectStatus.Completed, planned, 4, null, null)
            .Should().Be(new ProjectWidgetRules.ForecastFinish(null, null, true), "completed before AM-8: blank, never the planned end");
    }

    [Fact]
    public void The_weeks_of_a_window_run_from_its_first_to_its_last_week_ending()
    {
        ProjectWidgetRules.WeekEndings(new DateOnly(2031, 1, 26), new DateOnly(2031, 2, 16))
            .Should().Equal(new DateOnly(2031, 1, 26), new DateOnly(2031, 2, 2), new DateOnly(2031, 2, 9), new DateOnly(2031, 2, 16));
        ProjectWidgetRules.WeekEndings(new DateOnly(2031, 2, 16), new DateOnly(2031, 2, 16)).Should().ContainSingle();
    }

    [Fact]
    public void History_starts_is_named_only_when_the_recorded_weeks_do_not_reach_the_first_week()
    {
        var from = new DateOnly(2030, 12, 29);
        var current = new DateOnly(2031, 2, 16);
        ProjectWidgetRules.HistoryStartsNote(null, from, current).Should().Be(current, "an empty table: this week");
        ProjectWidgetRules.HistoryStartsNote(new DateOnly(2031, 1, 26), from, current).Should().Be(new DateOnly(2031, 1, 26));
        ProjectWidgetRules.HistoryStartsNote(from, from, current).Should().BeNull();
        ProjectWidgetRules.HistoryStartsNote(new DateOnly(2030, 6, 1), from, current).Should().BeNull();
    }

    [Fact]
    public void Mine_is_the_callers_own_and_nobody_owns_for_an_anonymous_caller()
    {
        ProjectWidgetRules.IsMine("u-1", "u-1").Should().BeTrue();
        ProjectWidgetRules.IsMine("u-1", "U-1").Should().BeFalse("user ids compare exactly");
        ProjectWidgetRules.IsMine("u-1", "u-2").Should().BeFalse();
        ProjectWidgetRules.IsMine("", null).Should().BeFalse();
        ProjectWidgetRules.IsMine("", "").Should().BeFalse();
    }

    [Fact]
    public void Kinds_listed_are_the_chosen_ones_exactly()
    {
        ProjectWidgetRules.KindListed("Risk", ["Risk", "Issue"]).Should().BeTrue();
        ProjectWidgetRules.KindListed("Issue", ["Risk"]).Should().BeFalse();
        ProjectWidgetRules.KindListed("risk", ["Risk"]).Should().BeFalse();
        ProjectWidgetRules.KindListed("Risk", []).Should().BeFalse();
        ProjectWidgetRules.KindRisk.Should().Be(nameof(RiskKind.Risk));
        ProjectWidgetRules.KindIssue.Should().Be(nameof(RiskKind.Issue));
    }

    [Fact]
    public void Stale_days_count_from_the_moment_staleness_counts_from_and_only_when_stale()
    {
        var created = new DateTime(2030, 12, 1);
        ProjectWidgetRules.StaleDays(true, new DateTime(2031, 1, 20, 9, 0, 0), new DateTime(2031, 1, 6), created, Today).Should().Be(23);
        ProjectWidgetRules.StaleDays(true, null, new DateTime(2031, 1, 2), created, Today).Should().Be(41);
        ProjectWidgetRules.StaleDays(true, null, null, created, Today).Should().Be(73);
        ProjectWidgetRules.StaleDays(false, null, null, created, Today).Should().BeNull();
    }
}
