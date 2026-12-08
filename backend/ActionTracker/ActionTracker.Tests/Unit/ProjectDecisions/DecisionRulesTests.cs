using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.ProjectDecisions;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectDecisions;

/// <summary>
/// WO-2026-12 F-3: the decision rules (<see cref="DecisionRules"/>, <see cref="ProjectDecisionRules"/>).
/// A pending decision is old when it was raised more than <c>Portfolio:DecisionOldAfterDays</c> (10)
/// calendar days back — 10 is not old, 11 is; it is overdue when it has a needed-by date before
/// today (owner's change 1: no date, never overdue). Decided and withdrawn decisions are neither.
/// Each rule is a function and a predicate, and both say the same for every case — the stats count
/// with the predicates, the list's rows carry the functions.
/// </summary>
public class DecisionRulesTests
{
    private static readonly DateTime Today = new(2026, 12, 7, 8, 30, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(9, false)]
    [InlineData(10, false)]
    [InlineData(11, true)]
    [InlineData(60, true)]
    public void A_pending_decision_is_old_after_more_than_10_days(int daysAgo, bool old)
    {
        var raised = Today.Date.AddDays(-daysAgo).AddHours(16);
        DecisionRules.DaysPending(raised, Today).Should().Be(daysAgo);
        DecisionRules.IsOld(ProjectDecisionStatus.Pending, raised, Today, 10).Should().Be(old);
        DecisionRules.IsOld(ProjectDecisionStatus.Decided, raised, Today, 10).Should().BeFalse();
        DecisionRules.IsOld(ProjectDecisionStatus.Withdrawn, raised, Today, 10).Should().BeFalse();
    }

    [Fact]
    public void Days_are_calendar_days_not_24_hour_periods()
    {
        var late = Today.Date.AddDays(-10).AddHours(23).AddMinutes(59);
        var early = Today.Date.AddMinutes(1);
        DecisionRules.DaysPending(late, early).Should().Be(10);
        DecisionRules.IsOld(ProjectDecisionStatus.Pending, late, early, 10).Should().BeFalse();
        DecisionRules.IsOld(ProjectDecisionStatus.Pending, late.AddDays(-1), early, 10).Should().BeTrue();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(-1, true)]
    [InlineData(0, false)]
    [InlineData(1, false)]
    public void Overdue_needs_a_needed_by_date_before_today(int? dueOffset, bool overdue)
    {
        DateTime? due = dueOffset is { } d ? Today.Date.AddDays(d) : null;
        DecisionRules.IsOverdue(ProjectDecisionStatus.Pending, due, Today).Should().Be(overdue);
        DecisionRules.IsOverdue(ProjectDecisionStatus.Decided, due, Today).Should().BeFalse();
        DecisionRules.IsOverdue(ProjectDecisionStatus.Withdrawn, due, Today).Should().BeFalse();
    }

    [Fact]
    public void Each_function_equals_its_predicate_for_every_case()
    {
        var statuses = Enum.GetValues<ProjectDecisionStatus>();
        var raisedTimes = Enumerable.Range(0, 30).SelectMany(d => new[]
        {
            Today.Date.AddDays(-d), Today.Date.AddDays(-d).AddHours(12), Today.Date.AddDays(-d).AddHours(23).AddMinutes(59).AddSeconds(59),
        }).ToList();
        DateTime?[] dues =
        {
            null, Today.Date.AddDays(-30), Today.Date.AddDays(-1), Today.Date.AddDays(-1).AddHours(23), Today.Date,
            Today.Date.AddHours(12), Today.Date.AddDays(1), Today.Date.AddDays(30),
        };
        var todays = new[] { Today, Today.Date, Today.Date.AddHours(23).AddMinutes(59) };

        var cases = 0;
        foreach (var today in todays)
        foreach (var threshold in new[] { 0, 1, 10, 14 })
        {
            var old = DecisionRules.OldPredicate(today, threshold).Compile();
            var overdue = DecisionRules.OverduePredicate(today).Compile();
            foreach (var status in statuses)
            foreach (var raised in raisedTimes)
            foreach (var due in dues)
            {
                var d = new ProjectDecision { Status = status, RaisedAt = raised, NeededByDate = due };
                old(d).Should().Be(DecisionRules.IsOld(status, raised, today, threshold), $"old {status} {raised:o} {today:o} > {threshold}");
                overdue(d).Should().Be(DecisionRules.IsOverdue(status, due, today), $"overdue {status} {due:o} {today:o}");
                cases++;
            }
        }
        cases.Should().BeGreaterThan(5000);
    }

    [Fact]
    public void The_old_threshold_defaults_to_10_days_and_a_bad_setting_falls_back_to_it()
    {
        new PortfolioOptions().EffectiveDecisionOldAfterDays.Should().Be(10);
        new PortfolioOptions { DecisionOldAfterDays = 21 }.EffectiveDecisionOldAfterDays.Should().Be(21);
        new PortfolioOptions { DecisionOldAfterDays = 0 }.EffectiveDecisionOldAfterDays.Should().Be(10);
        new PortfolioOptions { DecisionOldAfterDays = -3 }.EffectiveDecisionOldAfterDays.Should().Be(10);
    }

    [Theory]
    [InlineData(ProjectStatus.Draft, true)]
    [InlineData(ProjectStatus.Active, true)]
    [InlineData(ProjectStatus.OnHold, true)]
    [InlineData(ProjectStatus.PendingApproval, false)]
    [InlineData(ProjectStatus.Completed, false)]
    [InlineData(ProjectStatus.Cancelled, false)]
    public void Raise_edit_delete_and_restore_follow_the_milestone_open_project_rule(ProjectStatus status, bool open)
    {
        ProjectDecisionRules.IsOpenForChanges(status).Should().Be(open);
        ProjectDecisionRules.IsOpenForChanges(status).Should().Be(ActionTracker.Application.Features.Projects.ProjectContentRules.IsOpen(status));
        (ProjectDecisionRules.ClosedReason(status) is null).Should().Be(open);
        var act = () => ProjectDecisionRules.EnsureOpen(status);
        if (open) act.Should().NotThrow();
        else act.Should().Throw<ActionTracker.Application.Features.Projects.ProjectClosedForChangesException>()
            .WithMessage(ProjectDecisionRules.ClosedReason(status));
    }
}
