using System.Text.Json.Serialization;
using ActionTracker.Application.Features.Dashboard;

namespace ActionTracker.Application.Features.Dashboards.Portfolio;

/// <summary>What the portfolio source could work on (WO-2026-12 F-6, AM-1, R1).</summary>
public static class PortfolioStates
{
    /// <summary>An office workspace was found; the figures are in the row set.</summary>
    public const string Ready = "Ready";

    /// <summary>Several workspaces are offered and none is chosen: the dashboard shows the picker instead of figures.</summary>
    public const string ChooseWorkspace = "ChooseWorkspace";

    /// <summary>No workspace is offered and none is pinned.</summary>
    public const string NoWorkspace = "NoWorkspace";

    /// <summary>The pinned or chosen workspace does not exist or the viewer cannot see it — the same answer for both.</summary>
    public const string WorkspaceUnavailable = "WorkspaceUnavailable";

    public const string ChooseWorkspaceMessage      = "Choose a workspace to see its figures.";
    public const string NoWorkspaceMessage          = "There is no workspace to show figures for.";
    public const string WorkspaceUnavailableMessage = "This workspace is not available to you.";
    public const string NoOrgUnitMessage            = "This workspace has no org unit yet.";
}

/// <summary>
/// The portfolio source's result (WO-2026-12 F-6): the row set of one office workspace's portfolio scope (AM-1),
/// the department roll-up, the milestones and the office actions — everything already limited to what the viewer
/// may see. A project the viewer cannot see contributes to no number. Computed once per (scope, office, period).
/// </summary>
public sealed record PortfolioData
{
    /// <summary>One of <see cref="PortfolioStates"/>.</summary>
    public string State { get; init; } = PortfolioStates.Ready;

    /// <summary>
    /// The sentence a widget shows instead of (or above) its figures: the state's message, or
    /// <see cref="PortfolioStates.NoOrgUnitMessage"/> for a Ready office without an org unit (its own projects,
    /// ungrouped). Null when there is nothing to say.
    /// </summary>
    public string? Message { get; init; }

    public PortfolioOfficeDto? Office { get; init; }

    /// <summary>The day the figures describe (UTC date; whole days, as the dashboards count them).</summary>
    public DateTime AsOf { get; init; }

    /// <summary>"Data as of": when the figures were computed (Q9).</summary>
    public DateTime ComputedAt { get; init; }

    /// <summary>"In the period", both days inclusive (R7: the current calendar quarter until F-8).</summary>
    public DateOnly PeriodFrom { get; init; }
    public DateOnly PeriodTo { get; init; }

    /// <summary>The system thresholds (a project shows the pair of its own workspace).</summary>
    public int SystemAmberFromWorkingDays { get; init; }
    public int SystemRedAboveWorkingDays { get; init; }

    /// <summary>WO-2026-12 W-1: <c>Portfolio:DecisionOldAfterDays</c> — what "old" means in <see cref="PortfolioProjectRow.DecisionsOld"/>.</summary>
    public int DecisionOldAfterDays { get; init; }

    public List<PortfolioProjectRow> Projects { get; init; } = new();
    public List<PortfolioDepartmentRow> Departments { get; init; } = new();

    /// <summary>The live (not deleted) milestones of the projects, Cancelled ones included (without a forecast).</summary>
    public List<PortfolioMilestoneRow> Milestones { get; init; } = new();

    /// <summary>The office actions (AM-2) the viewer sees: items of the projects and standalone items of the office's workspaces.</summary>
    public List<PortfolioOfficeActionRow> OfficeActions { get; init; } = new();

    // ── WO-2026-12 F-8: the dashboard context ────────────────────────────────

    /// <summary>The context the rows were narrowed by (<see cref="PortfolioFilter.None"/> = none); the lists above are after it.</summary>
    [JsonIgnore]
    public PortfolioFilter Filter { get; init; } = PortfolioFilter.None;

    /// <summary>
    /// The department tabs (<see cref="DashboardContextRules.Tabs"/>): the root's children, then "Other", each only while it
    /// holds a project the viewer sees — worked out before the filter. None without an office or an org unit.
    /// </summary>
    public List<DepartmentTab> DepartmentTabs { get; init; } = new();

    /// <summary>Null when no department was asked for; else whether it is one of <see cref="DepartmentTabs"/>.</summary>
    public bool? DepartmentAvailable { get; init; }

    /// <summary>Null when no project was asked for; else whether it is one of <see cref="ProjectOptions"/>.</summary>
    public bool? ProjectAvailable { get; init; }

    /// <summary>The projects the department, type and RAG leave (the project picker's options), by code.</summary>
    public List<PortfolioProjectOption> ProjectOptions { get; init; } = new();

    /// <summary>
    /// The office-scope workspaces whose standalone items the context keeps — the list scope of a portfolio widget's
    /// drill-down. Server-side only: it may name a workspace the viewer cannot see (the list's own rules still apply).
    /// </summary>
    [JsonIgnore]
    public List<Guid> StandaloneWorkspaceIds { get; init; } = new();

    // WO-2026-12 W-7: a record only so the roadmap scenario can copy it with `with`. Equality, hashing and the text
    // stay those of a class (by reference), so nothing that compares, groups or keys by it changes.
    public bool Equals(PortfolioData? other) => ReferenceEquals(this, other);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    public override string ToString() => GetType().ToString();
}

/// <summary>One project of the project picker (F-8).</summary>
public sealed class PortfolioProjectOption
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public Guid? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public string? Rag { get; init; }
}

/// <summary>The office workspace the figures are for.</summary>
public sealed class PortfolioOfficeDto
{
    public Guid WorkspaceId { get; init; }
    public string Title { get; init; } = string.Empty;

    /// <summary>Pinned by the dashboard (no picker), else chosen or the only one offered.</summary>
    public bool IsPinned { get; init; }

    /// <summary>The root: the workspace's org unit when live, else null (then the scope is the workspace alone, ungrouped).</summary>
    public Guid? OrgUnitId { get; init; }
    public string? OrgUnitName { get; init; }
    public bool HasOrgUnit => OrgUnitId is not null;
}

/// <summary>One project of the portfolio scope, as every executive widget reads it.</summary>
public sealed record PortfolioProjectRow
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public Guid WorkspaceId { get; init; }
    public string WorkspaceTitle { get; init; } = string.Empty;

    /// <summary>Classification (global): <c>ProjectType</c> as a number, and its label.</summary>
    public int ProjectType { get; init; }
    public string TypeLabel { get; init; } = string.Empty;
    public Guid? InternalClassificationId { get; init; }
    public string? InternalClassificationName { get; init; }

    /// <summary>AM-1: the root's child org unit the project belongs to; null = "Other" (or no org unit at all).</summary>
    public Guid? DepartmentId { get; init; }
    public string? DepartmentName { get; init; }
    public Guid? OwnerOrgUnitId { get; init; }

    public string ProjectManagerUserId { get; init; } = string.Empty;
    public string ProjectManagerName { get; init; } = string.Empty;
    public int Status { get; init; }
    public string StatusLabel { get; init; } = string.Empty;
    public int Priority { get; init; }
    public string PriorityLabel { get; init; } = string.Empty;

    /// <summary>The Projects dashboard's health (<c>ProjectRules.Health</c>) and its label.</summary>
    public string Health { get; init; } = string.Empty;
    public string HealthLabel { get; init; } = string.Empty;

    /// <summary>The health RAG is judged by (On Hold as if Active — R2); null without a RAG.</summary>
    public string? RagHealth { get; init; }

    /// <summary>Red / Amber / Green — Active and On Hold only; null otherwise.</summary>
    public string? Rag { get; init; }

    /// <summary>The thresholds this project is coloured by (its workspace's, else the system's — AM-3).</summary>
    public int AmberFromWorkingDays { get; init; }
    public int RedAboveWorkingDays { get; init; }
    public bool UsesWorkspaceThresholds { get; init; }

    /// <summary>
    /// % complete (<c>ProjectRules.Progress</c>) and planned % (Q5; null without a baseline). Since WO-2026-15 PC-1
    /// and WO-2026-12 AM-11 <see cref="PercentComplete"/> is labelled "Actions done" and is the figure every
    /// "vs plan" comparison uses; the weekly snapshot records it.
    /// </summary>
    public decimal PercentComplete { get; init; }
    public decimal? PlannedPercent { get; init; }

    /// <summary>
    /// WO-2026-15 PC-1: Completion — the planned window passed in working days of the project's workspace calendar
    /// (<c>ProjectRules.TimeCompletion</c>). Never compared with <see cref="PlannedPercent"/> (AM-11: both would
    /// measure time); RAG, variance and planned % do not read it; the weekly snapshot does not record it.
    /// </summary>
    public decimal TimeCompletion { get; init; }

    public DateTime PlannedStartDate { get; init; }

    /// <summary>The forecast finish (Q3): the current planned end.</summary>
    public DateTime PlannedEndDate { get; init; }
    public bool HasBaseline { get; init; }
    public DateTime? BaselineStartDate { get; init; }
    public DateTime? BaselineEndDate { get; init; }

    /// <summary>Working days the planned end lies after the baseline end (negative = earlier); null without a baseline.</summary>
    public int? VarianceWorkingDays { get; init; }

    public DateTime? ActualStartDate { get; init; }

    /// <summary>AM-8: the actual end, and for a Completed project how it finished against the baseline end (≤ 0 = on time).</summary>
    public DateTime? ActualEndDate { get; init; }
    public int? FinishVarianceWorkingDays { get; init; }

    /// <summary>The next open milestone by planned due day (the General milestone left out); null when none.</summary>
    public PortfolioNextMilestone? NextMilestone { get; init; }

    /// <summary>Milestone counts over the live, not Cancelled milestones (the General one included).</summary>
    public int MilestonesTotal { get; init; }
    public int MilestonesDone { get; init; }
    /// <summary>Forecast Overdue or Late.</summary>
    public int MilestonesLate { get; init; }
    /// <summary>Forecast At risk.</summary>
    public int MilestonesAtRisk { get; init; }
    /// <summary>Open, not late, due within 30 days (the Projects dashboard's "due soon").</summary>
    public int MilestonesDueSoon { get; init; }
    public int MilestonesDueInPeriod { get; init; }
    public int MilestonesOnTimeInPeriod { get; init; }
    public int Gates { get; init; }
    public int KeyMilestones { get; init; }

    /// <summary>The project's action items (<c>ActionItemRules</c>).</summary>
    public int ActionsOpen { get; init; }
    public int ActionsOverdue { get; init; }

    /// <summary>The project's office actions (AM-2).</summary>
    public int OfficeActionsOpen { get; init; }
    public int OfficeActionsOverdue { get; init; }

    /// <summary>Active risks (every status but Closed) by kind and by rating.</summary>
    public int ActiveRisks { get; init; }
    public int ActiveIssues { get; init; }
    public int ActiveCritical { get; init; }
    public int ActiveHigh { get; init; }
    public int ActiveMedium { get; init; }
    public int ActiveLow { get; init; }

    /// <summary>Pending decisions (<c>DecisionRules</c>): count, old, overdue, days the oldest has waited.</summary>
    public int DecisionsPending { get; init; }
    public int DecisionsOld { get; init; }
    public int DecisionsOverdue { get; init; }
    public int? OldestPendingDecisionDays { get; init; }

    /// <summary>
    /// The last submitted status update (F-2) and the stale rule (<c>StatusUpdateRules</c>) — as on every project response:
    /// <see cref="DaysSinceStatusUpdate"/> counts from the last submitted update (null without one); stale counts from it,
    /// else the actual start, else the creation.
    /// </summary>
    public DateTime? LastStatusUpdateAt { get; init; }
    public DateTime? LastReportDate { get; init; }
    public string? HeadlineIssue { get; init; }
    public string? AskOfSponsor { get; init; }
    public int? DaysSinceStatusUpdate { get; init; }
    public bool IsStale { get; init; }

    /// <summary>"None" until F-7 has two weekly snapshots.</summary>
    public string Trend { get; init; } = string.Empty;

    /// <summary>WO-2026-12 W-1: the highest-scored active risk or issue (the order of <c>risks.top-open</c>); null when none.</summary>
    public PortfolioRiskRef? TopRisk { get; init; }

    /// <summary>WO-2026-12 W-1: the oldest pending decision (<c>DecisionRules</c>); null when none.</summary>
    public PortfolioDecisionRef? OldestPendingDecision { get; init; }

    // WO-2026-12 W-7: a record only so the roadmap scenario can copy it with `with`. Equality, hashing and the text
    // stay those of a class (by reference), so nothing that compares, groups or keys by it changes.
    public bool Equals(PortfolioProjectRow? other) => ReferenceEquals(this, other);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    public override string ToString() => GetType().ToString();
}

/// <summary>A project's highest-scored active risk or issue (WO-2026-12 W-1).</summary>
public sealed class PortfolioRiskRef
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Kind { get; init; } = string.Empty;
    public string RatingLabel { get; init; } = string.Empty;
    public int Score { get; init; }
}

/// <summary>A project's oldest pending decision (WO-2026-12 W-1).</summary>
public sealed class PortfolioDecisionRef
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public DateTime RaisedAt { get; init; }
}

/// <summary>A project's next open milestone.</summary>
public sealed class PortfolioNextMilestone
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public DateTime PlannedDueDate { get; init; }
    public string Forecast { get; init; } = string.Empty;
    public string ForecastLabel { get; init; } = string.Empty;
    public int? VarianceWorkingDays { get; init; }
    public bool IsGate { get; init; }
    public bool IsKeyMilestone { get; init; }
}

/// <summary>One milestone of a portfolio project.</summary>
public sealed record PortfolioMilestoneRow
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public Guid ProjectId { get; init; }
    public Guid? DepartmentId { get; init; }
    public int Status { get; init; }
    public string StatusLabel { get; init; } = string.Empty;
    public decimal Completion { get; init; }
    public DateTime PlannedStartDate { get; init; }
    public DateTime PlannedDueDate { get; init; }
    public DateTime? BaselineStartDate { get; init; }
    public DateTime? BaselineDueDate { get; init; }
    public DateTime? ActualCompletionDate { get; init; }
    public int? VarianceWorkingDays { get; init; }

    /// <summary>One of the <c>PortfolioRules.Forecast*</c> values; null for a Cancelled milestone.</summary>
    public string? Forecast { get; init; }
    public string? ForecastLabel { get; init; }
    public bool IsGate { get; init; }
    public bool IsKeyMilestone { get; init; }
    public bool IsGeneral { get; init; }

    // WO-2026-12 W-7: a record only so the roadmap scenario can copy it with `with`. Equality, hashing and the text
    // stay those of a class (by reference), so nothing that compares, groups or keys by it changes.
    public bool Equals(PortfolioMilestoneRow? other) => ReferenceEquals(this, other);
    public override int GetHashCode() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    public override string ToString() => GetType().ToString();
}

/// <summary>One office action (AM-2) the viewer sees.</summary>
public sealed class PortfolioOfficeActionRow
{
    public Guid Id { get; init; }
    public Guid? ProjectId { get; init; }
    public Guid WorkspaceId { get; init; }

    /// <summary>AM-2: its project's department, else the department of its workspace; null = "Other".</summary>
    public Guid? DepartmentId { get; init; }
    public string CreatedByUserId { get; init; } = string.Empty;
    public int Status { get; init; }
    public DateTime DueDate { get; init; }
    public DateTime CreatedAt { get; init; }
    public bool IsOpen { get; init; }
    public bool IsOverdue { get; init; }

    /// <summary>WO-2026-12 W-1: the actual end and whether it has an assignee — what the on-time closure rule reads.</summary>
    public DateTime? ActualEndDate { get; init; }
    public bool HasAssignee { get; init; }
}

/// <summary>
/// One department of the office (AM-1: a direct child org unit of the root), or "Other" (<see cref="Id"/> null,
/// named after the office workspace). Project figures count Active and On Hold projects; office actions count all.
/// </summary>
public sealed class PortfolioDepartmentRow
{
    public Guid? Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? HeadUserId { get; init; }
    public string? HeadName { get; init; }

    /// <summary>Every project of the department in the row set, whatever its status.</summary>
    public int ProjectCount { get; init; }

    /// <summary>Active and On Hold projects — the ones the figures below count.</summary>
    public int UnderWayCount { get; init; }
    public int StrategicCount { get; init; }
    public int OperationalCount { get; init; }
    public int RagRed { get; init; }
    public int RagAmber { get; init; }
    public int RagGreen { get; init; }
    public decimal? MeanPercentComplete { get; init; }
    public decimal? MeanPlannedPercent { get; init; }
    public int MilestonesDueSoon { get; init; }
    public int MilestonesOverdue { get; init; }
    public int OfficeActionsOpen { get; init; }
    public int OfficeActionsOverdue { get; init; }
    public string Trend { get; init; } = string.Empty;
}
