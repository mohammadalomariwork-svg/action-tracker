using ActionTracker.Application.Features.Dashboards.Portfolio;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

// WO-2026-12 W-1 — the data of the portfolio overview widgets. Every figure, colour band and flag is worked out on the
// server (PortfolioWidgetRules, PortfolioRules); the client formats and draws. "Actions done" is ProjectRules.Progress
// and every "vs plan" compares it with the planned % (AM-11) — Completion (TimeCompletion) is never compared with plan.

/// <summary>
/// What every portfolio widget carries besides its figures: the portfolio's state (<see cref="PortfolioStates"/>) and
/// its sentence, the office the figures are for, the day they describe and "the period". A state other than
/// <see cref="PortfolioStates.Ready"/> comes with no figures (the widget shows <see cref="Message"/> instead); a Ready
/// office without an org unit comes with its own projects ungrouped and the "no org unit" sentence.
/// </summary>
public abstract class PortfolioWidgetData
{
    public string State { get; set; } = PortfolioStates.Ready;
    public string? Message { get; set; }

    /// <summary>The office workspace (the drill-downs' <c>createdByOfficeOf</c>); null without one.</summary>
    public Guid? OfficeWorkspaceId { get; set; }
    public string? OfficeTitle { get; set; }

    /// <summary>True when the office has an org unit, so its projects are grouped by department (AM-1).</summary>
    public bool HasDepartments { get; set; }

    public DateTime AsOf { get; set; }
    public DateOnly PeriodFrom { get; set; }
    public DateOnly PeriodTo { get; set; }
}

/// <summary>A project as the W-1 widgets list it in a drill-down — the figures of its row, nothing else.</summary>
public sealed class PortfolioProjectRef
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;

    /// <summary>The department tab's key (a unit id, or <c>other</c>); null when the office has no org unit.</summary>
    public string? DepartmentKey { get; init; }
    public string? DepartmentName { get; init; }
    public int ProjectType { get; init; }
    public string TypeLabel { get; init; } = string.Empty;
    public string? ClassificationName { get; init; }
    public string StatusLabel { get; init; } = string.Empty;

    /// <summary>Red / Amber / Green.</summary>
    public string Rag { get; init; } = string.Empty;

    /// <summary>Actions done (<c>ProjectRules.Progress</c>) and the planned % (null without a baseline).</summary>
    public decimal ActionsDone { get; init; }
    public decimal? PlannedPercent { get; init; }
    public int? VarianceWorkingDays { get; init; }
    public bool IsBehindSchedule { get; init; }
    public DateTime PlannedEndDate { get; init; }
    public int DecisionsPending { get; init; }
    public int DecisionsOld { get; init; }
    public int HighRisks { get; init; }
}

/// <summary>A milestone as the W-1 widgets list it, with the flags that put it behind a figure.</summary>
public sealed class PortfolioMilestoneRef
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public Guid ProjectId { get; init; }
    public string ProjectCode { get; init; } = string.Empty;
    public string ProjectName { get; init; } = string.Empty;
    public string? DepartmentKey { get; init; }
    public string? DepartmentName { get; init; }
    public DateTime PlannedDueDate { get; init; }
    public DateTime? BaselineDueDate { get; init; }
    public string? Forecast { get; init; }
    public string? ForecastLabel { get; init; }
    public int? VarianceWorkingDays { get; init; }
    public bool IsGate { get; init; }
    public bool IsKeyMilestone { get; init; }

    /// <summary>Counted by "milestones on time": baseline due in the period (<c>PortfolioWidgetRules.IsBaselineDueIn</c>).</summary>
    public bool DueInPeriod { get; init; }
    public bool OnTimeInPeriod { get; init; }

    /// <summary>"Milestones next 30 days" (<c>PortfolioRules.IsDueSoon</c>) and its overdue ones (forecast Overdue).</summary>
    public bool Next30 { get; init; }
    public bool Overdue { get; init; }
}

// ── portfolio.stats ──────────────────────────────────────────────────────────

public sealed class PortfolioStatsData : PortfolioWidgetData
{
    /// <summary>The tiles to draw, in the order chosen (the <c>tiles</c> setting).</summary>
    public List<string> Tiles { get; init; } = new();

    public int ActiveProjects { get; init; }
    public int Strategic { get; init; }
    public int Operational { get; init; }
    public int Green { get; init; }
    public int Amber { get; init; }
    public int Red { get; init; }

    public int MilestonesDueInPeriod { get; init; }
    public int MilestonesOnTimeInPeriod { get; init; }
    public decimal? MilestonesOnTimePercent { get; init; }

    public int BehindSchedule { get; init; }

    /// <summary>Actions done vs plan (AM-11) over the projects with a baseline.</summary>
    public int Compared { get; init; }
    public int WithoutBaseline { get; init; }
    public decimal? ActionsDone { get; init; }
    public decimal? Plan { get; init; }
    public decimal? GapPoints { get; init; }

    public int MilestonesNext30 { get; init; }
    public int MilestonesOverdue { get; init; }

    public int OfficeActionsOpen { get; init; }
    public int OfficeActionsOverdue { get; init; }
    public int OfficeActionsDueThisWeek { get; init; }

    public int DecisionsPending { get; init; }
    public int DecisionsOld { get; init; }
    public int DecisionOldAfterDays { get; init; }

    public int HighRisks { get; init; }

    /// <summary>The projects with a RAG — every project tile lists a subset of these.</summary>
    public List<PortfolioProjectRef> Projects { get; init; } = new();

    /// <summary>The milestones behind the two milestone tiles (any with a flag set).</summary>
    public List<PortfolioMilestoneRef> Milestones { get; init; } = new();
}

// ── portfolio.department-health ──────────────────────────────────────────────

public sealed class PortfolioDepartmentHealthRow
{
    /// <summary>The department tab's key: a unit id, or <c>other</c>.</summary>
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public bool IsOther { get; init; }
    public string? HeadName { get; init; }

    public int UnderWay { get; init; }
    public int Strategic { get; init; }
    public int Operational { get; init; }
    public int Red { get; init; }
    public int Amber { get; init; }
    public int Green { get; init; }

    public int Compared { get; init; }
    public decimal? ActionsDone { get; init; }
    public decimal? Plan { get; init; }
    public decimal? GapPoints { get; init; }

    public int MilestonesNext30 { get; init; }
    public int MilestonesOverdue { get; init; }
    public int OfficeActionsOpen { get; init; }
    public int OfficeActionsOverdue { get; init; }

    /// <summary>Worse / Better / Same, or None without a previous weekly snapshot — with its words.</summary>
    public string Trend { get; init; } = string.Empty;
    public string TrendLabel { get; init; } = string.Empty;
}

public sealed class PortfolioDepartmentHealthData : PortfolioWidgetData
{
    /// <summary>The columns to draw, in the order chosen (the <c>columns</c> setting).</summary>
    public List<string> Columns { get; init; } = new();
    public List<PortfolioDepartmentHealthRow> Departments { get; init; } = new();

    /// <summary>The projects with a RAG of the departments listed (the numbers' drill-downs).</summary>
    public List<PortfolioProjectRef> Projects { get; init; } = new();
    public List<PortfolioMilestoneRef> Milestones { get; init; } = new();
}

// ── portfolio.attention ──────────────────────────────────────────────────────

public sealed class PortfolioAttentionRow
{
    public PortfolioProjectRef Project { get; init; } = new();

    /// <summary>Where the issue comes from: <c>update</c>, <c>risk</c> or <c>rule</c> (<c>PortfolioWidgetRules.Issue</c>).</summary>
    public string? IssueSource { get; init; }
    public string? Issue { get; init; }

    /// <summary><c>decision</c> (with its id) or <c>update</c> (<c>PortfolioWidgetRules.Ask</c>).</summary>
    public string? AskSource { get; init; }
    public string? Ask { get; init; }
    public Guid? AskDecisionId { get; init; }
    public bool IsStale { get; init; }
}

public sealed class PortfolioAttentionData : PortfolioWidgetData
{
    public bool IncludeAmber { get; init; }

    /// <summary>Every Red (and Amber) project, worst first; the widget shows the first <c>topN</c>.</summary>
    public List<PortfolioAttentionRow> Rows { get; init; } = new();
    public int Total { get; init; }
}

// ── office.actions-by-department ─────────────────────────────────────────────

public sealed class OfficeActionsDepartmentRow
{
    /// <summary>The department tab's key (a unit id, or <c>other</c>); null when the office has no org unit (one row).</summary>
    public string? Key { get; init; }
    public string Name { get; init; } = string.Empty;
    public bool IsOther { get; init; }

    /// <summary>True when the department is a tab of the dashboard's filter (it holds a project the viewer sees).</summary>
    public bool IsTab { get; init; }

    public int Open { get; init; }
    public int Overdue { get; init; }
    public int DueThisWeek { get; init; }
    public int ClosedOnTime { get; init; }
    public int ClosedLate { get; init; }
    public decimal? OnTimePercent { get; init; }
}

public sealed class OfficeAgeBar
{
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public int Count { get; init; }
}

public sealed class OfficeActionsByDepartmentData : PortfolioWidgetData
{
    public int PeriodDays { get; init; }
    public bool ShowAgeing { get; init; }
    public List<OfficeActionsDepartmentRow> Departments { get; init; } = new();
    public OfficeActionsDepartmentRow Total { get; init; } = new();

    /// <summary>The open office actions by age (0–7, 8–30, 31–60, 60+ days); they add up to the total open.</summary>
    public List<OfficeAgeBar> Ageing { get; init; } = new();
}

// ── portfolio.type-split ─────────────────────────────────────────────────────

public sealed class PortfolioTypeSplitRow
{
    /// <summary><c>Strategic</c> / <c>Operational</c>, or a classification id / <c>none</c> when grouped by classification.</summary>
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;

    /// <summary>The project type a row stands for (sets the dashboard's type filter); null for a classification row.</summary>
    public string? ProjectType { get; init; }

    public int Projects { get; init; }
    public int Red { get; init; }
    public int Amber { get; init; }
    public int Green { get; init; }
    public int Compared { get; init; }
    public decimal? ActionsDone { get; init; }
    public decimal? Plan { get; init; }
    public decimal? GapPoints { get; init; }
    public int BehindSchedule { get; init; }
    public List<Guid> ProjectIds { get; init; } = new();
}

public sealed class PortfolioTypeSplitData : PortfolioWidgetData
{
    /// <summary><c>type</c> or <c>classification</c>.</summary>
    public string GroupBy { get; init; } = string.Empty;
    public List<PortfolioTypeSplitRow> Rows { get; init; } = new();
    public List<PortfolioProjectRef> Projects { get; init; } = new();
}

// ── portfolio.upcoming-gates ─────────────────────────────────────────────────

public sealed class PortfolioUpcomingGatesData : PortfolioWidgetData
{
    public int DaysAhead { get; init; }
    public bool AllMilestones { get; init; }

    /// <summary>Overdue first, then by planned due day; the widget shows the first <c>topN</c>.</summary>
    public List<PortfolioMilestoneRef> Milestones { get; init; } = new();
    public int Total { get; init; }
    public int Overdue { get; init; }
}
