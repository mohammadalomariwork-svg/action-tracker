using ActionTracker.Application.Features.Projects;

namespace ActionTracker.Application.Features.CommitteeInbox;

/// <summary>
/// WO-2026-15 CM-1: the caller's row has already been converted or dismissed — or another request
/// claimed it a moment earlier (409). The message is meant for the user.
/// </summary>
public sealed class CommitteeInboxHandledException : Exception, IUserFacingException
{
    public CommitteeInboxHandledException(string message) : base(message) { }
}

/// <summary>WO-2026-15 CM-1: the committees system's table cannot be read (missing or changed) — 503.</summary>
public sealed class CommitteeInboxUnavailableException : Exception, IUserFacingException
{
    public CommitteeInboxUnavailableException() : base(CommitteeInboxRules.Unavailable) { }
}
