using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

/// <summary>
/// A decision a project needs from someone (WO-2026-12 F-3): what is to be decided, the
/// impact if it comes late, by when, and who decides. Numbered DEC-001, DEC-002 … per project.
/// <para>
/// Rules: raised, edited, withdrawn, deleted and restored by whoever may manage the project —
/// raise, edit, delete and restore only while the project is open (Draft, Active, On Hold);
/// decided by the decision owner, the project's sponsors or an Admin, with a decision text.
/// The decision owner is someone who already sees the project (Q7). Decided and withdrawn
/// decisions are read-only for every role; only a pending decision is ever soft-deleted.
/// Follows the project's visibility (query filter). Not an action item; never counted by
/// the existing dashboards.
/// </para>
/// </summary>
public class ProjectDecision
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }

    /// <summary>DEC-NNN, per project; never reused (deleted decisions keep theirs).</summary>
    public string DecisionCode { get; set; } = string.Empty;

    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public string? ImpactIfLate { get; set; }

    /// <summary>Optional; a calendar day at midnight. A working day of the workspace's calendar when set or changed.</summary>
    public DateTime? NeededByDate { get; set; }

    /// <summary>Optional milestone of the same project.</summary>
    public Guid? MilestoneId { get; set; }

    public string DecisionOwnerUserId { get; set; } = string.Empty;

    public ProjectDecisionStatus Status { get; set; } = ProjectDecisionStatus.Pending;

    public string RaisedByUserId { get; set; } = string.Empty;
    public DateTime RaisedAt { get; set; }

    /// <summary>The decision itself; set when decided.</summary>
    public string? DecisionText { get; set; }
    public string? DecidedByUserId { get; set; }
    public DateTime? DecidedAt { get; set; }

    public string? WithdrawnByUserId { get; set; }
    public DateTime? WithdrawnAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    /// <summary>Soft delete — only pending decisions are ever deleted.</summary>
    public bool IsDeleted { get; set; }

    // Navigation
    public Project Project { get; set; } = null!;
    public Milestone? Milestone { get; set; }
    public ApplicationUser DecisionOwner { get; set; } = null!;
    public ApplicationUser RaisedBy { get; set; } = null!;
    public ApplicationUser? DecidedBy { get; set; }
    public ApplicationUser? WithdrawnBy { get; set; }
}
