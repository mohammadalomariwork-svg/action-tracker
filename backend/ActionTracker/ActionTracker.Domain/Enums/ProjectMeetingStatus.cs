namespace ActionTracker.Domain.Enums;

/// <summary>
/// Life cycle of a meeting record made from uploaded minutes (WO-2026-14 MM-2). The document
/// service reads the file in the background (Processing); its answer is checked and the meeting
/// waits for a person (ReadyForReview) — nothing is created until someone who manages the project
/// confirms (MM-3). A failed reading can be retried.
/// </summary>
public enum ProjectMeetingStatus
{
    /// <summary>The file is with the document service; nothing proposed yet.</summary>
    Processing = 0,

    /// <summary>The answer was checked; the proposed actions wait for a reviewer.</summary>
    ReadyForReview = 1,

    /// <summary>No proposed action is left (MM-3).</summary>
    Completed = 2,

    /// <summary>The reading failed; the reason is the application's own sentence. Retry sends the stored file again.</summary>
    Failed = 3,
}
