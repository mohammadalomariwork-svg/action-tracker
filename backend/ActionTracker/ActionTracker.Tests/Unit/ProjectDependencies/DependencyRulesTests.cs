using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.ProjectDependencies;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectDependencies;

/// <summary>
/// WO-2026-12 F-4: the dependency rules. <see cref="DependencyRules"/> (DashboardRules.cs) — the two
/// dates and the slack in working days of the successor's calendar (finish-to-start: Mon → Tue = 0,
/// Mon → Thu = 2, Fri → Mon over a weekend = 0, Mon → Mon = −1; negative = a conflict, which is
/// exactly "the successor starts on or before the day the predecessor finishes").
/// <see cref="ProjectDependencyRules"/> — the ends (two different things; inside one project only a
/// milestone to another milestone), the note, the open-project rule, and the loop check on start /
/// finish events (A → B → A is refused; a milestone lies inside its project; interleaved hand-offs
/// between milestones are not a loop).
/// </summary>
public class DependencyRulesTests
{
    // 2031-01-06 is a Monday.
    private static readonly DateOnly Mon = new(2031, 1, 6);
    private static DateOnly Tue => Mon.AddDays(1);
    private static DateOnly Wed => Mon.AddDays(2);
    private static DateOnly Thu => Mon.AddDays(3);
    private static DateOnly Fri => Mon.AddDays(4);
    private static DateOnly Sat => Mon.AddDays(5);
    private static DateOnly Sun => Mon.AddDays(6);
    private static DateOnly NextMon => Mon.AddDays(7);
    private static DateOnly NextTue => Mon.AddDays(8);

    private static bool MonToFri(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);

    // ── Slack ────────────────────────────────────────────────────────────────

    [Fact]
    public void The_test_week_starts_on_a_Monday()
    {
        Mon.DayOfWeek.Should().Be(DayOfWeek.Monday);
        Fri.DayOfWeek.Should().Be(DayOfWeek.Friday);
    }

    public static IEnumerable<object[]> SlackCases() => new[]
    {
        // predecessor finishes, successor starts, slack
        new object[] { Mon, Tue, 0 },        // the next day: no day in between
        new object[] { Mon, Wed, 1 },
        new object[] { Mon, Thu, 2 },
        new object[] { Fri, NextMon, 0 },    // over a weekend: no working day in between
        new object[] { Fri, NextTue, 1 },
        new object[] { Thu, NextMon, 1 },    // Fri only
        new object[] { Fri, Sat, 0 },
        new object[] { Sat, Sun, 0 },
        new object[] { Mon, Mon, -1 },       // the same day: a conflict
        new object[] { Tue, Mon, -2 },       // Mon and Tue
        new object[] { NextMon, Fri, -2 },   // Fri and the next Mon (the weekend does not count)
        new object[] { NextMon, Sat, -1 },
        new object[] { Sat, Sat, -1 },       // the same day, not a working day: still a conflict
        new object[] { Sun, Sat, -1 },       // before, no working day in between: still a conflict
    };

    [Theory]
    [MemberData(nameof(SlackCases))]
    public void Slack_counts_working_days_finish_to_start(DateOnly predecessor, DateOnly successor, int slack)
    {
        DependencyRules.SlackWorkingDays(MonToFri, predecessor, successor).Should().Be(slack);
        DependencyRules.IsConflict(slack).Should().Be(successor <= predecessor);
    }

    [Fact]
    public void Slack_uses_the_calendar_it_is_given()
    {
        // Wednesday a holiday: Mon → Thu leaves Tue only.
        bool withHoliday(DateOnly d) => MonToFri(d) && d != Wed;
        DependencyRules.SlackWorkingDays(withHoliday, Mon, Thu).Should().Be(1);
        DependencyRules.SlackWorkingDays(withHoliday, Thu, Tue).Should().Be(-2);   // Tue, Thu
        // Every day a working day: the weekend counts.
        DependencyRules.SlackWorkingDays(_ => true, Fri, NextMon).Should().Be(2);
    }

    [Fact]
    public void Conflict_is_negative_slack_only()
    {
        DependencyRules.IsConflict(-1).Should().BeTrue();
        DependencyRules.IsConflict(0).Should().BeFalse();
        DependencyRules.IsConflict(5).Should().BeFalse();
    }

    [Fact]
    public void The_dates_are_the_milestone_dates_else_the_project_dates_without_the_time()
    {
        var projectStart = new DateTime(2031, 1, 6, 14, 0, 0);
        var projectEnd = new DateTime(2031, 6, 30, 23, 59, 0);
        var milestoneStart = new DateTime(2031, 2, 3, 9, 0, 0);
        var milestoneDue = new DateTime(2031, 3, 14, 18, 0, 0);

        DependencyRules.PredecessorDate(projectEnd, null).Should().Be(new DateOnly(2031, 6, 30));
        DependencyRules.PredecessorDate(projectEnd, milestoneDue).Should().Be(new DateOnly(2031, 3, 14));
        DependencyRules.SuccessorDate(projectStart, null).Should().Be(new DateOnly(2031, 1, 6));
        DependencyRules.SuccessorDate(projectStart, milestoneStart).Should().Be(new DateOnly(2031, 2, 3));
    }

    // ── The ends ─────────────────────────────────────────────────────────────

    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(),
        A1 = Guid.NewGuid(), A2 = Guid.NewGuid(), B1 = Guid.NewGuid(), B2 = Guid.NewGuid();

    private static DependencyEnd P(Guid project) => new(project, null);
    private static DependencyEnd M(Guid project, Guid milestone) => new(project, milestone);

    [Fact]
    public void Inside_one_project_only_a_milestone_to_another_milestone_is_a_dependency()
    {
        ProjectDependencyRules.IsSelfLink(P(A), P(A)).Should().BeTrue("a project cannot need itself");
        ProjectDependencyRules.IsSelfLink(P(A), M(A, A1)).Should().BeTrue("a milestone lies inside its own project");
        ProjectDependencyRules.IsSelfLink(M(A, A1), P(A)).Should().BeTrue();
        ProjectDependencyRules.IsSelfLink(M(A, A1), M(A, A1)).Should().BeTrue("a milestone cannot need itself");
        ProjectDependencyRules.IsSelfLink(M(A, A1), M(A, A2)).Should().BeFalse();
        ProjectDependencyRules.IsSelfLink(P(A), P(B)).Should().BeFalse();
        ProjectDependencyRules.IsSelfLink(M(A, A1), M(B, B1)).Should().BeFalse();
        ProjectDependencyRules.IsSelfLink(P(A), M(B, B1)).Should().BeFalse();

        var refused = () => ProjectDependencyRules.EnsureNotSelfLink(P(A), M(A, A1));
        refused.Should().Throw<ProjectRuleViolationException>().WithMessage(ProjectDependencyRules.SelfLink);
        ProjectDependencyRules.EnsureNotSelfLink(M(A, A1), M(A, A2));
    }

    [Fact]
    public void The_note_is_500_characters_at_most_after_trimming()
    {
        ProjectDependencyRules.EnsureNote(null);
        ProjectDependencyRules.EnsureNote(new string('x', 500));
        ProjectDependencyRules.EnsureNote("  " + new string('x', 500) + "  ");
        var refused = () => ProjectDependencyRules.EnsureNote(new string('x', 501));
        refused.Should().Throw<ProjectRuleViolationException>().WithMessage(ProjectDependencyRules.NoteTooLong);
    }

    [Theory]
    [InlineData(ProjectStatus.Draft, null)]
    [InlineData(ProjectStatus.Active, null)]
    [InlineData(ProjectStatus.OnHold, null)]
    [InlineData(ProjectStatus.PendingApproval, ProjectDependencyRules.PendingApprovalLocked)]
    [InlineData(ProjectStatus.Completed, ProjectDependencyRules.CompletedLocked)]
    [InlineData(ProjectStatus.Cancelled, ProjectDependencyRules.CancelledLocked)]
    public void Adding_and_removing_need_an_open_successor_project(ProjectStatus status, string? reason)
    {
        ProjectDependencyRules.ClosedReason(status).Should().Be(reason);
        var act = () => ProjectDependencyRules.EnsureOpen(status);
        if (reason is null) act.Should().NotThrow();
        else act.Should().Throw<ProjectClosedForChangesException>().WithMessage(reason);

        var watched = new ProjectAccess(A, Guid.NewGuid(), status, WorkspaceLevel: true, IsLeadProjectManager: false,
            IsAdditionalProjectManager: false, IsSponsor: true, IsViewer: false, IsTeamMember: false);
        var managed = watched with { IsAdditionalProjectManager = true };
        ProjectDependencyRules.CanChange(managed).Should().Be(reason is null);
        ProjectDependencyRules.CanChange(watched).Should().BeFalse();
    }

    // ── Loops ────────────────────────────────────────────────────────────────

    private static DependencyLink L(DependencyEnd predecessor, DependencyEnd successor) => new(Guid.NewGuid(), predecessor, successor);

    private static string Label(DependencyEnd e) =>
        (e.ProjectId == A ? "A" : e.ProjectId == B ? "B" : "C")
        + (e.MilestoneId is null ? "" : e.MilestoneId == A1 || e.MilestoneId == B1 ? ".m1" : ".m2");

    [Fact]
    public void A_needs_B_and_B_needs_A_is_a_loop()
    {
        var ab = L(P(A), P(B));
        var ba = L(P(B), P(A));
        var cycle = ProjectDependencyRules.FindCycle(new[] { ab }, ba);
        cycle.Should().Equal(ba, ab);
        ProjectDependencyRules.DescribeCycle(cycle!, Label).Should().Be("B → A → B");
        ProjectDependencyRules.CycleMessage("B → A → B").Should()
            .Be("This dependency would close a loop: B → A → B. A chain of dependencies cannot lead back to where it starts.");
    }

    [Fact]
    public void A_three_project_loop_is_found_in_order()
    {
        var ab = L(P(A), P(B));
        var bc = L(P(B), P(C));
        var ca = L(P(C), P(A));
        var cycle = ProjectDependencyRules.FindCycle(new[] { bc, ab }, ca);
        cycle.Should().Equal(ca, ab, bc);
        ProjectDependencyRules.DescribeCycle(cycle!, Label).Should().Be("C → A → B → C");
    }

    [Fact]
    public void A_chain_that_does_not_lead_back_is_not_a_loop()
    {
        var ab = L(P(A), P(B));
        var bc = L(P(B), P(C));
        ProjectDependencyRules.FindCycle(new[] { ab, bc }, L(P(A), P(C))).Should().BeNull("A → C beside A → B → C is redundant, not a loop");
        ProjectDependencyRules.FindCycle(new[] { ab }, L(P(A), M(B, B1))).Should().BeNull();
        ProjectDependencyRules.FindCycle(Array.Empty<DependencyLink>(), L(P(A), P(B))).Should().BeNull();
    }

    [Fact]
    public void Interleaved_hand_offs_between_milestones_are_not_a_loop()
    {
        // A's first milestone feeds B's first; B's second feeds A's second.
        var forward = L(M(A, A1), M(B, B1));
        ProjectDependencyRules.FindCycle(new[] { forward }, L(M(B, B2), M(A, A2))).Should().BeNull();
    }

    [Fact]
    public void A_milestone_lies_inside_its_project()
    {
        // B starts after A ends; a milestone of B cannot then be needed by A.
        var ab = L(P(A), P(B));
        var b1a = L(M(B, B1), P(A));
        var cycle = ProjectDependencyRules.FindCycle(new[] { ab }, b1a);
        cycle.Should().Equal(b1a, ab);
        ProjectDependencyRules.DescribeCycle(cycle!, Label).Should().Be("B.m1 → A → B");

        // A's milestone feeds B; B cannot then be needed by A (A starts before its milestone).
        var a1b = L(M(A, A1), P(B));
        var ba = L(P(B), P(A));
        cycle = ProjectDependencyRules.FindCycle(new[] { a1b }, ba);
        cycle.Should().Equal(ba, a1b);
        ProjectDependencyRules.DescribeCycle(cycle!, Label).Should().Be("B → A, A.m1 → B");
    }

    [Fact]
    public void A_loop_inside_one_project_is_found()
    {
        var forward = L(M(A, A1), M(A, A2));
        ProjectDependencyRules.FindCycle(new[] { forward }, L(M(A, A2), M(A, A1))).Should().NotBeNull();
    }

    [Fact]
    public void Only_the_links_given_are_followed()
    {
        // A → B → C exists, but B → C is not among the links the caller sees: C → A is not found.
        var ab = L(P(A), P(B));
        ProjectDependencyRules.FindCycle(new[] { ab }, L(P(C), P(A))).Should().BeNull();
    }

    [Fact]
    public void The_link_being_checked_is_never_counted_twice()
    {
        var ab = L(P(A), P(B));
        ProjectDependencyRules.FindCycle(new[] { ab }, ab).Should().BeNull();
    }

    [Fact]
    public void A_stored_version_of_the_link_being_checked_is_left_out()
    {
        // The link being checked replaces a stored row with its id: the old ends (B → A) are not part
        // of the graph it is checked against, so turning it into A → B is not a loop with itself.
        var stored = L(P(B), P(A));
        var turned = new DependencyLink(stored.Id, P(A), P(B));
        ProjectDependencyRules.FindCycle(new[] { stored }, turned).Should().BeNull();

        // Another link with the same ends does close the loop.
        ProjectDependencyRules.FindCycle(new[] { L(P(B), P(A)) }, turned).Should().NotBeNull();
    }
}
