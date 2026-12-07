using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

public class Milestone
{
    public Guid Id { get; set; }

    /// <summary>Auto-generated code in format MS-YYYY-001.</summary>
    public string MilestoneCode { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public Guid ProjectId { get; set; }

    /// <summary>Controls display order within the project.</summary>
    public int SequenceOrder { get; set; }

    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedDueDate { get; set; }
    public DateTime? ActualCompletionDate { get; set; }

    /// <summary>Whether the due date is a hard deadline.</summary>
    public bool IsDeadlineFixed { get; set; }

    /// <summary>
    /// Project phase this milestone belongs to; null = no phase (WO-2026-11 P-4,
    /// AM-1 — a phase is optional and no longer required for Submit).
    /// </summary>
    public ProjectPhase? Phase { get; set; }

    /// <summary>
    /// The project's General milestone (WO-2026-11 P-4, AM-2): where an action item
    /// added to the project without a milestone goes. Created on demand, at most one
    /// live per project (filtered unique index). An ordinary milestone otherwise —
    /// it can be renamed and edited; it is found by this flag, never by its name.
    /// </summary>
    public bool IsGeneral { get; set; }

    /// <summary>
    /// A gate (WO-2026-12 F-1): a decision point of the project, drawn as a diamond on the
    /// Gantt. Set by whoever manages the project; never on the General milestone; outside the
    /// baseline and the schedule-change history.
    /// </summary>
    public bool IsGate { get; set; }

    /// <summary>
    /// A key milestone (WO-2026-12 F-1). Same rules as <see cref="IsGate"/>.
    /// </summary>
    public bool IsKeyMilestone { get; set; }

    public MilestoneStatus Status { get; set; } = MilestoneStatus.NotStarted;

    /// <summary>0–100 completion percentage. Auto-calculated from action items or set manually.</summary>
    public decimal CompletionPercentage { get; set; }

    /// <summary>User responsible for formally signing off on completion.</summary>
    public string? ApproverUserId { get; set; }

    // ── Baseline fields ─────────────────────────────────────────────────────
    /// <summary>
    /// Planned start when the project got its baseline (approval / operational submit).
    /// WO-2026-11 P-4b: never changed by a later edit; null for a milestone added after.
    /// </summary>
    public DateTime? BaselinePlannedStartDate { get; set; }

    /// <summary>Planned due date at the baseline (P-4b). Non-null = the milestone has a baseline.</summary>
    public DateTime? BaselinePlannedDueDate { get; set; }

    public bool IsDeleted { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    // Navigation
    public Project Project { get; set; } = null!;
    public ApplicationUser? Approver { get; set; }
}
