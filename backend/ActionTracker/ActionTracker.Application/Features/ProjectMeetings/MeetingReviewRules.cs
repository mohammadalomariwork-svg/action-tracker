using System.Globalization;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectMeetings;

/// <summary>
/// The rules of reviewing a meeting's proposed actions and creating action items from them
/// (WO-2026-14 MM-3). Pure. None of the action item's own rules is here: the create is
/// <c>IActionItemService.CreateAsync</c> as the reviewer, and the date flags call the calendar and
/// planned-date rules (<c>IWorkCalendarService.EnsureWorkingDaysAsync</c>, <c>PlannedDateRules</c>).
/// </summary>
public static class MeetingReviewRules
{
    /// <summary>At most this many people on one proposed action (the stored list fits its column).</summary>
    public const int MaxAssignees = 50;

    // ── Messages ────────────────────────────────────────────────────────────
    public const string NotReadMessage =
        "The minutes of this meeting have not been read, so there is nothing to review.";
    public const string FinishedMessage =
        "The review of this meeting is finished. Re-open it to change it.";
    public const string NotFinishedMessage = "Only a finished review can be re-opened.";
    public const string RowCreatedMessage =
        "An action item was already created from this proposed action. It can no longer be changed here.";
    public const string RowSkippedMessage =
        "This proposed action was skipped. Restore it before creating its action item.";
    public const string RowNotFoundMessage = "This proposed action is not one of this meeting's.";
    public const string TitleRequiredMessage = "Give the meeting a title.";
    public const string AssigneeNotInPoolMessage =
        "Every assignee must be someone who can be assigned in this project.";
    public static readonly string TooManyAssigneesMessage =
        $"A proposed action can have at most {MaxAssignees} assignees.";
    public const string PriorityMessage = "Priority must be Low, Medium, High or Critical.";
    public const string NothingChosenMessage = "Choose at least one proposed action to create.";
    public static readonly string TooManyChosenMessage =
        $"At most {ProjectMeetingRules.MaxActionItems} proposed actions can be created at once.";
    public const string MeetingDateMissingMessage =
        "Set the meeting's date first: it becomes the action items' source date.";

    public static string MeetingDateFutureMessage(DateOnly meetingDate) =>
        $"The meeting's date {meetingDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)} is after today. " +
        "Correct it first: it becomes the action items' source date.";

    public static string TooLongMessage(string field, int max) => $"{field} must not exceed {max} characters.";

    // ── What a row becomes ──────────────────────────────────────────────────

    /// <summary>
    /// Q10: In Progress in the minutes → In Progress; Open, Completed and Overdue → To Do (a reviewer
    /// closes a completed one the normal way; the application works out overdue itself).
    /// </summary>
    public static ActionStatus StatusFor(int extractedStatus) =>
        extractedStatus == 2 ? ActionStatus.InProgress : ActionStatus.ToDo;

    /// <summary>The row is marked "completed in the minutes" (Q10): listed, not ticked.</summary>
    public static bool CompletedInMinutes(int extractedStatus) => extractedStatus == 3;

    /// <summary>"MoM &lt;meeting number, else title&gt;", cut to the source reference's length.</summary>
    public static string SourceReference(string? meetingNumber, string meetingTitle) =>
        ProjectMeetingRules.Cut(
            "MoM " + (ProjectMeetingRules.Line(meetingNumber, ProjectMeetingRules.MeetingNumberMax)
                      ?? ProjectMeetingRules.Line(meetingTitle, ProjectMeetingRules.TitleMax)
                      ?? "meeting"),
            ActionItemSourceRules.ReferenceMaxLength);

    /// <summary>
    /// Why the meeting's date cannot be the items' source date, or null: missing, or after
    /// <paramref name="today"/> (the workspace calendar's day). One message for the whole request.
    /// </summary>
    public static string? SourceDateProblem(DateOnly? meetingDate, DateOnly today) => meetingDate switch
    {
        null => MeetingDateMissingMessage,
        { } d when d > today => MeetingDateFutureMessage(d),
        _ => null,
    };

    /// <summary>A day as the web form sends it (no time, no zone).</summary>
    public static DateTime Day(DateOnly value) => value.ToDateTime(TimeOnly.MinValue);

    // ── Rights (the guards and the flags use the same functions) ────────────

    /// <summary>Change the review (meeting fields, a row, skip, restore): whoever manages the project while it accepts items, on a meeting ready for review.</summary>
    public static bool CanEdit(ProjectAccess access, ProjectMeetingStatus status) =>
        access.CanManageItems && status == ProjectMeetingStatus.ReadyForReview;

    /// <summary>Create action items: <see cref="CanEdit"/> and the <c>ActionItems.Create</c> permission.</summary>
    public static bool CanConvert(ProjectAccess access, ProjectMeetingStatus status, bool holdsActionItemsCreate) =>
        CanEdit(access, status) && holdsActionItemsCreate;

    /// <summary>Finish the review (what is left → skipped): whoever manages the project, any project status.</summary>
    public static bool CanComplete(ProjectAccess access, ProjectMeetingStatus status) =>
        access.CanManage && status == ProjectMeetingStatus.ReadyForReview;

    /// <summary>Re-open a finished review: whoever manages the project while it accepts items.</summary>
    public static bool CanReopen(ProjectAccess access, ProjectMeetingStatus status) =>
        access.CanManageItems && status == ProjectMeetingStatus.Completed;

    /// <summary>The meeting has been read (ready for review or finished): there is a review to show.</summary>
    public static bool HasReview(ProjectMeetingStatus status) =>
        status is ProjectMeetingStatus.ReadyForReview or ProjectMeetingStatus.Completed;

    // ── "Possibly already tracked" (Q12) ────────────────────────────────────

    /// <summary>The text two actions are compared by: normalised as names are (case, accents, punctuation, spaces).</summary>
    public static string TrackingKey(string? text) => MeetingOwnerMatcher.Normalize(text);
}
