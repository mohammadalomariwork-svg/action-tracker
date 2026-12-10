using System.Linq.Expressions;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboard;

/// <summary>
/// The office action tracker widgets (WO-2026-12 W-4, Appendix A "Office actions", slide 6; AM-2 / AM-9). Which items are
/// office actions is decided once, by <c>IOfficeScopeService</c> and <see cref="OfficeActionRules"/> — the F-6 row set's
/// <c>OfficeActions</c> and the list filter <c>createdByOfficeOf</c> both read it; these rules never restate it. Open,
/// overdue and due this week are <see cref="ActionItemRules"/>; closed on time / late / not judged are the D-5 measures
/// (<see cref="StaffPerformanceRules"/>, through <see cref="PortfolioWidgetRules.IsClosedOnTime"/>); days to close and
/// extension requests are F-5's <see cref="ActionItemRules.DaysToClose"/> and <see cref="ActionItemRules.IsExtensionRequest"/>.
/// What is new here: the tiles and their targets, the weeks of "closed per week", the owner and source orders, the tracker's
/// views and columns, and three list measures — each a function and a predicate (change both together).
/// Kept in a file of its own beside <c>DashboardRules.cs</c> (same namespace) while two widget packages are built at once.
/// </summary>
public static class OfficeTrackerRules
{
    // ── office.actions-stats: tiles and targets ─────────────────────────────

    public const string TileOpen        = "open";
    public const string TileOverdue     = "overdue";
    public const string TileDueThisWeek = "dueThisWeek";
    public const string TileOnTime      = "onTime";
    public const string TileDaysToClose = "daysToClose";
    public const string TileExtensions  = "extensions";

    /// <summary>The on-time closure target in per cent (0–100, default 80).</summary>
    public const int OnTimeTargetMin = 0;
    public const int OnTimeTargetMax = 100;
    public const int OnTimeTargetDefault = 80;

    /// <summary>The average days-to-close target (1–365, default 14).</summary>
    public const int DaysTargetMin = 1;
    public const int DaysTargetMax = 365;
    public const int DaysTargetDefault = 14;

    /// <summary>Mean <see cref="ActionItemRules.DaysToClose"/> (1 decimal); null when nothing counted.</summary>
    public static decimal? AverageDaysToClose(IReadOnlyCollection<int> days) =>
        days.Count > 0 ? Math.Round((decimal)days.Sum() / days.Count, 1) : null;

    /// <summary>The on-time rate meets its target when it is at least the target; null without a rate (nothing judged).</summary>
    public static bool? MeetsOnTimeTarget(decimal? rate, int target) => rate is { } r ? r >= target : null;

    /// <summary>The average days to close meets its target when it is at most the target; null without an average.</summary>
    public static bool? MeetsDaysTarget(decimal? average, int target) => average is { } a ? a <= target : null;

    // ── office.actions-by-source ────────────────────────────────────────────

    /// <summary>The <c>count</c> setting: open office actions only, or every one created in the period.</summary>
    public const string CountOpen   = "open";
    public const string CountPeriod = "period";

    /// <summary>The bars in the mockup's order: Meeting, E-mail, Manual, Project milestone.</summary>
    public static readonly ActionSource[] SourceOrder =
        [ActionSource.Meeting, ActionSource.Email, ActionSource.Manual, ActionSource.ProjectMilestone];

    /// <summary>Created on or after the period's first day (<see cref="StaffPerformanceRules.PeriodStart"/>), whatever its status.</summary>
    public static bool IsCreatedIn(DateTime createdAt, DateTime from) => createdAt >= from.Date;

    /// <summary>Counted by <c>office.actions-by-source</c>: open (<see cref="CountOpen"/>), or created in the period.</summary>
    public static bool CountsForSource(string count, ActionStatus status, DateTime createdAt, DateTime from) =>
        count == CountPeriod ? IsCreatedIn(createdAt, from) : ActionItemRules.IsOpen(status);

    // ── office.actions-closed-per-week ──────────────────────────────────────

    public const string ClosedOnTime    = StaffPerformanceRules.OnTime;
    public const string ClosedLate      = StaffPerformanceRules.Late;
    public const string ClosedNotJudged = StaffPerformanceRules.NotJudged;

    /// <summary>The Monday on or before <paramref name="day"/> (weeks run Monday to Sunday, UTC — as the F-7 snapshots).</summary>
    public static DateTime WeekStart(DateTime day)
    {
        var date = day.Date;
        var back = ((int)date.DayOfWeek + 6) % 7;   // Monday 0 … Sunday 6
        return DateTime.SpecifyKind(date.AddDays(-back), DateTimeKind.Utc);
    }

    /// <summary>The first days of the last <paramref name="weeks"/> weeks, oldest first; the last one is the current week.</summary>
    public static IReadOnlyList<DateTime> WeekStarts(int weeks, DateTime today)
    {
        var current = WeekStart(today);
        var n = Math.Max(weeks, 1);
        return Enumerable.Range(0, n).Select(i => current.AddDays(-7 * (n - 1 - i))).ToList();
    }

    /// <summary>
    /// Closed but not judged in the period: the D-5 measure <c>notJudged</c> — Done with an assignee and an actual end on or after
    /// <paramref name="from"/>, but before <paramref name="reliableFrom"/> (the A-1 backfill). Without a reliable-from day: never.
    /// </summary>
    public static bool IsNotJudgedClosure(
        ActionStatus status, DateTime? actualEnd, bool hasAssignee, DateTime from, DateTime? reliableFrom) =>
        hasAssignee
        && StaffPerformanceRules.IsCompleted(status, actualEnd, from)
        && !StaffPerformanceRules.IsReliable(actualEnd!.Value, reliableFrom);

    /// <summary>
    /// How a closure counts in "closed per week": <see cref="ClosedOnTime"/>, <see cref="ClosedLate"/> or
    /// <see cref="ClosedNotJudged"/> — the D-5 measures over the period starting <paramref name="from"/> — else null (not Done, no
    /// actual end in the period, or no assignee: the measures judge a closure for the person who did it).
    /// </summary>
    public static string? ClosureOf(
        ActionStatus status, DateTime dueDate, DateTime? actualEnd, bool hasAssignee, DateTime from, DateTime? reliableFrom) =>
        PortfolioWidgetRules.IsClosedOnTime(status, dueDate, actualEnd, hasAssignee, from, reliableFrom) ? ClosedOnTime
        : PortfolioWidgetRules.IsClosedLate(status, dueDate, actualEnd, hasAssignee, from, reliableFrom) ? ClosedLate
        : IsNotJudgedClosure(status, actualEnd, hasAssignee, from, reliableFrom) ? ClosedNotJudged
        : null;

    /// <summary>Whether an actual end lies in the week starting <paramref name="weekStart"/> (Monday to Sunday).</summary>
    public static bool IsInWeek(DateTime actualEnd, DateTime weekStart) =>
        actualEnd >= weekStart.Date && actualEnd < weekStart.Date.AddDays(7);

    // ── office.actions-by-owner ─────────────────────────────────────────────

    /// <summary>Most open first, then most overdue, then by name — the owners' order (ties by user id).</summary>
    public static IEnumerable<T> OwnersFirst<T>(IEnumerable<T> owners, Func<T, (int Open, int Overdue, string Name, string UserId)> key) =>
        owners.OrderByDescending(o => key(o).Open).ThenByDescending(o => key(o).Overdue)
            .ThenBy(o => key(o).Name, StringComparer.OrdinalIgnoreCase).ThenBy(o => key(o).UserId, StringComparer.Ordinal);

    // ── office.actions-tracker ──────────────────────────────────────────────

    public const string ViewTable = "table";
    public const string ViewBoard = "board";
    public const string ViewOwner = "owner";

    public const int PageSizeMin = 5;
    public const int PageSizeMax = 50;
    public const int PageSizeDefault = 10;

    /// <summary>The board's columns: the statuses in their order (a read-only board — a status changes on the item's own page).</summary>
    public static readonly ActionStatus[] BoardStatuses =
    [
        ActionStatus.ToDo, ActionStatus.InProgress, ActionStatus.InReview, ActionStatus.Overdue,
        ActionStatus.Done, ActionStatus.Deferred, ActionStatus.Cancelled,
    ];

    // ── List measures (the widget's /items; WidgetDataService) ──────────────

    /// <summary>Items with a pending extension request (<see cref="ActionItemRules.HasExtensionRequestPredicate"/>).</summary>
    public const string MeasureExtensionRequest = "extensionRequest";

    /// <summary>The closures an average days to close is taken over (<see cref="ActionItemRules.CountsForDaysToClose"/>).</summary>
    public const string MeasureDaysToClose = "daysToClose";

    /// <summary>Created in the period (<see cref="IsCreatedIn"/>).</summary>
    public const string MeasureCreated = "created";

    public static readonly IReadOnlyList<string> Measures = [MeasureExtensionRequest, MeasureDaysToClose, MeasureCreated];

    /// <summary>
    /// A W-4 measure as a database predicate over the period starting <paramref name="from"/>; null for a key that is not one.
    /// Each is the predicate of the function named on its constant.
    /// </summary>
    public static Expression<Func<ActionItem, bool>>? MeasurePredicate(string? measure, DateTime from, DateTime? reliableFrom)
    {
        var since = from.Date;
        return measure switch
        {
            MeasureExtensionRequest => ActionItemRules.HasExtensionRequestPredicate(),
            MeasureDaysToClose      => ActionItemRules.DaysToClosePredicate(since, reliableFrom),
            MeasureCreated          => a => a.CreatedAt >= since,
            _                       => null,
        };
    }

    /// <summary>The first day of a widget's period for its list measures: <c>periodDays</c>, else the weeks of "closed per week".</summary>
    public static DateTime? PeriodStart(int? periodDays, int? closedPerWeekWeeks, DateTime today) =>
        periodDays is { } days ? StaffPerformanceRules.PeriodStart(days, today)
        : closedPerWeekWeeks is { } weeks ? WeekStarts(weeks, today)[0]
        : null;
}
