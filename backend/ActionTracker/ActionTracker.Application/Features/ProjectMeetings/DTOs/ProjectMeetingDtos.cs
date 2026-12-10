using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectMeetings.DTOs;

/// <summary>One meeting in the project's list (WO-2026-14 MM-2). Every text is plain text.</summary>
public class ProjectMeetingSummaryDto
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? MeetingNumber { get; set; }
    public DateOnly? MeetingDate { get; set; }
    public ProjectMeetingStatus Status { get; set; }

    /// <summary>The application's sentence when the import failed — never the document service's own text.</summary>
    public string? FailureMessage { get; set; }

    public string UploadedByUserId { get; set; } = string.Empty;
    public string UploadedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? ReadyAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    /// <summary>While Processing: the document service's progress (null until it says).</summary>
    public int? PagesDone { get; set; }
    public int? PagesTotal { get; set; }

    public int ProposedCount { get; set; }
    public int CreatedCount { get; set; }
    public int SkippedCount { get; set; }

    /// <summary>The stored minutes file (read through <c>/api/documents</c> with <c>Projects.View</c>).</summary>
    public Guid? DocumentId { get; set; }
    public string? FileName { get; set; }

    /// <summary>The uploader of a failed import who may still import into the project.</summary>
    public bool CanRetry { get; set; }

    /// <summary>Whoever manages the project.</summary>
    public bool CanDelete { get; set; }
}

/// <summary>The project's meetings, newest meeting date first, and whether the caller may import now.</summary>
public class ProjectMeetingListDto
{
    public List<ProjectMeetingSummaryDto> Items { get; set; } = new();

    /// <summary>Q4: manages the project while it accepts items (the feature being on is not part of it — <c>/api/document-ai/status</c>).</summary>
    public bool CanImport { get; set; }

    /// <summary>Why a manager cannot import now (the project is closed); null otherwise.</summary>
    public string? ClosedReason { get; set; }
}

public class MeetingAttendeeDto
{
    public string? EmployeeNumber { get; set; }
    public string? Name { get; set; }
    public string? Title { get; set; }
    public string? Department { get; set; }
    public string? Role { get; set; }
    public string? VotingStatus { get; set; }
    public bool IsGuest { get; set; }
    public bool IsPresent { get; set; }
}

public class MeetingAgendaItemDto
{
    public string? ItemNumber { get; set; }
    public string? Title { get; set; }
    public string? Presenter { get; set; }
    public string? ItemType { get; set; }
    public string? Description { get; set; }
    public bool WasDiscussed { get; set; }
}

/// <summary>A discussion item and its decision as written in the minutes (Q9: shown, never turned into a project decision).</summary>
public class MeetingDiscussionItemDto
{
    public string? ItemNumber { get; set; }
    public string? AgendaItemNumber { get; set; }
    public string? Title { get; set; }
    public string? Category { get; set; }
    public string? Presenter { get; set; }
    public string? DiscussionSummary { get; set; }

    /// <summary>1 Approved, 2 Pending, 3 Returned, 4 Rejected, 5 none.</summary>
    public int Decision { get; set; }

    /// <summary>"Approved", "Pending", "Returned", "Rejected" or "None".</summary>
    public string DecisionLabel { get; set; } = string.Empty;

    public string? DecisionDetails { get; set; }
}

/// <summary>Counted from the stored lists — never taken from the answer.</summary>
public class MeetingStatisticsDto
{
    public int Attendees { get; set; }
    public int Present { get; set; }
    public int Absent { get; set; }
    public int Guests { get; set; }
    public int AgendaItems { get; set; }
    public int AgendaItemsDiscussed { get; set; }
    public int DiscussionItems { get; set; }

    /// <summary>Discussion items with a decision (Approved, Pending, Returned or Rejected).</summary>
    public int Decisions { get; set; }

    public int ActionItems { get; set; }
}

/// <summary>One proposed action: as extracted (never changed) and as the reviewer set it.</summary>
public class ProjectMeetingActionDto
{
    public Guid Id { get; set; }
    public int SortOrder { get; set; }

    public string? ExtractedNumber { get; set; }
    public string? ExtractedDescription { get; set; }
    public string? ExtractedOwner { get; set; }
    public DateOnly? ExtractedDueDate { get; set; }

    /// <summary>1 Open, 2 In Progress, 3 Completed, 4 Overdue.</summary>
    public int ExtractedStatus { get; set; }

    /// <summary>"Open", "In Progress", "Completed" or "Overdue".</summary>
    public string ExtractedStatusLabel { get; set; } = string.Empty;

    public string? ExtractedPriority { get; set; }
    public string? ExtractedNotes { get; set; }
    public string? RelatedDiscussionItem { get; set; }

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<string> AssigneeIds { get; set; } = new();
    public DateOnly? PlannedStart { get; set; }
    public DateOnly? PlannedEnd { get; set; }
    public ActionPriority Priority { get; set; }
    public Guid? MilestoneId { get; set; }

    public ProjectMeetingActionState State { get; set; }
    public Guid? CreatedActionItemId { get; set; }
    public DateTime? CreatedItemAt { get; set; }
    public string? LastError { get; set; }
}

/// <summary>One meeting with what was read from its minutes (WO-2026-14 MM-2, <c>GET …/meetings/{id}</c>).</summary>
public class ProjectMeetingDetailDto : ProjectMeetingSummaryDto
{
    public string? MeetingTime { get; set; }
    public string? Location { get; set; }
    public string? Duration { get; set; }
    public DateOnly? NextMeetingDate { get; set; }
    public string? Summary { get; set; }

    /// <summary>Q3: the answer said the document is confidential — a notice on the review screen, nothing blocked.</summary>
    public bool IsConfidentialInDocument { get; set; }

    /// <summary>The service's warning and what was left out at a cap.</summary>
    public string? Warning { get; set; }

    public string PromptVersion { get; set; } = string.Empty;

    public List<MeetingAttendeeDto> Attendees { get; set; } = new();
    public List<MeetingAgendaItemDto> AgendaItems { get; set; } = new();
    public List<MeetingDiscussionItemDto> DiscussionItems { get; set; } = new();
    public MeetingStatisticsDto Statistics { get; set; } = new();
    public List<ProjectMeetingActionDto> Actions { get; set; } = new();
}

/// <summary>The upload's form fields beside the file.</summary>
public class ProjectMeetingUploadDto
{
    /// <summary>Optional; else the document's title, else the file name.</summary>
    public string? Title { get; set; }

    /// <summary>Q12: import a file already imported to this project anyway.</summary>
    public bool ConfirmDuplicate { get; set; }
}

/// <summary>The 409 of an upload whose file is already a meeting of the project (Q12): who imported it and when.</summary>
public class ProjectMeetingDuplicateDto
{
    public Guid MeetingId { get; set; }
    public string UploadedByName { get; set; } = string.Empty;
    public DateTime UploadedAt { get; set; }
}
