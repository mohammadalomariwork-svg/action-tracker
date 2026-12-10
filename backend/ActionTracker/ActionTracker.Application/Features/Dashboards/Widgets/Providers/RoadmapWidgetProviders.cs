using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Domain.Enums;
using Microsoft.Extensions.Options;

namespace ActionTracker.Application.Features.Dashboards.Widgets.Providers;

// WO-2026-12 W-5 — the portfolio roadmap widgets (Appendix A "Roadmap", slide 3). Portfolio widgets like W-1's and W-2's
// (PortfolioWidgetProvider<T> : IPortfolioWidgetProvider): each reads the F-6 row set of the request's office — already
// narrowed to what the viewer sees, the widget's links and the dashboard context — and keeps its projects with a RAG
// (Active, On Hold). Dependencies are read only between two of those rows (and through the query filter, both ends live
// and visible), so an end the viewer cannot see is neither drawn nor mentioned; every watch-list rule reads only those rows.
// Working days come from the successor's own workspace calendar (IWorkCalendarService, as the F-6 source does).

/// <summary>What the three roadmap widgets share: the roadmap's rows, their calendars and dependencies.</summary>
public abstract class RoadmapWidgetProvider<TData> : PortfolioWidgetProvider<TData> where TData : PortfolioWidgetData, new()
{
    private readonly IWorkCalendarService? _calendars;

    /// <summary>The system's load threshold (<c>Portfolio:MilestoneLoadThreshold</c>).</summary>
    protected int SystemLoadThreshold { get; }

    /// <summary>For code that only reads <see cref="IWidgetDataProvider.Key"/>; computing data needs the calendars.</summary>
    protected RoadmapWidgetProvider() => SystemLoadThreshold = PortfolioOptions.DefaultMilestoneLoadThreshold;

    protected RoadmapWidgetProvider(IWorkCalendarService calendars, IOptions<PortfolioOptions> options)
    {
        _calendars = calendars;
        SystemLoadThreshold = options.Value.EffectiveMilestoneLoadThreshold;
    }

    /// <summary>The roadmap's rows: projects with a RAG (<see cref="RoadmapRules.IsOnRoadmap"/>), in plan order.</summary>
    protected static List<PortfolioProjectRow> RoadmapRows(PortfolioData data) =>
        RoadmapRules.InPlanOrder(
            data.Projects.Where(p => RoadmapRules.IsOnRoadmap((ProjectStatus)p.Status)),
            p => (p.Id, p.Code, p.PlannedStartDate, p.PlannedEndDate));

    /// <summary>Each workspace's calendar, resolved once per call (the service caches them too).</summary>
    protected async Task<Dictionary<Guid, ResolvedWorkCalendar>> CalendarsAsync(IEnumerable<Guid> workspaceIds, CancellationToken ct)
    {
        if (_calendars is null)
            throw new InvalidOperationException("The roadmap widgets need the work calendars (IWorkCalendarService).");
        var calendars = new Dictionary<Guid, ResolvedWorkCalendar>();
        foreach (var id in workspaceIds.Distinct())
            calendars[id] = await _calendars.GetForWorkspaceAsync(id, ct);
        return calendars;
    }

    /// <summary>
    /// WO-2026-12 W-7: the row set a widget draws — <paramref name="data"/> itself without a scenario (nothing else is called),
    /// else the scenario's copy (<see cref="PortfolioScenario.Apply"/>), every move inside the gantt's months. The copy lives
    /// only for this request: never cached, recorded or saved.
    /// </summary>
    protected async Task<(PortfolioData Data, PortfolioScenario.Outcome? Outcome)> WithScenarioAsync(
        PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        if (c.Scenario is not { } scenario) return (data, null);
        var rows = RoadmapRows(data);
        var calendars = await CalendarsAsync(rows.Select(r => r.WorkspaceId), ct);
        var range = DepartmentViewRules.MonthRange(data.AsOf, scenario.MonthsBack, scenario.MonthsAhead);
        var outcome = PortfolioScenario.Apply(data, scenario.Moves, calendars, range);
        return (outcome.Data, outcome);
    }

    /// <summary>
    /// W-7: the gantt's scenario block — the moves taken, and each row workspace's calendar over the months (the one the
    /// project's calendar route gives; a workspace the caller cannot read is left out, so its rows offer no move).
    /// </summary>
    protected async Task<RoadmapScenarioBlock> ScenarioBlockAsync(
        PortfolioScenario.Outcome outcome, IReadOnlyCollection<PortfolioProjectRow> rows, PortfolioPeriod range, CancellationToken ct)
    {
        if (_calendars is null)
            throw new InvalidOperationException("The roadmap widgets need the work calendars (IWorkCalendarService).");
        var calendars = new List<RoadmapScenarioCalendarDto>();
        foreach (var workspace in rows.GroupBy(r => r.WorkspaceId))
        {
            try
            {
                calendars.Add(new RoadmapScenarioCalendarDto
                {
                    ProjectIds = workspace.Select(r => r.Id).ToList(),
                    Calendar = await _calendars.GetWorkspaceCalendarAsync(workspace.Key, range.From, range.To, ct),
                });
            }
            catch (KeyNotFoundException)
            {
                // Not readable by the caller: its rows get no calendar and so no handle.
            }
        }
        return new RoadmapScenarioBlock
        {
            Applied = outcome.Applied.Select(a => new RoadmapScenarioAppliedDto
            {
                ProjectId = a.ProjectId, MilestoneId = a.MilestoneId, NewDate = a.NewDate, NewStartDate = a.NewStartDate,
            }).ToList(),
            Calendars = calendars,
        };
    }

    /// <summary>
    /// The dependencies between two rows of <paramref name="rows"/>, each with its ends' days and its slack on the successor's
    /// workspace calendar (<see cref="DependencyRules"/>). A dependency naming a milestone that is not in the row set's
    /// milestones is left out — the roadmap never names what it cannot show.
    /// </summary>
    protected static async Task<List<(RoadmapDependency Dto, RoadmapRules.DependencyInput Input)>> DependenciesAsync(
        PortfolioData data, IReadOnlyDictionary<Guid, PortfolioProjectRow> rows,
        IReadOnlyDictionary<Guid, ResolvedWorkCalendar> calendars, WidgetDataContext c, CancellationToken ct)
    {
        var links = await c.Sources.RoadmapDependenciesAsync(rows.Keys.ToList(), ct);
        var milestones = data.Milestones.ToDictionary(m => m.Id);
        var result = new List<(RoadmapDependency, RoadmapRules.DependencyInput)>();
        foreach (var link in links)
        {
            if (!rows.TryGetValue(link.PredecessorProjectId, out var predecessor)
                || !rows.TryGetValue(link.SuccessorProjectId, out var successor)) continue;
            PortfolioMilestoneRow? predecessorMilestone = null, successorMilestone = null;
            if (link.PredecessorMilestoneId is { } pm && !milestones.TryGetValue(pm, out predecessorMilestone)) continue;
            if (link.SuccessorMilestoneId is { } sm && !milestones.TryGetValue(sm, out successorMilestone)) continue;

            var predecessorDate = DependencyRules.PredecessorDate(predecessor.PlannedEndDate, predecessorMilestone?.PlannedDueDate);
            var successorDate = DependencyRules.SuccessorDate(successor.PlannedStartDate, successorMilestone?.PlannedStartDate);
            var slack = DependencyRules.SlackWorkingDays(calendars[successor.WorkspaceId].IsWorkingDay, predecessorDate, successorDate);

            var dto = new RoadmapDependency
            {
                Id = link.Id,
                Predecessor = End(predecessor, predecessorMilestone, predecessorDate),
                Successor = End(successor, successorMilestone, successorDate),
                SlackWorkingDays = slack,
                IsConflict = DependencyRules.IsConflict(slack),
            };
            result.Add((dto, new RoadmapRules.DependencyInput(
                link.Id, predecessor.Id, predecessorMilestone?.Id, (MilestoneStatus?)predecessorMilestone?.Status,
                successor.Id, successorMilestone?.Id, successorDate, slack)));
        }
        return result;
    }

    private static RoadmapDependencyEnd End(PortfolioProjectRow project, PortfolioMilestoneRow? milestone, DateOnly date) => new()
    {
        ProjectId = project.Id, ProjectCode = project.Code, ProjectName = project.Name,
        MilestoneId = milestone?.Id, MilestoneCode = milestone?.Code, MilestoneName = milestone?.Name,
        Date = date,
    };

    /// <summary>The planning periods that apply to a calendar of the rows and reach into the days.</summary>
    protected static async Task<List<RoadmapPeriodRow>> PeriodsAsync(
        IReadOnlyDictionary<Guid, ResolvedWorkCalendar> calendars, DateOnly from, DateOnly to, WidgetDataContext c, CancellationToken ct) =>
        await c.Sources.RoadmapPeriodsAsync(calendars.Values.Select(cal => cal.Id).Distinct().ToList(), from, to, ct);

    protected static RoadmapPeriod PeriodDto(RoadmapPeriodRow p) => new()
    {
        Id = p.Id, Name = p.Name, StartDate = p.StartDate, EndDate = p.EndDate, Kind = p.Kind,
    };

    /// <summary>The months of the load table and the watch-list: the current month and the five after it.</summary>
    protected static PortfolioPeriod LoadMonths(PortfolioData data) =>
        DepartmentViewRules.MonthRange(data.AsOf, 0, RoadmapRules.LoadMonthsAhead);

    /// <summary>
    /// The load cells (<see cref="RoadmapRules.LoadCells"/>) over the roadmap rows' milestones that
    /// <see cref="RoadmapRules.CountsForLoad"/>, by department key; and those milestones by planned due day.
    /// </summary>
    protected static (Dictionary<(string? Department, DateOnly Month), List<Guid>> Cells, List<PortfolioMilestoneRow> Counted) Load(
        PortfolioData data, IReadOnlyDictionary<Guid, PortfolioProjectRow> rows, PortfolioPeriod range, IReadOnlyList<DateOnly> months,
        bool allMilestones)
    {
        var counted = data.Milestones
            .Where(m => rows.ContainsKey(m.ProjectId)
                        && RoadmapRules.CountsForLoad((MilestoneStatus)m.Status, m.IsGate, m.IsKeyMilestone, m.IsGeneral, allMilestones)
                        && range.Contains(m.PlannedDueDate))
            .OrderBy(m => m.PlannedDueDate.Date).ThenBy(m => m.Code, StringComparer.Ordinal).ThenBy(m => m.Id)
            .ToList();
        var cells = RoadmapRules.LoadCells(
            counted.Select(m => new RoadmapRules.LoadInput(m.Id, PortfolioRefs.DepartmentKey(data, rows[m.ProjectId].DepartmentId), m.PlannedDueDate)),
            months);
        return (cells, counted);
    }

    /// <summary>The departments with a roadmap project, in the office's order ("Other" last); one row for an office without an org unit.</summary>
    protected static List<(string? Key, string Name, bool IsOther)> LoadDepartments(PortfolioData data, IReadOnlyCollection<PortfolioProjectRow> rows)
    {
        if (data.Office?.HasOrgUnit != true) return [(null, data.Office?.Title ?? string.Empty, false)];
        var withRows = rows.Select(r => r.DepartmentId).ToHashSet();
        return data.Departments
            .Where(d => withRows.Contains(d.Id))
            .Select(d => (PortfolioRefs.DepartmentKey(data, d.Id), d.Name, d.Id is null))
            .ToList();
    }
}

// ── roadmap.gantt ────────────────────────────────────────────────────────────

public sealed class RoadmapGanttProvider : RoadmapWidgetProvider<RoadmapGanttData>
{
    public RoadmapGanttProvider() { }

    public RoadmapGanttProvider(IWorkCalendarService calendars, IOptions<PortfolioOptions> options) : base(calendars, options) { }

    public override string Key => "roadmap.gantt";

    protected override async Task<RoadmapGanttData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var (scenarioData, outcome) = await WithScenarioAsync(data, c, ct);   // W-7: without a scenario, data itself
        data = scenarioData;
        var zoom = c.Settings.Choice(WidgetCatalog.RoadmapZoom.Name);
        var groupBy = c.Settings.Choice(WidgetCatalog.RoadmapGroupBy.Name);
        var showBaseline = c.Settings.Bool(WidgetCatalog.RoadmapShowBaseline.Name);
        var showGates = c.Settings.Bool(WidgetCatalog.RoadmapShowGates.Name);
        var showDependencies = c.Settings.Bool(WidgetCatalog.RoadmapShowDependencies.Name);
        var showPeriods = c.Settings.Bool(WidgetCatalog.RoadmapShowPeriods.Name);
        var back = c.Settings.Int(WidgetCatalog.RoadmapMonthsBack.Name);
        var ahead = c.Settings.Int(WidgetCatalog.RoadmapMonthsAhead.Name);
        var range = DepartmentViewRules.MonthRange(data.AsOf, back, ahead);

        var rows = RoadmapRows(data);
        var byId = rows.ToDictionary(r => r.Id);
        var marks = showGates
            ? data.Milestones
                .Where(m => byId.ContainsKey(m.ProjectId)
                            && RoadmapRules.IsMarked((MilestoneStatus)m.Status, m.IsGate, m.IsKeyMilestone, m.IsGeneral, m.PlannedDueDate, range))
                .OrderBy(m => m.PlannedDueDate.Date).ThenBy(m => m.Code, StringComparer.Ordinal).ThenBy(m => m.Id)
                .ToLookup(m => m.ProjectId)
            : Enumerable.Empty<PortfolioMilestoneRow>().ToLookup(m => m.ProjectId);

        var departmentRank = data.Departments.Select((d, i) => (Key: PortfolioRefs.DepartmentKey(data, d.Id), i))
            .Where(x => x.Key is not null).ToDictionary(x => x.Key!, x => x.i);
        var officeTitle = data.Office?.Title ?? string.Empty;
        var grouped = rows
            .Select(p =>
            {
                var key = PortfolioRefs.DepartmentKey(data, p.DepartmentId);
                var group = RoadmapRules.GroupOf(groupBy, new RoadmapRules.GroupInput(
                    key, PortfolioRefs.DepartmentName(data, p.DepartmentId),
                    key is not null && departmentRank.TryGetValue(key, out var rank) ? rank : int.MaxValue,
                    p.ProjectType, p.TypeLabel, p.WorkspaceId, p.WorkspaceTitle), officeTitle);
                return (Group: group, Department: key, Row: p);
            })
            .ToList();

        var groups = RoadmapRules.Ordered(grouped.Select(g => g.Group))
            .Select(g =>
            {
                var members = grouped.Where(x => x.Group.Key == g.Key).Select(x => x.Row).ToList();
                return new RoadmapGroup
                {
                    Key = g.Key, Label = g.Label,
                    DepartmentKey = RoadmapRules.DepartmentKeyOf(g),
                    Count = members.Count,
                    Green = members.Count(p => p.Rag == PortfolioRules.RagGreen),
                    Amber = members.Count(p => p.Rag == PortfolioRules.RagAmber),
                    Red = members.Count(p => p.Rag == PortfolioRules.RagRed),
                    Rows = members.Select(p => new RoadmapRow
                    {
                        Project = PortfolioRefs.Project(data, p),
                        PlannedStartDate = p.PlannedStartDate,
                        PlannedEndDate = p.PlannedEndDate,
                        HasBaseline = p.BaselineEndDate is not null,
                        BaselineStartDate = showBaseline && p.BaselineEndDate is not null ? p.BaselineStartDate : null,
                        BaselineEndDate = showBaseline ? p.BaselineEndDate : null,
                        InRange = DepartmentViewRules.Overlaps(p.PlannedStartDate, p.PlannedEndDate, range),
                        Milestones = marks[p.Id].Select(m => new RoadmapMilestoneMark
                        {
                            Id = m.Id, Code = m.Code, Name = m.Name, PlannedDueDate = m.PlannedDueDate,
                            IsGate = m.IsGate, IsKeyMilestone = m.IsKeyMilestone,
                            Forecast = m.Forecast, ForecastLabel = m.ForecastLabel,
                        }).ToList(),
                    }).ToList(),
                };
            })
            .ToList();

        var dependencies = new List<RoadmapDependency>();
        var periods = new List<RoadmapPeriod>();
        if (rows.Count > 0 && (showDependencies || showPeriods))
        {
            var calendars = await CalendarsAsync(rows.Select(r => r.WorkspaceId), ct);
            if (showDependencies)
                dependencies = (await DependenciesAsync(data, byId, calendars, c, ct)).Select(d => d.Dto).ToList();
            if (showPeriods)
                periods = (await PeriodsAsync(calendars, range.From, range.To, c, ct)).Select(PeriodDto).ToList();
        }

        return new RoadmapGanttData
        {
            Zoom = zoom, GroupBy = groupBy,
            ShowBaseline = showBaseline, ShowGates = showGates, ShowDependencies = showDependencies, ShowPeriods = showPeriods,
            MonthsBack = back, MonthsAhead = ahead, RangeFrom = range.From, RangeTo = range.To,
            Groups = groups,
            Total = rows.Count,
            Dependencies = dependencies,
            Periods = periods,
            Scenario = outcome is null ? null : await ScenarioBlockAsync(outcome, rows, range, ct),
        };
    }
}

// ── roadmap.load-by-month ────────────────────────────────────────────────────

public sealed class RoadmapLoadByMonthProvider : RoadmapWidgetProvider<RoadmapLoadData>
{
    public RoadmapLoadByMonthProvider() { }

    public RoadmapLoadByMonthProvider(IWorkCalendarService calendars, IOptions<PortfolioOptions> options) : base(calendars, options) { }

    public override string Key => "roadmap.load-by-month";

    protected override Task<RoadmapLoadData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct) =>
        c.Scenario is null ? Task.FromResult(Build(data, c)) : BuildInScenarioAsync(data, c, ct);

    /// <summary>W-7: the load table of the scenario's copy of the row set.</summary>
    private async Task<RoadmapLoadData> BuildInScenarioAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct) =>
        Build((await WithScenarioAsync(data, c, ct)).Data, c);

    private RoadmapLoadData Build(PortfolioData data, WidgetDataContext c)
    {
        var setting = c.Settings.Int(WidgetCatalog.RoadmapThreshold.Name);
        var threshold = RoadmapRules.Threshold(setting, SystemLoadThreshold);
        var all = c.Settings.Bool(WidgetCatalog.AllMilestones.Name);
        var range = LoadMonths(data);
        var months = RoadmapRules.MonthsOf(range);

        var rows = RoadmapRows(data);
        var byId = rows.ToDictionary(r => r.Id);
        var (cells, counted) = Load(data, byId, range, months, all);

        var tableRows = LoadDepartments(data, rows).Select(d =>
        {
            var rowCells = months.Select(month =>
            {
                var ids = cells.GetValueOrDefault((d.Key, month)) ?? new List<Guid>();
                return new RoadmapLoadCell { Month = month, Count = ids.Count, IsOver = RoadmapRules.IsOver(ids.Count, threshold), MilestoneIds = ids };
            }).ToList();
            return new RoadmapLoadRow { Key = d.Key, Name = d.Name, IsOther = d.IsOther, Cells = rowCells, Total = rowCells.Sum(x => x.Count) };
        }).ToList();

        var monthTotals = months.Select((month, i) => new RoadmapLoadMonth
        {
            Month = month,
            Total = tableRows.Sum(r => r.Cells[i].Count),
            IsOver = tableRows.Any(r => r.Cells[i].IsOver),
            MilestoneIds = tableRows.SelectMany(r => r.Cells[i].MilestoneIds).ToList(),
        }).ToList();

        return new RoadmapLoadData
        {
            Threshold = threshold, UsesSystemThreshold = setting < 1, AllMilestones = all,
            RangeFrom = range.From, RangeTo = range.To,
            Months = monthTotals,
            Rows = tableRows,
            Total = monthTotals.Sum(m => m.Total),
            Milestones = counted.Select(m => PortfolioRefs.Milestone(data, m, byId)).ToList(),
        };
    }
}

// ── roadmap.watch-list ───────────────────────────────────────────────────────

public sealed class RoadmapWatchListProvider : RoadmapWidgetProvider<RoadmapWatchListData>
{
    public RoadmapWatchListProvider() { }

    public RoadmapWatchListProvider(IWorkCalendarService calendars, IOptions<PortfolioOptions> options) : base(calendars, options) { }

    public override string Key => "roadmap.watch-list";

    protected override async Task<RoadmapWatchListData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        data = (await WithScenarioAsync(data, c, ct)).Data;   // W-7: without a scenario, data itself
        var rules = c.Settings.Choices(WidgetCatalog.RoadmapRulesOn.Name).ToList();
        var slackDays = c.Settings.Int(WidgetCatalog.RoadmapSlackDays.Name);
        var maxProjects = c.Settings.Int(WidgetCatalog.RoadmapMaxProjects.Name);
        var setting = c.Settings.Int(WidgetCatalog.RoadmapThreshold.Name);
        var threshold = RoadmapRules.Threshold(setting, SystemLoadThreshold);
        var maxFindings = c.Settings.Int(WidgetCatalog.RoadmapMaxFindings.Name);

        var range = LoadMonths(data);
        var today = DateOnly.FromDateTime(data.AsOf);
        var horizonEnd = range.To;
        var rows = RoadmapRows(data);
        var byId = rows.ToDictionary(r => r.Id);
        string? DepartmentOf(PortfolioProjectRow p) => PortfolioRefs.DepartmentKey(data, p.DepartmentId);

        var findings = new List<RoadmapRules.Finding>();
        var dependencies = new Dictionary<Guid, RoadmapDependency>();
        var periods = new Dictionary<Guid, RoadmapPeriodRow>();
        if (rows.Count > 0 && rules.Count > 0)
        {
            var calendars = await CalendarsAsync(rows.Select(r => r.WorkspaceId), ct);
            Guid CalendarOf(Guid projectId) => calendars[byId[projectId].WorkspaceId].Id;
            var needsPeriods = rules.Contains(RoadmapRules.RulePeakMonth) || rules.Contains(RoadmapRules.RuleGateInFreeze);
            if (needsPeriods)
                foreach (var p in await PeriodsAsync(calendars, today, horizonEnd.AddDays(RoadmapRules.FreezeAfterDays), c, ct))
                    periods[p.Id] = p;
            var periodInputs = periods.Values
                .Select(p => new RoadmapRules.PeriodInput(p.Id, p.StartDate, p.EndDate, p.Kind, p.WorkCalendarId)).ToList();

            var gates = data.Milestones
                .Where(m => byId.ContainsKey(m.ProjectId))
                .Select(m => new RoadmapRules.GateInput(m.Id, m.ProjectId, DepartmentOf(byId[m.ProjectId]), CalendarOf(m.ProjectId),
                    (MilestoneStatus)m.Status, m.IsGate, m.IsGeneral, m.PlannedDueDate))
                .ToList();

            if (rules.Contains(RoadmapRules.RulePeakMonth))
            {
                var months = RoadmapRules.MonthsOf(range);
                var (cells, _) = Load(data, byId, range, months, allMilestones: false);
                var milestoneProject = data.Milestones.ToDictionary(m => m.Id, m => m.ProjectId);
                findings.AddRange(RoadmapRules.PeakMonths(
                    cells.Select(x => new RoadmapRules.PeakCell(x.Key.Department, x.Key.Month, x.Value,
                        x.Value.Select(id => CalendarOf(milestoneProject[id])).ToHashSet())),
                    threshold, periodInputs));
            }
            if (rules.Contains(RoadmapRules.RuleTightDependency))
            {
                foreach (var (dto, input) in await DependenciesAsync(data, byId, calendars, c, ct))
                {
                    dependencies[dto.Id] = dto;
                    findings.AddRange(RoadmapRules.TightDependencies([input], slackDays, today, horizonEnd));
                }
            }
            if (rules.Contains(RoadmapRules.RuleGateCluster))
                findings.AddRange(RoadmapRules.GateClusters(gates, today, horizonEnd));
            if (rules.Contains(RoadmapRules.RuleDepartmentLoad))
                findings.AddRange(RoadmapRules.DepartmentLoad(
                    rows.Where(p => RoadmapRules.CountsForDepartmentLoad((ProjectStatus)p.Status))
                        .Select(p => new RoadmapRules.ProjectSpanInput(p.Id, DepartmentOf(p), p.PlannedStartDate, p.PlannedEndDate)),
                    RoadmapRules.QuartersOf(data.AsOf, horizonEnd), maxProjects));
            if (rules.Contains(RoadmapRules.RuleGateInFreeze))
                findings.AddRange(RoadmapRules.GatesInFreeze(gates, periodInputs, today, horizonEnd));
        }

        var ordered = RoadmapRules.Ordered(findings);
        var milestones = data.Milestones.Where(m => byId.ContainsKey(m.ProjectId)).ToDictionary(m => m.Id);
        var departmentNames = rows.Select(p => (Key: DepartmentOf(p), Name: PortfolioRefs.DepartmentName(data, p.DepartmentId)))
            .Where(x => x.Key is not null).DistinctBy(x => x.Key).ToDictionary(x => x.Key!, x => x.Name);

        return new RoadmapWatchListData
        {
            Rules = rules, SlackDays = slackDays, MaxProjects = maxProjects,
            Threshold = threshold, UsesSystemThreshold = setting < 1, MaxFindings = maxFindings,
            HorizonFrom = today, HorizonTo = horizonEnd,
            Total = ordered.Count,
            Findings = ordered.Take(maxFindings).Select(f => new RoadmapFinding
            {
                Rule = f.Rule, Severity = f.Severity, Date = f.Date,
                DepartmentKey = f.DepartmentKey,
                DepartmentName = f.DepartmentKey is null ? null : departmentNames.GetValueOrDefault(f.DepartmentKey),
                From = f.From, To = f.To, Count = f.Count, Limit = f.Limit,
                Projects = (f.ProjectIds ?? []).Distinct().Select(id => PortfolioRefs.Project(data, byId[id])).ToList(),
                Milestones = (f.MilestoneIds ?? []).Select(id => PortfolioRefs.Milestone(data, milestones[id], byId)).ToList(),
                Period = f.PeriodId is { } pid ? PeriodDto(periods[pid]) : null,
                Dependency = f.DependencyId is { } did ? dependencies[did] : null,
            }).ToList(),
        };
    }
}
