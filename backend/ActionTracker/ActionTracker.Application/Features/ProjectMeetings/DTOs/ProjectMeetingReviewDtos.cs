using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectMeetings.DTOs;

/// <summary>
/// The review of a meeting's proposed actions (WO-2026-14 MM-3, <c>GET …/meetings/{id}/review</c>): the
/// meeting's corrected fields, the caller's rights, the milestones an item can go into, the project's
/// assignable people (the pool, called once) and every proposed action with its owner suggestions and flags.
/// Every text is plain text.
/// </summary>
public class MeetingReviewDto
{
    public Guid MeetingId { get; set; }
    public Guid ProjectId { get; set; }
    public ProjectMeetingStatus Status { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? MeetingNumber { get; set; }
    public DateOnly? MeetingDate { get; set; }

    /// <summary>The source reference the created items get ("MoM &lt;number, else title&gt;").</summary>
    public string SourceReference { get; set; } = string.Empty;

    /// <summary>Why the meeting's date cannot be the items' source date (missing, after today); null when it can.</summary>
    public string? SourceDateProblem { get; set; }

    /// <summary>Today in the project's workspace calendar's time zone (the day the date flags compare with).</summary>
    public DateOnly Today { get; set; }

    /// <summary>Change the meeting's fields and the rows, skip and restore: manages the project, the project accepts items, the meeting is ready for review.</summary>
    public bool CanEdit { get; set; }

    /// <summary><see cref="CanEdit"/> and the <c>ActionItems.Create</c> permission.</summary>
    public bool CanConvert { get; set; }

    /// <summary>Finish the review (what is left becomes skipped): manages the project, the meeting is ready for review.</summary>
    public bool CanComplete { get; set; }

    /// <summary>Re-open a finished review: manages the project while it accepts items.</summary>
    public bool CanReopen { get; set; }

    /// <summary>Why the project does not accept items now; null when it does.</summary>
    public string? ClosedReason { get; set; }

    public int ProposedCount { get; set; }
    public int CreatedCount { get; set; }
    public int SkippedCount { get; set; }

    public List<MeetingReviewMilestoneDto> Milestones { get; set; } = new();

    /// <summary>The project's assignable people — the same list as <c>GET /api/projects/{id}/assignable-users</c>.</summary>
    public List<AssignableUserDto> AssignableUsers { get; set; } = new();

    public List<MeetingReviewActionDto> Actions { get; set; } = new();
}

/// <summary>A live milestone of the project with its planned window. No milestone chosen = the General milestone (made on demand).</summary>
public class MeetingReviewMilestoneDto
{
    public Guid Id { get; set; }
    public string MilestoneCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateOnly PlannedStart { get; set; }
    public DateOnly PlannedDue { get; set; }
    public bool IsGeneral { get; set; }
}

/// <summary>One proposed action as the reviewer sees it.</summary>
public class MeetingReviewActionDto : ProjectMeetingActionDto
{
    /// <summary>The owner as written, part by part, matched to the pool (Q8).</summary>
    public List<OwnerSuggestionDto> OwnerSuggestions { get; set; } = new();

    /// <summary>
    /// The people of the parts matched to exactly one person — to pre-select for the reviewer to confirm.
    /// Not an assignment: the row's <see cref="ProjectMeetingActionDto.AssigneeIds"/> are what is created.
    /// </summary>
    public List<string> SuggestedAssigneeIds { get; set; } = new();

    public MeetingActionFlagsDto Flags { get; set; } = new();

    /// <summary>Proposed, nothing blocks it, not completed in the minutes and not possibly already tracked.</summary>
    public bool StartsTicked { get; set; }

    /// <summary>The created action item's code, while the caller can see the item.</summary>
    public string? CreatedActionItemCode { get; set; }
}

/// <summary>One part of a written owner and the pool people it names.</summary>
public class OwnerSuggestionDto
{
    public string Text { get; set; } = string.Empty;

    /// <summary>"match" (one person — pre-selected), "candidates" (the reviewer chooses), "none" or "department".</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>"email", "name", "attendee" (settled by the minutes' attendee list) or "partOfName"; null for none / department.</summary>
    public string? MatchedBy { get; set; }

    public List<OwnerCandidateDto> Users { get; set; } = new();
}

public class OwnerCandidateDto
{
    public string UserId { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
}

/// <summary>
/// What a proposed action needs before it can be created, and what the reviewer should know. The date
/// texts are the existing rules' own messages (the working-day rule, the milestone and project windows).
/// </summary>
public class MeetingActionFlagsDto
{
    /// <summary>No planned end (Q11).</summary>
    public bool NeedsDate { get; set; }

    /// <summary>Nobody chosen yet.</summary>
    public bool NeedsAssignee { get; set; }

    /// <summary>A chosen person is no longer in the project's assignable pool.</summary>
    public bool AssigneeNotInPool { get; set; }

    /// <summary>The working-day rule's message when a planned date is not a working day; null otherwise.</summary>
    public string? NonWorkingDate { get; set; }

    /// <summary>The planned-date rule's message when the dates do not fit the chosen milestone (or the project, for the General one); null otherwise.</summary>
    public string? OutsideMilestone { get; set; }

    /// <summary>The create's message when the chosen milestone is no longer a live milestone of the project; null otherwise.</summary>
    public string? MilestoneUnavailable { get; set; }

    /// <summary>The planned end is before today: allowed, the item will be overdue at once.</summary>
    public bool PastDate { get; set; }

    /// <summary>Q10: the minutes mark it Completed — listed, not ticked; created as To Do when ticked.</summary>
    public bool CompletedInMinutes { get; set; }

    /// <summary>Q12: an action item created from another meeting of this project has the same text.</summary>
    public PossiblyTrackedDto? PossiblyTracked { get; set; }

    /// <summary>Something above that the create would refuse.</summary>
    public bool Blocked { get; set; }
}

public class PossiblyTrackedDto
{
    public Guid ActionItemId { get; set; }
    public string ActionItemCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
}

/// <summary><c>PUT …/meetings/{id}</c>: the reviewer's corrections of the meeting (all three replaced).</summary>
public class MeetingReviewMeetingUpdateDto
{
    public string? Title { get; set; }
    public string? MeetingNumber { get; set; }
    public DateOnly? MeetingDate { get; set; }
}

/// <summary><c>PUT …/meetings/{id}/actions/{actionId}</c>: the reviewer's fields of one proposed action (all replaced).</summary>
public class MeetingReviewActionUpdateDto
{
    public string? Title { get; set; }
    public string? Description { get; set; }
    public List<string>? AssigneeIds { get; set; }
    public DateOnly? PlannedStart { get; set; }
    public DateOnly? PlannedEnd { get; set; }
    public ActionPriority? Priority { get; set; }

    /// <summary>A live milestone of the project; none = the General milestone.</summary>
    public Guid? MilestoneId { get; set; }
}

/// <summary><c>POST …/meetings/{id}/convert</c>: the proposed actions to create.</summary>
public class MeetingConvertRequestDto
{
    public List<Guid>? ActionIds { get; set; }
}

/// <summary>The outcome of one proposed action of a convert.</summary>
public class MeetingConvertRowDto
{
    /// <summary>The proposed action (the row).</summary>
    public Guid ActionId { get; set; }

    /// <summary>"created" or "refused".</summary>
    public string Outcome { get; set; } = string.Empty;

    /// <summary>Created earlier (a repeated request or a double click): answered as created, not created again.</summary>
    public bool AlreadyCreated { get; set; }

    public Guid? ActionItemId { get; set; }

    /// <summary>The item's code (ACT-…), while the caller can see it.</summary>
    public string? ActionItemCode { get; set; }

    /// <summary>For a refusal: the status the web create route answers for it (400, 403, 404, 409, 422, 503 …).</summary>
    public int? Status { get; set; }

    /// <summary>For a refusal: the web create route's message for it.</summary>
    public string? Message { get; set; }

    /// <summary>For a refusal by the web route's model validation: field → messages.</summary>
    public Dictionary<string, string[]>? Errors { get; set; }
}

/// <summary>The convert's answer: every chosen row in the meeting's order, then the review as it now stands.</summary>
public class MeetingConvertResultDto
{
    public List<MeetingConvertRowDto> Results { get; set; } = new();
    public int Created { get; set; }
    public int Refused { get; set; }
    public MeetingReviewDto Review { get; set; } = new();
}

/// <summary>
/// The meeting an action item was created from (<c>GET /api/action-items/{id}/meeting</c>) — only while the
/// caller can see that meeting.
/// </summary>
public class ActionItemMeetingDto
{
    public Guid ActionItemId { get; set; }
    public Guid MeetingId { get; set; }
    public Guid ProjectId { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? MeetingNumber { get; set; }
    public DateOnly? MeetingDate { get; set; }
    public ProjectMeetingStatus Status { get; set; }

    /// <summary>The action's number in the minutes, as written.</summary>
    public string? ActionNumber { get; set; }

    /// <summary>The project page's Meetings view with this meeting open.</summary>
    public string Url { get; set; } = string.Empty;
}

/// <summary>
/// Why the web create route refuses one row: its status and message (the controller works them out the
/// same way the web route answers them), plus the model validation's field messages.
/// </summary>
public sealed record MeetingConvertRefusal(int Status, string Message, IReadOnlyDictionary<string, string[]>? Errors = null);
