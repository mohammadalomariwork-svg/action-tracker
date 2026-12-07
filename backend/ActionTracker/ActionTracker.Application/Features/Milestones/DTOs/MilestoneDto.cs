using System.ComponentModel.DataAnnotations;
using ActionTracker.Application.Common.Extensions;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Milestones.DTOs;

public class MilestoneResponseDto
{
    public Guid Id { get; set; }
    public string MilestoneCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public Guid ProjectId { get; set; }
    public int SequenceOrder { get; set; }

    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedDueDate { get; set; }
    public DateTime? ActualCompletionDate { get; set; }

    public bool IsDeadlineFixed { get; set; }

    /// <summary>Optional (WO-2026-11 P-4, AM-1); null — left out of the JSON — = no phase.</summary>
    public ProjectPhase? Phase { get; set; }

    /// <summary>The phase's name, or "No phase".</summary>
    public string PhaseLabel => Phase is { } phase ? phase.GetDescription() : NoPhaseLabel;

    public const string NoPhaseLabel = "No phase";

    /// <summary>The project's General milestone (P-4, AM-2) — set by the server only.</summary>
    public bool IsGeneral { get; set; }

    /// <summary>A gate (WO-2026-12 F-1) — a diamond on the project Gantt.</summary>
    public bool IsGate { get; set; }

    /// <summary>A key milestone (WO-2026-12 F-1).</summary>
    public bool IsKeyMilestone { get; set; }

    /// <summary>
    /// The caller may delete it (P-4): they may change the project's milestones and
    /// action items now (<c>canManageItems</c>) and it holds no live action item.
    /// </summary>
    public bool CanDelete { get; set; }

    public MilestoneStatus Status { get; set; }
    public decimal CompletionPercentage { get; set; }

    public string? ApproverUserId { get; set; }
    public string? ApproverName { get; set; }

    public DateTime? BaselinePlannedStartDate { get; set; }
    public DateTime? BaselinePlannedDueDate { get; set; }

    /// <summary>Positive = behind schedule, negative = ahead of schedule, null = no baseline.</summary>
    public int? ScheduleVarianceDays { get; set; }

    // ── WO-2026-11 P-4b (AM-6, rule 7) ───────────────────────────────────────
    /// <summary>A milestone without a baseline in a project that has one: "added after approval".</summary>
    public bool AddedAfterBaseline { get; set; }

    /// <summary>Planned start − baseline start, calendar days (positive = later).</summary>
    public int? PlannedStartBaselineVarianceDays => ProjectBaseline.VarianceDays(PlannedStartDate, BaselinePlannedStartDate);

    /// <summary>Planned due − baseline due, calendar days (positive = late).</summary>
    public int? PlannedEndBaselineVarianceDays => ProjectBaseline.VarianceDays(PlannedDueDate, BaselinePlannedDueDate);

    /// <summary>Actual completion − baseline due, calendar days (positive = late); null without both.</summary>
    public int? ActualEndBaselineVarianceDays => ProjectBaseline.VarianceDays(ActualCompletionDate, BaselinePlannedDueDate);

    public DateTime CreatedAt { get; set; }
    public DateTime? UpdatedAt { get; set; }

    // Human-readable label
    public string StatusLabel => Status.GetDescription();
}

public class MilestoneCreateDto
{
    [Required]
    [MaxLength(255)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(5000)]
    public string? Description { get; set; }

    public int SequenceOrder { get; set; }

    /// <summary>Optional (WO-2026-11 P-4): null or missing = no phase; an undefined value is refused.</summary>
    public ProjectPhase? Phase { get; set; }

    [Required]
    public DateTime PlannedStartDate { get; set; }

    [Required]
    public DateTime PlannedDueDate { get; set; }

    public bool IsDeadlineFixed { get; set; }

    [Range(0, 100)]
    public decimal CompletionPercentage { get; set; }

    public string? ApproverUserId { get; set; }

    /// <summary>WO-2026-12 F-1: a gate. Missing = false.</summary>
    public bool IsGate { get; set; }

    /// <summary>WO-2026-12 F-1: a key milestone. Missing = false.</summary>
    public bool IsKeyMilestone { get; set; }
}

public class MilestoneUpdateDto
{
    [Required]
    [MaxLength(255)]
    public string Name { get; set; } = string.Empty;

    [MaxLength(5000)]
    public string? Description { get; set; }

    public int SequenceOrder { get; set; }

    /// <summary>
    /// Optional (WO-2026-11 P-4). The update replaces every field, so null or
    /// missing = no phase; an undefined value is refused.
    /// </summary>
    public ProjectPhase? Phase { get; set; }

    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedDueDate { get; set; }
    public DateTime? ActualCompletionDate { get; set; }

    public bool IsDeadlineFixed { get; set; }

    public MilestoneStatus Status { get; set; }

    [Range(0, 100)]
    public decimal CompletionPercentage { get; set; }

    public string? ApproverUserId { get; set; }

    /// <summary>
    /// WO-2026-11 P-4b: optional reason stored with the schedule change when this save changes
    /// the planned dates of a milestone whose project has a baseline.
    /// </summary>
    [MaxLength(1000)]
    public string? ScheduleChangeReason { get; set; }

    /// <summary>
    /// WO-2026-11 P-3 (item 7): move the milestone's action items (and their sub-items) with it.
    /// Accepted only when both planned dates move by the same number of working days; every
    /// live item whose planned dates the caller could change moves by that number, in the same
    /// save; the others stay and must still fit. Needs <c>ActionItems.Edit</c> (checked by the
    /// controller). False or missing = the rule as before (items that would fall outside refuse the change).
    /// </summary>
    public bool MoveActionItems { get; set; }

    /// <summary>
    /// WO-2026-12 F-1: a gate. Unlike the other fields, missing (null) keeps the stored flag, so
    /// an edit screen that does not show it never clears it. True is refused on the General milestone.
    /// </summary>
    public bool? IsGate { get; set; }

    /// <summary>WO-2026-12 F-1: a key milestone. Missing (null) keeps the stored flag; true is refused on the General milestone.</summary>
    public bool? IsKeyMilestone { get; set; }
}
