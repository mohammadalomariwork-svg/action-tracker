using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Projects;

/// <summary>
/// The actual end date of a project (2026-12-08), on the pattern of the action items'
/// actual dates (WO-2026-11 A-1, <c>ActionItemActualDates</c>).
///
/// <list type="bullet">
/// <item>Moving a project into Completed sets its actual end to today (the workspace calendar's
/// day), unless the same save supplies it.</item>
/// <item>While the project is Completed the actual end can be changed by whoever may edit the
/// project. A save without it keeps the stored value (screens that do not show it never send it).</item>
/// <item>It exists only on a Completed project — a value sent for any other status is refused.
/// Completed is final for a plain edit (<see cref="ProjectStatusRules"/>), so nothing ever clears it.</item>
/// <item>It may not be after today, nor before the project's actual start.</item>
/// </list>
///
/// Like every actual date it is a recorded fact: the planned-date rules, the working-day rule,
/// the baseline and the schedule-change history do not apply. Stored as a calendar day at midnight.
/// Client copy: <c>shared/utils/project-actual-dates.util.ts</c> — change both together.
/// </summary>
public static class ProjectActualDates
{
    public const string OnlyWhenCompleted = "The actual end date can only be set on a Completed project.";

    public static string AfterToday(DateTime end, DateTime today) =>
        $"The actual end date ({end:yyyy-MM-dd}) cannot be after today ({today:yyyy-MM-dd}).";

    public static string BeforeStart(DateTime end, DateTime start) =>
        $"The actual end date ({end:yyyy-MM-dd}) cannot be before the actual start date ({start:yyyy-MM-dd}).";

    /// <summary>
    /// The actual end a project keeps after a save.
    /// </summary>
    /// <param name="previousStatus">The stored status before the save.</param>
    /// <param name="resultingStatus">The status after the save.</param>
    /// <param name="currentEnd">The stored actual end.</param>
    /// <param name="suppliedEnd">The actual end sent with the save; null = keep.</param>
    /// <param name="actualStart">The actual start the project has after the save.</param>
    /// <param name="actualStartChanged">True when this save changes the actual start's day.</param>
    /// <param name="today">Today as a calendar day in the workspace calendar's time zone.</param>
    /// <exception cref="ProjectRuleViolationException">A rule is broken (400, message kept in production).</exception>
    public static DateTime? ResolveEnd(
        ProjectStatus previousStatus,
        ProjectStatus resultingStatus,
        DateTime? currentEnd,
        DateTime? suppliedEnd,
        DateTime? actualStart,
        bool actualStartChanged,
        DateTime today)
    {
        today = ToDay(today);
        var supplied = suppliedEnd.HasValue ? ToDay(suppliedEnd.Value) : (DateTime?)null;

        if (supplied.HasValue && resultingStatus != ProjectStatus.Completed)
            throw new ProjectRuleViolationException(OnlyWhenCompleted);
        if (supplied > today)
            throw new ProjectRuleViolationException(AfterToday(supplied.Value, today));

        if (resultingStatus != ProjectStatus.Completed)
            return null;

        var movingIntoCompleted = previousStatus != ProjectStatus.Completed;
        var end = supplied ?? (movingIntoCompleted ? today : currentEnd);

        // The order is checked whenever this save sets or moves either date. A stored pair that
        // nobody touches is left alone, so it never blocks an unrelated edit.
        var touched = supplied.HasValue || movingIntoCompleted || actualStartChanged;
        if (touched && end.HasValue && actualStart.HasValue && end < ToDay(actualStart.Value))
            throw new ProjectRuleViolationException(BeforeStart(end.Value, ToDay(actualStart.Value)));

        return end;
    }

    /// <summary>The calendar day of <paramref name="value"/>, at midnight.</summary>
    public static DateTime ToDay(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);
}
