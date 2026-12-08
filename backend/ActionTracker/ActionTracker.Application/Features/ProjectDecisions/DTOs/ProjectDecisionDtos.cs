using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectDecisions.DTOs;

/// <summary>One project decision (WO-2026-12 F-3). Every text is plain text — shown as text, never as markup.</summary>
public class ProjectDecisionDto
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;

    /// <summary>DEC-NNN, per project.</summary>
    public string DecisionCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? ImpactIfLate { get; set; }

    /// <summary>Optional; a calendar day.</summary>
    public DateTime? NeededByDate { get; set; }

    /// <summary>The linked milestone; code and name are missing when it was deleted since.</summary>
    public Guid? MilestoneId { get; set; }
    public string? MilestoneCode { get; set; }
    public string? MilestoneName { get; set; }

    public string DecisionOwnerUserId { get; set; } = string.Empty;
    public string DecisionOwnerName { get; set; } = string.Empty;

    public ProjectDecisionStatus Status { get; set; }

    public string RaisedByUserId { get; set; } = string.Empty;
    public string RaisedByName { get; set; } = string.Empty;
    public DateTime RaisedAt { get; set; }

    public string? DecisionText { get; set; }
    public string? DecidedByUserId { get; set; }
    public string? DecidedByName { get; set; }
    public DateTime? DecidedAt { get; set; }

    public string? WithdrawnByUserId { get; set; }
    public string? WithdrawnByName { get; set; }
    public DateTime? WithdrawnAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public bool IsDeleted { get; set; }

    /// <summary>Whole days since it was raised, while pending; null otherwise.</summary>
    public int? DaysPending { get; set; }

    /// <summary><c>DecisionRules.IsOld</c>: pending for more than <c>Portfolio:DecisionOldAfterDays</c> (10) days.</summary>
    public bool IsOld { get; set; }

    /// <summary><c>DecisionRules.IsOverdue</c>: pending with a needed-by date before today.</summary>
    public bool IsOverdue { get; set; }

    /// <summary>The caller may edit and delete it (manages the project, pending, project open).</summary>
    public bool CanManage { get; set; }

    /// <summary>The caller may withdraw it (manages the project, pending; any project status).</summary>
    public bool CanWithdraw { get; set; }

    /// <summary>The caller may decide it (owner, sponsor or Admin; pending; any project status).</summary>
    public bool CanDecide { get; set; }

    /// <summary>On a deleted decision: the caller may restore it (manages the project, project open).</summary>
    public bool CanRestore { get; set; }

    /// <summary>
    /// Files attached to the decision (2026-12-08; <c>/api/documents?entityType=ProjectDecision</c>).
    /// Added and removed when <see cref="CanManage"/> is true; read-only once decided or withdrawn.
    /// </summary>
    public int DocumentCount { get; set; }
}

/// <summary>A project's decisions for the caller (WO-2026-12 F-3).</summary>
public class ProjectDecisionListDto
{
    public Guid ProjectId { get; set; }

    /// <summary>Pending first (needed-by date, then raised), then decided and withdrawn, newest first.</summary>
    public List<ProjectDecisionDto> Items { get; set; } = new();

    /// <summary>The caller may raise a decision now (manages the project and it is open). The route also needs <c>Projects.Edit</c>.</summary>
    public bool CanRaise { get; set; }

    /// <summary>For a caller who manages the project while it is closed: why raising, editing, deleting and restoring are refused.</summary>
    public string? ClosedReason { get; set; }

    /// <summary>The "old" threshold in days (<c>Portfolio:DecisionOldAfterDays</c>), for the wording.</summary>
    public int OldAfterDays { get; set; }
}

/// <summary>
/// Counts of a project's live decisions for the caller (WO-2026-12 F-3) — by the same rules as
/// the list's rows and flags (<c>DecisionRules</c>).
/// </summary>
public class ProjectDecisionStatsDto
{
    public Guid ProjectId { get; set; }
    public int Total { get; set; }
    public int Pending { get; set; }
    public int Decided { get; set; }
    public int Withdrawn { get; set; }

    /// <summary>Pending and old (<c>DecisionRules.IsOld</c>).</summary>
    public int OldPending { get; set; }

    /// <summary>Pending and past the needed-by date (<c>DecisionRules.IsOverdue</c>).</summary>
    public int OverduePending { get; set; }

    public int OldAfterDays { get; set; }
}

/// <summary>Someone who may be chosen as decision owner (Q7), with their links to the project.</summary>
public class DecisionOwnerOptionDto
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }

    /// <summary>
    /// How they see the project, as words: Lead project manager, Project manager, Sponsor, Viewer,
    /// Team member, Workspace admin, Workspace member.
    /// </summary>
    public List<string> Links { get; set; } = new();
}

/// <summary>A new decision (raise). Needed by and milestone are optional.</summary>
public class CreateProjectDecisionDto
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? ImpactIfLate { get; set; }
    public DateTime? NeededByDate { get; set; }
    public Guid? MilestoneId { get; set; }
    public string DecisionOwnerUserId { get; set; } = string.Empty;
}

/// <summary>An edit of a pending decision: every field replaced (a missing optional field is cleared).</summary>
public class UpdateProjectDecisionDto
{
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? ImpactIfLate { get; set; }
    public DateTime? NeededByDate { get; set; }
    public Guid? MilestoneId { get; set; }
    public string DecisionOwnerUserId { get; set; } = string.Empty;
}

/// <summary>The decision (required).</summary>
public class DecideProjectDecisionDto
{
    public string DecisionText { get; set; } = string.Empty;
}
