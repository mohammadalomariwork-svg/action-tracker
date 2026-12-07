using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectStatusUpdates;

/// <summary>
/// WO-2026-12 F-2: the stale rule and the request window (<see cref="StatusUpdateRules"/>).
/// A watched project (Active, On Hold) is stale when its last submitted update — with none yet,
/// its actual start, else its creation (owner's change 1) — lies more than 14 days back: 14 days
/// is not stale, 15 is. Days are calendar days; the time of day does not count.
/// </summary>
public class StatusUpdateRulesTests
{
    private static readonly DateTime Today = new(2026, 12, 7, 8, 30, 0, DateTimeKind.Utc);
    private static readonly DateTime LongAgo = Today.AddDays(-200);

    [Theory]
    [InlineData(ProjectStatus.Active, true)]
    [InlineData(ProjectStatus.OnHold, true)]
    [InlineData(ProjectStatus.Draft, false)]
    [InlineData(ProjectStatus.PendingApproval, false)]
    [InlineData(ProjectStatus.Completed, false)]
    [InlineData(ProjectStatus.Cancelled, false)]
    public void Only_active_and_on_hold_projects_are_watched(ProjectStatus status, bool watched)
    {
        StatusUpdateRules.IsWatched(status).Should().Be(watched);
        // Never stale when not watched, however old.
        StatusUpdateRules.IsStale(status, null, null, LongAgo, Today, 14).Should().Be(watched);
    }

    [Theory]
    [InlineData(13, false)]
    [InlineData(14, false)]
    [InlineData(15, true)]
    [InlineData(40, true)]
    public void A_project_is_stale_after_more_than_14_days_since_its_last_submitted_update(int daysAgo, bool stale)
    {
        var last = Today.Date.AddDays(-daysAgo).AddHours(17);
        StatusUpdateRules.DaysSince(last, Today).Should().Be(daysAgo);
        StatusUpdateRules.IsStale(ProjectStatus.Active, last, LongAgo, LongAgo, Today, 14).Should().Be(stale);
        StatusUpdateRules.IsStale(ProjectStatus.OnHold, last, LongAgo, LongAgo, Today, 14).Should().Be(stale);
    }

    [Fact]
    public void Days_are_calendar_days_not_24_hour_periods()
    {
        // Submitted late on the evening 14 days back, read early on the morning: still 14 days.
        var late = Today.Date.AddDays(-14).AddHours(23).AddMinutes(59);
        var early = Today.Date.AddMinutes(1);
        StatusUpdateRules.DaysSince(late, early).Should().Be(14);
        StatusUpdateRules.IsStale(ProjectStatus.Active, late, null, LongAgo, early, 14).Should().BeFalse();
        StatusUpdateRules.IsStale(ProjectStatus.Active, late.AddDays(-1), null, LongAgo, early, 14).Should().BeTrue();
    }

    [Fact]
    public void With_no_update_yet_the_actual_start_counts_when_set_else_the_creation()
    {
        // Change 1: the actual start (set at approval) first.
        StatusUpdateRules.StaleReference(null, Today.AddDays(-10), LongAgo).Should().Be(Today.AddDays(-10));
        StatusUpdateRules.IsStale(ProjectStatus.Active, null, Today.AddDays(-14), LongAgo, Today, 14).Should().BeFalse();
        StatusUpdateRules.IsStale(ProjectStatus.Active, null, Today.AddDays(-15), LongAgo, Today, 14).Should().BeTrue();

        // No actual start: the creation.
        StatusUpdateRules.StaleReference(null, null, Today.AddDays(-3)).Should().Be(Today.AddDays(-3));
        StatusUpdateRules.IsStale(ProjectStatus.Active, null, null, Today.AddDays(-14), Today, 14).Should().BeFalse();
        StatusUpdateRules.IsStale(ProjectStatus.Active, null, null, Today.AddDays(-15), Today, 14).Should().BeTrue();
    }

    [Fact]
    public void A_submitted_update_wins_over_the_actual_start_and_the_creation()
    {
        StatusUpdateRules.StaleReference(Today.AddDays(-2), LongAgo, LongAgo).Should().Be(Today.AddDays(-2));
        StatusUpdateRules.IsStale(ProjectStatus.Active, Today.AddDays(-2), LongAgo, LongAgo, Today, 14).Should().BeFalse();
        // An old update is stale even when the project started yesterday.
        StatusUpdateRules.IsStale(ProjectStatus.Active, Today.AddDays(-20), Today.AddDays(-1), Today.AddDays(-1), Today, 14).Should().BeTrue();
    }

    [Fact]
    public void The_day_count_comes_from_the_setting()
    {
        StatusUpdateRules.IsStale(ProjectStatus.Active, Today.AddDays(-8), null, LongAgo, Today, 7).Should().BeTrue();
        StatusUpdateRules.IsStale(ProjectStatus.Active, Today.AddDays(-7), null, LongAgo, Today, 7).Should().BeFalse();

        new PortfolioOptions().EffectiveStaleAfterDays.Should().Be(14);
        new PortfolioOptions { StaleAfterDays = 7 }.EffectiveStaleAfterDays.Should().Be(7);
        new PortfolioOptions { StaleAfterDays = 0 }.EffectiveStaleAfterDays.Should().Be(14);
        new PortfolioOptions { StaleAfterDays = -3 }.EffectiveStaleAfterDays.Should().Be(14);
    }

    [Fact]
    public void A_request_blocks_the_next_one_for_exactly_24_hours()
    {
        var at = new DateTime(2026, 12, 7, 9, 15, 0, DateTimeKind.Utc);
        StatusUpdateRules.BlocksNewRequest(at, at).Should().BeTrue();
        StatusUpdateRules.BlocksNewRequest(at, at.AddHours(24).AddTicks(-1)).Should().BeTrue();
        StatusUpdateRules.BlocksNewRequest(at, at.AddHours(24)).Should().BeFalse();
        StatusUpdateRules.BlocksNewRequest(at, at.AddHours(30)).Should().BeFalse();

        // The recorder's window: requests after (now − 24 h) block — the same boundary.
        var now = at.AddHours(24);
        (at > StatusUpdateRules.BlockingRequestsAfter(now)).Should().BeFalse();
        (at > StatusUpdateRules.BlockingRequestsAfter(now.AddTicks(-1))).Should().BeTrue();
    }
}
