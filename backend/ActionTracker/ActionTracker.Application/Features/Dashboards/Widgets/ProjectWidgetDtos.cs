using ActionTracker.Application.Features.Dashboard;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

// WO-2026-12 W-3 — the data of the project drill-down widgets. One project of the office's portfolio: the dashboard
// context's project (F-8). Its figures are the F-6 row's; every "vs plan" compares Actions done with the planned %
// (AM-11) — Completion (TimeCompletion) is a third, separately labelled figure and never compared with plan.

/// <summary>
/// What every project widget carries besides the portfolio frame: which project it shows. <see cref="ProjectState"/> is
/// one of <see cref="ProjectWidgetRules.ProjectShown"/>, <see cref="ProjectWidgetRules.ChooseProject"/> (no project in the
/// context — the widget asks for one) and <see cref="ProjectWidgetRules.ProjectUnavailable"/> (asked, but not one of the
/// viewer's portfolio: no id, no name — a hidden project is answered like a made-up one); null while the portfolio
/// itself is not Ready. Figures come only with <see cref="ProjectWidgetRules.ProjectShown"/>.
/// </summary>
public abstract class ProjectWidgetData : PortfolioWidgetData
{
    public string? ProjectState { get; set; }
    public string? ProjectMessage { get; set; }
    public ProjectWidgetProject? Project { get; set; }
}

/// <summary>The project a widget shows: who it is, and the context it sits in.</summary>
public sealed class ProjectWidgetProject
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public int Status { get; init; }
    public string StatusLabel { get; init; } = string.Empty;

    /// <summary>Red / Amber / Green; null for a project without a RAG (only Active and On Hold have one).</summary>
    public string? Rag { get; init; }

    /// <summary>The department tab's key (a unit id, or <c>other</c>); null when the office has no org unit.</summary>
    public string? DepartmentKey { get; init; }
    public string? DepartmentName { get; init; }
}

// ── project.header ───────────────────────────────────────────────────────────

/// <summary>
/// AM-8: what the project page's header card does not show — RAG, objective, baseline end, the last status update and
/// how stale it is — and the buttons. Each button only where the server allows what it leads to: the project page for
/// anyone who sees the project; "Request status update" with <c>canRequestStatusUpdate</c>; "Assign action" with
/// <c>canManageItems</c> (the client adds the <c>ActionItems.Create</c> permission).
/// </summary>
public sealed class ProjectHeaderData : ProjectWidgetData
{
    /// <summary>The <c>buttons</c> setting, in the order chosen.</summary>
    public List<string> Buttons { get; init; } = new();

    public Guid? ObjectiveId { get; init; }
    public string? ObjectiveCode { get; init; }
    public string? ObjectiveName { get; init; }

    public DateTime PlannedEndDate { get; init; }
    public DateTime? BaselineEndDate { get; init; }
    public int? VarianceWorkingDays { get; init; }

    public DateTime? LastStatusUpdateAt { get; init; }
    public DateTime? LastReportDate { get; init; }
    public int? DaysSinceStatusUpdate { get; init; }
    public bool IsStale { get; init; }

    /// <summary>"Stale: N days" — days since the moment staleness counts from; null unless stale.</summary>
    public int? StaleDays { get; init; }

    public bool CanRequestStatusUpdate { get; init; }
    public bool CanManageItems { get; init; }
}

// ── project.stats ────────────────────────────────────────────────────────────

public sealed class ProjectStatsData : ProjectWidgetData
{
    /// <summary>The <c>tiles</c> setting, in the order chosen.</summary>
    public List<string> Tiles { get; init; } = new();

    /// <summary>Actions done (<c>ProjectRules.Progress</c>) vs the planned % (null without a baseline) — AM-11.</summary>
    public decimal ActionsDone { get; init; }
    public decimal? PlannedPercent { get; init; }
    public decimal? GapPoints { get; init; }

    /// <summary>Completion (WO-2026-15 PC-1): the planned window passed, in working days — never compared with plan.</summary>
    public decimal Completion { get; init; }

    public DateTime? LastStatusUpdateAt { get; init; }
    public int? DaysSinceStatusUpdate { get; init; }
    public bool IsStale { get; init; }
    public int? StaleDays { get; init; }

    /// <summary>Forecast finish (AM-8): the planned end and its variance; a Completed project's actual end and finish variance.</summary>
    public DateTime? ForecastDate { get; init; }
    public int? ForecastVarianceWorkingDays { get; init; }
    public bool ForecastIsActual { get; init; }
    public DateTime? BaselineEndDate { get; init; }

    public int MilestonesTotal { get; init; }
    public int MilestonesDone { get; init; }
    public int MilestonesLate { get; init; }
    public int MilestonesAtRisk { get; init; }

    public int ActionsOpen { get; init; }
    public int ActionsOverdue { get; init; }

    public int ActiveRisks { get; init; }
    public int ActiveIssues { get; init; }

    /// <summary>Active risks and issues rated High or Critical.</summary>
    public int HighRisks { get; init; }

    /// <summary>The milestones behind the milestone tile — the ones <see cref="MilestonesTotal"/> counts.</summary>
    public List<ProjectMilestoneRow> Milestones { get; init; } = new();
}

// ── project.milestones ───────────────────────────────────────────────────────

/// <summary>One milestone of the shown project, as the row set worked it out.</summary>
public sealed class ProjectMilestoneRow
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;

    /// <summary>The phase's name; null = "No phase".</summary>
    public string? PhaseLabel { get; init; }
    public bool IsGate { get; init; }
    public bool IsKeyMilestone { get; init; }
    public bool IsGeneral { get; init; }
    public int Status { get; init; }
    public string StatusLabel { get; init; } = string.Empty;
    public decimal Completion { get; init; }
    public DateTime PlannedDueDate { get; init; }
    public DateTime? BaselineDueDate { get; init; }
    public DateTime? ActualCompletionDate { get; init; }

    /// <summary>In a baselined project, a milestone without a baseline: "Added after approval", no variance.</summary>
    public bool AddedAfterApproval { get; init; }

    /// <summary><c>PortfolioRules.Forecast*</c>: Done / On track / At risk / Late / Overdue.</summary>
    public string? Forecast { get; init; }
    public string? ForecastLabel { get; init; }
    public int? VarianceWorkingDays { get; init; }
}

public sealed class ProjectMilestoneTableData : ProjectWidgetData
{
    public bool KeyOnly { get; init; }
    public bool ShowPhase { get; init; }
    public bool HasBaseline { get; init; }
    public List<ProjectMilestoneRow> Milestones { get; init; } = new();
}

// ── project.progress-history ─────────────────────────────────────────────────

/// <summary>One week of the history: recorded by the snapshot job (F-7), the live current week, or missing.</summary>
public sealed class ProjectHistoryWeek
{
    /// <summary>The Sunday ending the week.</summary>
    public DateOnly WeekEnding { get; init; }
    public bool Recorded { get; init; }

    /// <summary>The current week: today's figures, in place of a recorded row of the same week.</summary>
    public bool Live { get; init; }

    /// <summary>Actions done that week (AM-11), and the planned %; both null for a missing week.</summary>
    public decimal? ActionsDone { get; init; }
    public decimal? PlannedPercent { get; init; }

    /// <summary>That week's RAG; null for a missing week and a week without one.</summary>
    public string? Rag { get; init; }
}

public sealed class ProjectProgressHistoryData : ProjectWidgetData
{
    public int Weeks { get; init; }
    public DateOnly From { get; init; }
    public DateOnly To { get; init; }

    /// <summary>"History starts …" — set when the recorded weeks do not reach the window's first week (<see cref="ProjectWidgetRules.HistoryStartsNote"/>).</summary>
    public DateOnly? HistoryStartsOn { get; init; }
    public List<ProjectHistoryWeek> Points { get; init; } = new();
}

// ── project.decisions ────────────────────────────────────────────────────────

public sealed class ProjectDecisionRow
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public Guid ProjectId { get; init; }
    public string ProjectCode { get; init; } = string.Empty;
    public string ProjectName { get; init; } = string.Empty;
    public DateTime RaisedAt { get; init; }
    public int DaysPending { get; init; }
    public string? ImpactIfLate { get; init; }
    public DateTime? NeededByDate { get; init; }
    public bool IsOld { get; init; }
    public bool IsOverdue { get; init; }
    public string OwnerName { get; init; } = string.Empty;
    public bool IsMine { get; init; }

    /// <summary>The caller may decide it (<c>DecisionRights.CanDecide</c>): the owner, a sponsor, the Admin role.</summary>
    public bool CanDecide { get; init; }
}

/// <summary>
/// The pending decisions of the shown project — or, without a project in the context, of every project of the office with
/// a RAG (the projects <c>portfolio.stats</c>' "Decisions pending" counts), with a project column.
/// </summary>
public sealed class ProjectDecisionsData : ProjectWidgetData
{
    public bool OnlyMine { get; init; }

    /// <summary>True when no project is chosen: every project of the office, with a project column.</summary>
    public bool AcrossPortfolio { get; init; }
    public int DecisionOldAfterDays { get; init; }
    public int Total { get; init; }
    public int Old { get; init; }
    public int Overdue { get; init; }

    /// <summary>Every row (oldest first); the widget shows the first <c>topN</c>, "View all" lists them all.</summary>
    public List<ProjectDecisionRow> Decisions { get; init; } = new();
}

// ── project.risks-issues ─────────────────────────────────────────────────────

/// <summary>A row of <c>risks.top-open</c> — the same source and order — with its kind and mitigation.</summary>
public sealed class ProjectRiskRow : DashboardRiskRowDto
{
    /// <summary>"Risk" / "Issue" (F-1 <c>RiskKind</c>).</summary>
    public string Kind { get; set; } = string.Empty;
    public string? Mitigation { get; set; }
}

public sealed class ProjectRisksIssuesData : ProjectWidgetData
{
    /// <summary>The <c>kinds</c> setting.</summary>
    public List<string> Kinds { get; init; } = new();

    /// <summary>The listed rows (kinds chosen), and how many of each kind.</summary>
    public int Total { get; init; }
    public int Risks { get; init; }
    public int Issues { get; init; }
    public List<ProjectRiskRow> Rows { get; init; } = new();
}

// ── project.latest-status ────────────────────────────────────────────────────

/// <summary>The last submitted status update (F-2) — its texts are shown as text, never as markup — and the last request.</summary>
public sealed class ProjectLatestStatusData : ProjectWidgetData
{
    /// <summary>The <c>lines</c> setting: lines of each text before "Show more".</summary>
    public int Lines { get; init; }

    public Guid? UpdateId { get; init; }
    public DateTime? ReportDate { get; init; }
    public DateTime? SubmittedAt { get; init; }
    public string? AuthorName { get; init; }
    public string? Done { get; init; }
    public string? Next { get; init; }
    public string? Blockers { get; init; }
    public string? HeadlineIssue { get; init; }
    public string? AskOfSponsor { get; init; }

    /// <summary>Active or On Hold: the only projects whose reporting is watched.</summary>
    public bool IsWatched { get; init; }
    public int? DaysSinceStatusUpdate { get; init; }
    public bool IsStale { get; init; }
    public int? StaleDays { get; init; }

    public DateTime? LastRequestAt { get; init; }
    public string? LastRequestedByName { get; init; }
}
