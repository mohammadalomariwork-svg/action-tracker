using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

// WO-2026-12 W-5 — the data of the portfolio roadmap widgets (Appendix A "Roadmap", slide 3). Every figure, flag, group and
// finding is worked out on the server (RoadmapRules, PortfolioRules, DependencyRules); the client draws the bars with the
// project Gantt's layout helper and composes the watch-list's sentences. The bar fill is Actions done (AM-11). A dependency is
// listed only when both its ends are rows of the roadmap, so an end the viewer cannot see is neither drawn nor mentioned.

// ── roadmap.gantt ────────────────────────────────────────────────────────────

/// <summary>A gate or key milestone marked on a project's bar (inside the roadmap's months).</summary>
public sealed class RoadmapMilestoneMark
{
    public Guid Id { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public DateTime PlannedDueDate { get; init; }
    public bool IsGate { get; init; }
    public bool IsKeyMilestone { get; init; }

    /// <summary>The milestone's forecast (<c>PortfolioRules.Forecast*</c>) and its words.</summary>
    public string? Forecast { get; init; }
    public string? ForecastLabel { get; init; }
}

/// <summary>One project of the roadmap.</summary>
public sealed class RoadmapRow
{
    /// <summary>The project as every portfolio widget lists it (RAG, type, Actions done, variance …).</summary>
    public PortfolioProjectRef Project { get; init; } = new();

    /// <summary>The bar: the planned start to the current planned end (the forecast finish, Q3).</summary>
    public DateTime PlannedStartDate { get; init; }
    public DateTime PlannedEndDate { get; init; }

    /// <summary>The baseline line (P-4b); both null without a baseline or when the baseline is not shown.</summary>
    public bool HasBaseline { get; init; }
    public DateTime? BaselineStartDate { get; init; }
    public DateTime? BaselineEndDate { get; init; }

    /// <summary>The bar reaches into the roadmap's months (a bar wholly outside draws nothing).</summary>
    public bool InRange { get; init; }

    /// <summary>Gates and key milestones in the months, by planned due day; empty when they are not shown.</summary>
    public List<RoadmapMilestoneMark> Milestones { get; init; } = new();
}

/// <summary>One group of rows ("N projects · xG yA zR"), collapsible on the screen.</summary>
public sealed class RoadmapGroup
{
    /// <summary><c>department:&lt;key&gt;</c>, <c>type:&lt;n&gt;</c>, <c>workspace:&lt;id&gt;</c> or <c>all</c>.</summary>
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;

    /// <summary>For a department group: the department tab's key (a unit id, or <c>other</c>); else null.</summary>
    public string? DepartmentKey { get; init; }

    public int Count { get; init; }
    public int Green { get; init; }
    public int Amber { get; init; }
    public int Red { get; init; }

    /// <summary>The group's projects in plan order (<c>RoadmapRules.InPlanOrder</c>).</summary>
    public List<RoadmapRow> Rows { get; init; } = new();
}

/// <summary>One end of a dependency: a project, or one of its milestones, and the day that counts.</summary>
public sealed class RoadmapDependencyEnd
{
    public Guid ProjectId { get; init; }
    public string ProjectCode { get; init; } = string.Empty;
    public string ProjectName { get; init; } = string.Empty;
    public Guid? MilestoneId { get; init; }
    public string? MilestoneCode { get; init; }
    public string? MilestoneName { get; init; }

    /// <summary>
    /// The predecessor's planned finish (its milestone's planned due day, else the project's planned end) or the successor's
    /// planned start (its milestone's planned start, else the project's) — <c>DependencyRules</c>.
    /// </summary>
    public DateOnly Date { get; init; }
}

/// <summary>A dependency between two rows of the roadmap (F-4, display only).</summary>
public sealed class RoadmapDependency
{
    public Guid Id { get; init; }
    public RoadmapDependencyEnd Predecessor { get; init; } = new();
    public RoadmapDependencyEnd Successor { get; init; } = new();

    /// <summary>Working days of the successor's workspace calendar between the two days (<c>DependencyRules.SlackWorkingDays</c>).</summary>
    public int SlackWorkingDays { get; init; }

    /// <summary>Negative slack: the successor is planned to start on or before the day the predecessor finishes.</summary>
    public bool IsConflict { get; init; }
}

/// <summary>A planning period (F-4) that applies to a roadmap project's calendar and reaches into the months.</summary>
public sealed class RoadmapPeriod
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public DateOnly StartDate { get; init; }
    public DateOnly EndDate { get; init; }
    public PlanningPeriodKind Kind { get; init; }
}

public sealed class RoadmapGanttData : PortfolioWidgetData
{
    /// <summary>The settings as applied: <c>zoom</c>, <c>groupBy</c>, the four switches and the months.</summary>
    public string Zoom { get; init; } = string.Empty;
    public string GroupBy { get; init; } = string.Empty;
    public bool ShowBaseline { get; init; }
    public bool ShowGates { get; init; }
    public bool ShowDependencies { get; init; }
    public bool ShowPeriods { get; init; }
    public int MonthsBack { get; init; }
    public int MonthsAhead { get; init; }

    /// <summary>The months drawn, both days inclusive.</summary>
    public DateOnly RangeFrom { get; init; }
    public DateOnly RangeTo { get; init; }

    public List<RoadmapGroup> Groups { get; init; } = new();

    /// <summary>Every project on the roadmap (the sum of the groups' counts).</summary>
    public int Total { get; init; }

    /// <summary>Dependencies whose two ends are both rows here; empty when they are not shown.</summary>
    public List<RoadmapDependency> Dependencies { get; init; } = new();

    /// <summary>Planning periods (Freeze and Information) in the months; empty when they are not shown.</summary>
    public List<RoadmapPeriod> Periods { get; init; } = new();

    /// <summary>
    /// WO-2026-12 W-7: only in a scenario answer (<c>POST …/scenario</c>) — the moves taken and the calendars the moves snap to.
    /// Null, and so left out, on every other answer: the widget's data is then exactly what it was before W-7.
    /// </summary>
    public RoadmapScenarioBlock? Scenario { get; init; }
}

// ── roadmap.load-by-month ────────────────────────────────────────────────────

/// <summary>One department's milestones in one month.</summary>
public sealed class RoadmapLoadCell
{
    public DateOnly Month { get; init; }
    public int Count { get; init; }

    /// <summary>A load peak: more milestones in the department in the month than the threshold (<c>RoadmapRules.IsOver</c>).</summary>
    public bool IsOver { get; init; }

    /// <summary>The milestones behind the figure (its drill-down): <see cref="Count"/> = their number.</summary>
    public List<Guid> MilestoneIds { get; init; } = new();
}

/// <summary>A department's row of the load table (the office itself when it has no org unit).</summary>
public sealed class RoadmapLoadRow
{
    /// <summary>The department tab's key (a unit id, or <c>other</c>); null when the office has no org unit.</summary>
    public string? Key { get; init; }
    public string Name { get; init; } = string.Empty;
    public bool IsOther { get; init; }
    public List<RoadmapLoadCell> Cells { get; init; } = new();
    public int Total { get; init; }
}

/// <summary>One month of the load table: its total over every department.</summary>
public sealed class RoadmapLoadMonth
{
    public DateOnly Month { get; init; }
    public int Total { get; init; }

    /// <summary>A peak month: one department or more is over the threshold in it (F-6: the threshold is per department and month).</summary>
    public bool IsOver { get; init; }
    public List<Guid> MilestoneIds { get; init; } = new();
}

public sealed class RoadmapLoadData : PortfolioWidgetData
{
    /// <summary>The threshold in use, and whether it is the system's (<c>Portfolio:MilestoneLoadThreshold</c>).</summary>
    public int Threshold { get; init; }
    public bool UsesSystemThreshold { get; init; }

    /// <summary>Every milestone counted (the <c>allMilestones</c> setting), else gates and key milestones only.</summary>
    public bool AllMilestones { get; init; }

    public DateOnly RangeFrom { get; init; }
    public DateOnly RangeTo { get; init; }

    public List<RoadmapLoadMonth> Months { get; init; } = new();
    public List<RoadmapLoadRow> Rows { get; init; } = new();

    /// <summary>Every milestone counted in the months.</summary>
    public int Total { get; init; }

    /// <summary>Those milestones, by planned due day — every cell lists its own from here.</summary>
    public List<PortfolioMilestoneRef> Milestones { get; init; } = new();
}

// ── roadmap.watch-list ───────────────────────────────────────────────────────

/// <summary>
/// One finding of a fixed rule (<c>RoadmapRules</c>) — structured; the client composes its sentence from a template per
/// <see cref="Rule"/>. Only what the rule needs is set.
/// </summary>
public sealed class RoadmapFinding
{
    /// <summary><c>peakMonth</c>, <c>tightDependency</c>, <c>gateCluster</c>, <c>departmentLoad</c> or <c>gateInFreeze</c>.</summary>
    public string Rule { get; init; } = string.Empty;

    /// <summary><c>high</c> (a conflict, a gate in a freeze) or <c>watch</c>.</summary>
    public string Severity { get; init; } = string.Empty;

    /// <summary>The day the finding is about (its order): the month's or quarter's first day, the gate's or successor's day.</summary>
    public DateOnly Date { get; init; }

    public string? DepartmentKey { get; init; }
    public string? DepartmentName { get; init; }

    /// <summary>The month, fortnight, quarter or freeze period the finding covers (both days inclusive).</summary>
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }

    /// <summary>How many (milestones in the month, gates in the fortnight, projects in the quarter) and the limit passed.</summary>
    public int? Count { get; init; }
    public int? Limit { get; init; }

    /// <summary>The projects and milestones it names — rows of the roadmap, as every portfolio widget lists them (their drill rows).</summary>
    public List<PortfolioProjectRef> Projects { get; init; } = new();
    public List<PortfolioMilestoneRef> Milestones { get; init; } = new();

    /// <summary>The freeze right after a peak month, or the freeze a gate falls in.</summary>
    public RoadmapPeriod? Period { get; init; }

    /// <summary>The tight dependency, with its ends and slack.</summary>
    public RoadmapDependency? Dependency { get; init; }
}

public sealed class RoadmapWatchListData : PortfolioWidgetData
{
    /// <summary>The rules on (the <c>rules</c> setting, in the order chosen) and their thresholds.</summary>
    public List<string> Rules { get; init; } = new();
    public int SlackDays { get; init; }
    public int MaxProjects { get; init; }
    public int Threshold { get; init; }
    public bool UsesSystemThreshold { get; init; }
    public int MaxFindings { get; init; }

    /// <summary>The days the rules look at: today to the end of the load table's last month (the current month and five more).</summary>
    public DateOnly HorizonFrom { get; init; }
    public DateOnly HorizonTo { get; init; }

    /// <summary>The first <see cref="MaxFindings"/> findings in <c>RoadmapRules.Ordered</c> order.</summary>
    public List<RoadmapFinding> Findings { get; init; } = new();

    /// <summary>Every finding of the rules on; more than <see cref="Findings"/> when the maximum cut the list.</summary>
    public int Total { get; init; }
}
