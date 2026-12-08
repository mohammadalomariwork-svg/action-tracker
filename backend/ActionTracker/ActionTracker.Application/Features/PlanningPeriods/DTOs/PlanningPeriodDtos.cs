using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.PlanningPeriods.DTOs;

/// <summary>A planning period as the Calendars admin page shows it (WO-2026-12 F-4).</summary>
public class PlanningPeriodDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public PlanningPeriodKind Kind { get; set; }

    /// <summary>Null = every calendar.</summary>
    public Guid? WorkCalendarId { get; set; }
    public string? WorkCalendarName { get; set; }

    /// <summary>The calendar it names was deleted: the period applies to nothing until the calendar is restored.</summary>
    public bool WorkCalendarDeleted { get; set; }

    public bool IsActive { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime CreatedAt { get; set; }
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

/// <summary>Body of <c>POST /api/planning-periods</c> and <c>PUT /api/planning-periods/{id}</c> (every field replaced).</summary>
public class PlanningPeriodInputDto
{
    public string Name { get; set; } = string.Empty;
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }
    public PlanningPeriodKind Kind { get; set; } = PlanningPeriodKind.Freeze;

    /// <summary>Null = every calendar.</summary>
    public Guid? WorkCalendarId { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>A planning period that applies to one project (<c>GET /api/projects/{id}/planning-periods</c>, the project Gantt).</summary>
public class ProjectPlanningPeriodDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public PlanningPeriodKind Kind { get; set; }
}
