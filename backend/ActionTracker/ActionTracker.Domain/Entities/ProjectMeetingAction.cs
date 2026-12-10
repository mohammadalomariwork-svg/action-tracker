using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

/// <summary>
/// One action proposed from a meeting's minutes (WO-2026-14 MM-2). The <c>Extracted…</c> fields are
/// the checked answer and are never changed; the reviewer's fields start from them and are changed
/// in the review (MM-3). An action item is created from a row only by a person who manages the
/// project (MM-3). Follows its meeting (query filter). <see cref="State"/> is a concurrency token.
/// </summary>
public class ProjectMeetingAction
{
    public Guid Id { get; set; }
    public Guid MeetingId { get; set; }
    public int SortOrder { get; set; }

    // ── As extracted, never changed ──────────────────────────────────────────
    public string? ExtractedNumber { get; set; }
    public string? ExtractedDescription { get; set; }

    /// <summary>The owner as the minutes write it (a person, several, or a department).</summary>
    public string? ExtractedOwner { get; set; }

    public DateOnly? ExtractedDueDate { get; set; }

    /// <summary>1 Open, 2 In Progress, 3 Completed, 4 Overdue (1 when the answer had none or another value).</summary>
    public int ExtractedStatus { get; set; } = 1;

    /// <summary>"High", "Medium", "Low" or "" (anything else in the answer).</summary>
    public string? ExtractedPriority { get; set; }

    public string? ExtractedNotes { get; set; }
    public string? RelatedDiscussionItem { get; set; }

    // ── As the reviewer set it (starts from the answer) ─────────────────────
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }

    /// <summary>The chosen assignees' user ids as a JSON array; empty until a reviewer chooses (MM-3).</summary>
    public string AssigneeIdsJson { get; set; } = "[]";

    public DateOnly? PlannedStart { get; set; }
    public DateOnly? PlannedEnd { get; set; }
    public ActionPriority Priority { get; set; } = ActionPriority.Medium;
    public Guid? MilestoneId { get; set; }

    public ProjectMeetingActionState State { get; set; } = ProjectMeetingActionState.Proposed;

    /// <summary>The action item made from this row (MM-3).</summary>
    public Guid? CreatedActionItemId { get; set; }

    /// <summary>When the action item was made from this row (MM-3).</summary>
    public DateTime? CreatedItemAt { get; set; }

    /// <summary>The service's reason the last create was refused (MM-3), ≤ 500.</summary>
    public string? LastError { get; set; }

    // Navigation
    public ProjectMeeting Meeting { get; set; } = null!;
}
