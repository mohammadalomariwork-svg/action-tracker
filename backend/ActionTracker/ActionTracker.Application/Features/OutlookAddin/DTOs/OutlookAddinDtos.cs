namespace ActionTracker.Application.Features.OutlookAddin.DTOs;

/// <summary>
/// The read permissions of the caller that decide which linked records <c>GET /links</c> may show,
/// evaluated by the API layer with the policies of the records' own read routes
/// (<c>ActionItems.View</c>, <c>Projects.View</c>).
/// </summary>
public sealed record LinkReadPermissions(bool ActionItemsView, bool ProjectsView);

/// <summary>
/// What the task pane needs after sign-in (WO-2026-13 O-1): who the user is, which of the three
/// paths it may offer — each true only when the permission is held <b>and</b> at least one target
/// exists, so the pane never offers a path that leads nowhere —, the upload rules, and the web
/// app's address for "Open in KUmmand Center".
/// </summary>
public class OutlookAddinContextDto
{
    public OutlookAddinUserDto User { get; set; } = new();

    /// <summary><c>ActionItems.Create</c> and at least one workspace where a standalone item is accepted.</summary>
    public bool CanCreateActionItem { get; set; }

    /// <summary><c>Projects.Create</c> and at least one workspace where a project is accepted.</summary>
    public bool CanCreateProject { get; set; }

    /// <summary><c>ActionItems.Create</c> and at least one project the caller may add an item to now.</summary>
    public bool CanAddToProject { get; set; }

    public OutlookAddinDocumentLimitsDto Documents { get; set; } = new();

    /// <summary>The web app's base address (<c>App:FrontendBaseUrl</c>), without a trailing slash.</summary>
    public string WebAppBaseUrl { get; set; } = string.Empty;
}

public class OutlookAddinUserDto
{
    public string UserId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}

/// <summary>The upload rules of the documents service, as it applies them (read from it, not copied).</summary>
public class OutlookAddinDocumentLimitsDto
{
    public long MaxFileSizeBytes { get; set; }
    public List<string> AllowedExtensions { get; set; } = new();
    public List<string> AllowedContentTypes { get; set; } = new();
    public RecordFileRulesDto ActionItem { get; set; } = new();
    public RecordFileRulesDto Project { get; set; } = new();
}

public class RecordFileRulesDto
{
    /// <summary>Whether new files can be added to such a record at all (a project itself: no, since 2026-12-08).</summary>
    public bool AcceptsFiles { get; set; }

    /// <summary>How many files one record may hold; null = no cap.</summary>
    public int? MaxFiles { get; set; }
}

/// <summary>
/// WO-2026-13 O-6 (owner decision 1): the body of <c>POST /api/outlook-addin/links</c>. The e-mail's
/// message id travels in the body, never in an address, so it is kept out of server and proxy logs.
/// </summary>
public class EmailLinksQueryDto
{
    /// <summary>The e-mail's <c>Message-ID</c> header; required, at most 500 characters.</summary>
    public string? InternetMessageId { get; set; }
}

/// <summary>
/// WO-2026-13 O-6-02: the body of <c>POST /api/outlook-addin/targets/assignees</c>. The e-mail's
/// addresses travel in the body, never in an address, so they are kept out of server and proxy logs.
/// Exactly one of <see cref="WorkspaceId"/> / <see cref="ProjectId"/>.
/// </summary>
public class AssigneeTargetsQueryDto
{
    /// <summary>A workspace target, for a standalone action item.</summary>
    public Guid? WorkspaceId { get; set; }

    /// <summary>A project target, for an item of that project.</summary>
    public Guid? ProjectId { get; set; }

    /// <summary>The e-mail's addresses: each entry one address or a comma- / semicolon-separated list; at most 50 in all.</summary>
    public string[]? Emails { get; set; }
}

/// <summary>
/// A record created from the e-mail that the caller may see: its type (<c>ActionItem</c> /
/// <c>Project</c>), code, title, status (the API's camelCase name and its label) and its address
/// in the web app.
/// </summary>
public class EmailLinkRecordDto
{
    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string StatusLabel { get; set; } = string.Empty;
    public string Url { get; set; } = string.Empty;
    public DateTime LinkedAt { get; set; }
}
