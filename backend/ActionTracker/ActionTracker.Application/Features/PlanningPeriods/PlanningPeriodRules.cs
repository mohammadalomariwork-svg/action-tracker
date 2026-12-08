using System.Linq.Expressions;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.PlanningPeriods;

/// <summary>
/// Rules of planning periods (WO-2026-12 F-4). The client repeats the field rules in
/// <c>shared/utils/planning-period-rules.util.ts</c> — <b>change both together</b>.
/// Planning periods do not change working-day maths, and their own dates are not held to the
/// working-day rule: a period belongs to a calendar (or to every calendar), not to a workspace.
/// </summary>
public static class PlanningPeriodRules
{
    public const int NameMaxLength = 100;

    public const string NameRequired = "Name is required.";
    public const string NameTooLong = "Name must be 100 characters or fewer.";
    public const string DatesRequired = "Start and end dates are required.";
    public const string EndBeforeStart = "The end date must be on or after the start date.";
    public const string KindUnknown = "Kind must be Freeze or Information.";
    public const string CalendarNotFound = "That calendar was not found.";
    public const string WindowEndBeforeStart = "'to' must be on or after 'from'.";

    /// <summary>The fields of a create or update (400 <see cref="ProjectRuleViolationException"/>).</summary>
    public static void EnsureValid(string? name, DateOnly? startDate, DateOnly? endDate, PlanningPeriodKind kind)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ProjectRuleViolationException(NameRequired);
        if (name.Trim().Length > NameMaxLength) throw new ProjectRuleViolationException(NameTooLong);
        if (startDate is null || endDate is null) throw new ProjectRuleViolationException(DatesRequired);
        if (endDate < startDate) throw new ProjectRuleViolationException(EndBeforeStart);
        if (!Enum.IsDefined(kind)) throw new ProjectRuleViolationException(KindUnknown);
    }

    /// <summary>The period lies at least partly within <paramref name="from"/>..<paramref name="to"/> (both inclusive).</summary>
    public static bool Overlaps(PlanningPeriod p, DateOnly from, DateOnly to) => p.StartDate <= to && p.EndDate >= from;

    /// <summary>The database form of <see cref="Overlaps"/>.</summary>
    public static Expression<Func<PlanningPeriod, bool>> OverlapsPredicate(DateOnly from, DateOnly to) =>
        p => p.StartDate <= to && p.EndDate >= from;

    /// <summary>
    /// The period applies to projects whose workspace uses <paramref name="calendarId"/> (the
    /// workspace's own calendar, else the default): it is active and set for that calendar or for
    /// every calendar.
    /// </summary>
    public static bool AppliesTo(PlanningPeriod p, Guid calendarId) =>
        p.IsActive && (p.WorkCalendarId == null || p.WorkCalendarId == calendarId);

    /// <summary>The database form of <see cref="AppliesTo"/>.</summary>
    public static Expression<Func<PlanningPeriod, bool>> AppliesToPredicate(Guid calendarId) =>
        p => p.IsActive && (p.WorkCalendarId == null || p.WorkCalendarId == calendarId);
}
