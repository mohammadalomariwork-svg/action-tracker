using ActionTracker.Application.Features.Projects;

namespace ActionTracker.Application.Features.ProjectMeetings;

/// <summary>A meeting write refused by the meeting's own state (in progress, not failed, changed at the same moment) — 409.</summary>
public sealed class ProjectMeetingConflictException : ProjectRuleConflictException
{
    public ProjectMeetingConflictException(string message) : base(message) { }
}

/// <summary>
/// The same file (SHA-256) is already a live meeting of the project and the upload did not confirm
/// (Q12) — 409 with who imported it and when.
/// </summary>
public sealed class ProjectMeetingDuplicateFileException : ProjectRuleConflictException
{
    public ProjectMeetingDuplicateFileException(Guid meetingId, string uploadedByName, DateTime uploadedAtUtc)
        : base(ProjectMeetingRules.DuplicateMessage(uploadedByName, uploadedAtUtc))
    {
        MeetingId = meetingId;
        UploadedByName = uploadedByName;
        UploadedAt = uploadedAtUtc;
    }

    public Guid MeetingId { get; }
    public string UploadedByName { get; }
    public DateTime UploadedAt { get; }
}

/// <summary>The caller's imports of the last hour reached the limit (Q13) — 429 with the time the next may start.</summary>
public sealed class ProjectMeetingLimitException : Exception, IUserFacingException
{
    public ProjectMeetingLimitException(int limit, DateTime freesAtUtc)
        : base(ProjectMeetingRules.LimitMessage(limit, freesAtUtc))
    {
        FreesAt = freesAtUtc;
    }

    public DateTime FreesAt { get; }
}

/// <summary>The uploaded file is not one the import reads (type, content, size) — 400 with the reason.</summary>
public sealed class ProjectMeetingFileException : ArgumentException, IUserFacingException
{
    public ProjectMeetingFileException(string message) : base(message) { }
}
