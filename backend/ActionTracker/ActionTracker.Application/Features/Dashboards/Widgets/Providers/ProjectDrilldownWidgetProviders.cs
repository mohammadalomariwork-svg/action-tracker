using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Snapshots;
using ActionTracker.Application.Common.Extensions;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards.Widgets.Providers;

// WO-2026-12 W-3 — the project drill-down widgets (Appendix A "Project"). Each is a portfolio widget: it reads the F-6 row
// set of the request's office, already narrowed to what the viewer sees, the widget's links and the dashboard context —
// whose project (F-8 `projectId`) is the one shown. A project that is not in the set (unknown, hidden, outside the office
// or the other context values) is answered with one sentence and nothing of it, exactly like a made-up id.

/// <summary>The shared frame: which project, then its figures — only for a project of the row set.</summary>
public abstract class ProjectWidgetProvider<TData> : PortfolioWidgetProvider<TData>
    where TData : ProjectWidgetData, new()
{
    protected sealed override async Task<TData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var asked = data.Filter.ProjectId;
        var row = asked is { } id ? data.Projects.FirstOrDefault(p => p.Id == id) : null;
        var state = ProjectWidgetRules.ProjectState(asked, row is not null);
        var dto = state switch
        {
            ProjectWidgetRules.ProjectShown  => await BuildProjectAsync(data, row!, c, ct),
            ProjectWidgetRules.ChooseProject => await BuildWithoutProjectAsync(data, c, ct),
            _                                => new TData(),
        };
        dto.ProjectState = state;
        dto.ProjectMessage = ProjectWidgetRules.ProjectMessage(state);
        dto.Project = row is null ? null : ProjectRefs.Project(data, row);
        return dto;
    }

    /// <summary>The widget for the project of the context, a row of the set.</summary>
    protected abstract Task<TData> BuildProjectAsync(PortfolioData data, PortfolioProjectRow project, WidgetDataContext c, CancellationToken ct);

    /// <summary>Without a project in the context: nothing but the sentence asking for one (<c>project.decisions</c> lists the office instead).</summary>
    protected virtual Task<TData> BuildWithoutProjectAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct) =>
        Task.FromResult(new TData());
}

/// <summary>How the W-3 providers turn a row of the set into the widgets' rows.</summary>
internal static class ProjectRefs
{
    public static ProjectWidgetProject Project(PortfolioData data, PortfolioProjectRow p) => new()
    {
        Id = p.Id, Code = p.Code, Name = p.Name, Status = p.Status, StatusLabel = p.StatusLabel, Rag = p.Rag,
        DepartmentKey = PortfolioRefs.DepartmentKey(data, p.DepartmentId),
        DepartmentName = PortfolioRefs.DepartmentName(data, p.DepartmentId),
    };

    /// <summary>
    /// The project's milestones the widget lists (<see cref="ProjectWidgetRules.IsListed"/>), by planned due date. Without
    /// <paramref name="keyOnly"/> they are exactly the milestones the row's <c>MilestonesTotal</c> counts.
    /// </summary>
    public static List<ProjectMilestoneRow> Milestones(
        PortfolioData data, PortfolioProjectRow project, IReadOnlyDictionary<Guid, ProjectPhase?>? phases, bool keyOnly) =>
        data.Milestones
            .Where(m => m.ProjectId == project.Id
                && ProjectWidgetRules.IsListed((MilestoneStatus)m.Status, m.IsGate, m.IsKeyMilestone, keyOnly))
            .OrderBy(m => m.PlannedDueDate).ThenBy(m => m.Code, StringComparer.Ordinal).ThenBy(m => m.Id)
            .Select(m => new ProjectMilestoneRow
            {
                Id = m.Id, Code = m.Code, Name = m.Name,
                PhaseLabel = phases is not null && phases.TryGetValue(m.Id, out var phase) && phase is { } ph ? ph.GetDescription() : null,
                IsGate = m.IsGate, IsKeyMilestone = m.IsKeyMilestone, IsGeneral = m.IsGeneral,
                Status = m.Status, StatusLabel = m.StatusLabel, Completion = m.Completion,
                PlannedDueDate = m.PlannedDueDate, BaselineDueDate = m.BaselineDueDate, ActualCompletionDate = m.ActualCompletionDate,
                AddedAfterApproval = project.HasBaseline && m.BaselineDueDate is null,
                Forecast = m.Forecast, ForecastLabel = m.ForecastLabel, VarianceWorkingDays = m.VarianceWorkingDays,
            })
            .ToList();
}

// ── project.header ───────────────────────────────────────────────────────────

public sealed class ProjectHeaderProvider : ProjectWidgetProvider<ProjectHeaderData>
{
    public override string Key => "project.header";

    protected override async Task<ProjectHeaderData> BuildProjectAsync(
        PortfolioData data, PortfolioProjectRow p, WidgetDataContext c, CancellationToken ct)
    {
        var facts = await c.Sources.ProjectFactsAsync(p.Id, ct);
        return new ProjectHeaderData
        {
            Buttons = c.Settings.Choices(WidgetCatalog.HeaderButtons.Name).ToList(),
            ObjectiveId = facts?.ObjectiveId, ObjectiveCode = facts?.ObjectiveCode, ObjectiveName = facts?.ObjectiveName,
            PlannedEndDate = p.PlannedEndDate, BaselineEndDate = p.BaselineEndDate, VarianceWorkingDays = p.VarianceWorkingDays,
            LastStatusUpdateAt = p.LastStatusUpdateAt, LastReportDate = p.LastReportDate,
            DaysSinceStatusUpdate = p.DaysSinceStatusUpdate, IsStale = p.IsStale,
            StaleDays = facts is null ? null
                : ProjectWidgetRules.StaleDays(p.IsStale, p.LastStatusUpdateAt, p.ActualStartDate, facts.CreatedAt, data.AsOf),
            CanRequestStatusUpdate = facts?.CanRequestStatusUpdate == true,
            CanManageItems = facts?.CanManageItems == true,
        };
    }
}

// ── project.stats ────────────────────────────────────────────────────────────

public sealed class ProjectStatsProvider : ProjectWidgetProvider<ProjectStatsData>
{
    public override string Key => "project.stats";

    protected override async Task<ProjectStatsData> BuildProjectAsync(
        PortfolioData data, PortfolioProjectRow p, WidgetDataContext c, CancellationToken ct)
    {
        var facts = await c.Sources.ProjectFactsAsync(p.Id, ct);
        var vsPlan = PortfolioWidgetRules.DoneVsPlan([(p.PercentComplete, p.PlannedPercent)]);
        var forecast = ProjectWidgetRules.Forecast(
            (ProjectStatus)p.Status, p.PlannedEndDate, p.VarianceWorkingDays, p.ActualEndDate, p.FinishVarianceWorkingDays);
        return new ProjectStatsData
        {
            Tiles = c.Settings.Choices(WidgetCatalog.ProjectStatsTiles.Name).ToList(),
            ActionsDone = p.PercentComplete, PlannedPercent = p.PlannedPercent, GapPoints = vsPlan.GapPoints,
            Completion = p.TimeCompletion,
            LastStatusUpdateAt = p.LastStatusUpdateAt, DaysSinceStatusUpdate = p.DaysSinceStatusUpdate, IsStale = p.IsStale,
            StaleDays = facts is null ? null
                : ProjectWidgetRules.StaleDays(p.IsStale, p.LastStatusUpdateAt, p.ActualStartDate, facts.CreatedAt, data.AsOf),
            ForecastDate = forecast.Date, ForecastVarianceWorkingDays = forecast.VarianceWorkingDays,
            ForecastIsActual = forecast.IsActual, BaselineEndDate = p.BaselineEndDate,
            MilestonesTotal = p.MilestonesTotal, MilestonesDone = p.MilestonesDone,
            MilestonesLate = p.MilestonesLate, MilestonesAtRisk = p.MilestonesAtRisk,
            ActionsOpen = p.ActionsOpen, ActionsOverdue = p.ActionsOverdue,
            ActiveRisks = p.ActiveRisks, ActiveIssues = p.ActiveIssues,
            HighRisks = PortfolioWidgetRules.HighRisks(p.ActiveCritical, p.ActiveHigh),
            Milestones = ProjectRefs.Milestones(data, p, facts?.Phases, keyOnly: false),
        };
    }
}

// ── project.milestones ───────────────────────────────────────────────────────

public sealed class ProjectMilestonesProvider : ProjectWidgetProvider<ProjectMilestoneTableData>
{
    public override string Key => "project.milestones";

    protected override async Task<ProjectMilestoneTableData> BuildProjectAsync(
        PortfolioData data, PortfolioProjectRow p, WidgetDataContext c, CancellationToken ct)
    {
        var keyOnly = c.Settings.Bool(WidgetCatalog.KeyMilestonesOnly.Name);
        var showPhase = c.Settings.Bool(WidgetCatalog.PhaseColumn.Name);
        var phases = showPhase ? (await c.Sources.ProjectFactsAsync(p.Id, ct))?.Phases : null;
        return new ProjectMilestoneTableData
        {
            KeyOnly = keyOnly, ShowPhase = showPhase, HasBaseline = p.HasBaseline,
            Milestones = ProjectRefs.Milestones(data, p, phases, keyOnly),
        };
    }
}

// ── project.progress-history ─────────────────────────────────────────────────

public sealed class ProjectProgressHistoryProvider : ProjectWidgetProvider<ProjectProgressHistoryData>
{
    public override string Key => "project.progress-history";

    protected override async Task<ProjectProgressHistoryData> BuildProjectAsync(
        PortfolioData data, PortfolioProjectRow p, WidgetDataContext c, CancellationToken ct)
    {
        var weeks = c.Settings.Int(WidgetCatalog.Weeks.Name);
        // Through the reader (F-7) over the widget's covered scope: a hidden project has no history.
        var history = await c.Sources.ProjectHistoryAsync(p.Id, weeks, ct);
        var to = history?.To ?? SnapshotRules.WeekEnding(data.AsOf);
        var from = history?.From ?? SnapshotRules.HistoryFrom(data.AsOf, weeks);
        var recorded = (history?.Weeks ?? new List<ProjectSnapshotDto>()).ToDictionary(w => w.SnapshotDate);

        var points = ProjectWidgetRules.WeekEndings(from, to).Select(week =>
            week == to
                // The current week: today's figures, in place of a row the job may have written earlier this week.
                ? new ProjectHistoryWeek { WeekEnding = week, Live = true, ActionsDone = p.PercentComplete, PlannedPercent = p.PlannedPercent, Rag = p.Rag }
                : recorded.TryGetValue(week, out var s)
                    ? new ProjectHistoryWeek { WeekEnding = week, Recorded = true, ActionsDone = s.PercentComplete, PlannedPercent = s.PlannedPercent, Rag = s.Rag }
                    : new ProjectHistoryWeek { WeekEnding = week })
            .ToList();

        return new ProjectProgressHistoryData
        {
            Weeks = weeks, From = from, To = to,
            HistoryStartsOn = ProjectWidgetRules.HistoryStartsNote(history?.HistoryStartsOn, from, to),
            Points = points,
        };
    }
}

// ── project.decisions ────────────────────────────────────────────────────────

public sealed class ProjectDecisionsProvider : ProjectWidgetProvider<ProjectDecisionsData>
{
    public override string Key => "project.decisions";

    protected override Task<ProjectDecisionsData> BuildProjectAsync(
        PortfolioData data, PortfolioProjectRow p, WidgetDataContext c, CancellationToken ct) =>
        BuildAsync(data, [p], acrossPortfolio: false, c, ct);

    /// <summary>Without a project: the projects <c>portfolio.stats</c>' "Decisions pending" counts (Active and On Hold).</summary>
    protected override Task<ProjectDecisionsData> BuildWithoutProjectAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct) =>
        BuildAsync(data, PortfolioRefs.WithRag(data), acrossPortfolio: true, c, ct);

    private static async Task<ProjectDecisionsData> BuildAsync(
        PortfolioData data, IReadOnlyCollection<PortfolioProjectRow> projects, bool acrossPortfolio, WidgetDataContext c, CancellationToken ct)
    {
        var onlyMine = c.Settings.Bool(WidgetCatalog.OnlyMine.Name);
        var byId = projects.ToDictionary(p => p.Id);
        var today = data.AsOf;
        var rows = (await c.Sources.PendingDecisionsAsync(byId.Keys.ToList(), ct))
            .Where(d => byId.ContainsKey(d.ProjectId) && (!onlyMine || d.IsMine))
            .OrderBy(d => d.RaisedAt).ThenBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Id)
            .Select(d =>
            {
                var project = byId[d.ProjectId];
                return new ProjectDecisionRow
                {
                    Id = d.Id, Code = d.Code, Title = d.Title, ProjectId = d.ProjectId,
                    ProjectCode = project.Code, ProjectName = project.Name,
                    RaisedAt = d.RaisedAt, DaysPending = DecisionRules.DaysPending(d.RaisedAt, today),
                    ImpactIfLate = d.ImpactIfLate, NeededByDate = d.NeededByDate,
                    IsOld = DecisionRules.IsOld(d.Status, d.RaisedAt, today, data.DecisionOldAfterDays),
                    IsOverdue = DecisionRules.IsOverdue(d.Status, d.NeededByDate, today),
                    OwnerName = d.OwnerName, IsMine = d.IsMine, CanDecide = d.CanDecide,
                };
            })
            .ToList();
        return new ProjectDecisionsData
        {
            OnlyMine = onlyMine, AcrossPortfolio = acrossPortfolio, DecisionOldAfterDays = data.DecisionOldAfterDays,
            Total = rows.Count, Old = rows.Count(d => d.IsOld), Overdue = rows.Count(d => d.IsOverdue),
            Decisions = rows,
        };
    }
}

// ── project.risks-issues ─────────────────────────────────────────────────────

public sealed class ProjectRisksIssuesProvider : ProjectWidgetProvider<ProjectRisksIssuesData>
{
    public override string Key => "project.risks-issues";

    protected override async Task<ProjectRisksIssuesData> BuildProjectAsync(
        PortfolioData data, PortfolioProjectRow p, WidgetDataContext c, CancellationToken ct)
    {
        var kinds = c.Settings.Choices(WidgetCatalog.RiskKinds.Name).ToList();
        // The risks.top-open source and order (no second ranking), one project.
        var rows = (await c.Sources.ProjectRisksAsync(p, ct)).Where(r => ProjectWidgetRules.KindListed(r.Kind, kinds)).ToList();
        return new ProjectRisksIssuesData
        {
            Kinds = kinds, Total = rows.Count,
            Risks = rows.Count(r => r.Kind == ProjectWidgetRules.KindRisk),
            Issues = rows.Count(r => r.Kind == ProjectWidgetRules.KindIssue),
            Rows = rows,
        };
    }
}

// ── project.latest-status ────────────────────────────────────────────────────

public sealed class ProjectLatestStatusProvider : ProjectWidgetProvider<ProjectLatestStatusData>
{
    public override string Key => "project.latest-status";

    protected override async Task<ProjectLatestStatusData> BuildProjectAsync(
        PortfolioData data, PortfolioProjectRow p, WidgetDataContext c, CancellationToken ct)
    {
        var facts = await c.Sources.ProjectFactsAsync(p.Id, ct);
        return new ProjectLatestStatusData
        {
            Lines = c.Settings.Int(WidgetCatalog.StatusLines.Name),
            UpdateId = facts?.UpdateId, ReportDate = facts?.ReportDate, SubmittedAt = facts?.SubmittedAt,
            AuthorName = facts?.AuthorName, Done = facts?.Done, Next = facts?.Next, Blockers = facts?.Blockers,
            HeadlineIssue = facts?.HeadlineIssue, AskOfSponsor = facts?.AskOfSponsor,
            IsWatched = StatusUpdateRules.IsWatched((ProjectStatus)p.Status),
            DaysSinceStatusUpdate = p.DaysSinceStatusUpdate, IsStale = p.IsStale,
            StaleDays = facts is null ? null
                : ProjectWidgetRules.StaleDays(p.IsStale, p.LastStatusUpdateAt, p.ActualStartDate, facts.CreatedAt, data.AsOf),
            LastRequestAt = facts?.LastRequestAt, LastRequestedByName = facts?.LastRequestedByName,
        };
    }
}
