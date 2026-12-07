using ActionTracker.Application.Features.Projects;

namespace ActionTracker.Application.Features.ProjectStatusUpdates;

/// <summary>
/// An edit, submit or delete of a submitted status update (WO-2026-12 F-2) — 409 for
/// every role, Admin included. Its own type, like <c>ActionItemUpdateLockedException</c>,
/// so unrelated <see cref="InvalidOperationException"/>s are not turned into 409s.
/// </summary>
public sealed class ProjectStatusUpdateLockedException : ProjectRuleConflictException
{
    public const string SubmittedMessage =
        "This status update has been submitted. A submitted update cannot be changed or deleted.";

    public ProjectStatusUpdateLockedException() : base(SubmittedMessage) { }
}

/// <summary>
/// A status-update write or request refused because of the current state (WO-2026-12 F-2) —
/// 409 with the reason: a second draft, a request within 24 hours of the last one, a
/// project that is not Active or On Hold, nobody to ask.
/// </summary>
public sealed class ProjectStatusUpdateConflictException : ProjectRuleConflictException
{
    public ProjectStatusUpdateConflictException(string message) : base(message) { }

    public const string OneDraft =
        "You already have a draft status update for this project. Edit or submit that draft instead.";

    public const string NobodyToAsk =
        "There is nobody to ask: the project has no other active project manager.";

    public static string NotWatched(string statusLabel) =>
        $"A status update can be requested only for an active or on-hold project. This project is {statusLabel}.";
}
