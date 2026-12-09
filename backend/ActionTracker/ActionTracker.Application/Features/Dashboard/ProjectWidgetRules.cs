using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboard;

/// <summary>
/// The project drill-down widgets (WO-2026-12 W-3). One project of the office's portfolio — the dashboard context's
/// project (F-8). Its figures are the F-6 row's (<c>PortfolioProjectRow</c>), worked out by <see cref="PortfolioRules"/>,
/// <see cref="ProjectRules"/>, <see cref="StatusUpdateRules"/> and <see cref="DecisionRules"/>; these rules only choose
/// what is shown. Every "vs plan" compares Actions done with the planned % (AM-11): see <see cref="PortfolioWidgetRules.DoneVsPlan"/>.
/// Kept in a file of its own beside <c>DashboardRules.cs</c> (same namespace) while two widget packages are built at once.
/// </summary>
public static class ProjectWidgetRules
{
    // ── Setting values (WidgetCatalog) ──────────────────────────────────────

    public const string ButtonOpen    = "open";
    public const string ButtonRequest = "request";
    public const string ButtonAssign  = "assign";

    public const string TileDoneVsPlan = "doneVsPlan";
    public const string TileCompletion = "completion";
    public const string TileLastUpdate = "lastUpdate";
    public const string TileForecast   = "forecast";
    public const string TileMilestones = "milestones";
    public const string TileActions    = "actions";
    public const string TileRisks      = "risks";

    /// <summary>The <c>kinds</c> values: the <see cref="RiskKind"/> names, as every risk response writes them.</summary>
    public const string KindRisk  = nameof(RiskKind.Risk);
    public const string KindIssue = nameof(RiskKind.Issue);

    /// <summary>Lines of each status-update text before "Show more" (1–20, default 4).</summary>
    public const int LinesMin = 1;
    public const int LinesMax = 20;
    public const int LinesDefault = 4;

    // ── Which project ───────────────────────────────────────────────────────

    /// <summary>The project is chosen and in the viewer's portfolio: the widget shows it.</summary>
    public const string ProjectShown = "Shown";

    /// <summary>No project in the dashboard context: the widget asks for one.</summary>
    public const string ChooseProject = "ChooseProject";

    /// <summary>
    /// The project asked for is not one of the portfolio's (unknown, hidden, outside the office or the other context values):
    /// one sentence, no id, no name — a hidden project is answered like a made-up one (F-8).
    /// </summary>
    public const string ProjectUnavailable = "ProjectUnavailable";

    public const string ChooseProjectMessage      = DashboardContextRules.ChooseProjectMessage;
    public const string ProjectUnavailableMessage = "This project is not available to you.";

    /// <summary>
    /// The widget's project state: none asked → choose one; asked and in the row set (<paramref name="inRows"/>) → shown;
    /// anything else → unavailable, whatever the reason.
    /// </summary>
    public static string ProjectState(Guid? asked, bool inRows) =>
        asked is null ? ChooseProject : inRows ? ProjectShown : ProjectUnavailable;

    public static string? ProjectMessage(string state) => state switch
    {
        ChooseProject      => ChooseProjectMessage,
        ProjectUnavailable => ProjectUnavailableMessage,
        _                  => null,
    };

    // ── project.stats ───────────────────────────────────────────────────────

    /// <summary>
    /// "Forecast finish" (AM-8): a Completed project shows its actual end and how it finished against the baseline
    /// (<see cref="PortfolioRules.FinishVarianceWorkingDays"/>, blank without an actual end); every other project its
    /// planned end and the working days it lies behind (+) or ahead of (−) the baseline end.
    /// </summary>
    public static ForecastFinish Forecast(
        ProjectStatus status, DateTime plannedEnd, int? varianceWorkingDays, DateTime? actualEnd, int? finishVarianceWorkingDays) =>
        status == ProjectStatus.Completed
            ? new ForecastFinish(actualEnd, finishVarianceWorkingDays, IsActual: true)
            : new ForecastFinish(plannedEnd, varianceWorkingDays, IsActual: false);

    public sealed record ForecastFinish(DateTime? Date, int? VarianceWorkingDays, bool IsActual);

    // ── project.milestones ──────────────────────────────────────────────────

    /// <summary>
    /// A milestone the widget lists: every live one but Cancelled, the General milestone included — exactly the milestones
    /// the row's <c>MilestonesTotal</c> counts; "gates and key only" keeps the gates and key milestones.
    /// </summary>
    public static bool IsListed(MilestoneStatus status, bool isGate, bool isKeyMilestone, bool keyOnly) =>
        status != MilestoneStatus.Cancelled && (!keyOnly || isGate || isKeyMilestone);

    // ── project.progress-history ────────────────────────────────────────────

    /// <summary>The week endings of a history window, oldest first, both ends included.</summary>
    public static List<DateOnly> WeekEndings(DateOnly from, DateOnly to)
    {
        var weeks = new List<DateOnly>();
        for (var week = from; week <= to; week = week.AddDays(7)) weeks.Add(week);
        return weeks;
    }

    /// <summary>
    /// "History starts …": the day to name when the recorded weeks do not reach back to the window's first week — the
    /// project's first recorded week, or, when nothing is recorded yet (an empty snapshot table), the current week, whose
    /// live figures are the first the widget shows. Null when the history covers the whole window.
    /// </summary>
    public static DateOnly? HistoryStartsNote(DateOnly? firstRecorded, DateOnly from, DateOnly currentWeek) =>
        firstRecorded is { } first && first <= from ? null : firstRecorded ?? currentWeek;

    // ── project.decisions ───────────────────────────────────────────────────

    /// <summary>"Only mine": the caller owns the decision.</summary>
    public static bool IsMine(string decisionOwnerUserId, string? callerUserId) =>
        !string.IsNullOrEmpty(callerUserId) && string.Equals(decisionOwnerUserId, callerUserId, StringComparison.Ordinal);

    // ── project.risks-issues ────────────────────────────────────────────────

    /// <summary>A risk of a kind the widget lists (its <c>kinds</c> setting; none chosen lists none). <paramref name="kind"/> = the <see cref="RiskKind"/> name.</summary>
    public static bool KindListed(string kind, IReadOnlyCollection<string> kinds) => kinds.Contains(kind, StringComparer.Ordinal);

    // ── project.header / project.latest-status ──────────────────────────────

    /// <summary>
    /// The days the stale notice names: whole days since the moment staleness counts from (<see cref="StatusUpdateRules.StaleReference"/>);
    /// null unless the project is stale (<paramref name="isStale"/> = the row's <see cref="StatusUpdateRules.IsStale"/>).
    /// </summary>
    public static int? StaleDays(bool isStale, DateTime? lastSubmittedAt, DateTime? actualStart, DateTime createdAt, DateTime today) =>
        isStale
            ? StatusUpdateRules.DaysSince(StatusUpdateRules.StaleReference(lastSubmittedAt, actualStart, createdAt), today)
            : null;
}
