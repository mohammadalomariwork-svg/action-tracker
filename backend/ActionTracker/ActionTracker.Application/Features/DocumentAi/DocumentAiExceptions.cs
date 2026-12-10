using ActionTracker.Application.Features.Projects;

namespace ActionTracker.Application.Features.DocumentAi;

/// <summary>A settings save refused for a reason an administrator can act on — 422 with the reason.</summary>
public sealed class DocumentAiConfigRefusedException : InvalidOperationException, IUserFacingException
{
    public DocumentAiConfigRefusedException(string message) : base(message) { }
}

/// <summary>Two first saves of the settings at the same moment — 409; nothing of the second is saved.</summary>
public sealed class DocumentAiConfigConflictException : Exception, IUserFacingException
{
    public DocumentAiConfigConflictException()
        : base("Someone else saved these settings at the same moment. Reload them and save again.") { }
}

/// <summary>
/// AI document parsing is off or cannot work on this server — 503 with a plain sentence (the route
/// that needs it maps it; MM-2's upload).
/// </summary>
public sealed class DocumentAiUnavailableException : Exception, IUserFacingException
{
    public const string DefaultMessage =
        "Reading meeting minutes is not available at the moment: AI document parsing is switched off or not set up. Ask an administrator.";

    public DocumentAiUnavailableException() : base(DefaultMessage) { }
}
