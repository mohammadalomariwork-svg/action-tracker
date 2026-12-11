using ActionTracker.Application.Features.Projects;

namespace ActionTracker.Application.Features.ProjectMeetings;

/// <summary>
/// A review request refused because of a value: a field of the meeting or of a proposed action, the
/// choice of rows, or the meeting's date as the items' source date (WO-2026-14 MM-3) — 400 with the reason.
/// </summary>
public sealed class ProjectMeetingReviewException : ArgumentException, IUserFacingException
{
    public ProjectMeetingReviewException(string message) : base(message) { }
}
