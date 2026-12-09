using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

// WO-2026-12 W-2 — the data of the department view widgets (Appendix A, slide 4). Every figure, flag and order is worked
// out on the server (DepartmentViewRules, PortfolioWidgetRules, PortfolioRules); the client formats and draws. "Actions
// done" is ProjectRules.Progress and "vs plan" compares it with the planned % (AM-11); Completion (TimeCompletion) is a
// column of its own in the project table and is never compared with plan.

// ── portfolio.project-table ──────────────────────────────────────────────────

/// <summary>One row of the project table: the W-1 project reference plus what the table adds.</summary>
public sealed class ProjectTableRow
{
    /// <summary>
    /// The project as every portfolio widget lists it. <see cref="PortfolioProjectRef.Rag"/> is empty for a Draft or
    /// Pending Approval project (no RAG).
    /// </summary>
    public PortfolioProjectRef Project { get; init; } = new();

    public int Status { get; init; }
    public string ProjectManagerName { get; init; } = string.Empty;

    /// <summary>WO-2026-15 PC-1 Completion — its own column, labelled "Completion"; never compared with plan (AM-11).</summary>
    public decimal TimeCompletion { get; init; }

    /// <summary>The next open milestone by planned due day (not the General one); null when none.</summary>
    public PortfolioNextMilestone? NextMilestone { get; init; }

    /// <summary>The project's open and overdue action items (<c>ActionItemRules</c>) — its drill-down lists the open ones.</summary>
    public int ActionsOpen { get; init; }
    public int ActionsOverdue { get; init; }

    /// <summary>The last submitted status update and the stale rule (<c>StatusUpdateRules</c>).</summary>
    public DateTime? LastStatusUpdateAt { get; init; }
    public int? DaysSinceStatusUpdate { get; init; }
    public bool IsStale { get; init; }
}

public sealed class ProjectTableData : PortfolioWidgetData
{
    /// <summary>The columns to draw, in the order chosen (the <c>columns</c> setting).</summary>
    public List<string> Columns { get; init; } = new();

    /// <summary>The order of <see cref="Rows"/> (the <c>sortBy</c> setting, <c>DepartmentViewRules.Sort</c>).</summary>
    public string SortBy { get; init; } = string.Empty;

    /// <summary>Whether Draft and Pending Approval projects are listed (<c>includeDraft</c>).</summary>
    public bool IncludeNotStarted { get; init; }

    /// <summary>Rows per page of the table (<c>pageSize</c>); the export takes every row.</summary>
    public int PageSize { get; init; }

    /// <summary>Every project the table lists, in <see cref="SortBy"/>'s order.</summary>
    public List<ProjectTableRow> Rows { get; init; } = new();
    public int Total { get; init; }
}

// ── portfolio.baseline-vs-forecast ───────────────────────────────────────────

/// <summary>One project of the chart: its baseline and forecast spans and how they sit in the range.</summary>
public sealed class BaselineForecastRow
{
    public PortfolioProjectRef Project { get; init; } = new();

    /// <summary>The baseline span (P-4b); both null without a baseline ("no baseline" in words).</summary>
    public DateTime? BaselineStartDate { get; init; }
    public DateTime? BaselineEndDate { get; init; }

    /// <summary>The forecast span: the planned start and the current planned end (Q3).</summary>
    public DateTime PlannedStartDate { get; init; }
    public DateTime PlannedEndDate { get; init; }

    public bool HasBaseline { get; init; }

    /// <summary>The forecast finish is a later day than the baseline end (<c>DepartmentViewRules.IsPastBaseline</c>).</summary>
    public bool PastBaseline { get; init; }

    /// <summary>Whether each span reaches into the chart's months (a span wholly outside draws nothing).</summary>
    public bool BaselineInRange { get; init; }
    public bool ForecastInRange { get; init; }
}

public sealed class BaselineForecastData : PortfolioWidgetData
{
    public int MonthsBack { get; init; }
    public int MonthsAhead { get; init; }

    /// <summary>The chart's months, both days inclusive (<c>DepartmentViewRules.MonthRange</c>).</summary>
    public DateOnly RangeFrom { get; init; }
    public DateOnly RangeTo { get; init; }

    /// <summary>The first <c>topN</c> projects with a RAG, the most working days behind first (<c>SortVariance</c>).</summary>
    public List<BaselineForecastRow> Rows { get; init; } = new();

    /// <summary>Every project with a RAG; more than <see cref="Rows"/> when <c>topN</c> cut the list.</summary>
    public int Total { get; init; }
    public int PastBaselineCount { get; init; }
    public int WithoutBaseline { get; init; }

    /// <summary>Every project with a RAG in the same order — the drill-down of "View all".</summary>
    public List<PortfolioProjectRef> Projects { get; init; } = new();
}

// ── office.actions-list ──────────────────────────────────────────────────────

/// <summary>One open office action, as the list shows it.</summary>
public sealed class OfficeActionListRow
{
    public Guid Id { get; init; }
    public string ActionId { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;

    /// <summary>The first assignee by name, and how many more there are ("+N"); null without one.</summary>
    public string? OwnerName { get; init; }
    public int OtherOwners { get; init; }

    public DateTime DueDate { get; init; }
    public ActionStatus Status { get; init; }
    public string StatusLabel { get; init; } = string.Empty;
    public bool IsOverdue { get; init; }
    public int DaysOverdue { get; init; }

    public Guid? ProjectId { get; init; }
    public string? ProjectName { get; init; }

    /// <summary>The department tab's key (a unit id, or <c>other</c>) and name; null when the office has no org unit.</summary>
    public string? DepartmentKey { get; init; }
    public string? DepartmentName { get; init; }
}

public sealed class OfficeActionsListData : PortfolioWidgetData
{
    /// <summary>The <c>topN</c> most urgent open office actions (<c>DepartmentViewRules.MostUrgentFirst</c>).</summary>
    public List<OfficeActionListRow> Rows { get; init; } = new();

    /// <summary>Every open office action — "View all N"; equals <c>portfolio.stats</c>' "office actions open".</summary>
    public int Total { get; init; }
    public int Overdue { get; init; }
}
