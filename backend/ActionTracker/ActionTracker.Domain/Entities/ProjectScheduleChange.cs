using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

/// <summary>
/// One change to a planned date after the project's baseline (WO-2026-11 P-4b, AM-6
/// rule 6): the project's own dates, a milestone's or a project action item's. Written
/// in the same save as the change; never edited or deleted. The record's code and name
/// are kept as they were at the time, so the list still reads after a rename or delete.
/// Visible to everyone who can see the project (query filter follows the project).
/// </summary>
public class ProjectScheduleChange
{
    public Guid Id { get; set; }

    public Guid ProjectId { get; set; }

    public ScheduleChangeRecordType RecordType { get; set; }

    /// <summary>Id of the project, milestone or action item (no FK — polymorphic).</summary>
    public Guid RecordId { get; set; }

    /// <summary>PRJ-…, MS-… or ACT-… at the time of the change.</summary>
    public string RecordCode { get; set; } = string.Empty;

    /// <summary>Name / title at the time of the change.</summary>
    public string RecordName { get; set; } = string.Empty;

    public DateTime? OldStartDate { get; set; }
    public DateTime OldEndDate { get; set; }
    public DateTime? NewStartDate { get; set; }
    public DateTime NewEndDate { get; set; }

    /// <summary>Who made the change (for an approved request: the reviewer); null in system context.</summary>
    public string? ChangedByUserId { get; set; }

    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Optional reason (required when the project's planned end moves later — D3).</summary>
    public string? Reason { get; set; }

    public ScheduleChangeCause Cause { get; set; } = ScheduleChangeCause.Direct;

    /// <summary>The approved date-change request, for <see cref="ScheduleChangeCause.ApprovedRequest"/>.</summary>
    public Guid? WorkflowRequestId { get; set; }

    // Navigation
    public Project Project { get; set; } = null!;
    public ApplicationUser? ChangedBy { get; set; }
}
