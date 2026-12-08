using System.Linq.Expressions;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboard;

/// <summary>
/// The definitions the dashboards count by ("open", "overdue", the due and age
/// windows). Each rule exists twice on purpose: as a plain function for
/// aggregating rows already in memory, and as an expression for filtering the
/// action-item list in the database. A chart segment and the list it drills
/// down to must agree, so change both together —
/// <c>DashboardAnalyticsServiceTests</c> asserts that they do.
/// </summary>
public static class ActionItemRules
{
    // ── Due windows (open items only) ────────────────────────────────────────
    public const string DueOverdue = "overdue";
    public const string DueNext7   = "next7";
    public const string DueNext30  = "next30";
    public const string DueLater   = "later";

    public static readonly (string Key, string Label)[] DueBuckets =
    {
        (DueOverdue, "Overdue"),
        (DueNext7,   "Due in 7 days"),
        (DueNext30,  "Due in 8–30 days"),
        (DueLater,   "Later"),
    };

    // ── Age windows (open items only, by days since creation) ────────────────
    public const string Age0To7   = "0-7";
    public const string Age8To30  = "8-30";
    public const string Age31To90 = "31-90";
    public const string Age90Plus = "90+";

    public static readonly (string Key, string Label)[] AgeBuckets =
    {
        (Age0To7,   "0–7 days"),
        (Age8To30,  "8–30 days"),
        (Age31To90, "31–90 days"),
        (Age90Plus, "Over 90 days"),
    };

    /// <summary>Still needs work. Done, Cancelled and Deferred items are not open.</summary>
    public static bool IsOpen(ActionStatus status) =>
        status == ActionStatus.ToDo || status == ActionStatus.InProgress ||
        status == ActionStatus.InReview || status == ActionStatus.Overdue;

    /// <summary>
    /// Open and either flagged Overdue or past its due date. The date check
    /// matters because the Overdue status is only applied by a periodic job.
    /// </summary>
    public static bool IsOverdue(ActionStatus status, DateTime dueDate, DateTime today) =>
        IsOpen(status) && (status == ActionStatus.Overdue || dueDate < today);

    /// <summary>The due window an item falls in, or null when it is not open.</summary>
    public static string? DueBucket(ActionStatus status, DateTime dueDate, DateTime today)
    {
        if (!IsOpen(status)) return null;
        if (IsOverdue(status, dueDate, today)) return DueOverdue;
        if (dueDate < today.AddDays(8))  return DueNext7;
        if (dueDate < today.AddDays(31)) return DueNext30;
        return DueLater;
    }

    /// <summary>The age window an item falls in, or null when it is not open.</summary>
    public static string? AgeBucket(ActionStatus status, DateTime createdAt, DateTime today)
    {
        if (!IsOpen(status)) return null;
        if (createdAt >= today.AddDays(-7))  return Age0To7;
        if (createdAt >= today.AddDays(-30)) return Age8To30;
        if (createdAt >= today.AddDays(-90)) return Age31To90;
        return Age90Plus;
    }

    // ── The same rules as database predicates ────────────────────────────────

    public static Expression<Func<ActionItem, bool>> OpenPredicate() => a =>
        a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
        a.Status == ActionStatus.InReview || a.Status == ActionStatus.Overdue;

    public static Expression<Func<ActionItem, bool>> OverduePredicate(DateTime today) => a =>
        a.Status == ActionStatus.Overdue ||
        ((a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
          a.Status == ActionStatus.InReview) && a.DueDate < today);

    /// <summary>Predicate for a due window; null for an unknown key (caller ignores the filter).</summary>
    public static Expression<Func<ActionItem, bool>>? DueBucketPredicate(string? bucket, DateTime today)
    {
        var in8  = today.AddDays(8);
        var in31 = today.AddDays(31);

        return bucket?.Trim().ToLowerInvariant() switch
        {
            DueOverdue => OverduePredicate(today),
            DueNext7 => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview) && a.DueDate >= today && a.DueDate < in8,
            DueNext30 => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview) && a.DueDate >= in8 && a.DueDate < in31,
            DueLater => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview) && a.DueDate >= in31,
            _ => null,
        };
    }

    /// <summary>Predicate for an age window; null for an unknown key (caller ignores the filter).</summary>
    public static Expression<Func<ActionItem, bool>>? AgeBucketPredicate(string? bucket, DateTime today)
    {
        var d7  = today.AddDays(-7);
        var d30 = today.AddDays(-30);
        var d90 = today.AddDays(-90);

        return bucket?.Trim().ToLowerInvariant() switch
        {
            Age0To7 => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview || a.Status == ActionStatus.Overdue) && a.CreatedAt >= d7,
            Age8To30 => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview || a.Status == ActionStatus.Overdue) &&
                a.CreatedAt < d7 && a.CreatedAt >= d30,
            Age31To90 => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview || a.Status == ActionStatus.Overdue) &&
                a.CreatedAt < d30 && a.CreatedAt >= d90,
            Age90Plus => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview || a.Status == ActionStatus.Overdue) && a.CreatedAt < d90,
            _ => null,
        };
    }

    // ═════════════════════════════════════════════════════════════════════════
    // WO-2026-12 F-5 — new members only; every member above is unchanged. Each
    // rule again as a function and as a predicate (change both together —
    // F5ActionItemRulesTests compares them over a status × date matrix). On time /
    // late stay StaffPerformanceRules' (no second definition).
    // ═════════════════════════════════════════════════════════════════════════

    // ── Office ageing windows (open items only, by days since creation) ──────
    // The office widgets' windows; the age windows above stay for the existing widgets.
    public const string OfficeAge0To7   = "0-7";
    public const string OfficeAge8To30  = "8-30";
    public const string OfficeAge31To60 = "31-60";
    public const string OfficeAge60Plus = "60+";

    public static readonly (string Key, string Label)[] OfficeAgeBuckets =
    {
        (OfficeAge0To7,   "0–7 days"),
        (OfficeAge8To30,  "8–30 days"),
        (OfficeAge31To60, "31–60 days"),
        (OfficeAge60Plus, "Over 60 days"),
    };

    /// <summary>
    /// Whole calendar days an overdue item is past its planned end (the day count is
    /// <see cref="StaffPerformanceRules.DaysOverdue"/>); 0 when it is not overdue — also for an
    /// item flagged Overdue whose planned end has not passed yet.
    /// </summary>
    public static int DaysOverdue(ActionStatus status, DateTime dueDate, DateTime today) =>
        IsOverdue(status, dueDate, today) ? StaffPerformanceRules.DaysOverdue(dueDate, today) : 0;

    /// <summary>Overdue and at least <paramref name="days"/> days past the planned end (0 or less = overdue).</summary>
    public static bool IsOverdueByAtLeast(ActionStatus status, DateTime dueDate, DateTime today, int days) =>
        IsOverdue(status, dueDate, today) && DaysOverdue(status, dueDate, today) >= days;

    /// <summary>
    /// Whole calendar days from creation to the actual end of a Done item (never below 0). Null when
    /// the item is not Done, has no actual end, or its actual end is before
    /// <paramref name="reliableFrom"/> — the same "not judged" rule as on time / late
    /// (<see cref="StaffPerformanceRules.IsReliable"/>).
    /// </summary>
    public static int? DaysToClose(ActionStatus status, DateTime createdAt, DateTime? actualEnd, DateTime? reliableFrom) =>
        status == ActionStatus.Done && actualEnd is { } end && StaffPerformanceRules.IsReliable(end, reliableFrom)
            ? Math.Max(0, (end.Date - createdAt.Date).Days)
            : null;

    /// <summary>
    /// The items an average of <see cref="DaysToClose"/> is taken over for a period starting on
    /// <paramref name="from"/>: Done, actual end on or after <paramref name="from"/>, and judged.
    /// </summary>
    public static bool CountsForDaysToClose(ActionStatus status, DateTime? actualEnd, DateTime from, DateTime? reliableFrom) =>
        StaffPerformanceRules.IsCompleted(status, actualEnd, from)
        && StaffPerformanceRules.IsReliable(actualEnd!.Value, reliableFrom);

    /// <summary>The office ageing window an item falls in, or null when it is not open.</summary>
    public static string? OfficeAgeBucket(ActionStatus status, DateTime createdAt, DateTime today)
    {
        if (!IsOpen(status)) return null;
        if (createdAt >= today.AddDays(-7))  return OfficeAge0To7;
        if (createdAt >= today.AddDays(-30)) return OfficeAge8To30;
        if (createdAt >= today.AddDays(-60)) return OfficeAge31To60;
        return OfficeAge60Plus;
    }

    /// <summary>
    /// A pending date-change request whose requested planned end is a later day than the item's
    /// current planned end — an extension. A deleted request never counts.
    /// </summary>
    public static bool IsExtensionRequest(
        WorkflowRequestType type, WorkflowRequestStatus status, bool isDeleted,
        DateTime? requestedDueDate, DateTime currentDueDate) =>
        type == WorkflowRequestType.DateChangeRequest && status == WorkflowRequestStatus.Pending && !isDeleted
        && requestedDueDate is { } requested && requested.Date > currentDueDate.Date;

    // ── The F-5 rules as database predicates ─────────────────────────────────

    public static Expression<Func<ActionItem, bool>> OverdueByAtLeastPredicate(int days, DateTime today)
    {
        if (days <= 0) return OverduePredicate(today);
        var before = today.Date.AddDays(1 - days);   // planned end on or before today − days
        return a =>
            (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
             a.Status == ActionStatus.InReview || a.Status == ActionStatus.Overdue) && a.DueDate < before;
    }

    public static Expression<Func<ActionItem, bool>> DaysToClosePredicate(DateTime from, DateTime? reliableFrom)
    {
        var since = reliableFrom?.Date;
        return since == null
            ? a => a.Status == ActionStatus.Done && a.ActualEndDate != null && a.ActualEndDate >= from
            : a => a.Status == ActionStatus.Done && a.ActualEndDate != null && a.ActualEndDate >= from
                   && a.ActualEndDate >= since;
    }

    /// <summary>Predicate for an office ageing window; null for an unknown key (caller ignores the filter).</summary>
    public static Expression<Func<ActionItem, bool>>? OfficeAgeBucketPredicate(string? bucket, DateTime today)
    {
        var d7  = today.AddDays(-7);
        var d30 = today.AddDays(-30);
        var d60 = today.AddDays(-60);

        return bucket?.Trim().ToLowerInvariant() switch
        {
            OfficeAge0To7 => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview || a.Status == ActionStatus.Overdue) && a.CreatedAt >= d7,
            OfficeAge8To30 => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview || a.Status == ActionStatus.Overdue) &&
                a.CreatedAt < d7 && a.CreatedAt >= d30,
            OfficeAge31To60 => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview || a.Status == ActionStatus.Overdue) &&
                a.CreatedAt < d30 && a.CreatedAt >= d60,
            OfficeAge60Plus => a =>
                (a.Status == ActionStatus.ToDo || a.Status == ActionStatus.InProgress ||
                 a.Status == ActionStatus.InReview || a.Status == ActionStatus.Overdue) && a.CreatedAt < d60,
            _ => null,
        };
    }

    /// <summary><see cref="IsExtensionRequest"/> over the requests (the item's current planned end through its navigation).</summary>
    public static Expression<Func<ActionItemWorkflowRequest, bool>> ExtensionRequestPredicate() => r =>
        r.RequestType == WorkflowRequestType.DateChangeRequest && r.Status == WorkflowRequestStatus.Pending
        && !r.IsDeleted && r.RequestedNewDueDate != null && r.RequestedNewDueDate.Value.Date > r.ActionItem.DueDate.Date;

    /// <summary>Items with at least one <see cref="IsExtensionRequest"/> request.</summary>
    public static Expression<Func<ActionItem, bool>> HasExtensionRequestPredicate() => a =>
        a.WorkflowRequests.Any(r =>
            r.RequestType == WorkflowRequestType.DateChangeRequest && r.Status == WorkflowRequestStatus.Pending
            && !r.IsDeleted && r.RequestedNewDueDate != null && r.RequestedNewDueDate.Value.Date > a.DueDate.Date);
}

/// <summary>How the dashboards judge a project's progress and health.</summary>
public static class ProjectRules
{
    public const string HealthOnTrack    = "OnTrack";
    public const string HealthAtRisk     = "AtRisk";
    public const string HealthDelayed    = "Delayed";
    public const string HealthCompleted  = "Completed";
    public const string HealthNotStarted = "NotStarted";
    public const string HealthOnHold     = "OnHold";
    public const string HealthCancelled  = "Cancelled";

    public static string HealthLabel(string health) => health switch
    {
        HealthOnTrack    => "On track",
        HealthAtRisk     => "At risk",
        HealthDelayed    => "Delayed",
        HealthCompleted  => "Completed",
        HealthNotStarted => "Not started",
        HealthOnHold     => "On hold",
        HealthCancelled  => "Cancelled",
        _                => health,
    };

    /// <summary>
    /// 0–100. A completed project is 100. Otherwise the share of its action
    /// items that are done (the same measure as the project page's completion
    /// rate); a project with no action items falls back to the mean completion
    /// of its milestones.
    /// </summary>
    public static decimal Progress(
        ProjectStatus status, int actionsTotal, int actionsDone, IReadOnlyCollection<decimal> milestoneCompletion)
    {
        if (status == ProjectStatus.Completed) return 100m;
        if (actionsTotal > 0) return Math.Round((decimal)actionsDone / actionsTotal * 100m, 1);
        if (milestoneCompletion.Count > 0) return Math.Round(milestoneCompletion.Average(), 1);
        return 0m;
    }

    /// <summary>
    /// Delayed: active and past its planned end date. At risk: active, not yet
    /// late, but carrying overdue action items or late milestones. Everything
    /// else that is active is on track.
    /// </summary>
    public static string Health(
        ProjectStatus status, DateTime plannedEndDate, int actionsOverdue, int milestonesDelayed, DateTime today) =>
        status switch
        {
            ProjectStatus.Completed       => HealthCompleted,
            ProjectStatus.Cancelled       => HealthCancelled,
            ProjectStatus.OnHold          => HealthOnHold,
            ProjectStatus.Draft           => HealthNotStarted,
            ProjectStatus.PendingApproval => HealthNotStarted,
            _ when plannedEndDate < today                      => HealthDelayed,
            _ when actionsOverdue > 0 || milestonesDelayed > 0 => HealthAtRisk,
            _                                                  => HealthOnTrack,
        };

    /// <summary>A milestone is late when flagged Delayed, or still open past its due date.</summary>
    public static bool IsMilestoneLate(MilestoneStatus status, DateTime plannedDueDate, DateTime today) =>
        status == MilestoneStatus.Delayed ||
        ((status == MilestoneStatus.NotStarted || status == MilestoneStatus.InProgress) && plannedDueDate < today);
}

/// <summary>Direction-aware KPI achievement and the health bands built on it.</summary>
public static class KpiAchievement
{
    public const string HealthOnTrack  = "OnTrack";
    public const string HealthAtRisk   = "AtRisk";
    public const string HealthOffTrack = "OffTrack";
    public const string HealthNoData   = "NoData";

    /// <summary>At or above this is on track.</summary>
    public const decimal OnTrackThreshold = 90m;
    /// <summary>At or above this (and below on-track) is at risk; below is off track.</summary>
    public const decimal AtRiskThreshold  = 60m;

    /// <summary>
    /// Achievement of an actual against its target as a percentage, respecting
    /// whether higher, lower or exactly-on-target is better. Null when the
    /// target is missing or zero.
    /// </summary>
    public static decimal? Compute(decimal actual, decimal? target, KpiDirection direction)
    {
        if (target is null or 0) return null;
        var t = target.Value;

        return direction switch
        {
            KpiDirection.HigherIsBetter => Math.Round((actual / t) * 100m, 2),
            KpiDirection.LowerIsBetter when actual == 0 => 100m,
            KpiDirection.LowerIsBetter => Math.Round((t / actual) * 100m, 2),
            KpiDirection.OnTarget when actual == t => 100m,
            KpiDirection.OnTarget => Math.Round(100m - Math.Abs((actual - t) / t) * 100m, 2),
            _ => null,
        };
    }

    public static string Health(decimal? achievement) => achievement switch
    {
        null                => HealthNoData,
        >= OnTrackThreshold => HealthOnTrack,
        >= AtRiskThreshold  => HealthAtRisk,
        _                   => HealthOffTrack,
    };

    public static string HealthLabel(string health) => health switch
    {
        HealthOnTrack  => "On track",
        HealthAtRisk   => "At risk",
        HealthOffTrack => "Off track",
        HealthNoData   => "No data yet",
        _              => health,
    };
}

// ═════════════════════════════════════════════════════════════════════════════
// WO-2026-11 D-2 — rules of the new widgets. New classes only: the rules above
// (ActionItemRules, ProjectRules, KpiAchievement) are unchanged.
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Which risks the risk widgets count (<c>risks.by-rating</c>, <c>risks.top-open</c>).
/// "Active" = every status but Closed — deliberately not called "open", which the
/// project page's Risks tab uses for the status Open only.
/// </summary>
public static class RiskRules
{
    /// <summary>Ratings from most to least severe; every rating is listed, also with no risks.</summary>
    public static readonly RiskRating[] RatingOrder =
        { RiskRating.Critical, RiskRating.High, RiskRating.Medium, RiskRating.Low };

    /// <summary>Still to be dealt with: Open, Mitigating, Accepted or Transferred.</summary>
    public static bool IsActive(RiskStatus status) => status != RiskStatus.Closed;

    /// <summary>The same rule as a database predicate.</summary>
    public static Expression<Func<ProjectRisk, bool>> ActivePredicate() => r => r.Status != RiskStatus.Closed;

    /// <summary>Past its due date and still active.</summary>
    public static bool IsOverdue(RiskStatus status, DateTime? dueDate, DateTime today) =>
        IsActive(status) && dueDate is { } due && due.Date < today;
}

/// <summary>
/// Slips against the baseline (<c>projects.behind-baseline</c>, WO-2026-11 P-4b / D-2).
/// Project health is worked out from planned dates (<see cref="ProjectRules.Health"/>), so a
/// project whose planned end a manager moved later stops counting as delayed; this rule keeps
/// the slip visible. Days are calendar days (<see cref="ProjectBaseline.VarianceDays"/>).
/// </summary>
public static class BaselineRules
{
    /// <summary>The projects the widget looks at: Active and On Hold.</summary>
    public static bool IsUnderWay(ProjectStatus status) =>
        status == ProjectStatus.Active || status == ProjectStatus.OnHold;

    /// <summary>A milestone still to be delivered: not Completed and not Cancelled.</summary>
    public static bool IsOpenMilestone(MilestoneStatus status) =>
        status != MilestoneStatus.Completed && status != MilestoneStatus.Cancelled;

    /// <summary>Days the planned end lies after the baseline end; null without a baseline.</summary>
    public static int? SlipDays(DateTime plannedEnd, DateTime? baselineEnd) =>
        ProjectBaseline.VarianceDays(plannedEnd, baselineEnd);

    /// <summary>Behind baseline: there is a baseline and the planned end is now later than it.</summary>
    public static bool IsBehind(DateTime plannedEnd, DateTime? baselineEnd) =>
        SlipDays(plannedEnd, baselineEnd) is > 0;
}

// ═════════════════════════════════════════════════════════════════════════════
// WO-2026-11 D-5 — staff performance and the drill-down levels. New classes only:
// the rules above are unchanged.
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// The KPI figures of the strategy dashboard named as rules, so the drill-down level
/// "KPI → targets and actuals" lists exactly the rows a KPI row counted
/// (<c>StrategyKpiRowDto.TargetCount</c> / <c>ActualCount</c>). Same behaviour as before D-5.
/// </summary>
public static class KpiCountRules
{
    /// <summary>A target of the year counts when it has a value.</summary>
    public static bool CountsAsTarget(decimal? target) => target.HasValue;

    /// <summary>An actual of the year counts when it is approved and its achievement can be worked out.</summary>
    public static bool CountsAsActual(KpiActualStatus status, decimal? achievement) =>
        status == KpiActualStatus.Approved && achievement.HasValue;
}

/// <summary>
/// Per-person measures of the staff-performance widgets (<c>staff.on-time-ranking</c>,
/// <c>staff.overdue-by-person</c>, <c>staff.scorecard</c>). A person's figures count the action
/// items they are assigned to (<c>ActionItemAssignees</c>) inside the widget's scope — an item
/// with several assignees counts in full for each, sub-item assignments are not counted.
/// Days are UTC calendar days, as everywhere on the dashboards; actual dates are calendar days.
/// <list type="bullet">
/// <item><b>Period</b>: the last N days ending today, from today − (N − 1).</item>
/// <item><b>Assigned</b>: planned end inside the period; Deferred and Cancelled are left out.</item>
/// <item><b>Completed</b>: Done with an actual end on or after the period's first day (an actual end is
/// never after today in the workspace's time zone, so there is no upper bound). Done without an
/// actual end is not completed in any period — counted on its own (<see cref="NoActualEnd"/>).</item>
/// <item><b>Judged</b>: completed with an actual end on or after <c>ActualDatesReliableFrom</c>
/// (<c>Dashboards:StaffPerformance</c>). Earlier actual ends were written by the A-1 migration from
/// the last-edited day, so they count as completed but not as on time or late (<see cref="NotJudged"/>).</item>
/// <item><b>On time</b> / <b>late</b>: judged, actual end not after / after the planned end, by date.</item>
/// <item><b>On-time %</b>: on time ÷ judged. <b>Average days late</b>: over the late ones.</item>
/// <item><b>Overdue now</b> and <b>open workload</b>: <see cref="ActionItemRules.IsOverdue"/> and
/// <see cref="ActionItemRules.IsOpen"/>, today — no period.</item>
/// </list>
/// Each rule exists as a function and as a predicate; the drill-down lists use the predicates
/// (<see cref="MeasurePredicate"/>), so every figure equals the rows of its list.
/// </summary>
public static class StaffPerformanceRules
{
    public const int DefaultPeriodDays = 90;

    // ── Measures a drill-down list can be asked for ──────────────────────────
    public const string Assigned    = "assigned";
    public const string Completed   = "completed";
    public const string OnTime      = "onTime";
    public const string Late        = "late";
    public const string NotJudged   = "notJudged";
    public const string NoActualEnd = "noActualEnd";

    public static readonly IReadOnlyList<string> Measures = [Assigned, Completed, OnTime, Late, NotJudged, NoActualEnd];

    /// <summary>The period's first day: today − (days − 1).</summary>
    public static DateTime PeriodStart(int days, DateTime today) => today.Date.AddDays(-(Math.Max(days, 1) - 1));

    public static bool IsAssigned(ActionStatus status, DateTime dueDate, DateTime from, DateTime today) =>
        status != ActionStatus.Deferred && status != ActionStatus.Cancelled
        && dueDate >= from && dueDate < today.Date.AddDays(1);

    public static bool IsCompleted(ActionStatus status, DateTime? actualEnd, DateTime from) =>
        status == ActionStatus.Done && actualEnd is { } end && end >= from;

    /// <summary>The actual end can be judged: on or after the reliable-from day (none set = every one).</summary>
    public static bool IsReliable(DateTime actualEnd, DateTime? reliableFrom) =>
        reliableFrom is not { } since || actualEnd >= since.Date;

    public static bool IsOnTime(DateTime actualEnd, DateTime dueDate) => actualEnd.Date <= dueDate.Date;

    /// <summary>Calendar days the actual end lies after the planned end (0 or less = on time).</summary>
    public static int DaysLate(DateTime actualEnd, DateTime dueDate) => (actualEnd.Date - dueDate.Date).Days;

    public static bool IsDoneWithoutActualEnd(ActionStatus status, DateTime? actualEnd) =>
        status == ActionStatus.Done && actualEnd is null;

    /// <summary>Calendar days an overdue item is past its planned end (never below 0).</summary>
    public static int DaysOverdue(DateTime dueDate, DateTime today) => Math.Max(0, (today.Date - dueDate.Date).Days);

    /// <summary>On time ÷ judged as a percentage (1 decimal); null when nothing was judged.</summary>
    public static decimal? OnTimeRate(int onTime, int late) =>
        onTime + late > 0 ? Math.Round((decimal)onTime / (onTime + late) * 100m, 1) : null;

    /// <summary>Mean days late (1 decimal); null when nothing was late.</summary>
    public static decimal? AverageDaysLate(IReadOnlyCollection<int> daysLate) =>
        daysLate.Count > 0 ? Math.Round((decimal)daysLate.Sum() / daysLate.Count, 1) : null;

    /// <summary>
    /// A measure as a database predicate (items with at least one assignee); null for an unknown
    /// key. <paramref name="from"/> is <see cref="PeriodStart"/> of the widget's period.
    /// </summary>
    public static Expression<Func<ActionItem, bool>>? MeasurePredicate(
        string? measure, DateTime from, DateTime today, DateTime? reliableFrom)
    {
        var tomorrow = today.Date.AddDays(1);
        var since    = reliableFrom?.Date;

        return measure switch
        {
            Assigned => a => a.Assignees.Any()
                && a.Status != ActionStatus.Deferred && a.Status != ActionStatus.Cancelled
                && a.DueDate >= from && a.DueDate < tomorrow,
            Completed => a => a.Assignees.Any()
                && a.Status == ActionStatus.Done && a.ActualEndDate != null && a.ActualEndDate >= from,
            OnTime => since == null
                ? a => a.Assignees.Any()
                    && a.Status == ActionStatus.Done && a.ActualEndDate != null && a.ActualEndDate >= from
                    && a.ActualEndDate.Value.Date <= a.DueDate.Date
                : a => a.Assignees.Any()
                    && a.Status == ActionStatus.Done && a.ActualEndDate != null && a.ActualEndDate >= from
                    && a.ActualEndDate >= since
                    && a.ActualEndDate.Value.Date <= a.DueDate.Date,
            Late => since == null
                ? a => a.Assignees.Any()
                    && a.Status == ActionStatus.Done && a.ActualEndDate != null && a.ActualEndDate >= from
                    && a.ActualEndDate.Value.Date > a.DueDate.Date
                : a => a.Assignees.Any()
                    && a.Status == ActionStatus.Done && a.ActualEndDate != null && a.ActualEndDate >= from
                    && a.ActualEndDate >= since
                    && a.ActualEndDate.Value.Date > a.DueDate.Date,
            NotJudged => since == null
                ? a => false
                : a => a.Assignees.Any()
                    && a.Status == ActionStatus.Done && a.ActualEndDate != null && a.ActualEndDate >= from
                    && a.ActualEndDate < since,
            NoActualEnd => a => a.Assignees.Any() && a.Status == ActionStatus.Done && a.ActualEndDate == null,
            _ => null,
        };
    }
}

// ═════════════════════════════════════════════════════════════════════════════
// WO-2026-12 F-2 — project status updates. A new class only: the rules above are
// unchanged. F-6's portfolio rules call these (one definition of "stale").
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// When a project's status reporting is overdue ("stale", WO-2026-12 Q6) and when the
/// project managers may be asked for an update (Q8). Days are whole UTC calendar days,
/// as the dashboards count them. The threshold is <c>Portfolio:StaleAfterDays</c>
/// (<c>PortfolioOptions</c>, default 14).
/// </summary>
public static class StatusUpdateRules
{
    /// <summary>A second request for the same project inside this window is refused (Q8).</summary>
    public static readonly TimeSpan RequestWindow = TimeSpan.FromHours(24);

    /// <summary>
    /// The projects whose status reporting is watched: Active and On Hold. Only they can be
    /// stale, and only for them can an update be requested.
    /// </summary>
    public static bool IsWatched(ProjectStatus status) =>
        status == ProjectStatus.Active || status == ProjectStatus.OnHold;

    /// <summary>Whole calendar days from <paramref name="moment"/>'s day to <paramref name="today"/>.</summary>
    public static int DaysSince(DateTime moment, DateTime today) => (today.Date - moment.Date).Days;

    /// <summary>
    /// The moment staleness counts from: the last submitted update; with none yet, the
    /// project's actual start (set when it became active), else its creation (owner, F-2 go-ahead).
    /// </summary>
    public static DateTime StaleReference(DateTime? lastSubmittedAt, DateTime? actualStart, DateTime createdAt) =>
        lastSubmittedAt ?? actualStart ?? createdAt;

    /// <summary>
    /// Stale: a watched project whose reference moment (<see cref="StaleReference"/>) lies more
    /// than <paramref name="staleAfterDays"/> days back — 14 days is not stale, 15 is.
    /// </summary>
    public static bool IsStale(
        ProjectStatus status, DateTime? lastSubmittedAt, DateTime? actualStart, DateTime createdAt,
        DateTime today, int staleAfterDays) =>
        IsWatched(status)
        && DaysSince(StaleReference(lastSubmittedAt, actualStart, createdAt), today) > staleAfterDays;

    /// <summary>A request made at <paramref name="requestedAt"/> still blocks a new one at <paramref name="now"/>.</summary>
    public static bool BlocksNewRequest(DateTime requestedAt, DateTime now) => now < requestedAt + RequestWindow;

    /// <summary>Requests made after this moment block a new one at <paramref name="now"/> (the database form of <see cref="BlocksNewRequest"/>).</summary>
    public static DateTime BlockingRequestsAfter(DateTime now) => now - RequestWindow;
}

/// <summary>
/// Project decisions (WO-2026-12 F-3). Only a pending decision is old or overdue. Each rule is
/// a function (the flags on a decision response) and a predicate (the counts of
/// <c>GET …/decisions/stats</c>) — change both together; <c>DecisionRulesTests</c> holds them
/// equal over a status × date matrix. F-6's portfolio rules use these, not a second definition.
/// </summary>
public static class DecisionRules
{
    /// <summary>Whole calendar days from the day it was raised to <paramref name="today"/> (the F-2 day count).</summary>
    public static int DaysPending(DateTime raisedAt, DateTime today) => StatusUpdateRules.DaysSince(raisedAt, today);

    /// <summary>
    /// Old (Q6): pending for more than <paramref name="oldAfterDays"/> whole days —
    /// 10 days is not old, 11 is (with the default of 10).
    /// </summary>
    public static bool IsOld(ProjectDecisionStatus status, DateTime raisedAt, DateTime today, int oldAfterDays) =>
        status == ProjectDecisionStatus.Pending && DaysPending(raisedAt, today) > oldAfterDays;

    /// <summary>The database form of <see cref="IsOld"/>: raised before the start of the day <paramref name="oldAfterDays"/> days before today.</summary>
    public static Expression<Func<ProjectDecision, bool>> OldPredicate(DateTime today, int oldAfterDays)
    {
        var raisedBefore = today.Date.AddDays(-oldAfterDays);
        return d => d.Status == ProjectDecisionStatus.Pending && d.RaisedAt < raisedBefore;
    }

    /// <summary>Overdue: pending, with a needed-by date, and that day is before <paramref name="today"/>. Without a date never overdue.</summary>
    public static bool IsOverdue(ProjectDecisionStatus status, DateTime? neededBy, DateTime today) =>
        status == ProjectDecisionStatus.Pending && neededBy is { } due && due.Date < today.Date;

    /// <summary>The database form of <see cref="IsOverdue"/>.</summary>
    public static Expression<Func<ProjectDecision, bool>> OverduePredicate(DateTime today)
    {
        var day = today.Date;
        return d => d.Status == ProjectDecisionStatus.Pending && d.NeededByDate != null && d.NeededByDate < day;
    }
}

/// <summary>
/// Cross-project dependencies (WO-2026-12 F-4). A dependency is display only: these rules measure,
/// they never move a date. F-6's portfolio rules and W-5's watch-list use these, not a second definition.
/// </summary>
public static class DependencyRules
{
    /// <summary>The predecessor's planned date: its milestone's planned due day, else the project's planned end.</summary>
    public static DateOnly PredecessorDate(DateTime projectPlannedEnd, DateTime? milestonePlannedDue) =>
        DateOnly.FromDateTime(milestonePlannedDue ?? projectPlannedEnd);

    /// <summary>The successor's planned date: its milestone's planned start day, else the project's planned start.</summary>
    public static DateOnly SuccessorDate(DateTime projectPlannedStart, DateTime? milestonePlannedStart) =>
        DateOnly.FromDateTime(milestonePlannedStart ?? projectPlannedStart);

    /// <summary>
    /// Slack in working days (the successor's workspace calendar) between the predecessor finishing on
    /// <paramref name="predecessorDate"/> and the successor starting on <paramref name="successorDate"/>
    /// (finish-to-start, both days inclusive):
    /// <list type="bullet">
    /// <item>successor later — the working days strictly between the two days (Mon → Tue = 0, Mon → Thu = 2;
    /// Fri → Mon over a weekend = 0);</item>
    /// <item>successor on or before the predecessor's day — minus the working days from the successor's day
    /// through the predecessor's day (Mon → Mon = −1), at least −1 (Sat → Sat = −1). Negative = a conflict,
    /// so a conflict is exactly "the successor starts on or before the day the predecessor finishes".</item>
    /// </list>
    /// </summary>
    public static int SlackWorkingDays(Func<DateOnly, bool> isWorkingDay, DateOnly predecessorDate, DateOnly successorDate)
    {
        ArgumentNullException.ThrowIfNull(isWorkingDay);
        return successorDate > predecessorDate
            ? CountWorkingDays(isWorkingDay, predecessorDate.AddDays(1), successorDate.AddDays(-1))
            : -Math.Max(1, CountWorkingDays(isWorkingDay, successorDate, predecessorDate));
    }

    /// <summary>Negative slack: the successor is planned to start before the predecessor finishes.</summary>
    public static bool IsConflict(int slackWorkingDays) => slackWorkingDays < 0;

    private static int CountWorkingDays(Func<DateOnly, bool> isWorkingDay, DateOnly first, DateOnly last)
    {
        var count = 0;
        for (var day = first; day <= last; day = day.AddDays(1))
        {
            if (isWorkingDay(day)) count++;
            if (day == DateOnly.MaxValue) break;
        }
        return count;
    }
}

// ═════════════════════════════════════════════════════════════════════════════
// WO-2026-12 F-5 — office actions (AM-1, AM-2). A new class only: the rules above are
// unchanged. F-6's portfolio scope calls ProjectInScope / ProjectPredicate (one
// definition of the office scope).
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// The office scope of an office workspace (AM-1) and which action items are its office actions
/// (AM-2). The sets come from <see cref="OfficeScope"/> (resolved once per request by
/// <c>IOfficeScopeService</c>); these rules only test against them.
/// <list type="bullet">
/// <item><b>Scope:</b> the office workspace and its sub-workspaces (workspaces whose org unit lies in the
/// subtree of the office workspace's org unit — the root itself included), and every project whose
/// owner org unit lies in that subtree. A workspace without an org unit: itself only.</item>
/// <item><b>Office action:</b> created by someone who holds the VP role now and is an admin or member of
/// the office workspace, and either a project item of a project in the scope or a standalone item of
/// a workspace in the scope. Items made for a VP by office staff do not count (AM-6).</item>
/// </list>
/// Nothing here grants access: the list's own visibility rules always apply on top.
/// A project item lies in its project's workspace, so "the project's workspace is in the scope"
/// is tested on the item's own workspace.
/// </summary>
public static class OfficeActionRules
{
    public static bool ProjectInScope(Guid workspaceId, Guid? ownerOrgUnitId, OfficeScope scope) =>
        scope.WorkspaceIds.Contains(workspaceId)
        || (ownerOrgUnitId is { } owner && scope.OrgUnitIds.Contains(owner));

    public static bool IsOfficeAction(
        string? createdByUserId, Guid workspaceId, Guid? projectId, Guid? projectOwnerOrgUnitId, OfficeScope scope) =>
        createdByUserId is not null && scope.OfficeCreatorIds.Contains(createdByUserId)
        && (projectId is null
            ? scope.WorkspaceIds.Contains(workspaceId)
            : ProjectInScope(workspaceId, projectOwnerOrgUnitId, scope));

    public static Expression<Func<Project, bool>> ProjectPredicate(OfficeScope scope)
    {
        var workspaces = scope.WorkspaceIds.ToList();
        var orgUnits = scope.OrgUnitIds.ToList();
        return p => workspaces.Contains(p.WorkspaceId)
                    || (p.OwnerOrgUnitId != null && orgUnits.Contains(p.OwnerOrgUnitId.Value));
    }

    public static Expression<Func<ActionItem, bool>> Predicate(OfficeScope scope)
    {
        var creators = scope.OfficeCreatorIds.ToList();
        var workspaces = scope.WorkspaceIds.ToList();
        var orgUnits = scope.OrgUnitIds.ToList();
        return a => a.CreatedByUserId != null && creators.Contains(a.CreatedByUserId)
                    && (workspaces.Contains(a.WorkspaceId)
                        || (a.ProjectId != null && a.Project!.OwnerOrgUnitId != null
                            && orgUnits.Contains(a.Project.OwnerOrgUnitId.Value)));
    }
}

/// <summary>
/// The resolved office scope of one office workspace (WO-2026-12 F-5, AM-1 / AM-2) — see
/// <see cref="OfficeActionRules"/>.
/// </summary>
/// <param name="OfficeWorkspaceId">The office workspace.</param>
/// <param name="RootOrgUnitId">Its org unit (live), or null — then the scope is the workspace alone.</param>
/// <param name="OrgUnitIds">The root and its live descendants; empty without a root.</param>
/// <param name="WorkspaceIds">The office workspace and its sub-workspaces.</param>
/// <param name="OfficeCreatorIds">Holders of the VP role who are admins or members of the office workspace.</param>
public sealed record OfficeScope(
    Guid OfficeWorkspaceId,
    Guid? RootOrgUnitId,
    IReadOnlySet<Guid> OrgUnitIds,
    IReadOnlySet<Guid> WorkspaceIds,
    IReadOnlySet<string> OfficeCreatorIds);
