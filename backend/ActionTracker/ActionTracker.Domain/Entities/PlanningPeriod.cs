using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

/// <summary>
/// A named period of the planning calendar (WO-2026-12 F-4) — a change freeze, or a period shown
/// for information (exams, year end …). <b>It does not change working-day maths</b>: working days
/// stay with <see cref="WorkCalendar"/> and its exceptions. The project Gantt shades Freeze periods;
/// the roadmap (W-5) draws both kinds.
/// <para>
/// Applies to the projects whose workspace uses <see cref="WorkCalendarId"/> (the workspace's own
/// calendar, else the default); null = every calendar. Managed with the <c>Calendars</c>
/// permissions. Soft delete.
/// </para>
/// </summary>
public class PlanningPeriod
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>First day (inclusive).</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>Last day (inclusive).</summary>
    public DateOnly EndDate { get; set; }

    public PlanningPeriodKind Kind { get; set; } = PlanningPeriodKind.Freeze;

    /// <summary>The calendar whose projects it applies to; null = every calendar.</summary>
    public Guid? WorkCalendarId { get; set; }

    /// <summary>An inactive period is kept but applies to nothing.</summary>
    public bool IsActive { get; set; } = true;

    public bool IsDeleted { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    // Navigation
    public WorkCalendar? WorkCalendar { get; set; }
}
