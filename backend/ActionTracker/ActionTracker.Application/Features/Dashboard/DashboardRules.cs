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
    /// WO-2026-15 PC-1 (Q15, Q16): a project's <b>Completion</b> — the share of its planned window
    /// (planned start … planned end, inclusive) that has passed by the start of <paramref name="asOf"/>, in
    /// working days of its own workspace's calendar (<paramref name="isWorkingDay"/>), one decimal. The
    /// arithmetic is <see cref="PortfolioRules.WindowPercent"/>: working days up to and including the day
    /// before <paramref name="asOf"/>; 0 on or before the start; 100 after the end; a window without a
    /// working day is 0 until it has passed. Completed = 100; Draft and Pending Approval = 0; Active, On
    /// Hold and Cancelled = the formula (not frozen when the project stopped).
    /// <para>It measures <b>time passed, not work done</b>: a late project reads 100 while work remains, so it is
    /// always shown beside <see cref="Progress"/> ("Actions done"), which is unchanged. RAG, variance and
    /// planned % do not read it.</para>
    /// </summary>
    public static decimal TimeCompletion(
        ProjectStatus status, Func<DateOnly, bool> isWorkingDay, DateTime asOf, DateTime plannedStart, DateTime plannedEnd)
    {
        ArgumentNullException.ThrowIfNull(isWorkingDay);
        return status switch
        {
            ProjectStatus.Completed => 100m,
            ProjectStatus.Draft or ProjectStatus.PendingApproval => 0m,
            _ => Math.Round(PortfolioRules.WindowPercent(isWorkingDay, DateOnly.FromDateTime(asOf),
                DateOnly.FromDateTime(plannedStart), DateOnly.FromDateTime(plannedEnd)), 1),
        };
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
/// <item><b>Office action:</b> created by an office creator — someone who holds the VP role now, or is on
/// the office workspace's office staff list (F-6, owner decision of 2026-12-08, replacing AM-6's
/// "items created by office staff do not count"), and is an admin or member of the office workspace —
/// and either a project item of a project in the scope or a standalone item of a workspace in the
/// scope.</item>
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
/// <param name="OfficeCreatorIds">Holders of the VP role and listed office staff, each only while an admin or member of the office workspace.</param>
public sealed record OfficeScope(
    Guid OfficeWorkspaceId,
    Guid? RootOrgUnitId,
    IReadOnlySet<Guid> OrgUnitIds,
    IReadOnlySet<Guid> WorkspaceIds,
    IReadOnlySet<string> OfficeCreatorIds);

// ═════════════════════════════════════════════════════════════════════════════
// WO-2026-12 F-6 — portfolio rules (Q3, Q4, Q5, AM-1, AM-3, AM-8). New types only: ProjectRules,
// ActionItemRules, BaselineRules, RiskRules and StaffPerformanceRules are unchanged. Stale, old
// decision and dependency slack stay in StatusUpdateRules, DecisionRules and DependencyRules — the
// portfolio source calls those, there is no second definition.
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// The RAG thresholds that apply to one project (AM-3): its own workspace's pair when set, else the
/// system's (<c>Portfolio:AmberFromWorkingDays</c> / <c>RedAboveWorkingDays</c>). Amber from
/// <see cref="AmberFromWorkingDays"/> working days behind the baseline; red above
/// <see cref="RedAboveWorkingDays"/>.
/// </summary>
public sealed record HealthThresholds(int AmberFromWorkingDays, int RedAboveWorkingDays)
{
    public const int DefaultAmberFromWorkingDays = 1;
    public const int DefaultRedAboveWorkingDays  = 10;
    public const int MinWorkingDays = 0;
    public const int MaxWorkingDays = 365;

    public static readonly HealthThresholds Default = new(DefaultAmberFromWorkingDays, DefaultRedAboveWorkingDays);
}

/// <summary>
/// A span of days, both inclusive — "in the period" of the portfolio figures (milestones due and
/// on time in the period). Until F-8 adds the period filter the source uses <see cref="QuarterOf"/>.
/// </summary>
public sealed record PortfolioPeriod(DateOnly From, DateOnly To)
{
    /// <summary>The calendar quarter that holds <paramref name="today"/>.</summary>
    public static PortfolioPeriod QuarterOf(DateTime today)
    {
        var firstMonth = (today.Month - 1) / 3 * 3 + 1;
        var from = new DateOnly(today.Year, firstMonth, 1);
        return new PortfolioPeriod(from, from.AddMonths(3).AddDays(-1));
    }

    public bool Contains(DateTime day) => DateOnly.FromDateTime(day) is var d && d >= From && d <= To;

    public string Key => $"{From:yyyy-MM-dd}..{To:yyyy-MM-dd}";
}

/// <summary>
/// The portfolio figures of the executive dashboards (WO-2026-12 F-6). Pure functions; the source
/// (<c>PortfolioSource</c>) feeds them rows already in memory. Working days come from the project's
/// own workspace calendar (<c>ResolvedWorkCalendar.IsWorkingDay</c>), passed in as a function.
/// <list type="bullet">
/// <item><b>Variance</b> (Q3): baseline end → current planned end (the forecast), in working days.</item>
/// <item><b>Planned %</b> (Q5): how much of the baseline plan should be done by a day.</item>
/// <item><b>RAG</b> (Q4, AM-3): Active and On Hold projects only; health Delayed or more than the red
/// threshold behind = Red; health At risk or at least the amber threshold behind = Amber; else Green.
/// No baseline = health alone. No manual override.</item>
/// <item><b>Milestone forecast</b>: Done · Done late · Overdue · Late +N · At risk +N · Not started ·
/// On track · Added after approval.</item>
/// </list>
/// </summary>
public static class PortfolioRules
{
    public const string RagRed   = "Red";
    public const string RagAmber = "Amber";
    public const string RagGreen = "Green";

    /// <summary>Most to least severe.</summary>
    public static readonly string[] RagOrder = { RagRed, RagAmber, RagGreen };

    public const string ForecastDone               = "Done";
    public const string ForecastDoneLate           = "DoneLate";
    public const string ForecastOverdue            = "Overdue";
    public const string ForecastLate               = "Late";
    public const string ForecastAtRisk             = "AtRisk";
    public const string ForecastNotStarted         = "NotStarted";
    public const string ForecastOnTrack            = "OnTrack";
    public const string ForecastAddedAfterApproval = "AddedAfterApproval";

    public const string TrendNone   = "None";
    public const string TrendUp     = "Up";
    public const string TrendDown   = "Down";
    public const string TrendSteady = "Steady";

    /// <summary>A milestone due within this many days (and not late) is "due soon" — the Projects dashboard's window.</summary>
    public const int DueSoonDays = 30;

    // ── Thresholds (AM-3) ────────────────────────────────────────────────────

    /// <summary>
    /// Why a threshold pair cannot be saved, or null when it can: both values or neither, each
    /// 0–365 working days, amber below red. Neither = "use the system defaults".
    /// </summary>
    public static string? ThresholdProblem(int? amberFromWorkingDays, int? redAboveWorkingDays)
    {
        if (amberFromWorkingDays is null && redAboveWorkingDays is null) return null;
        if (amberFromWorkingDays is not { } amber || redAboveWorkingDays is not { } red)
            return "Set both thresholds, or neither to use the system defaults.";
        if (amber is < HealthThresholds.MinWorkingDays or > HealthThresholds.MaxWorkingDays
            || red is < HealthThresholds.MinWorkingDays or > HealthThresholds.MaxWorkingDays)
            return $"Each threshold must be between {HealthThresholds.MinWorkingDays} and {HealthThresholds.MaxWorkingDays} working days.";
        if (amber >= red)
            return "The amber threshold must be lower than the red threshold.";
        return null;
    }

    /// <summary>
    /// The thresholds of a project (AM-3): its workspace's pair when both are set and valid, else
    /// <paramref name="system"/>. Never the viewer's or the dashboard's, so a project has the same
    /// colour on every dashboard.
    /// </summary>
    public static HealthThresholds ThresholdsFor(int? workspaceAmber, int? workspaceRed, HealthThresholds system) =>
        workspaceAmber is { } amber && workspaceRed is { } red && ThresholdProblem(amber, red) is null
            ? new HealthThresholds(amber, red)
            : system;

    // ── Variance and planned % (Q3, Q5, AM-8) ────────────────────────────────

    /// <summary>
    /// Working days the planned end lies after the baseline end: the working days after the baseline
    /// end up to and including the planned end (positive), minus the working days after the planned
    /// end up to and including the baseline end when it is earlier (negative), 0 on the same day.
    /// Null without a baseline.
    /// </summary>
    public static int? VarianceWorkingDays(Func<DateOnly, bool> isWorkingDay, DateTime? baselineEnd, DateTime plannedEnd)
    {
        ArgumentNullException.ThrowIfNull(isWorkingDay);
        if (baselineEnd is not { } baseline) return null;
        var from = DateOnly.FromDateTime(baseline);
        var to   = DateOnly.FromDateTime(plannedEnd);
        if (to == from) return 0;
        return to > from
            ? CountWorkingDays(isWorkingDay, from.AddDays(1), to)
            : -CountWorkingDays(isWorkingDay, to.AddDays(1), from);
    }

    /// <summary>
    /// AM-8: a Completed project's actual end against its baseline end, as <see cref="VarianceWorkingDays"/>
    /// (0 or less = finished on time). Null for any other status, without a baseline or without an actual end.
    /// </summary>
    public static int? FinishVarianceWorkingDays(
        Func<DateOnly, bool> isWorkingDay, ProjectStatus status, DateTime? baselineEnd, DateTime? actualEnd) =>
        status == ProjectStatus.Completed && actualEnd is { } actual
            ? VarianceWorkingDays(isWorkingDay, baselineEnd, actual)
            : null;

    /// <summary>
    /// Planned % on <paramref name="asOf"/> (Q5): the mean over the project's baselined milestones (live,
    /// not Cancelled, the General milestone included) of <see cref="WindowPercent"/>; with no baselined
    /// milestone the same over the project's baseline window; null without a baseline. One decimal.
    /// </summary>
    public static decimal? PlannedPercent(
        Func<DateOnly, bool> isWorkingDay, DateTime asOf,
        IReadOnlyCollection<(DateTime? BaselineStart, DateTime BaselineDue)> baselinedMilestones,
        DateTime? projectBaselineStart, DateTime? projectBaselineEnd)
    {
        ArgumentNullException.ThrowIfNull(isWorkingDay);
        ArgumentNullException.ThrowIfNull(baselinedMilestones);
        var day = DateOnly.FromDateTime(asOf);
        if (baselinedMilestones.Count > 0)
            return Math.Round(baselinedMilestones
                .Select(m => WindowPercent(isWorkingDay, day, DateOnly.FromDateTime(m.BaselineStart ?? m.BaselineDue),
                    DateOnly.FromDateTime(m.BaselineDue)))
                .Average(), 1);
        if (projectBaselineEnd is { } end)
            return Math.Round(WindowPercent(isWorkingDay, day, DateOnly.FromDateTime(projectBaselineStart ?? end),
                DateOnly.FromDateTime(end)), 1);
        return null;
    }

    /// <summary>
    /// The share of a window <paramref name="start"/>..<paramref name="due"/> (inclusive) that has passed
    /// by the start of <paramref name="asOf"/>, in working days: 0 on or before the start, 100 after the due
    /// day, else the working days from the start up to the day before <paramref name="asOf"/> over the
    /// working days of the window. A window without working days is 0 until it has passed. A due day before
    /// the start counts as a one-day window on the due day.
    /// </summary>
    public static decimal WindowPercent(Func<DateOnly, bool> isWorkingDay, DateOnly asOf, DateOnly start, DateOnly due)
    {
        ArgumentNullException.ThrowIfNull(isWorkingDay);
        if (due < start) start = due;
        if (asOf > due) return 100m;
        if (asOf <= start) return 0m;
        var total = CountWorkingDays(isWorkingDay, start, due);
        if (total == 0) return 0m;
        return CountWorkingDays(isWorkingDay, start, asOf.AddDays(-1)) * 100m / total;
    }

    // ── RAG (Q4, AM-3) ───────────────────────────────────────────────────────

    /// <summary>Only Active and On Hold projects have a RAG.</summary>
    public static bool HasRag(ProjectStatus status) =>
        status == ProjectStatus.Active || status == ProjectStatus.OnHold;

    /// <summary>
    /// The health RAG is judged by: <see cref="ProjectRules.Health"/> as if the project were Active — for an
    /// Active project exactly its health, for an On Hold one what its dates and late work say (its own health
    /// reads "On hold"). Null without a RAG.
    /// </summary>
    public static string? RagHealth(
        ProjectStatus status, DateTime plannedEndDate, int actionsOverdue, int milestonesLate, DateTime today) =>
        HasRag(status)
            ? ProjectRules.Health(ProjectStatus.Active, plannedEndDate, actionsOverdue, milestonesLate, today)
            : null;

    /// <summary>
    /// Q4 / AM-3: Red when the health is Delayed or the variance is above the red threshold; Amber when the
    /// health is At risk or the variance is at least the amber threshold; else Green. Null variance (no
    /// baseline) = health alone. Null for a project without a RAG.
    /// </summary>
    public static string? Rag(ProjectStatus status, string? health, int? varianceWorkingDays, HealthThresholds thresholds)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        if (!HasRag(status)) return null;
        if (health == ProjectRules.HealthDelayed || varianceWorkingDays > thresholds.RedAboveWorkingDays) return RagRed;
        if (health == ProjectRules.HealthAtRisk || varianceWorkingDays >= thresholds.AmberFromWorkingDays) return RagAmber;
        return RagGreen;
    }

    // ── Milestones ───────────────────────────────────────────────────────────

    /// <summary>
    /// A milestone's forecast status; null for a Cancelled one.
    /// <list type="bullet">
    /// <item>Completed: <see cref="ForecastDoneLate"/> when completed after its baseline due day, else <see cref="ForecastDone"/>.</item>
    /// <item>Open, first match: <see cref="ForecastOverdue"/> (<see cref="ProjectRules.IsMilestoneLate"/> — flagged Delayed,
    /// or open past its planned due day: the milestones project health counts as late);
    /// <see cref="ForecastAddedAfterApproval"/> (no baseline of its own in a baselined project);
    /// <see cref="ForecastLate"/> (variance above the red threshold); <see cref="ForecastAtRisk"/> (at least the amber
    /// threshold); <see cref="ForecastNotStarted"/> (status Not Started); <see cref="ForecastOnTrack"/>.</item>
    /// </list>
    /// The thresholds are those of the milestone's project's workspace.
    /// </summary>
    public static string? MilestoneForecastStatus(
        MilestoneStatus status, DateTime plannedDueDate, DateTime? baselineDueDate, DateTime? actualCompletionDate,
        bool projectHasBaseline, int? varianceWorkingDays, HealthThresholds thresholds, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        switch (status)
        {
            case MilestoneStatus.Cancelled:
                return null;
            case MilestoneStatus.Completed:
                return baselineDueDate is { } baseline && actualCompletionDate is { } done && done.Date > baseline.Date
                    ? ForecastDoneLate
                    : ForecastDone;
        }
        if (ProjectRules.IsMilestoneLate(status, plannedDueDate, today)) return ForecastOverdue;
        if (projectHasBaseline && baselineDueDate is null) return ForecastAddedAfterApproval;
        if (varianceWorkingDays > thresholds.RedAboveWorkingDays) return ForecastLate;
        if (varianceWorkingDays >= thresholds.AmberFromWorkingDays) return ForecastAtRisk;
        if (status == MilestoneStatus.NotStarted) return ForecastNotStarted;
        return ForecastOnTrack;
    }

    /// <summary>The words shown for a forecast status: "Late +3", "At risk +1", "Done late" …</summary>
    public static string ForecastLabel(string forecast, int? varianceWorkingDays) => forecast switch
    {
        ForecastDone               => "Done",
        ForecastDoneLate           => "Done late",
        ForecastOverdue            => "Overdue",
        ForecastLate               => $"Late +{varianceWorkingDays ?? 0}",
        ForecastAtRisk             => $"At risk +{varianceWorkingDays ?? 0}",
        ForecastNotStarted         => "Not started",
        ForecastOnTrack            => "On track",
        ForecastAddedAfterApproval => "Added after approval",
        _                          => forecast,
    };

    /// <summary>The milestone counts as late: forecast <see cref="ForecastOverdue"/> or <see cref="ForecastLate"/>.</summary>
    public static bool IsLateForecast(string? forecast) => forecast is ForecastOverdue or ForecastLate;

    /// <summary>
    /// Due soon: open (<see cref="BaselineRules.IsOpenMilestone"/>), not late, and due before
    /// <paramref name="today"/> + <see cref="DueSoonDays"/> — the Projects dashboard's "due soon" milestones.
    /// </summary>
    public static bool IsDueSoon(MilestoneStatus status, DateTime plannedDueDate, DateTime today) =>
        BaselineRules.IsOpenMilestone(status)
        && !ProjectRules.IsMilestoneLate(status, plannedDueDate, today)
        && plannedDueDate.Date < today.Date.AddDays(DueSoonDays);

    /// <summary>Due in the period: not Cancelled, planned due day inside <paramref name="period"/>.</summary>
    public static bool IsDueIn(MilestoneStatus status, DateTime plannedDueDate, PortfolioPeriod period) =>
        status != MilestoneStatus.Cancelled && period.Contains(plannedDueDate);

    /// <summary>
    /// On time in the period: due in it (<see cref="IsDueIn"/>), Completed, and completed on or before its
    /// baseline due day — its planned due day when it has no baseline. Completed without a completion date
    /// is not judged (not on time).
    /// </summary>
    public static bool IsOnTimeIn(
        MilestoneStatus status, DateTime plannedDueDate, DateTime? baselineDueDate, DateTime? actualCompletionDate,
        PortfolioPeriod period) =>
        IsDueIn(status, plannedDueDate, period)
        && status == MilestoneStatus.Completed
        && actualCompletionDate is { } done
        && done.Date <= (baselineDueDate ?? plannedDueDate).Date;

    // ── Departments (AM-1) and trend ─────────────────────────────────────────

    /// <summary>
    /// AM-1: a project's department — the root's child org unit that holds its owner org unit when that lies
    /// in the office's subtree, else the one that holds its workspace's org unit. Null = "Other" (directly on
    /// the root, or outside every child). <paramref name="departmentOfUnit"/> maps every unit of the subtree
    /// to its department (null for the root itself).
    /// </summary>
    public static Guid? DepartmentOf(
        Guid? ownerOrgUnitId, Guid? workspaceOrgUnitId, IReadOnlyDictionary<Guid, Guid?> departmentOfUnit)
    {
        ArgumentNullException.ThrowIfNull(departmentOfUnit);
        var unit = ownerOrgUnitId is { } owner && departmentOfUnit.ContainsKey(owner) ? owner : workspaceOrgUnitId;
        return unit is { } u && departmentOfUnit.TryGetValue(u, out var department) ? department : null;
    }

    /// <summary>
    /// The direction of a figure since the previous weekly snapshot: <see cref="TrendNone"/> without one
    /// (always, until F-7 has two snapshots), else up, down or steady.
    /// </summary>
    public static string Trend(decimal? previous, decimal? current) =>
        previous is not { } before || current is not { } now ? TrendNone
        : now > before ? TrendUp
        : now < before ? TrendDown
        : TrendSteady;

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
// WO-2026-12 F-7 — weekly snapshots. A new class only: the rules above are unchanged.
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Which projects the weekly snapshot job records, which week a run writes, and the read side's
/// windows. Days are whole UTC days, as the portfolio figures count them (<c>PortfolioData.AsOf</c>);
/// weeks run Monday to Sunday, as the Actions dashboard's weekly trend.
/// </summary>
public static class SnapshotRules
{
    /// <summary>The history a widget shows when it asks for no number of weeks (W-3's default).</summary>
    public const int DefaultHistoryWeeks = 8;

    /// <summary>The most weeks one history read returns.</summary>
    public const int MaxHistoryWeeks = 52;

    /// <summary>
    /// The week a run on <paramref name="day"/> writes: the last day (Sunday) of the Monday-based week
    /// holding the day's date. Every run of one week writes the same row; the latest run's figures stay.
    /// </summary>
    public static DateOnly WeekEnding(DateTime day)
    {
        var date = DateOnly.FromDateTime(day);
        var daysSinceMonday = ((int)date.DayOfWeek + 6) % 7;
        return date.AddDays(6 - daysSinceMonday);
    }

    /// <summary>
    /// "Previous week" for a trend on <paramref name="day"/>: exactly the week before the day's week.
    /// A week the job did not record gives no trend — never an older one.
    /// </summary>
    public static DateOnly PreviousWeekEnding(DateTime day) => WeekEnding(day).AddDays(-7);

    /// <summary>Recorded: Active and On Hold — the projects that have a RAG (<see cref="PortfolioRules.HasRag"/>).</summary>
    public static bool IsRecorded(ProjectStatus status) => PortfolioRules.HasRag(status);

    /// <summary>The same rule as a database predicate (the query filters add "live").</summary>
    public static Expression<Func<Project, bool>> RecordedPredicate() =>
        p => p.Status == ProjectStatus.Active || p.Status == ProjectStatus.OnHold;

    /// <summary>"High" in <c>ActiveHighRisks</c>: rated High or Critical (risks and issues alike).</summary>
    public static bool IsHighOrAbove(RiskRating rating) => rating == RiskRating.Critical || rating == RiskRating.High;

    /// <summary>The number of weeks a history read covers: the default when none is asked, 1 to <see cref="MaxHistoryWeeks"/>.</summary>
    public static int HistoryWeeks(int? weeks) => Math.Clamp(weeks ?? DefaultHistoryWeeks, 1, MaxHistoryWeeks);

    /// <summary>The first week ending of a history of <paramref name="weeks"/> weeks that ends with the week of <paramref name="day"/>.</summary>
    public static DateOnly HistoryFrom(DateTime day, int? weeks) => WeekEnding(day).AddDays(-7 * (HistoryWeeks(weeks) - 1));
}

// ═════════════════════════════════════════════════════════════════════════════
// WO-2026-12 F-8 — dashboard context: the values of the filter bar and the parameters, and what they
// narrow. New types only: every rule above is unchanged. The values reach the portfolio widgets only
// (IPortfolioWidgetProvider); the other widgets ignore them.
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>A context value the request got wrong (400): a period, department, type or RAG that is not one. The message says which.</summary>
public sealed class DashboardContextRequestException : ArgumentException, IUserFacingException
{
    public DashboardContextRequestException(string message) : base(message) { }
}

/// <summary>
/// A department of the filter bar (AM-1): a direct child org unit of the office's root (<see cref="UnitId"/>), or
/// "Other" (<see cref="UnitId"/> null) — the office's projects under none of the root's children.
/// </summary>
public sealed record DepartmentChoice(Guid? UnitId)
{
    public static readonly DepartmentChoice Other = new((Guid?)null);

    public bool IsOther => UnitId is null;

    /// <summary>The value in an address and in a request: the unit's id, or <see cref="DashboardContextRules.OtherDepartment"/>.</summary>
    public string Key => UnitId?.ToString() ?? DashboardContextRules.OtherDepartment;

    /// <summary>A project's or an office action's department (null = Other) is this one.</summary>
    public bool Matches(Guid? department) => department == UnitId;
}

/// <summary>What the context narrows the portfolio to; a null part narrows nothing. Every part only narrows.</summary>
public sealed record PortfolioFilter(DepartmentChoice? Department, Guid? ProjectId, ProjectType? ProjectType, string? Rag)
{
    public static readonly PortfolioFilter None = new(null, null, null, null);

    public bool IsEmpty => Department is null && ProjectId is null && ProjectType is null && Rag is null;

    /// <summary>Narrows to projects only (project, type or RAG): standalone items, which have none, drop out.</summary>
    public bool NarrowsToProjects => ProjectId is not null || ProjectType is not null || Rag is not null;

    public string Key => $"{Department?.Key}|{ProjectId}|{ProjectType}|{Rag}";
}

/// <summary>One department tab: a child unit of the root, or "Other" (<see cref="Id"/> null, named after the office workspace).</summary>
public sealed record DepartmentTab(Guid? Id, string Name)
{
    public bool IsOther => Id is null;
    public string Key => Id?.ToString() ?? DashboardContextRules.OtherDepartment;
}

/// <summary>
/// The dashboard context (WO-2026-12 F-8): parsing the request's values and the rules that narrow the portfolio.
/// <list type="bullet">
/// <item><b>Period</b> ("in the period" of the portfolio figures): this month, this quarter (the default — F-6's R7),
/// this year, or a range of days, both inclusive, at most <see cref="MaxPeriodYears"/> years — whole UTC days, as the
/// portfolio counts them.</item>
/// <item><b>Department tabs</b>: the root's children, then "Other" (the office's projects under none of them, named after
/// the office workspace), each only while it holds at least one project of the viewer's row set — a project the viewer
/// cannot see never makes a tab.</item>
/// <item><b>Available</b>: a department is available when it is a tab; a project when it is in the rows the department,
/// type and RAG leave. Anything else — unknown, hidden, filtered out — is answered alike: nothing counted, no name.</item>
/// <item><b>Narrowing</b>: a project row matches when its department, type, RAG and id match each value given (a project
/// without a RAG never matches a RAG); an office action follows its project, and a standalone one (no project) matches
/// only when the context names no project, type or RAG and its workspace's department matches.</item>
/// </list>
/// </summary>
public static class DashboardContextRules
{
    /// <summary>The department value that means "Other".</summary>
    public const string OtherDepartment = "other";

    public const string ThisMonth   = "thisMonth";
    public const string ThisQuarter = "thisQuarter";
    public const string ThisYear    = "thisYear";

    /// <summary>The named periods, in the order the filter bar offers them.</summary>
    public static readonly string[] NamedPeriods = { ThisMonth, ThisQuarter, ThisYear };

    /// <summary>A range of days may be at most this many years long.</summary>
    public const int MaxPeriodYears = 3;

    public const string ChooseDepartmentMessage = "Choose a department.";
    public const string ChooseProjectMessage    = "Choose a project.";

    private const string RangeSeparator = "..";
    private const string DayFormat = "yyyy-MM-dd";

    // ── Period ───────────────────────────────────────────────────────────────

    /// <summary>
    /// The period a request names on <paramref name="today"/> (UTC): none = this quarter. 400
    /// (<see cref="DashboardContextRequestException"/>) for anything that is not a named period or a range
    /// <c>yyyy-MM-dd..yyyy-MM-dd</c>, a range that ends before it starts, or one longer than <see cref="MaxPeriodYears"/> years.
    /// </summary>
    public static PortfolioPeriod Period(string? value, DateTime today)
    {
        var named = NamedPeriodOf(value);
        if (named is not null)
        {
            var day = DateOnly.FromDateTime(today);
            return named switch
            {
                ThisMonth => new PortfolioPeriod(new DateOnly(day.Year, day.Month, 1), new DateOnly(day.Year, day.Month, 1).AddMonths(1).AddDays(-1)),
                ThisYear  => new PortfolioPeriod(new DateOnly(day.Year, 1, 1), new DateOnly(day.Year, 12, 31)),
                _         => PortfolioPeriod.QuarterOf(today),
            };
        }

        var (from, to) = RangeOf(value!);
        if (to < from)
            throw new DashboardContextRequestException("A period cannot end before it starts.");
        if (to >= from.AddYears(MaxPeriodYears))
            throw new DashboardContextRequestException($"A period can be at most {MaxPeriodYears} years long.");
        return new PortfolioPeriod(from, to);
    }

    /// <summary>The value as the response and the address carry it: a named period as written here, a range as <c>yyyy-MM-dd..yyyy-MM-dd</c>.</summary>
    public static string PeriodValue(string? value)
    {
        var named = NamedPeriodOf(value);
        if (named is not null) return named;
        var (from, to) = RangeOf(value!);
        return $"{from.ToString(DayFormat, System.Globalization.CultureInfo.InvariantCulture)}{RangeSeparator}"
               + to.ToString(DayFormat, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>The named period (any case), <see cref="ThisQuarter"/> for none; null for anything else.</summary>
    private static string? NamedPeriodOf(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return ThisQuarter;
        return NamedPeriods.FirstOrDefault(p => string.Equals(p, value.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    private static (DateOnly From, DateOnly To) RangeOf(string value)
    {
        var parts = value.Trim().Split(RangeSeparator);
        if (parts.Length == 2
            && DateOnly.TryParseExact(parts[0], DayFormat, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var from)
            && DateOnly.TryParseExact(parts[1], DayFormat, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var to))
            return (from, to);
        throw new DashboardContextRequestException(
            $"\"{value}\" is not a period. Use {string.Join(", ", NamedPeriods)} or a range of days yyyy-MM-dd..yyyy-MM-dd.");
    }

    // ── Department, type, RAG ────────────────────────────────────────────────

    /// <summary>
    /// The department a request names: none (null), <see cref="OtherDepartment"/> (any case) or a unit id. Whether it is
    /// available is decided against the tabs (<see cref="IsAvailable"/>); 400 only for a value that is neither.
    /// </summary>
    public static DepartmentChoice? Department(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        if (string.Equals(trimmed, OtherDepartment, StringComparison.OrdinalIgnoreCase)) return DepartmentChoice.Other;
        if (Guid.TryParse(trimmed, out var id)) return new DepartmentChoice(id);
        throw new DashboardContextRequestException($"\"{value}\" is not a department. Use a department's id or \"{OtherDepartment}\".");
    }

    /// <summary>The project type a request names (its name, any case); null for none; 400 for anything else.</summary>
    public static ProjectType? ProjectTypeOf(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var name = Enum.GetNames<ProjectType>().FirstOrDefault(n => string.Equals(n, value.Trim(), StringComparison.OrdinalIgnoreCase));
        return name is not null
            ? Enum.Parse<ProjectType>(name)
            : throw new DashboardContextRequestException(
                $"\"{value}\" is not a project type. Use {string.Join(" or ", Enum.GetNames<ProjectType>())}.");
    }

    /// <summary>The RAG a request names (any case), as <see cref="PortfolioRules"/> writes it; null for none; 400 for anything else.</summary>
    public static string? RagOf(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return PortfolioRules.RagOrder.FirstOrDefault(r => string.Equals(r, value.Trim(), StringComparison.OrdinalIgnoreCase))
               ?? throw new DashboardContextRequestException(
                   $"\"{value}\" is not a RAG. Use {string.Join(", ", PortfolioRules.RagOrder)}.");
    }

    // ── Tabs and availability ────────────────────────────────────────────────

    /// <summary>
    /// The department tabs: <paramref name="children"/> (the root's child units, in their order), then "Other" named
    /// <paramref name="otherName"/> — each only when at least one of <paramref name="projectDepartments"/> (the department
    /// of every project in the viewer's row set; null = Other) is it.
    /// </summary>
    public static List<DepartmentTab> Tabs(
        IEnumerable<(Guid Id, string Name)> children, string otherName, IEnumerable<Guid?> projectDepartments)
    {
        var held = projectDepartments.ToList();
        var tabs = children.Where(c => held.Contains(c.Id)).Select(c => new DepartmentTab(c.Id, c.Name)).ToList();
        if (held.Contains(null)) tabs.Add(new DepartmentTab(null, otherName));
        return tabs;
    }

    /// <summary>A department is available exactly when it is one of the tabs.</summary>
    public static bool IsAvailable(DepartmentChoice department, IEnumerable<DepartmentTab> tabs) =>
        tabs.Any(t => t.Id == department.UnitId);

    // ── Narrowing ────────────────────────────────────────────────────────────

    /// <summary>A project row matches the filter's department, type and RAG (the project id is checked by <see cref="Matches"/>).</summary>
    public static bool MatchesBeforeProject(Guid? department, ProjectType type, string? rag, PortfolioFilter filter) =>
        (filter.Department is null || filter.Department.Matches(department))
        && (filter.ProjectType is null || filter.ProjectType == type)
        && (filter.Rag is null || string.Equals(filter.Rag, rag, StringComparison.Ordinal));

    /// <summary>A project row matches every value of the filter.</summary>
    public static bool Matches(Guid projectId, Guid? department, ProjectType type, string? rag, PortfolioFilter filter) =>
        MatchesBeforeProject(department, type, rag, filter) && (filter.ProjectId is null || filter.ProjectId == projectId);

    /// <summary>
    /// An office action (or any item of the scope) under the filter: one of a project follows its project
    /// (<paramref name="keptProjects"/> = the rows that matched); a standalone one matches only when the filter names no
    /// project, type or RAG, and its workspace's department (<paramref name="department"/>) matches the department.
    /// </summary>
    public static bool ItemMatches(Guid? projectId, Guid? department, PortfolioFilter filter, IReadOnlySet<Guid> keptProjects) =>
        projectId is { } id
            ? keptProjects.Contains(id)
            : !filter.NarrowsToProjects && (filter.Department is null || filter.Department.Matches(department));

    /// <summary>
    /// <see cref="ItemMatches"/> as a list condition (a portfolio widget's drill-down): an item of one of
    /// <paramref name="keptProjects"/>, or a standalone item of one of <paramref name="standaloneWorkspaces"/> (the office
    /// scope's workspaces whose department the context keeps — none when it names a project, type or RAG).
    /// </summary>
    public static Expression<Func<ActionItem, bool>> ItemPredicate(
        IReadOnlyCollection<Guid> keptProjects, IReadOnlyCollection<Guid> standaloneWorkspaces) =>
        a => (a.ProjectId != null && keptProjects.Contains(a.ProjectId.Value))
             || (a.ProjectId == null && standaloneWorkspaces.Contains(a.WorkspaceId));

    // ── Required parameter ───────────────────────────────────────────────────

    /// <summary>
    /// The dashboard's required parameter when the request does not give one that is available — then nothing is computed
    /// and the picker is shown; null when none is required or it is given and available.
    /// </summary>
    public static DashboardParameter? MissingParameter(
        DashboardParameter requires, DepartmentChoice? department, bool? departmentAvailable, Guid? projectId, bool? projectAvailable) =>
        requires switch
        {
            DashboardParameter.Department when department is null || departmentAvailable != true => DashboardParameter.Department,
            DashboardParameter.Project when projectId is null || projectAvailable != true => DashboardParameter.Project,
            _ => null,
        };

    /// <summary>The note a widget carries while the parameter is missing.</summary>
    public static string ChooseMessage(DashboardParameter missing) =>
        missing == DashboardParameter.Project ? ChooseProjectMessage : ChooseDepartmentMessage;
}

// ═════════════════════════════════════════════════════════════════════════════
// WO-2026-12 W-1 — the portfolio overview widgets (Appendix A, AM-1 / AM-2 / AM-9 / AM-11). A new class only:
// every class above is unchanged. The figures read the F-6 row set (PortfolioRules) and these definitions; every
// "% complete vs plan" compares Actions done (ProjectRules.Progress) with the planned % — never Completion.
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// The definitions of the W-1 widgets (<c>portfolio.stats</c>, <c>portfolio.department-health</c>,
/// <c>portfolio.attention</c>, <c>office.actions-by-department</c>, <c>portfolio.type-split</c>,
/// <c>portfolio.upcoming-gates</c>). Project figures count the projects with a RAG (Active and On Hold —
/// <see cref="PortfolioRules.HasRag"/>); office actions count all the viewer's office actions (AM-2 / AM-9).
/// Days are whole UTC days, as the portfolio counts them.
/// </summary>
public static class PortfolioWidgetRules
{
    // ── portfolio.stats tiles (the setting's values) ────────────────────────
    public const string TileActive           = "active";
    public const string TileHealth           = "health";
    public const string TileMilestonesOnTime = "milestonesOnTime";
    public const string TileBehind           = "behind";
    public const string TileDoneVsPlan       = "doneVsPlan";
    public const string TileMilestonesNext30 = "milestonesNext30";
    public const string TileOfficeActions    = "officeActions";
    public const string TileDecisions        = "decisions";
    public const string TileHighRisks        = "highRisks";

    // ── Milestones on time in the period (Appendix A, portfolio.stats) ───────

    /// <summary>
    /// Counted by "milestones on time": a live milestone (not Cancelled) whose <b>baseline</b> due day is in the period.
    /// A milestone without a baseline is not counted (added after approval, or an unbaselined project).
    /// </summary>
    public static bool IsBaselineDueIn(MilestoneStatus status, DateTime? baselineDueDate, PortfolioPeriod period) =>
        status != MilestoneStatus.Cancelled && baselineDueDate is { } due && period.Contains(due);

    /// <summary>
    /// On time (Appendix A): counted (<see cref="IsBaselineDueIn"/>) and either Completed on or before the baseline due day,
    /// or not yet due — open, not late (<see cref="ProjectRules.IsMilestoneLate"/>) — and planned on or before it.
    /// Completed without a completion day is not on time (not judged, as <see cref="PortfolioRules.IsOnTimeIn"/>).
    /// </summary>
    public static bool IsOnTimeAgainstBaseline(
        MilestoneStatus status, DateTime plannedDueDate, DateTime? baselineDueDate, DateTime? actualCompletionDate,
        PortfolioPeriod period, DateTime today)
    {
        if (!IsBaselineDueIn(status, baselineDueDate, period)) return false;
        var baseline = baselineDueDate!.Value.Date;
        if (status == MilestoneStatus.Completed)
            return actualCompletionDate is { } done && done.Date <= baseline;
        return BaselineRules.IsOpenMilestone(status)
               && !ProjectRules.IsMilestoneLate(status, plannedDueDate, today)
               && baseline >= today.Date
               && plannedDueDate.Date <= baseline;
    }

    /// <summary>A share as a percentage with one decimal; null when there is nothing to share.</summary>
    public static decimal? Percent(int part, int whole) =>
        whole > 0 ? Math.Round((decimal)part / whole * 100m, 1) : null;

    // ── Actions done vs plan (AM-11) ─────────────────────────────────────────

    /// <summary>
    /// "Actions done vs plan" over a set of projects with a RAG (AM-11): <see cref="Compared"/> = those with a planned %
    /// (a baseline); <see cref="Done"/> and <see cref="Plan"/> = the means of their Actions done
    /// (<c>ProjectRules.Progress</c>) and planned %, one decimal; <see cref="GapPoints"/> = <see cref="Done"/> −
    /// <see cref="Plan"/> as shown (negative = behind). A project without a baseline is not compared (<see cref="WithoutBaseline"/>).
    /// </summary>
    public sealed record DoneVsPlanFigures(int Projects, int Compared, decimal? Done, decimal? Plan, decimal? GapPoints)
    {
        public int WithoutBaseline => Projects - Compared;
    }

    /// <summary>
    /// Compares Actions done with the planned % (AM-11) — never <c>TimeCompletion</c>: both sides would then measure time.
    /// </summary>
    public static DoneVsPlanFigures DoneVsPlan(IReadOnlyCollection<(decimal ActionsDone, decimal? PlannedPercent)> projects)
    {
        ArgumentNullException.ThrowIfNull(projects);
        var compared = projects.Where(p => p.PlannedPercent is not null).ToList();
        if (compared.Count == 0) return new DoneVsPlanFigures(projects.Count, 0, null, null, null);
        var done = Math.Round(compared.Average(p => p.ActionsDone), 1);
        var plan = Math.Round(compared.Average(p => p.PlannedPercent!.Value), 1);
        return new DoneVsPlanFigures(projects.Count, compared.Count, done, plan, done - plan);
    }

    // ── Behind schedule ──────────────────────────────────────────────────────

    /// <summary>Behind schedule: the planned end (the forecast finish) lies after the baseline end, in working days.</summary>
    public static bool IsBehindSchedule(int? varianceWorkingDays) => varianceWorkingDays is > 0;

    /// <summary>Working days behind over a set of projects: the sum of the positive variances (none = 0).</summary>
    public static int DaysBehind(IEnumerable<int?> varianceWorkingDays) =>
        varianceWorkingDays.Sum(v => v is > 0 ? v.Value : 0);

    /// <summary>Active risks and issues rated High or Critical — the snapshot's "active high risks" (<see cref="SnapshotRules.IsHighOrAbove"/>).</summary>
    public static int HighRisks(int activeCritical, int activeHigh) => activeCritical + activeHigh;

    // ── portfolio.attention ──────────────────────────────────────────────────

    public const string IssueFromUpdate = "update";
    public const string IssueFromRisk   = "risk";
    public const string IssueFromRule   = "rule";
    public const string AskFromDecision = "decision";
    public const string AskFromUpdate   = "update";

    /// <summary>Needs attention: Red, and Amber unless the widget leaves Amber out.</summary>
    public static bool NeedsAttention(string? rag, bool includeAmber) =>
        rag == PortfolioRules.RagRed || (includeAmber && rag == PortfolioRules.RagAmber);

    /// <summary>The order of the attention list: Red before Amber (0, 1), then the most working days behind first.</summary>
    public static (int Rag, int Behind) AttentionOrder(string? rag, int? varianceWorkingDays) =>
        (rag == PortfolioRules.RagRed ? 0 : 1, -(varianceWorkingDays ?? int.MinValue / 2));

    /// <summary>
    /// The rule that made a project Red or Amber, in words (Q4 / AM-3, the first that applies): past its planned end;
    /// above the red threshold; its overdue action items and late milestones (health At risk); at least the amber
    /// threshold. Null for a project without a RAG or a Green one.
    /// </summary>
    public static string? RuleWords(
        string? rag, string? ragHealth, int? varianceWorkingDays, HealthThresholds thresholds, int actionsOverdue,
        int milestonesOverdue)
    {
        ArgumentNullException.ThrowIfNull(thresholds);
        if (rag is not (PortfolioRules.RagRed or PortfolioRules.RagAmber)) return null;
        if (ragHealth == ProjectRules.HealthDelayed) return "Past its planned end";
        if (varianceWorkingDays > thresholds.RedAboveWorkingDays) return BehindWords(varianceWorkingDays.Value);
        if (ragHealth == ProjectRules.HealthAtRisk)
        {
            var parts = new List<string>();
            if (actionsOverdue > 0) parts.Add(Count(actionsOverdue, "overdue action item"));
            if (milestonesOverdue > 0) parts.Add(Count(milestonesOverdue, "overdue milestone"));
            if (parts.Count > 0) return string.Join(" and ", parts);
        }
        if (varianceWorkingDays >= thresholds.AmberFromWorkingDays) return BehindWords(varianceWorkingDays!.Value);
        return null;
    }

    /// <summary>
    /// The issue of an attention row (Appendix A): the headline of the last submitted status update; else the
    /// highest-scored active risk or issue; else the rule that fired in words (<see cref="RuleWords"/>).
    /// </summary>
    public static (string? Source, string? Text) Issue(string? headline, string? topRiskTitle, string? ruleWords) =>
        !string.IsNullOrWhiteSpace(headline) ? (IssueFromUpdate, headline)
        : !string.IsNullOrWhiteSpace(topRiskTitle) ? (IssueFromRisk, topRiskTitle)
        : ruleWords is not null ? (IssueFromRule, ruleWords)
        : (null, null);

    /// <summary>The ask of an attention row (Appendix A): the oldest pending decision; else the last update's ask.</summary>
    public static (string? Source, string? Text) Ask(string? oldestPendingDecisionTitle, string? askOfSponsor) =>
        !string.IsNullOrWhiteSpace(oldestPendingDecisionTitle) ? (AskFromDecision, oldestPendingDecisionTitle)
        : !string.IsNullOrWhiteSpace(askOfSponsor) ? (AskFromUpdate, askOfSponsor)
        : (null, null);

    // ── portfolio.upcoming-gates ─────────────────────────────────────────────

    public const int GatesDaysDefault = PortfolioRules.DueSoonDays;
    public const int GatesDaysMin     = 7;
    public const int GatesDaysMax     = 90;

    /// <summary>
    /// Listed by the upcoming-gates widget: a gate or key milestone (any milestone when <paramref name="allMilestones"/>;
    /// never the General one), still open, and either overdue (<see cref="ProjectRules.IsMilestoneLate"/> — listed until
    /// it is done) or planned within the window: before today + <paramref name="daysAhead"/> (the "due soon" convention
    /// of <see cref="PortfolioRules.IsDueSoon"/>, so 30 days lists what "milestones next 30 days" counts).
    /// </summary>
    public static bool IsUpcomingGate(
        MilestoneStatus status, DateTime plannedDueDate, bool isGate, bool isKeyMilestone, bool isGeneral,
        bool allMilestones, int daysAhead, DateTime today) =>
        !isGeneral
        && (allMilestones || isGate || isKeyMilestone)
        && BaselineRules.IsOpenMilestone(status)
        && (ProjectRules.IsMilestoneLate(status, plannedDueDate, today) || plannedDueDate.Date < today.Date.AddDays(daysAhead));

    // ── office.actions-by-department (F-5 rules, AM-2 / AM-9) ────────────────

    /// <summary>Due this week: open, not overdue and due within 7 days — the action dashboards' "next 7 days" window.</summary>
    public static bool IsDueThisWeek(ActionStatus status, DateTime dueDate, DateTime today) =>
        ActionItemRules.DueBucket(status, dueDate, today) == ActionItemRules.DueNext7;

    /// <summary>
    /// Closed on time in the period: the D-5 measure <c>onTime</c> (<see cref="StaffPerformanceRules.MeasurePredicate"/>) —
    /// Done with an actual end on or after <paramref name="from"/>, judged (on or after <paramref name="reliableFrom"/>), on or
    /// before its planned end, with at least one assignee — so the drill-down lists exactly these.
    /// </summary>
    public static bool IsClosedOnTime(
        ActionStatus status, DateTime dueDate, DateTime? actualEnd, bool hasAssignee, DateTime from, DateTime? reliableFrom) =>
        IsJudgedClosure(status, actualEnd, hasAssignee, from, reliableFrom) && StaffPerformanceRules.IsOnTime(actualEnd!.Value, dueDate);

    /// <summary>Closed late in the period: the D-5 measure <c>late</c> (see <see cref="IsClosedOnTime"/>).</summary>
    public static bool IsClosedLate(
        ActionStatus status, DateTime dueDate, DateTime? actualEnd, bool hasAssignee, DateTime from, DateTime? reliableFrom) =>
        IsJudgedClosure(status, actualEnd, hasAssignee, from, reliableFrom) && !StaffPerformanceRules.IsOnTime(actualEnd!.Value, dueDate);

    private static bool IsJudgedClosure(
        ActionStatus status, DateTime? actualEnd, bool hasAssignee, DateTime from, DateTime? reliableFrom) =>
        hasAssignee
        && StaffPerformanceRules.IsCompleted(status, actualEnd, from)
        && StaffPerformanceRules.IsReliable(actualEnd!.Value, reliableFrom);

    // ── Department trend (portfolio.department-health; F-7 snapshots) ───────

    public const string TrendWorse  = "Worse";
    public const string TrendBetter = "Better";
    public const string TrendSame   = "Same";

    /// <summary>
    /// A department's trend since the previous weekly snapshot (Appendix A), over the same projects on both sides:
    /// worse when its red projects or its working days behind (<see cref="DaysBehind"/>) grew; better when either fell
    /// and neither grew; else the same. <see cref="PortfolioRules.TrendNone"/> without a previous week.
    /// </summary>
    public static string DepartmentTrend(int? previousRed, int? previousDaysBehind, int currentRed, int currentDaysBehind)
    {
        if (previousRed is not { } red || previousDaysBehind is not { } behind) return PortfolioRules.TrendNone;
        if (currentRed > red || currentDaysBehind > behind) return TrendWorse;
        if (currentRed < red || currentDaysBehind < behind) return TrendBetter;
        return TrendSame;
    }

    public static string TrendLabel(string trend) => trend switch
    {
        TrendWorse  => "Worse",
        TrendBetter => "Better",
        TrendSame   => "Same",
        _           => "No trend yet",
    };

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    private static string BehindWords(int days) =>
        days == 1 ? "1 working day behind baseline" : $"{days} working days behind baseline";
}

// ═════════════════════════════════════════════════════════════════════════════
// WO-2026-12 W-2 — the department view widgets (Appendix A, slide 4; AM-1 / AM-2 / AM-9 / AM-11). A new class only:
// every class above is unchanged. The figures read the F-6 row set (PortfolioRules) like W-1's; "Actions done / plan"
// compares Actions done (ProjectRules.Progress) with the planned % — Completion is a column of its own, never compared.
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// The definitions of the W-2 widgets (<c>portfolio.project-table</c>, <c>portfolio.baseline-vs-forecast</c>,
/// <c>office.actions-list</c>): which projects the table lists and in what order, the months the baseline-vs-forecast
/// chart covers, and which office actions are the most urgent. Days are whole UTC days, as the portfolio counts them.
/// </summary>
public static class DepartmentViewRules
{
    // ── portfolio.project-table ──────────────────────────────────────────────

    /// <summary>RAG worst first (Red, Amber, Green, none), then the most working days behind — the attention order.</summary>
    public const string SortRag        = "rag";
    /// <summary>The most working days behind baseline first; a project without a baseline last.</summary>
    public const string SortVariance   = "variance";
    /// <summary>The soonest planned end (forecast finish) first.</summary>
    public const string SortPlannedEnd = "plannedEnd";
    /// <summary>The longest without a submitted status update first; never updated first of all.</summary>
    public const string SortLastUpdate = "lastUpdate";
    public const string SortCode       = "code";
    public const string SortName       = "name";

    /// <summary>
    /// Listed by the project table: the projects with a RAG (Active and On Hold — <see cref="PortfolioRules.HasRag"/>);
    /// Draft and Pending Approval too when <paramref name="includeNotStarted"/>; Completed and Cancelled never.
    /// </summary>
    public static bool IsListed(ProjectStatus status, bool includeNotStarted) =>
        PortfolioRules.HasRag(status)
        || (includeNotStarted && status is ProjectStatus.Draft or ProjectStatus.PendingApproval);

    /// <summary>Red 0, Amber 1, Green 2, no RAG 3.</summary>
    public static int RagRank(string? rag) => rag switch
    {
        PortfolioRules.RagRed   => 0,
        PortfolioRules.RagAmber => 1,
        PortfolioRules.RagGreen => 2,
        _                       => 3,
    };

    /// <summary>What a project table row is sorted by.</summary>
    public sealed record TableKey(
        Guid Id, string Code, string Name, string? Rag, int? VarianceWorkingDays, DateTime PlannedEndDate, DateTime? LastStatusUpdateAt);

    /// <summary>
    /// The rows in the order <paramref name="sortBy"/> names (an unknown value = <see cref="SortRag"/>), ties broken by code
    /// and id — the same order on every request. <see cref="SortVariance"/> is also the baseline-vs-forecast order.
    /// </summary>
    public static List<T> Sort<T>(IEnumerable<T> rows, Func<T, TableKey> key, string sortBy)
    {
        var keyed = rows.Select(r => (Row: r, Key: key(r)));
        var ordered = sortBy switch
        {
            SortVariance   => keyed.OrderBy(x => x.Key.VarianceWorkingDays is null ? 1 : 0)
                                   .ThenByDescending(x => x.Key.VarianceWorkingDays ?? 0),
            SortPlannedEnd => keyed.OrderBy(x => x.Key.PlannedEndDate.Date),
            SortLastUpdate => keyed.OrderBy(x => x.Key.LastStatusUpdateAt ?? DateTime.MinValue),
            SortCode       => keyed.OrderBy(x => x.Key.Code, StringComparer.Ordinal),
            SortName       => keyed.OrderBy(x => x.Key.Name, StringComparer.OrdinalIgnoreCase),
            _              => keyed.OrderBy(x => RagRank(x.Key.Rag))
                                   .ThenBy(x => x.Key.VarianceWorkingDays is null ? 1 : 0)
                                   .ThenByDescending(x => x.Key.VarianceWorkingDays ?? 0),
        };
        return ordered.ThenBy(x => x.Key.Code, StringComparer.Ordinal).ThenBy(x => x.Key.Id).Select(x => x.Row).ToList();
    }

    public const int PageSizeMin     = 5;
    public const int PageSizeMax     = 50;
    public const int PageSizeDefault = 10;

    // ── portfolio.baseline-vs-forecast ───────────────────────────────────────

    public const int MonthsBackMin      = 0;
    public const int MonthsBackMax      = 12;
    public const int MonthsBackDefault  = 1;
    public const int MonthsAheadMin     = 1;
    public const int MonthsAheadMax     = 24;
    public const int MonthsAheadDefault = 7;

    /// <summary>
    /// The months the chart covers: from the first day of the month <paramref name="monthsBack"/> months before today's
    /// to the last day of the month <paramref name="monthsAhead"/> months after it, both inclusive.
    /// </summary>
    public static PortfolioPeriod MonthRange(DateTime today, int monthsBack, int monthsAhead)
    {
        var first = new DateOnly(today.Year, today.Month, 1);
        return new PortfolioPeriod(first.AddMonths(-monthsBack), first.AddMonths(monthsAhead + 1).AddDays(-1));
    }

    /// <summary>Past the baseline: the forecast finish (the planned end) is a later day than the baseline end. No baseline: false.</summary>
    public static bool IsPastBaseline(DateTime plannedEndDate, DateTime? baselineEndDate) =>
        baselineEndDate is { } baseline && plannedEndDate.Date > baseline.Date;

    /// <summary>Whether a span of days lies (partly) inside the range; a span without a start is its end day.</summary>
    public static bool Overlaps(DateTime? start, DateTime end, PortfolioPeriod range)
    {
        var to = DateOnly.FromDateTime(end);
        var from = start is { } s && s.Date <= end.Date ? DateOnly.FromDateTime(s) : to;
        return from <= range.To && to >= range.From;
    }

    // ── office.actions-list ──────────────────────────────────────────────────

    /// <summary>
    /// The most urgent office actions first (Appendix A: "open items, most days overdue first"): open only
    /// (<see cref="ActionItemRules.IsOpen"/>); the most days overdue (<see cref="ActionItemRules.DaysOverdue"/>) first, then
    /// the earliest planned end, the oldest, the id.
    /// </summary>
    public static List<T> MostUrgentFirst<T>(
        IEnumerable<T> items, Func<T, (ActionStatus Status, DateTime DueDate, DateTime CreatedAt, Guid Id)> key, DateTime today) =>
        items.Select(i => (Item: i, Key: key(i)))
            .Where(x => ActionItemRules.IsOpen(x.Key.Status))
            .OrderByDescending(x => ActionItemRules.DaysOverdue(x.Key.Status, x.Key.DueDate, today))
            .ThenBy(x => x.Key.DueDate.Date).ThenBy(x => x.Key.CreatedAt).ThenBy(x => x.Key.Id)
            .Select(x => x.Item)
            .ToList();
}
