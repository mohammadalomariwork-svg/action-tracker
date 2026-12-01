using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Projects.DTOs;

/// <summary>
/// WO-2026-11 P-4b (AM-6, rule 6): <c>GET /api/projects/{id}/schedule-changes</c> — every
/// change of a planned date after the project's baseline, newest first. Visible to everyone
/// who can see the project.
/// </summary>
public class ProjectScheduleChangesDto
{
    public Guid ProjectId { get; set; }
    public DateTime? BaselinePlannedStartDate { get; set; }
    public DateTime? BaselinePlannedEndDate { get; set; }
    public bool HasBaseline => BaselinePlannedEndDate != null;
    public List<ProjectScheduleChangeDto> Changes { get; set; } = new();
}

public class ProjectScheduleChangeDto
{
    public Guid Id { get; set; }
    public ScheduleChangeRecordType RecordType { get; set; }
    public Guid RecordId { get; set; }
    public string RecordCode { get; set; } = string.Empty;
    public string RecordName { get; set; } = string.Empty;

    /// <summary>The milestone / item is still live and visible (the page can link to it).</summary>
    public bool RecordAvailable { get; set; }

    public DateTime? OldStartDate { get; set; }
    public DateTime OldEndDate { get; set; }
    public DateTime? NewStartDate { get; set; }
    public DateTime NewEndDate { get; set; }

    /// <summary>New start − old start, calendar days; null when either is missing.</summary>
    public int? StartShiftDays => ProjectBaseline.VarianceDays(NewStartDate, OldStartDate);

    /// <summary>New end − old end, calendar days (positive = later).</summary>
    public int EndShiftDays => ProjectBaseline.VarianceDays(NewEndDate, OldEndDate) ?? 0;

    public string? ChangedByUserId { get; set; }
    public string? ChangedByName { get; set; }
    public DateTime ChangedAt { get; set; }
    public string? Reason { get; set; }
    public ScheduleChangeCause Cause { get; set; }
    public Guid? WorkflowRequestId { get; set; }
}
