using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboard;

/// <summary>
/// The portfolio roadmap widgets (WO-2026-12 W-5, Appendix A "Roadmap", slide 3): <c>roadmap.gantt</c>,
/// <c>roadmap.load-by-month</c> and <c>roadmap.watch-list</c>. They read the F-6 row set of the office (projects with a RAG —
/// Active and On Hold — and their milestones), F-4's dependencies (display only) and planning periods. Every figure of a
/// project comes from <see cref="PortfolioRules"/>; the bar fill is Actions done (<c>ProjectRules.Progress</c>, AM-11).
/// Slack is <see cref="DependencyRules.SlackWorkingDays"/> on the successor's workspace calendar — never a copy.
/// <para>
/// The watch-list is fixed rules returning structured findings (the sentence is composed on the client). Each rule reads only
/// rows of the roadmap, which hold only what the viewer sees, and a dependency only when both its ends are rows of the
/// roadmap: a rule that would need a hidden project yields nothing.
/// </para>
/// Kept in a file of its own beside <c>DashboardRules.cs</c> (same namespace) while two widget packages are built at once.
/// </summary>
public static class RoadmapRules
{
    // ── Setting values (WidgetCatalog) ──────────────────────────────────────

    /// <summary>The time axis: months over weeks, quarters over months, years over quarters.</summary>
    public const string ZoomMonth   = "month";
    public const string ZoomQuarter = "quarter";
    public const string ZoomYear    = "year";

    public const string GroupDepartment = "department";
    public const string GroupType       = "type";
    public const string GroupWorkspace  = "workspace";
    public const string GroupNone       = "none";

    /// <summary>The roadmap's months before and after the current one (whole months, both ends inclusive).</summary>
    public const int MonthsBackMin      = 0;
    public const int MonthsBackMax      = 12;
    public const int MonthsBackDefault  = 2;
    public const int MonthsAheadMin     = 1;
    public const int MonthsAheadMax     = 24;
    public const int MonthsAheadDefault = 12;

    /// <summary>
    /// The months of the load table and of the watch-list: the current month and the five after it (Appendix A gives neither
    /// widget a range setting, so both always look at the same six months).
    /// </summary>
    public const int LoadMonthsAhead = 5;

    /// <summary>The load threshold of a widget; 0 = the system's (<c>Portfolio:MilestoneLoadThreshold</c>).</summary>
    public const int ThresholdMin     = 0;
    public const int ThresholdMax     = 50;
    public const int ThresholdDefault = 0;

    /// <summary>The watch-list's rules (the <c>rules</c> values), in the order they are listed.</summary>
    public const string RulePeakMonth       = "peakMonth";
    public const string RuleTightDependency = "tightDependency";
    public const string RuleGateCluster     = "gateCluster";
    public const string RuleDepartmentLoad  = "departmentLoad";
    public const string RuleGateInFreeze    = "gateInFreeze";

    public static readonly IReadOnlyList<string> AllRules =
        [RulePeakMonth, RuleTightDependency, RuleGateCluster, RuleDepartmentLoad, RuleGateInFreeze];

    /// <summary>"Tight": slack under this many working days (conflicts included). 0–60, default 5.</summary>
    public const int SlackDaysMin     = 0;
    public const int SlackDaysMax     = 60;
    public const int SlackDaysDefault = 5;

    /// <summary>More than this many projects under way in one department in one quarter. 1–50, default 5.</summary>
    public const int MaxProjectsMin     = 1;
    public const int MaxProjectsMax     = 50;
    public const int MaxProjectsDefault = 5;

    /// <summary>Findings shown. 1–20, default 6 (Appendix A).</summary>
    public const int MaxFindingsMin     = 1;
    public const int MaxFindingsMax     = 20;
    public const int MaxFindingsDefault = 6;

    /// <summary>"One fortnight": two gates whose planned due days lie within 14 consecutive days.</summary>
    public const int FortnightDays = 14;

    /// <summary>"A freeze right after" a peak month: a Freeze period that starts within this many days after the month ends.</summary>
    public const int FreezeAfterDays = 14;

    public const string SeverityHigh  = "high";
    public const string SeverityWatch = "watch";

    // ── Rows ────────────────────────────────────────────────────────────────

    /// <summary>The roadmap's rows: projects with a RAG (Active and On Hold — <see cref="PortfolioRules.HasRag"/>).</summary>
    public static bool IsOnRoadmap(ProjectStatus status) => PortfolioRules.HasRag(status);

    /// <summary>Rows in plan order: the earliest planned start first, then planned end, code and id — the same order on every request.</summary>
    public static List<T> InPlanOrder<T>(IEnumerable<T> rows, Func<T, (Guid Id, string Code, DateTime Start, DateTime End)> key) =>
        rows.Select(r => (Row: r, Key: key(r)))
            .OrderBy(x => x.Key.Start.Date).ThenBy(x => x.Key.End.Date)
            .ThenBy(x => x.Key.Code, StringComparer.Ordinal).ThenBy(x => x.Key.Id)
            .Select(x => x.Row)
            .ToList();

    /// <summary>The months of a range, as their first days.</summary>
    public static List<DateOnly> MonthsOf(PortfolioPeriod range)
    {
        var months = new List<DateOnly>();
        for (var m = new DateOnly(range.From.Year, range.From.Month, 1); m <= range.To; m = m.AddMonths(1)) months.Add(m);
        return months;
    }

    /// <summary>The first day of the month <paramref name="day"/> falls in.</summary>
    public static DateOnly MonthOf(DateTime day) => new(day.Year, day.Month, 1);

    /// <summary>
    /// A milestone the roadmap marks on its project's bar: a gate or key milestone, never the General one, not Cancelled,
    /// planned due inside the range.
    /// </summary>
    public static bool IsMarked(MilestoneStatus status, bool isGate, bool isKeyMilestone, bool isGeneral, DateTime plannedDue,
        PortfolioPeriod range) =>
        !isGeneral && status != MilestoneStatus.Cancelled && (isGate || isKeyMilestone) && range.Contains(plannedDue);

    // ── Groups ──────────────────────────────────────────────────────────────

    /// <summary>A group of the roadmap: its key, label and place.</summary>
    public sealed record Group(string Key, string Label, int Rank);

    /// <summary>What a row is grouped by.</summary>
    public sealed record GroupInput(
        string? DepartmentKey, string? DepartmentName, int DepartmentRank, int ProjectType, string TypeLabel,
        Guid WorkspaceId, string WorkspaceTitle);

    /// <summary>
    /// The group of a row for <paramref name="groupBy"/> (an unknown value = department): its department (in the office's
    /// department order, "Other" last; with no department — an office without an org unit — one group), its type (Strategic
    /// first), its workspace, or one group for all.
    /// </summary>
    public static Group GroupOf(string groupBy, GroupInput row, string officeTitle) => groupBy switch
    {
        GroupType      => new Group($"type:{row.ProjectType}", row.TypeLabel, row.ProjectType == (int)ProjectType.Strategic ? 0 : 1),
        GroupWorkspace => new Group($"workspace:{row.WorkspaceId}", row.WorkspaceTitle, 0),
        GroupNone      => new Group("all", "All projects", 0),
        _ => row.DepartmentKey is null
            ? new Group("all", officeTitle, 0)
            : new Group($"department:{row.DepartmentKey}", row.DepartmentName ?? officeTitle, row.DepartmentRank),
    };

    /// <summary>A department group's department tab key (a unit id, or <c>other</c>); null for any other group.</summary>
    public static string? DepartmentKeyOf(Group group) =>
        group.Key.StartsWith("department:", StringComparison.Ordinal) ? group.Key["department:".Length..] : null;

    /// <summary>Groups in their order: rank, then label (workspaces by title), then key.</summary>
    public static List<Group> Ordered(IEnumerable<Group> groups) =>
        groups.DistinctBy(g => g.Key)
            .OrderBy(g => g.Rank).ThenBy(g => g.Label, StringComparer.OrdinalIgnoreCase).ThenBy(g => g.Key, StringComparer.Ordinal)
            .ToList();

    // ── Load (roadmap.load-by-month; the watch-list's peak month) ────────────

    /// <summary>The threshold in use: the widget's own when set (1 or more), else the system's.</summary>
    public static int Threshold(int setting, int system) => setting >= 1 ? setting : system;

    /// <summary>Over the threshold: more milestones than it in one month (a department's or the office's).</summary>
    public static bool IsOver(int count, int threshold) => count > threshold;

    /// <summary>
    /// A milestone the load counts: a gate or key milestone (any milestone when <paramref name="allMilestones"/>), never the
    /// General one, not Cancelled — by the month of its planned due day.
    /// </summary>
    public static bool CountsForLoad(MilestoneStatus status, bool isGate, bool isKeyMilestone, bool isGeneral, bool allMilestones) =>
        !isGeneral && status != MilestoneStatus.Cancelled && (allMilestones || isGate || isKeyMilestone);

    /// <summary>One milestone the load counts: its department (null = the office as a whole) and planned due day.</summary>
    public sealed record LoadInput(Guid Id, string? DepartmentKey, DateTime PlannedDue);

    /// <summary>
    /// The milestones of each (department, month) of <paramref name="months"/>, in the order given: the cell's figure is the
    /// number of its ids, so a cell's list always equals its figure. Milestones outside the months are in no cell.
    /// </summary>
    public static Dictionary<(string? Department, DateOnly Month), List<Guid>> LoadCells(
        IEnumerable<LoadInput> milestones, IReadOnlyCollection<DateOnly> months)
    {
        var inMonths = months.ToHashSet();
        var cells = new Dictionary<(string?, DateOnly), List<Guid>>();
        foreach (var m in milestones)
        {
            var month = MonthOf(m.PlannedDue);
            if (!inMonths.Contains(month)) continue;
            if (!cells.TryGetValue((m.DepartmentKey, month), out var ids)) cells[(m.DepartmentKey, month)] = ids = new List<Guid>();
            ids.Add(m.Id);
        }
        return cells;
    }

    // ── Watch-list ──────────────────────────────────────────────────────────

    /// <summary>A finding of a rule, before names are put on it.</summary>
    public sealed record Finding(
        string Rule, string Severity, DateOnly Date, string? DepartmentKey = null, DateOnly? From = null, DateOnly? To = null,
        int? Count = null, int? Limit = null, IReadOnlyList<Guid>? ProjectIds = null, IReadOnlyList<Guid>? MilestoneIds = null,
        Guid? PeriodId = null, Guid? DependencyId = null, int? SlackWorkingDays = null, bool IsConflict = false);

    /// <summary>A Freeze or Information period that applies to some roadmap project (<c>PlanningPeriodRules.AppliesTo</c>).</summary>
    public sealed record PeriodInput(Guid Id, DateOnly Start, DateOnly End, PlanningPeriodKind Kind, Guid? CalendarId);

    /// <summary>One department's milestones of one month (a cell of the load table) and the calendars of their projects.</summary>
    public sealed record PeakCell(string? DepartmentKey, DateOnly Month, IReadOnlyList<Guid> MilestoneIds, IReadOnlyCollection<Guid> CalendarIds);

    /// <summary>
    /// A load peak (<c>Portfolio:MilestoneLoadThreshold</c>, F-6): more milestones (<see cref="CountsForLoad"/>) due in one
    /// department in one month than the threshold. Each peak cell is a finding, with the first Freeze period that applies to one
    /// of its projects' calendars and starts within <see cref="FreezeAfterDays"/> days after the month ends.
    /// </summary>
    public static IEnumerable<Finding> PeakMonths(IEnumerable<PeakCell> cells, int threshold, IEnumerable<PeriodInput> periods)
    {
        var freezes = periods.Where(p => p.Kind == PlanningPeriodKind.Freeze)
            .OrderBy(p => p.Start).ThenBy(p => p.End).ThenBy(p => p.Id).ToList();
        foreach (var cell in cells.OrderBy(c => c.Month).ThenBy(c => c.DepartmentKey ?? string.Empty, StringComparer.Ordinal))
        {
            if (!IsOver(cell.MilestoneIds.Count, threshold)) continue;
            var end = cell.Month.AddMonths(1).AddDays(-1);
            var freeze = freezes.FirstOrDefault(p =>
                (p.CalendarId is null || cell.CalendarIds.Contains(p.CalendarId.Value))
                && p.Start > end && p.Start <= end.AddDays(FreezeAfterDays));
            yield return new Finding(RulePeakMonth, SeverityWatch, cell.Month, cell.DepartmentKey, From: cell.Month, To: end,
                Count: cell.MilestoneIds.Count, Limit: threshold, MilestoneIds: cell.MilestoneIds, PeriodId: freeze?.Id);
        }
    }

    /// <summary>One dependency between two roadmap rows, with its slack (<see cref="DependencyRules"/>).</summary>
    public sealed record DependencyInput(
        Guid Id, Guid PredecessorProjectId, Guid? PredecessorMilestoneId, MilestoneStatus? PredecessorMilestoneStatus,
        Guid SuccessorProjectId, Guid? SuccessorMilestoneId, DateOnly SuccessorDate, int SlackWorkingDays);

    /// <summary>
    /// Still in play: the predecessor has not finished — a project on the roadmap is under way; a milestone, not Completed or
    /// Cancelled.
    /// </summary>
    public static bool IsLive(MilestoneStatus? predecessorMilestoneStatus) =>
        predecessorMilestoneStatus is not (MilestoneStatus.Completed or MilestoneStatus.Cancelled);

    /// <summary>Tight: slack under <paramref name="slackDays"/> working days — a conflict (negative slack) always.</summary>
    public static bool IsTight(int slackWorkingDays, int slackDays) =>
        DependencyRules.IsConflict(slackWorkingDays) || slackWorkingDays < slackDays;

    /// <summary>
    /// Tight dependencies still in play (<see cref="IsLive"/>) whose successor is planned to start from today up to the horizon's
    /// end; a conflict is <see cref="SeverityHigh"/>.
    /// </summary>
    public static IEnumerable<Finding> TightDependencies(
        IEnumerable<DependencyInput> dependencies, int slackDays, DateOnly today, DateOnly horizonEnd) =>
        dependencies
            .Where(d => IsLive(d.PredecessorMilestoneStatus) && d.SuccessorDate >= today && d.SuccessorDate <= horizonEnd
                        && IsTight(d.SlackWorkingDays, slackDays))
            .Select(d =>
            {
                var conflict = DependencyRules.IsConflict(d.SlackWorkingDays);
                return new Finding(RuleTightDependency, conflict ? SeverityHigh : SeverityWatch, d.SuccessorDate,
                    Limit: slackDays, ProjectIds: [d.PredecessorProjectId, d.SuccessorProjectId],
                    MilestoneIds: new[] { d.PredecessorMilestoneId, d.SuccessorMilestoneId }.OfType<Guid>().ToList(),
                    DependencyId: d.Id, SlackWorkingDays: d.SlackWorkingDays, IsConflict: conflict);
            });

    /// <summary>A gate of a roadmap project: its department, calendar and planned due day.</summary>
    public sealed record GateInput(
        Guid Id, Guid ProjectId, string? DepartmentKey, Guid CalendarId, MilestoneStatus Status, bool IsGate, bool IsGeneral,
        DateTime PlannedDue);

    /// <summary>A gate the watch-list looks at: a gate (not only a key milestone), open, due from today up to the horizon's end.</summary>
    public static bool IsWatchedGate(GateInput g, DateOnly today, DateOnly horizonEnd) =>
        g.IsGate && !g.IsGeneral && g.Status is not (MilestoneStatus.Completed or MilestoneStatus.Cancelled)
        && DateOnly.FromDateTime(g.PlannedDue) is var due && due >= today && due <= horizonEnd;

    /// <summary>
    /// Gates of one department in one fortnight: per department, the watched gates by due day; a cluster starts at a gate and
    /// takes every following gate due within <see cref="FortnightDays"/> days of it (the first's day counted); a cluster of two
    /// or more is a finding; the next cluster starts after it.
    /// </summary>
    public static IEnumerable<Finding> GateClusters(IEnumerable<GateInput> gates, DateOnly today, DateOnly horizonEnd)
    {
        var watched = gates.Where(g => IsWatchedGate(g, today, horizonEnd)).ToList();
        foreach (var department in watched.GroupBy(g => g.DepartmentKey).OrderBy(d => d.Key ?? string.Empty, StringComparer.Ordinal))
        {
            var ordered = department.OrderBy(g => g.PlannedDue.Date).ThenBy(g => g.Id).ToList();
            var i = 0;
            while (i < ordered.Count)
            {
                var first = DateOnly.FromDateTime(ordered[i].PlannedDue);
                var last = first.AddDays(FortnightDays - 1);
                var cluster = ordered.Skip(i).TakeWhile(g => DateOnly.FromDateTime(g.PlannedDue) <= last).ToList();
                if (cluster.Count >= 2)
                    yield return new Finding(RuleGateCluster, SeverityWatch, first, department.Key, From: first, To: last,
                        Count: cluster.Count, ProjectIds: cluster.Select(g => g.ProjectId).Distinct().ToList(),
                        MilestoneIds: cluster.Select(g => g.Id).ToList());
                i += cluster.Count;
            }
        }
    }

    /// <summary>A gate due inside a Freeze period that applies to its project's calendar — <see cref="SeverityHigh"/>.</summary>
    public static IEnumerable<Finding> GatesInFreeze(
        IEnumerable<GateInput> gates, IEnumerable<PeriodInput> periods, DateOnly today, DateOnly horizonEnd)
    {
        var freezes = periods.Where(p => p.Kind == PlanningPeriodKind.Freeze)
            .OrderBy(p => p.Start).ThenBy(p => p.End).ThenBy(p => p.Id).ToList();
        foreach (var g in gates.Where(g => IsWatchedGate(g, today, horizonEnd)).OrderBy(g => g.PlannedDue).ThenBy(g => g.Id))
        {
            var due = DateOnly.FromDateTime(g.PlannedDue);
            var freeze = freezes.FirstOrDefault(p => (p.CalendarId is null || p.CalendarId == g.CalendarId) && p.Start <= due && p.End >= due);
            if (freeze is not null)
                yield return new Finding(RuleGateInFreeze, SeverityHigh, due, g.DepartmentKey, From: freeze.Start, To: freeze.End,
                    ProjectIds: [g.ProjectId], MilestoneIds: [g.Id], PeriodId: freeze.Id);
        }
    }

    /// <summary>An Active roadmap project's department and planned span (On Hold projects are not counted as load).</summary>
    public sealed record ProjectSpanInput(Guid Id, string? DepartmentKey, DateTime PlannedStart, DateTime PlannedEnd);

    /// <summary>The calendar quarters from the one holding <paramref name="today"/> to the one holding <paramref name="horizonEnd"/>.</summary>
    public static List<PortfolioPeriod> QuartersOf(DateTime today, DateOnly horizonEnd)
    {
        var quarters = new List<PortfolioPeriod>();
        for (var q = PortfolioPeriod.QuarterOf(today); q.From <= horizonEnd;
             q = PortfolioPeriod.QuarterOf(q.To.AddDays(1).ToDateTime(TimeOnly.MinValue)))
            quarters.Add(q);
        return quarters;
    }

    /// <summary>"Active projects" of the department-load rule: Active only — an On Hold project is paused, not load.</summary>
    public static bool CountsForDepartmentLoad(ProjectStatus status) => status == ProjectStatus.Active;

    /// <summary>
    /// More than <paramref name="maxProjects"/> Active projects of one department planned to be under way in one quarter (their
    /// planned span overlaps it), for each quarter from today's to the horizon's.
    /// </summary>
    public static IEnumerable<Finding> DepartmentLoad(
        IEnumerable<ProjectSpanInput> projects, IReadOnlyList<PortfolioPeriod> quarters, int maxProjects)
    {
        var list = projects.ToList();
        foreach (var quarter in quarters)
        foreach (var department in list.GroupBy(p => p.DepartmentKey).OrderBy(d => d.Key ?? string.Empty, StringComparer.Ordinal))
        {
            var under = department
                .Where(p => DepartmentViewRules.Overlaps(p.PlannedStart, p.PlannedEnd, quarter))
                .OrderBy(p => p.PlannedStart.Date).ThenBy(p => p.Id)
                .Select(p => p.Id).ToList();
            if (under.Count > maxProjects)
                yield return new Finding(RuleDepartmentLoad, SeverityWatch, quarter.From, department.Key, From: quarter.From,
                    To: quarter.To, Count: under.Count, Limit: maxProjects, ProjectIds: under);
        }
    }

    /// <summary>
    /// The findings in the order shown: high severity first, then the earliest day, then the rule's place in <see cref="AllRules"/>,
    /// then the department and the first named record — the same order on every request.
    /// </summary>
    public static List<Finding> Ordered(IEnumerable<Finding> findings) =>
        findings
            .OrderBy(f => f.Severity == SeverityHigh ? 0 : 1)
            .ThenBy(f => f.Date)
            .ThenBy(f => AllRules.ToList().IndexOf(f.Rule))
            .ThenBy(f => f.DepartmentKey ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(f => f.MilestoneIds?.FirstOrDefault() ?? f.ProjectIds?.FirstOrDefault() ?? Guid.Empty)
            .ToList();
}
