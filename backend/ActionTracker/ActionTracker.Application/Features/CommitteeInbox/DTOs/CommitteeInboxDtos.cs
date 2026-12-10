using System.ComponentModel.DataAnnotations;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.CommitteeInbox.DTOs;

/// <summary>
/// WO-2026-15 CM-1 — one open committee action addressed to the caller, as the committees system
/// sent it, with the values the Create form starts from. Text is plain text (never HTML).
/// </summary>
public class CommitteeInboxItemDto
{
    /// <summary>The inbox row's id — the address of convert and dismiss.</summary>
    public int InboxId { get; set; }

    /// <summary>The committees system's own id of the action.</summary>
    public int CommitteeActionId { get; set; }

    public string CommitteeCode { get; set; } = string.Empty;
    public string CommitteeName { get; set; } = string.Empty;
    public string? MeetingNumber { get; set; }

    /// <summary>Date only.</summary>
    public DateTime MeetingDate { get; set; }

    public string? ActionNumber { get; set; }

    /// <summary>The owner's name as the committees system wrote it.</summary>
    public string? ActionOwner { get; set; }

    public string? StatusName { get; set; }

    /// <summary>Their priority word, as sent.</summary>
    public string? Priority { get; set; }

    /// <summary>Date only.</summary>
    public DateTime? DueDate { get; set; }

    /// <summary>The day the committees system sent it (date only — their clock is the server's local time).</summary>
    public DateTime ReceivedDate { get; set; }

    /// <summary>The action's whole text, control characters removed.</summary>
    public string Text { get; set; } = string.Empty;

    /// <summary>The first line of the text, at most 255 characters (the table has no title).</summary>
    public string SuggestedTitle { get; set; } = string.Empty;

    /// <summary>The text cut to the item's 5,000 characters, with a note of what was left out.</summary>
    public string SuggestedDescription { get; set; } = string.Empty;

    /// <summary>True when <see cref="SuggestedDescription"/> leaves part of the text out.</summary>
    public bool DescriptionCut { get; set; }

    /// <summary>Their priority word as ours, when it is one.</summary>
    public ActionPriority? SuggestedPriority { get; set; }

    /// <summary>The source reference the action item will get (source Meeting).</summary>
    public string SourceReference { get; set; } = string.Empty;
}

/// <summary>One page of the caller's open committee actions, newest first.</summary>
public class CommitteeInboxPageDto
{
    public List<CommitteeInboxItemDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }

    /// <summary>False when the committees system's table cannot be read (missing or changed): the list is empty.</summary>
    public bool Available { get; set; } = true;
}

/// <summary>How many open committee actions the caller has (the My Actions badge).</summary>
public class CommitteeInboxCountDto
{
    public int Count { get; set; }

    /// <summary>False when the committees system's table cannot be read: the count is 0.</summary>
    public bool Available { get; set; } = true;
}

/// <summary>
/// The Create action body: where the item goes (a workspace for a standalone item, or a project and
/// optionally one of its milestones — never both), and the fields of the web form. The caller is the
/// first assignee (Q3); <see cref="AssigneeIds"/> adds others from the place's assignee pool. The
/// source is set by the server (Meeting, the row's reference and meeting date).
/// </summary>
public class CommitteeInboxConvertDto
{
    public Guid? WorkspaceId { get; set; }
    public Guid? ProjectId { get; set; }
    public Guid? MilestoneId { get; set; }

    [Required]
    [MaxLength(255)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(5000)]
    public string Description { get; set; } = string.Empty;

    /// <summary>Planned start (optional).</summary>
    public DateTime? StartDate { get; set; }

    /// <summary>Planned end.</summary>
    [Required]
    public DateTime? DueDate { get; set; }

    [Required]
    public ActionPriority? Priority { get; set; }

    /// <summary>Other assignees besides the caller (user ids from the place's pool).</summary>
    public List<string> AssigneeIds { get; set; } = new();

    /// <summary>Tag names, as on the web form (missing or empty = none).</summary>
    public List<string>? Tags { get; set; }
}

/// <summary>Dismiss a row without creating an action item (Q5).</summary>
public class CommitteeInboxDismissDto
{
    [MaxLength(200)]
    public string? Reason { get; set; }
}

/// <summary>The action item created from a committee action, as <c>GET /api/action-items/{id}</c> answers it.</summary>
public class CommitteeInboxConvertResultDto
{
    public int InboxId { get; set; }
    public ActionItemResponseDto ActionItem { get; set; } = null!;
}

/// <summary>Where an action item created from the committee inbox came from.</summary>
public class CommitteeOriginDto
{
    public Guid ActionItemId { get; set; }
    public int CommitteeActionId { get; set; }
    public string CommitteeCode { get; set; } = string.Empty;
    public string CommitteeName { get; set; } = string.Empty;
    public string? MeetingNumber { get; set; }

    /// <summary>Date only.</summary>
    public DateTime MeetingDate { get; set; }

    public string? ActionNumber { get; set; }
}
