using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

// WO-2026-12 W-4 — the data of the office action tracker widgets. Every figure is worked out on the server over the F-6
// row set's office actions (IOfficeScopeService, AM-2 / AM-9) with the F-5 / D-5 rules (ActionItemRules,
// StaffPerformanceRules, OfficeTrackerRules); the client formats and draws, and every figure's list is the widget's
// /items through the existing action-item list.

// ── office.actions-stats ─────────────────────────────────────────────────────

public sealed class OfficeActionsStatsData : PortfolioWidgetData
{
    /// <summary>The tiles chosen, in their order (<c>OfficeTrackerRules.Tile…</c>).</summary>
    public List<string> Tiles { get; init; } = new();

    /// <summary>The period of the closure tiles (on time, days to close), in days back from today.</summary>
    public int PeriodDays { get; init; }
    public DateTime PeriodStart { get; init; }

    public int OnTimeTarget { get; init; }
    public int DaysTarget { get; init; }

    /// <summary>Open office actions; overdue among them and their share of open (1 decimal; null without open ones).</summary>
    public int Open { get; init; }
    public int Overdue { get; init; }
    public decimal? OverduePercent { get; init; }

    /// <summary>Open, planned end in the next 7 days (<c>dueBucket=next7</c>).</summary>
    public int DueThisWeek { get; init; }

    /// <summary>Closed on time / late in the period (the D-5 measures <c>onTime</c> / <c>late</c>); the rate and whether it meets the target.</summary>
    public int ClosedOnTime { get; init; }
    public int ClosedLate { get; init; }
    public decimal? OnTimePercent { get; init; }
    public bool? OnTimeMeetsTarget { get; init; }

    /// <summary>The closures in the period an average days to close is taken over (measure <c>daysToClose</c>), the average and whether it meets the target.</summary>
    public int DaysToCloseCount { get; init; }
    public decimal? AverageDaysToClose { get; init; }
    public bool? DaysMeetsTarget { get; init; }

    /// <summary>Office actions with a pending extension request (measure <c>extensionRequest</c>).</summary>
    public int ExtensionRequests { get; init; }

    /// <summary>The first actual end judged on time or late (earlier closures are not judged); null = all are.</summary>
    public DateTime? JudgedFrom { get; init; }
}

// ── office.actions-by-owner ──────────────────────────────────────────────────

public sealed class OfficeActionOwnerRow
{
    public string UserId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;

    /// <summary>The department holding most of the owner's open office actions; how many other departments hold some.</summary>
    public string? DepartmentKey { get; init; }
    public string? DepartmentName { get; init; }
    public int OtherDepartments { get; init; }

    /// <summary>Open office actions assigned to the owner (<c>assigneeId</c> + <c>openOnly</c>) and the overdue ones among them.</summary>
    public int Open { get; init; }
    public int Overdue { get; init; }
}

public sealed class OfficeActionsByOwnerData : PortfolioWidgetData
{
    public int TopN { get; init; }

    /// <summary>The <c>topN</c> owners with the most open office actions (then most overdue, then by name).</summary>
    public List<OfficeActionOwnerRow> Owners { get; init; } = new();

    /// <summary>Every owner with an open office action (the rows shown are the first <see cref="TopN"/>).</summary>
    public int OwnerCount { get; init; }

    /// <summary>The open office actions (<c>openOnly</c>) — each once, however many owners it has; the foot note's figure.</summary>
    public int OpenActions { get; init; }

    /// <summary>The largest open count — the load bars' full width.</summary>
    public int MaxOpen { get; init; }
}

// ── office.actions-by-source ─────────────────────────────────────────────────

public sealed class OfficeActionSourceBar
{
    public ActionSource Source { get; init; }
    public int SourceCode { get; init; }
    public string Label { get; init; } = string.Empty;
    public int Count { get; init; }
}

public sealed class OfficeActionsBySourceData : PortfolioWidgetData
{
    /// <summary><c>open</c> (open office actions) or <c>period</c> (every office action created in the period).</summary>
    public string Count { get; init; } = string.Empty;
    public int PeriodDays { get; init; }
    public DateTime PeriodStart { get; init; }

    /// <summary>Meeting, E-mail, Manual, Project milestone — always all four, in that order.</summary>
    public List<OfficeActionSourceBar> Bars { get; init; } = new();
    public int Total { get; init; }
}

// ── office.actions-closed-per-week ───────────────────────────────────────────

public sealed class OfficeActionWeekRow
{
    /// <summary>Monday and Sunday of the week (UTC days); the last row is the current week, up to today.</summary>
    public DateTime WeekStart { get; init; }
    public DateTime WeekEnd { get; init; }
    public bool IsCurrent { get; init; }

    public int OnTime { get; init; }
    public int Late { get; init; }

    /// <summary>Closed before the actual dates were recorded reliably — counted, not judged (D-5).</summary>
    public int NotJudged { get; init; }
}

public sealed class OfficeActionsClosedPerWeekData : PortfolioWidgetData
{
    public int Weeks { get; init; }

    /// <summary>Oldest week first.</summary>
    public List<OfficeActionWeekRow> Rows { get; init; } = new();
    public int OnTime { get; init; }
    public int Late { get; init; }
    public int NotJudged { get; init; }

    /// <summary>The first actual end judged on time or late; null = all are.</summary>
    public DateTime? JudgedFrom { get; init; }
}

// ── office.actions-tracker ───────────────────────────────────────────────────

/// <summary>An owner the tracker's owner filter offers: every assignee of an office action, by name.</summary>
public sealed class OfficeTrackerOwnerOption
{
    public string UserId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public int Open { get; init; }
}

/// <summary>What a tracker row shows that the action-item list does not carry: department, days overdue, last update, extension.</summary>
public sealed class OfficeTrackerItemFacts
{
    public Guid Id { get; init; }
    public string? DepartmentKey { get; init; }
    public string? DepartmentName { get; init; }
    public int DaysOverdue { get; init; }
    public DateTime? LastUpdateAt { get; init; }
    public bool HasExtensionRequest { get; init; }
}

public sealed class OfficeActionsTrackerData : PortfolioWidgetData
{
    /// <summary>The settings: <c>table</c> / <c>board</c> / <c>owner</c>; the columns in their order; rows a page; the two buttons.</summary>
    public string DefaultView { get; init; } = string.Empty;
    public List<string> Columns { get; init; } = new();
    public int PageSize { get; init; }
    public bool ShowNewAction { get; init; }
    public bool ShowExport { get; init; }

    /// <summary>Every office action (any status), the open and the overdue ones — the list unfiltered, <c>openOnly</c>, <c>overdueOnly</c>.</summary>
    public int Total { get; init; }
    public int Open { get; init; }
    public int Overdue { get; init; }

    public List<OfficeTrackerOwnerOption> Owners { get; init; } = new();

    /// <summary>The facts of every office action, by the list's row id.</summary>
    public List<OfficeTrackerItemFacts> Items { get; init; } = new();
}
