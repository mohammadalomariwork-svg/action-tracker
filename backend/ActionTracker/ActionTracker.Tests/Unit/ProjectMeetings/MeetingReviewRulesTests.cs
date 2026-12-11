using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ProjectMeetings;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.ProjectMeetings;

/// <summary>WO-2026-14 MM-3 — the review's pure rules: what a row becomes, the meeting date as source date, the rights.</summary>
public class MeetingReviewRulesTests
{
    [Theory]
    [InlineData(1, ActionStatus.ToDo)]
    [InlineData(2, ActionStatus.InProgress)]
    [InlineData(3, ActionStatus.ToDo)]
    [InlineData(4, ActionStatus.ToDo)]
    [InlineData(0, ActionStatus.ToDo)]
    public void Q10_status_in_the_minutes_to_the_item_s_status(int extracted, ActionStatus expected) =>
        MeetingReviewRules.StatusFor(extracted).Should().Be(expected);

    [Fact]
    public void Only_completed_in_the_minutes_is_flagged() =>
        Enumerable.Range(0, 6).Where(MeetingReviewRules.CompletedInMinutes).Should().Equal(3);

    [Fact]
    public void The_source_reference_names_the_meeting_number_else_the_title_and_fits_its_column()
    {
        MeetingReviewRules.SourceReference("12/2026", "Board meeting").Should().Be("MoM 12/2026");
        MeetingReviewRules.SourceReference("  ", "Board   meeting").Should().Be("MoM Board meeting");
        MeetingReviewRules.SourceReference(null, "").Should().Be("MoM meeting");
        MeetingReviewRules.SourceReference(null, new string('x', 255)).Length.Should().BeLessThanOrEqualTo(ActionItemSourceRules.ReferenceMaxLength);
    }

    [Fact]
    public void The_meeting_date_must_be_set_and_not_after_today()
    {
        var today = new DateOnly(2026, 12, 11);
        MeetingReviewRules.SourceDateProblem(null, today).Should().Be(MeetingReviewRules.MeetingDateMissingMessage);
        MeetingReviewRules.SourceDateProblem(today.AddDays(1), today).Should().Be(MeetingReviewRules.MeetingDateFutureMessage(today.AddDays(1)))
            .And.Contain("2026-12-12");
        MeetingReviewRules.SourceDateProblem(today, today).Should().BeNull();
        MeetingReviewRules.SourceDateProblem(today.AddYears(-1), today).Should().BeNull();
    }

    [Fact]
    public void A_day_is_sent_without_time_or_zone()
    {
        var day = MeetingReviewRules.Day(new DateOnly(2030, 6, 3));
        (day, day.Kind).Should().Be((new DateTime(2030, 6, 3), DateTimeKind.Unspecified));
    }

    private static ProjectAccess Access(ProjectStatus status, bool manages) =>
        new(Guid.NewGuid(), Guid.NewGuid(), status, WorkspaceLevel: true,
            IsLeadProjectManager: manages, IsAdditionalProjectManager: false, IsSponsor: false, IsViewer: !manages, IsTeamMember: false);

    [Theory]
    [InlineData(ProjectStatus.Draft, true)]
    [InlineData(ProjectStatus.Active, true)]
    [InlineData(ProjectStatus.OnHold, true)]
    [InlineData(ProjectStatus.PendingApproval, false)]
    [InlineData(ProjectStatus.Completed, false)]
    [InlineData(ProjectStatus.Cancelled, false)]
    public void Edit_convert_and_reopen_need_a_project_that_accepts_items_complete_does_not(ProjectStatus status, bool open)
    {
        var manager = Access(status, manages: true);
        MeetingReviewRules.CanEdit(manager, ProjectMeetingStatus.ReadyForReview).Should().Be(open);
        MeetingReviewRules.CanConvert(manager, ProjectMeetingStatus.ReadyForReview, holdsActionItemsCreate: true).Should().Be(open);
        MeetingReviewRules.CanConvert(manager, ProjectMeetingStatus.ReadyForReview, holdsActionItemsCreate: false).Should().BeFalse();
        MeetingReviewRules.CanReopen(manager, ProjectMeetingStatus.Completed).Should().Be(open);
        MeetingReviewRules.CanComplete(manager, ProjectMeetingStatus.ReadyForReview).Should().BeTrue();

        var viewer = Access(status, manages: false);
        MeetingReviewRules.CanEdit(viewer, ProjectMeetingStatus.ReadyForReview).Should().BeFalse();
        MeetingReviewRules.CanConvert(viewer, ProjectMeetingStatus.ReadyForReview, true).Should().BeFalse();
        MeetingReviewRules.CanComplete(viewer, ProjectMeetingStatus.ReadyForReview).Should().BeFalse();
        MeetingReviewRules.CanReopen(viewer, ProjectMeetingStatus.Completed).Should().BeFalse();
    }

    [Theory]
    [InlineData(ProjectMeetingStatus.Processing)]
    [InlineData(ProjectMeetingStatus.Failed)]
    [InlineData(ProjectMeetingStatus.Completed)]
    public void Only_a_meeting_ready_for_review_is_changed_or_completed(ProjectMeetingStatus status)
    {
        var manager = Access(ProjectStatus.Active, manages: true);
        MeetingReviewRules.CanEdit(manager, status).Should().BeFalse();
        MeetingReviewRules.CanComplete(manager, status).Should().BeFalse();
        MeetingReviewRules.CanReopen(manager, status).Should().Be(status == ProjectMeetingStatus.Completed);
        MeetingReviewRules.HasReview(status).Should().Be(status == ProjectMeetingStatus.Completed);
    }

    [Fact]
    public void Two_texts_track_alike_regardless_of_case_punctuation_and_spaces() =>
        MeetingReviewRules.TrackingKey("Prepare the  budget, Q1!").Should().Be(MeetingReviewRules.TrackingKey("prepare the budget q1"));
}
