using System.ComponentModel.DataAnnotations;
using ActionTracker.Application.Common.Extensions;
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
}
