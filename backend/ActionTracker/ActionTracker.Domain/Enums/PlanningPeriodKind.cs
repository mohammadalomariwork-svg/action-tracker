namespace ActionTracker.Domain.Enums;

/// <summary>Kind of a <see cref="Entities.PlanningPeriod"/> (WO-2026-12 F-4).</summary>
public enum PlanningPeriodKind
{
    /// <summary>A change freeze: the project Gantt shades it.</summary>
    Freeze = 0,

    /// <summary>Shown for information only (the roadmap draws it; the project Gantt does not).</summary>
    Information = 1,
}
