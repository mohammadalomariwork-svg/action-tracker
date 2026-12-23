using ActionTracker.Application.Features.Calendars.Services;

namespace ActionTracker.Tools.DemoData;

/// <summary>
/// The load's days: <see cref="Today"/> is the load day in the default calendar's time zone (the API's
/// "today" for actual dates); every story date is a whole number of days from it, moved to a working day
/// of the default calendar ("KU Standard") so the API's working-day rule accepts it.
/// </summary>
public sealed class DemoClock
{
    private readonly ResolvedWorkCalendar _calendar;

    /// <param name="calendar">The default work calendar.</param>
    /// <param name="utcNow">The load's moment; now when not given (tests pass one).</param>
    public DemoClock(ResolvedWorkCalendar calendar, DateTime? utcNow = null)
    {
        _calendar = calendar;
        var now = utcNow ?? DateTime.UtcNow;
        var zone = TimeZoneInfo.FindSystemTimeZoneById(calendar.TimeZoneId);
        Today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(now, DateTimeKind.Utc), zone));
        UtcToday = DateOnly.FromDateTime(now);
    }

    /// <summary>The load day in the calendar's time zone.</summary>
    public DateOnly Today { get; }

    /// <summary>The load day in UTC (the dashboards' "today").</summary>
    public DateOnly UtcToday { get; }

    /// <summary>The last working day before today (the latest a past event may carry).</summary>
    public DateOnly Yesterday => _calendar.PreviousWorkingDay(Today.AddDays(-1));

    public bool IsWorkingDay(DateOnly day) => _calendar.IsWorkingDay(day);

    /// <summary>Today + <paramref name="days"/> calendar days, on or after it the next working day.</summary>
    public DateOnly Day(int days) => _calendar.NextWorkingDay(Today.AddDays(days));

    /// <summary>A working day on or after <paramref name="day"/>.</summary>
    public DateOnly OnOrAfter(DateOnly day) => _calendar.NextWorkingDay(day);

    /// <summary>A working day on or before <paramref name="day"/>.</summary>
    public DateOnly OnOrBefore(DateOnly day) => _calendar.PreviousWorkingDay(day);

    public DateOnly AddWorkingDays(DateOnly day, int workingDays) => _calendar.AddWorkingDays(day, workingDays);

    public int WorkingDaysBetween(DateOnly start, DateOnly end) => _calendar.WorkingDaysBetween(start, end);

    /// <summary>A past day, never later than yesterday's working day.</summary>
    public DateOnly Past(DateOnly day) => OnOrBefore(day < Yesterday ? day : Yesterday);

    /// <summary>
    /// A day of this snapshot week: <see cref="Past"/>(today − <paramref name="daysAgo"/>) when that lies after last
    /// week's snapshot day (the previous Sunday), else yesterday's working day, else today — so a move dated with it
    /// shows as this week's change on the trend whatever weekday the load runs.
    /// </summary>
    public DateOnly ThisWeek(int daysAgo)
    {
        var lastWeek = WeekEnding(Today).AddDays(-7);
        var day = Past(Today.AddDays(-daysAgo));
        if (day > lastWeek) return day;
        return Yesterday > lastWeek ? Yesterday : Today;
    }

    public static string S(DateOnly day) => day.ToString("yyyy-MM-dd");

    /// <summary>The Sunday ending the Monday-based week of <paramref name="day"/> (<c>SnapshotRules.WeekEnding</c>).</summary>
    public static DateOnly WeekEnding(DateOnly day) => day.AddDays((7 - (int)day.DayOfWeek) % 7);
}
