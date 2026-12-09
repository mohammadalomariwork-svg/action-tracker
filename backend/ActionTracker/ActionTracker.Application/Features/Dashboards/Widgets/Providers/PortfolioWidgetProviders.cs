using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Snapshots;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards.Widgets.Providers;

// WO-2026-12 W-1 — the portfolio overview widgets (Appendix A). Each is a portfolio widget (IPortfolioWidgetProvider): it
// reads the F-6 row set of the request's office through IWidgetSources.PortfolioDataAsync — already narrowed to what the
// viewer sees, the widget's links and the dashboard context — and slices it with PortfolioWidgetRules. A project the
// viewer cannot see is in no row of the set, so it is in no figure here.

/// <summary>The shared frame: the portfolio's state, office and period; figures only for a Ready office.</summary>
public abstract class PortfolioWidgetProvider<TData> : WidgetDataProvider<TData>, IPortfolioWidgetProvider
    where TData : PortfolioWidgetData, new()
{
    public sealed override async Task<TData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var data = await c.Sources.PortfolioDataAsync(null, ct);
        var dto = data.State == PortfolioStates.Ready ? await BuildAsync(data, c, ct) : new TData();
        dto.State = data.State;
        dto.Message = data.Message;
        dto.OfficeWorkspaceId = data.Office?.WorkspaceId;
        dto.OfficeTitle = data.Office?.Title;
        dto.HasDepartments = data.Office?.HasOrgUnit == true;
        dto.AsOf = data.AsOf;
        dto.PeriodFrom = data.PeriodFrom;
        dto.PeriodTo = data.PeriodTo;
        return dto;
    }

    protected abstract Task<TData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct);
}

/// <summary>How the W-1 providers turn rows of the set into the widgets' rows.</summary>
internal static class PortfolioRefs
{
    /// <summary>The projects every W-1 project figure counts: those with a RAG (Active and On Hold), in the set's order.</summary>
    public static List<PortfolioProjectRow> WithRag(PortfolioData data) => data.Projects.Where(p => p.Rag is not null).ToList();

    /// <summary>The department tab's key of a department id (null = Other); null when the office has no org unit.</summary>
    public static string? DepartmentKey(PortfolioData data, Guid? departmentId) =>
        data.Office?.HasOrgUnit == true ? departmentId?.ToString() ?? DashboardContextRules.OtherDepartment : null;

    public static string? DepartmentName(PortfolioData data, Guid? departmentId) =>
        data.Office?.HasOrgUnit != true ? null
        : departmentId is null ? data.Office.Title
        : data.Departments.FirstOrDefault(d => d.Id == departmentId)?.Name
          ?? data.Projects.FirstOrDefault(p => p.DepartmentId == departmentId)?.DepartmentName;

    public static PortfolioProjectRef Project(PortfolioData data, PortfolioProjectRow p) => new()
    {
        Id = p.Id, Code = p.Code, Name = p.Name,
        DepartmentKey = DepartmentKey(data, p.DepartmentId), DepartmentName = DepartmentName(data, p.DepartmentId),
        ProjectType = p.ProjectType, TypeLabel = p.TypeLabel, ClassificationName = p.InternalClassificationName,
        StatusLabel = p.StatusLabel, Rag = p.Rag ?? string.Empty,
        ActionsDone = p.PercentComplete, PlannedPercent = p.PlannedPercent, VarianceWorkingDays = p.VarianceWorkingDays,
        IsBehindSchedule = PortfolioWidgetRules.IsBehindSchedule(p.VarianceWorkingDays), PlannedEndDate = p.PlannedEndDate,
        DecisionsPending = p.DecisionsPending, DecisionsOld = p.DecisionsOld,
        HighRisks = PortfolioWidgetRules.HighRisks(p.ActiveCritical, p.ActiveHigh),
    };

    public static PortfolioMilestoneRef Milestone(
        PortfolioData data, PortfolioMilestoneRow m, IReadOnlyDictionary<Guid, PortfolioProjectRow> projects)
    {
        var status = (MilestoneStatus)m.Status;
        var period = new PortfolioPeriod(data.PeriodFrom, data.PeriodTo);
        var project = projects[m.ProjectId];
        return new PortfolioMilestoneRef
        {
            Id = m.Id, Code = m.Code, Name = m.Name, ProjectId = m.ProjectId, ProjectCode = project.Code, ProjectName = project.Name,
            DepartmentKey = DepartmentKey(data, m.DepartmentId), DepartmentName = DepartmentName(data, m.DepartmentId),
            PlannedDueDate = m.PlannedDueDate, BaselineDueDate = m.BaselineDueDate, Forecast = m.Forecast,
            ForecastLabel = m.ForecastLabel, VarianceWorkingDays = m.VarianceWorkingDays, IsGate = m.IsGate,
            IsKeyMilestone = m.IsKeyMilestone,
            DueInPeriod = PortfolioWidgetRules.IsBaselineDueIn(status, m.BaselineDueDate, period),
            OnTimeInPeriod = PortfolioWidgetRules.IsOnTimeAgainstBaseline(
                status, m.PlannedDueDate, m.BaselineDueDate, m.ActualCompletionDate, period, data.AsOf),
            Next30 = PortfolioRules.IsDueSoon(status, m.PlannedDueDate, data.AsOf),
            Overdue = m.Forecast == PortfolioRules.ForecastOverdue,
        };
    }

    /// <summary>The milestones of <paramref name="projects"/> that sit behind a milestone figure (any flag set).</summary>
    public static List<PortfolioMilestoneRef> FlaggedMilestones(PortfolioData data, IReadOnlyCollection<PortfolioProjectRow> projects)
    {
        var byId = projects.ToDictionary(p => p.Id);
        return data.Milestones
            .Where(m => byId.ContainsKey(m.ProjectId))
            .Select(m => Milestone(data, m, byId))
            .Where(m => m.DueInPeriod || m.Next30 || m.Overdue)
            .ToList();
    }

    public static PortfolioWidgetRules.DoneVsPlanFigures DoneVsPlan(IEnumerable<PortfolioProjectRow> projects) =>
        PortfolioWidgetRules.DoneVsPlan(projects.Select(p => (p.PercentComplete, p.PlannedPercent)).ToList());
}

// ── portfolio.stats ──────────────────────────────────────────────────────────

public sealed class PortfolioStatsProvider : PortfolioWidgetProvider<PortfolioStatsData>
{
    public override string Key => "portfolio.stats";

    protected override Task<PortfolioStatsData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var rag = PortfolioRefs.WithRag(data);
        var milestones = PortfolioRefs.FlaggedMilestones(data, rag);
        var due = milestones.Count(m => m.DueInPeriod);
        var onTime = milestones.Count(m => m.OnTimeInPeriod);
        var doneVsPlan = PortfolioRefs.DoneVsPlan(rag);
        var office = data.OfficeActions;
        return Task.FromResult(new PortfolioStatsData
        {
            Tiles = c.Settings.Choices(WidgetCatalog.StatsTiles.Name).ToList(),
            ActiveProjects = rag.Count,
            Strategic = rag.Count(p => p.ProjectType == (int)ProjectType.Strategic),
            Operational = rag.Count(p => p.ProjectType == (int)ProjectType.Operational),
            Green = rag.Count(p => p.Rag == PortfolioRules.RagGreen),
            Amber = rag.Count(p => p.Rag == PortfolioRules.RagAmber),
            Red = rag.Count(p => p.Rag == PortfolioRules.RagRed),
            MilestonesDueInPeriod = due,
            MilestonesOnTimeInPeriod = onTime,
            MilestonesOnTimePercent = PortfolioWidgetRules.Percent(onTime, due),
            BehindSchedule = rag.Count(p => PortfolioWidgetRules.IsBehindSchedule(p.VarianceWorkingDays)),
            Compared = doneVsPlan.Compared, WithoutBaseline = doneVsPlan.WithoutBaseline,
            ActionsDone = doneVsPlan.Done, Plan = doneVsPlan.Plan, GapPoints = doneVsPlan.GapPoints,
            MilestonesNext30 = milestones.Count(m => m.Next30),
            MilestonesOverdue = milestones.Count(m => m.Overdue),
            OfficeActionsOpen = office.Count(a => a.IsOpen),
            OfficeActionsOverdue = office.Count(a => a.IsOverdue),
            OfficeActionsDueThisWeek = office.Count(a => PortfolioWidgetRules.IsDueThisWeek((ActionStatus)a.Status, a.DueDate, data.AsOf)),
            DecisionsPending = rag.Sum(p => p.DecisionsPending),
            DecisionsOld = rag.Sum(p => p.DecisionsOld),
            DecisionOldAfterDays = data.DecisionOldAfterDays,
            HighRisks = rag.Sum(p => PortfolioWidgetRules.HighRisks(p.ActiveCritical, p.ActiveHigh)),
            Projects = rag.Select(p => PortfolioRefs.Project(data, p)).ToList(),
            Milestones = milestones,
        });
    }
}

// ── portfolio.department-health ──────────────────────────────────────────────

public sealed class PortfolioDepartmentHealthProvider : PortfolioWidgetProvider<PortfolioDepartmentHealthData>
{
    public override string Key => "portfolio.department-health";

    protected override async Task<PortfolioDepartmentHealthData> BuildAsync(
        PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var showOther = c.Settings.Bool(WidgetCatalog.ShowOther.Name);
        // The departments of the filter's tabs: those holding a project the viewer sees (F-8), "Other" by the setting.
        var departments = data.Departments.Where(d => d.ProjectCount > 0 && (showOther || d.Id is not null)).ToList();
        var listed = departments.Select(d => d.Id).ToHashSet();
        var rag = PortfolioRefs.WithRag(data).Where(p => listed.Contains(p.DepartmentId)).ToList();
        IReadOnlyDictionary<Guid, ProjectSnapshotDto> previous = rag.Count == 0
            ? new Dictionary<Guid, ProjectSnapshotDto>()
            : await c.Sources.PreviousWeekAsync(rag.Select(p => p.Id).ToList(), ct);

        var rows = departments.Select(d =>
        {
            var mine = rag.Where(p => p.DepartmentId == d.Id).ToList();
            var doneVsPlan = PortfolioRefs.DoneVsPlan(mine);
            var tracked = mine.Where(p => previous.ContainsKey(p.Id)).ToList();
            var trend = tracked.Count == 0
                ? PortfolioRules.TrendNone
                : PortfolioWidgetRules.DepartmentTrend(
                    tracked.Count(p => previous[p.Id].Rag == PortfolioRules.RagRed),
                    PortfolioWidgetRules.DaysBehind(tracked.Select(p => previous[p.Id].VarianceWorkingDays)),
                    tracked.Count(p => p.Rag == PortfolioRules.RagRed),
                    PortfolioWidgetRules.DaysBehind(tracked.Select(p => p.VarianceWorkingDays)));
            return new PortfolioDepartmentHealthRow
            {
                Key = d.Id?.ToString() ?? DashboardContextRules.OtherDepartment, Name = d.Name, IsOther = d.Id is null,
                HeadName = d.HeadName, UnderWay = d.UnderWayCount, Strategic = d.StrategicCount, Operational = d.OperationalCount,
                Red = d.RagRed, Amber = d.RagAmber, Green = d.RagGreen,
                Compared = doneVsPlan.Compared, ActionsDone = doneVsPlan.Done, Plan = doneVsPlan.Plan, GapPoints = doneVsPlan.GapPoints,
                MilestonesNext30 = d.MilestonesDueSoon, MilestonesOverdue = d.MilestonesOverdue,
                OfficeActionsOpen = d.OfficeActionsOpen, OfficeActionsOverdue = d.OfficeActionsOverdue,
                Trend = trend, TrendLabel = PortfolioWidgetRules.TrendLabel(trend),
            };
        }).ToList();

        return new PortfolioDepartmentHealthData
        {
            Columns = c.Settings.Choices(WidgetCatalog.DepartmentHealthColumns.Name).ToList(),
            Departments = rows,
            Projects = rag.Select(p => PortfolioRefs.Project(data, p)).ToList(),
            Milestones = PortfolioRefs.FlaggedMilestones(data, rag).Where(m => m.Next30 || m.Overdue).ToList(),
        };
    }
}

// ── portfolio.attention ──────────────────────────────────────────────────────

public sealed class PortfolioAttentionProvider : PortfolioWidgetProvider<PortfolioAttentionData>
{
    public override string Key => "portfolio.attention";

    protected override Task<PortfolioAttentionData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var includeAmber = c.Settings.Bool(WidgetCatalog.IncludeAmber.Name);
        var overdueMilestones = data.Milestones
            .Where(m => m.Forecast == PortfolioRules.ForecastOverdue)
            .GroupBy(m => m.ProjectId)
            .ToDictionary(g => g.Key, g => g.Count());
        var rows = data.Projects
            .Where(p => PortfolioWidgetRules.NeedsAttention(p.Rag, includeAmber))
            .OrderBy(p => PortfolioWidgetRules.AttentionOrder(p.Rag, p.VarianceWorkingDays))
            .ThenBy(p => p.PlannedEndDate).ThenBy(p => p.Code, StringComparer.Ordinal).ThenBy(p => p.Id)
            .Select(p =>
            {
                var rule = PortfolioWidgetRules.RuleWords(p.Rag, p.RagHealth, p.VarianceWorkingDays,
                    new HealthThresholds(p.AmberFromWorkingDays, p.RedAboveWorkingDays), p.ActionsOverdue,
                    overdueMilestones.GetValueOrDefault(p.Id));
                var issue = PortfolioWidgetRules.Issue(p.HeadlineIssue, p.TopRisk?.Title, rule);
                var ask = PortfolioWidgetRules.Ask(p.OldestPendingDecision?.Title, p.AskOfSponsor);
                return new PortfolioAttentionRow
                {
                    Project = PortfolioRefs.Project(data, p),
                    IssueSource = issue.Source, Issue = issue.Text,
                    AskSource = ask.Source, Ask = ask.Text,
                    AskDecisionId = ask.Source == PortfolioWidgetRules.AskFromDecision ? p.OldestPendingDecision!.Id : null,
                    IsStale = p.IsStale,
                };
            })
            .ToList();
        return Task.FromResult(new PortfolioAttentionData { IncludeAmber = includeAmber, Rows = rows, Total = rows.Count });
    }
}

// ── office.actions-by-department ─────────────────────────────────────────────

public sealed class OfficeActionsByDepartmentProvider : PortfolioWidgetProvider<OfficeActionsByDepartmentData>
{
    public override string Key => "office.actions-by-department";

    protected override Task<OfficeActionsByDepartmentData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var days = c.Settings.Int(WidgetCatalog.PeriodDays.Name);
        var today = data.AsOf;
        var from = StaffPerformanceRules.PeriodStart(days, today);
        var reliable = c.Sources.ActualDatesReliableFrom;

        OfficeActionsDepartmentRow Row(string? key, string name, bool isOther, bool isTab, IReadOnlyCollection<PortfolioOfficeActionRow> items)
        {
            var onTime = items.Count(a => PortfolioWidgetRules.IsClosedOnTime(
                (ActionStatus)a.Status, a.DueDate, a.ActualEndDate, a.HasAssignee, from, reliable));
            var late = items.Count(a => PortfolioWidgetRules.IsClosedLate(
                (ActionStatus)a.Status, a.DueDate, a.ActualEndDate, a.HasAssignee, from, reliable));
            return new OfficeActionsDepartmentRow
            {
                Key = key, Name = name, IsOther = isOther, IsTab = isTab,
                Open = items.Count(a => a.IsOpen),
                Overdue = items.Count(a => a.IsOverdue),
                DueThisWeek = items.Count(a => PortfolioWidgetRules.IsDueThisWeek((ActionStatus)a.Status, a.DueDate, today)),
                ClosedOnTime = onTime, ClosedLate = late, OnTimePercent = StaffPerformanceRules.OnTimeRate(onTime, late),
            };
        }

        var all = data.OfficeActions;
        var rows = data.Office?.HasOrgUnit == true
            ? data.Departments
                .Select(d => (Department: d, Items: all.Where(a => a.DepartmentId == d.Id).ToList()))
                .Where(x => x.Items.Count > 0)
                .Select(x => Row(x.Department.Id?.ToString() ?? DashboardContextRules.OtherDepartment, x.Department.Name,
                    x.Department.Id is null, x.Department.ProjectCount > 0, x.Items))
                .ToList()
            : all.Count == 0
                ? new List<OfficeActionsDepartmentRow>()
                : [Row(null, data.Office?.Title ?? string.Empty, isOther: false, isTab: false, all)];

        var open = all.Where(a => a.IsOpen).ToList();
        return Task.FromResult(new OfficeActionsByDepartmentData
        {
            PeriodDays = days,
            ShowAgeing = c.Settings.Bool(WidgetCatalog.ShowAgeing.Name),
            Departments = rows,
            Total = Row(null, "Total", isOther: false, isTab: false, all),
            Ageing = ActionItemRules.OfficeAgeBuckets
                .Select(b => new OfficeAgeBar
                {
                    Key = b.Key, Label = b.Label,
                    Count = open.Count(a => ActionItemRules.OfficeAgeBucket((ActionStatus)a.Status, a.CreatedAt, today) == b.Key),
                })
                .ToList(),
        });
    }
}

// ── portfolio.type-split ─────────────────────────────────────────────────────

public sealed class PortfolioTypeSplitProvider : PortfolioWidgetProvider<PortfolioTypeSplitData>
{
    public override string Key => "portfolio.type-split";

    protected override Task<PortfolioTypeSplitData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var groupBy = c.Settings.Choice(WidgetCatalog.TypeSplitGroupBy.Name);
        var rag = PortfolioRefs.WithRag(data);

        PortfolioTypeSplitRow Row(string key, string label, string? type, IReadOnlyCollection<PortfolioProjectRow> projects)
        {
            var doneVsPlan = PortfolioRefs.DoneVsPlan(projects);
            return new PortfolioTypeSplitRow
            {
                Key = key, Label = label, ProjectType = type, Projects = projects.Count,
                Red = projects.Count(p => p.Rag == PortfolioRules.RagRed),
                Amber = projects.Count(p => p.Rag == PortfolioRules.RagAmber),
                Green = projects.Count(p => p.Rag == PortfolioRules.RagGreen),
                Compared = doneVsPlan.Compared, ActionsDone = doneVsPlan.Done, Plan = doneVsPlan.Plan, GapPoints = doneVsPlan.GapPoints,
                BehindSchedule = projects.Count(p => PortfolioWidgetRules.IsBehindSchedule(p.VarianceWorkingDays)),
                ProjectIds = projects.Select(p => p.Id).ToList(),
            };
        }

        List<PortfolioTypeSplitRow> rows;
        if (groupBy == WidgetCatalog.GroupByClassification)
        {
            // Classifications belong to one workspace: the same name in two workspaces is two rows, told apart by the workspace.
            var groups = rag.Where(p => p.InternalClassificationId is not null)
                .GroupBy(p => p.InternalClassificationId!.Value)
                .Select(g => (Id: g.Key, Name: g.First().InternalClassificationName ?? string.Empty,
                    Workspace: g.First().WorkspaceTitle, Projects: g.ToList()))
                .ToList();
            var repeated = groups.GroupBy(g => g.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1)
                .Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            rows = groups
                .Select(g => Row(g.Id.ToString(), repeated.Contains(g.Name) ? $"{g.Name} ({g.Workspace})" : g.Name, null, g.Projects))
                .OrderBy(r => r.Label, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Key, StringComparer.Ordinal)
                .ToList();
            var none = rag.Where(p => p.InternalClassificationId is null).ToList();
            if (none.Count > 0) rows.Add(Row("none", "No classification", null, none));
        }
        else
        {
            rows = new[] { ProjectType.Strategic, ProjectType.Operational }
                .Select(t => Row(t.ToString(), t.ToString(), t.ToString(), rag.Where(p => p.ProjectType == (int)t).ToList()))
                .ToList();
        }

        return Task.FromResult(new PortfolioTypeSplitData
        {
            GroupBy = groupBy, Rows = rows, Projects = rag.Select(p => PortfolioRefs.Project(data, p)).ToList(),
        });
    }
}

// ── portfolio.upcoming-gates ─────────────────────────────────────────────────

public sealed class PortfolioUpcomingGatesProvider : PortfolioWidgetProvider<PortfolioUpcomingGatesData>
{
    public override string Key => "portfolio.upcoming-gates";

    protected override Task<PortfolioUpcomingGatesData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var days = c.Settings.Int(WidgetCatalog.GatesDaysAhead.Name);
        var all = c.Settings.Bool(WidgetCatalog.AllMilestones.Name);
        var rag = PortfolioRefs.WithRag(data).ToDictionary(p => p.Id);
        var rows = data.Milestones
            .Where(m => rag.ContainsKey(m.ProjectId)
                        && PortfolioWidgetRules.IsUpcomingGate((MilestoneStatus)m.Status, m.PlannedDueDate, m.IsGate, m.IsKeyMilestone,
                            m.IsGeneral, all, days, data.AsOf))
            .Select(m => PortfolioRefs.Milestone(data, m, rag))
            .OrderBy(m => m.Overdue ? 0 : 1).ThenBy(m => m.PlannedDueDate)
            .ThenBy(m => m.ProjectCode, StringComparer.Ordinal).ThenBy(m => m.Code, StringComparer.Ordinal).ThenBy(m => m.Id)
            .ToList();
        return Task.FromResult(new PortfolioUpcomingGatesData
        {
            DaysAhead = days, AllMilestones = all, Milestones = rows, Total = rows.Count, Overdue = rows.Count(m => m.Overdue),
        });
    }
}
