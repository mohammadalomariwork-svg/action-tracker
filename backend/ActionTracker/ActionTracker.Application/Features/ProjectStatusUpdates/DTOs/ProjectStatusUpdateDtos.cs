using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectStatusUpdates.DTOs;

/// <summary>One project status update (WO-2026-12 F-2). Every text is plain text — shown as text, never as markup.</summary>
public class ProjectStatusUpdateDto
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }

    /// <summary>The day the update describes.</summary>
    public DateTime ReportDate { get; set; }

    public string? Done { get; set; }
    public string? Next { get; set; }
    public string? Blockers { get; set; }
    public string? HeadlineIssue { get; set; }
    public string? AskOfSponsor { get; set; }

    public ProjectStatusUpdateStatus Status { get; set; }
    public bool IsDraft => Status == ProjectStatusUpdateStatus.Draft;
    public DateTime? SubmittedAt { get; set; }

    public string AuthorUserId { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    /// <summary>The caller may edit, submit and delete it: only the author's own draft. Always false once submitted.</summary>
    public bool CanEdit { get; set; }

    /// <summary>
    /// Files attached to the update (2026-12-08; <c>/api/documents?entityType=ProjectStatusUpdate</c>).
    /// Added and removed by the author while it is a draft (<see cref="CanEdit"/>), read-only once submitted.
    /// </summary>
    public int DocumentCount { get; set; }
}

/// <summary>The last "Request status update" of a project (WO-2026-12 F-2).</summary>
public class ProjectStatusUpdateRequestInfoDto
{
    public DateTime RequestedAt { get; set; }
    public string RequestedByUserId { get; set; } = string.Empty;
    public string RequestedByName { get; set; } = string.Empty;
}

/// <summary>
/// A project's status-reporting state for the caller (WO-2026-12 F-2): the stale rule's
/// figures (the same as on the project response), the last request and the caller's rights.
/// </summary>
public class ProjectStatusUpdateStateDto
{
    public Guid ProjectId { get; set; }

    /// <summary>When the last update was submitted; null when there is none yet.</summary>
    public DateTime? LastStatusUpdateAt { get; set; }

    /// <summary>Whole days since <see cref="LastStatusUpdateAt"/>; null when there is none yet.</summary>
    public int? DaysSinceStatusUpdate { get; set; }

    /// <summary>The stale rule (<c>StatusUpdateRules.IsStale</c>).</summary>
    public bool IsStale { get; set; }

    /// <summary>The configured threshold (<c>Portfolio:StaleAfterDays</c>), for the wording.</summary>
    public int StaleAfterDays { get; set; }

    /// <summary>The most recent request, or null.</summary>
    public ProjectStatusUpdateRequestInfoDto? LastRequest { get; set; }

    /// <summary>While the last request still blocks a new one: when a new one is accepted. Null otherwise.</summary>
    public DateTime? NextRequestAllowedAt { get; set; }

    /// <summary>The caller may write status updates (manages the project). The route also needs <c>Projects.Edit</c>.</summary>
    public bool CanWrite { get; set; }

    /// <summary>The caller may press "Request status update" (<c>ProjectAccess.CanRequestStatusUpdate</c>).</summary>
    public bool CanRequestStatusUpdate { get; set; }
}

/// <summary>The updates the caller can see: every submitted one plus the caller's own draft.</summary>
public class ProjectStatusUpdateListDto : ProjectStatusUpdateStateDto
{
    public int SubmittedCount { get; set; }

    /// <summary>The caller's own drafts (at most one; nobody else's are ever returned).</summary>
    public int DraftCount { get; set; }

    /// <summary>The caller's draft first, then submitted updates, newest submitted first.</summary>
    public List<ProjectStatusUpdateDto> Items { get; set; } = new();
}

/// <summary>The latest submitted update (null when there is none) with the project's state.</summary>
public class ProjectStatusUpdateLatestDto : ProjectStatusUpdateStateDto
{
    public ProjectStatusUpdateDto? Latest { get; set; }
}

/// <summary>New status update. Saved as a draft, or submitted at once when <see cref="Submit"/> is true.</summary>
public class CreateProjectStatusUpdateDto
{
    public DateTime ReportDate { get; set; }
    public string? Done { get; set; }
    public string? Next { get; set; }
    public string? Blockers { get; set; }
    public string? HeadlineIssue { get; set; }
    public string? AskOfSponsor { get; set; }
    public bool Submit { get; set; }
}

/// <summary>The caller's own draft, every field replaced.</summary>
public class EditProjectStatusUpdateDto
{
    public DateTime ReportDate { get; set; }
    public string? Done { get; set; }
    public string? Next { get; set; }
    public string? Blockers { get; set; }
    public string? HeadlineIssue { get; set; }
    public string? AskOfSponsor { get; set; }
}
