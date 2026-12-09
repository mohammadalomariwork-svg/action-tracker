using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Projects.DTOs;

namespace ActionTracker.Application.Features.OutlookAddin.DTOs;

/// <summary>
/// WO-2026-13 O-2: the <c>email</c> block of a conversion payload — the e-mail the record is made from.
/// Values are data only: plain text, never rendered as HTML, never logged; addresses are never
/// matched to users here (that is <c>targets/assignees</c>).
/// </summary>
public class EmailMessageDto
{
    /// <summary>The <c>Message-ID</c> header; required, at most 500 characters.</summary>
    public string? InternetMessageId { get; set; }

    /// <summary>Outlook's conversation id, at most 500 characters.</summary>
    public string? ConversationId { get; set; }

    /// <summary>The subject as received; longer than 500 characters is cut.</summary>
    public string? Subject { get; set; }

    /// <summary>The sender's display name; longer than 200 characters is cut.</summary>
    public string? SenderName { get; set; }

    /// <summary>The sender's address, at most 320 characters.</summary>
    public string? SenderEmail { get; set; }

    /// <summary>When the e-mail was received.</summary>
    public DateTime? ReceivedAt { get; set; }

    /// <summary>
    /// The e-mail's text as plain text (AM-3): kept with the e-mail link, markup removed, at most
    /// 100,000 characters (longer is cut and says so). The record's description is sent separately.
    /// </summary>
    public string? BodyText { get; set; }
}

/// <summary>What became of one file sent with a conversion (Q9).</summary>
public enum ConvertedFileStatus
{
    Attached,
    Skipped,
}

/// <summary>One file of a conversion: attached (with its document id) or skipped with the reason.</summary>
public class ConvertedFileDto
{
    public string FileName { get; set; } = string.Empty;
    public long Size { get; set; }
    public ConvertedFileStatus Status { get; set; }

    /// <summary>Why the file was skipped — DocumentService's own message. Null when attached.</summary>
    public string? Reason { get; set; }

    /// <summary>The new document. Null when skipped.</summary>
    public Guid? DocumentId { get; set; }
}

/// <summary>The answer of <c>POST /api/outlook-addin/action-items</c>.</summary>
public class EmailActionItemResultDto
{
    /// <summary>The action item exactly as <c>POST /api/action-items</c> answers it.</summary>
    public ActionItemResponseDto ActionItem { get; set; } = new();

    public Guid EmailLinkId { get; set; }

    /// <summary>True when the description was longer than its limit and was cut.</summary>
    public bool DescriptionCut { get; set; }

    /// <summary>True when the e-mail's text was longer than 100,000 characters and was cut.</summary>
    public bool EmailTextCut { get; set; }

    /// <summary>Each file sent, in the order sent.</summary>
    public List<ConvertedFileDto> Files { get; set; } = new();
}

/// <summary>The answer of <c>POST /api/outlook-addin/projects</c>.</summary>
public class EmailProjectResultDto
{
    /// <summary>The project exactly as <c>POST /api/projects</c> answers it (always Draft).</summary>
    public ProjectResponseDto Project { get; set; } = new();

    public Guid EmailLinkId { get; set; }
    public bool DescriptionCut { get; set; }
    public bool EmailTextCut { get; set; }

    /// <summary>Each file sent — all skipped: a project takes no files (AM-3, decision 2).</summary>
    public List<ConvertedFileDto> Files { get; set; } = new();
}

/// <summary>
/// One e-mail a record was created from, with its text (AM-3, decision 1) —
/// <c>GET /api/email-links?entityType=&amp;entityId=</c>, only for someone who can see the record.
/// </summary>
public class EmailLinkDetailDto
{
    public Guid Id { get; set; }
    public string EntityType { get; set; } = string.Empty;
    public Guid EntityId { get; set; }
    public string? Subject { get; set; }
    public string? SenderName { get; set; }
    public string? SenderEmail { get; set; }
    public DateTime? ReceivedAt { get; set; }

    /// <summary>The e-mail's text (plain text; show it as text, never as HTML). Null when it had none.</summary>
    public string? BodyText { get; set; }

    public string CreatedByUserId { get; set; } = string.Empty;
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
