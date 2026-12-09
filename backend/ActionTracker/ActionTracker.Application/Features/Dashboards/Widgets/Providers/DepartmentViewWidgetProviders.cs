using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards.Widgets.Providers;

// WO-2026-12 W-2 — the department view widgets (Appendix A, slide 4). Portfolio widgets like W-1's
// (PortfolioWidgetProvider<T> : IPortfolioWidgetProvider): each reads the F-6 row set of the request's office — already
// narrowed to what the viewer sees, the widget's links and the dashboard context (the department tab) — and slices it with
// DepartmentViewRules. A project or item the viewer cannot see is in no row of the set, so it is in no figure here.

// ── portfolio.project-table ──────────────────────────────────────────────────

public sealed class PortfolioProjectTableProvider : PortfolioWidgetProvider<ProjectTableData>
{
    public override string Key => "portfolio.project-table";

    protected override Task<ProjectTableData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var include = c.Settings.Bool(WidgetCatalog.IncludeNotStarted.Name);
        var sortBy = c.Settings.Choice(WidgetCatalog.ProjectTableSort.Name);
        var listed = data.Projects.Where(p => DepartmentViewRules.IsListed((ProjectStatus)p.Status, include));
        var rows = DepartmentViewRules.Sort(listed, p => new DepartmentViewRules.TableKey(
                p.Id, p.Code, p.Name, p.Rag, p.VarianceWorkingDays, p.PlannedEndDate, p.LastStatusUpdateAt), sortBy)
            .Select(p => new ProjectTableRow
            {
                Project = PortfolioRefs.Project(data, p),
                Status = p.Status,
                ProjectManagerName = p.ProjectManagerName,
                TimeCompletion = p.TimeCompletion,
                NextMilestone = p.NextMilestone,
                ActionsOpen = p.ActionsOpen, ActionsOverdue = p.ActionsOverdue,
                LastStatusUpdateAt = p.LastStatusUpdateAt, DaysSinceStatusUpdate = p.DaysSinceStatusUpdate, IsStale = p.IsStale,
            })
            .ToList();

        return Task.FromResult(new ProjectTableData
        {
            Columns = c.Settings.Choices(WidgetCatalog.ProjectTableColumns.Name).ToList(),
            SortBy = sortBy,
            IncludeNotStarted = include,
            PageSize = c.Settings.Int(WidgetCatalog.RowsPerPage.Name),
            Rows = rows,
            Total = rows.Count,
        });
    }
}

// ── portfolio.baseline-vs-forecast ───────────────────────────────────────────

public sealed class PortfolioBaselineForecastProvider : PortfolioWidgetProvider<BaselineForecastData>
{
    public override string Key => "portfolio.baseline-vs-forecast";

    protected override Task<BaselineForecastData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var back = c.Settings.Int(WidgetCatalog.MonthsBack.Name);
        var ahead = c.Settings.Int(WidgetCatalog.MonthsAhead.Name);
        var topN = c.Settings.Int("topN");
        var range = DepartmentViewRules.MonthRange(data.AsOf, back, ahead);

        // The projects with a RAG (Active, On Hold), the most working days behind first — the table's "variance" order.
        var ordered = DepartmentViewRules.Sort(PortfolioRefs.WithRag(data), p => new DepartmentViewRules.TableKey(
            p.Id, p.Code, p.Name, p.Rag, p.VarianceWorkingDays, p.PlannedEndDate, p.LastStatusUpdateAt), DepartmentViewRules.SortVariance);

        var rows = ordered.Take(topN).Select(p => new BaselineForecastRow
        {
            Project = PortfolioRefs.Project(data, p),
            HasBaseline = p.BaselineEndDate is not null,
            BaselineStartDate = p.BaselineEndDate is null ? null : p.BaselineStartDate,
            BaselineEndDate = p.BaselineEndDate,
            PlannedStartDate = p.PlannedStartDate,
            PlannedEndDate = p.PlannedEndDate,
            PastBaseline = DepartmentViewRules.IsPastBaseline(p.PlannedEndDate, p.BaselineEndDate),
            BaselineInRange = p.BaselineEndDate is { } end && DepartmentViewRules.Overlaps(p.BaselineStartDate, end, range),
            ForecastInRange = DepartmentViewRules.Overlaps(p.PlannedStartDate, p.PlannedEndDate, range),
        }).ToList();

        return Task.FromResult(new BaselineForecastData
        {
            MonthsBack = back, MonthsAhead = ahead, RangeFrom = range.From, RangeTo = range.To,
            Rows = rows,
            Total = ordered.Count,
            PastBaselineCount = ordered.Count(p => DepartmentViewRules.IsPastBaseline(p.PlannedEndDate, p.BaselineEndDate)),
            WithoutBaseline = ordered.Count(p => p.BaselineEndDate is null),
            Projects = ordered.Select(p => PortfolioRefs.Project(data, p)).ToList(),
        });
    }
}

// ── office.actions-list ──────────────────────────────────────────────────────

public sealed class OfficeActionsListProvider : PortfolioWidgetProvider<OfficeActionsListData>
{
    public override string Key => "office.actions-list";

    protected override async Task<OfficeActionsListData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var topN = c.Settings.Int("topN");
        var open = DepartmentViewRules.MostUrgentFirst(data.OfficeActions,
            a => ((ActionStatus)a.Status, a.DueDate, a.CreatedAt, a.Id), data.AsOf);
        var top = open.Take(topN).ToList();

        // Titles and owners of the few shown: the drill-down's own list (same scope, the office filter), by id.
        var details = new Dictionary<Guid, ActionItemResponseDto>();
        if (top.Count > 0)
        {
            var ids = top.Select(a => a.Id).ToList();
            var page = await c.Sources.PortfolioItemsAsync(
                new ActionItemFilterDto { CreatedByOfficeOf = data.Office!.WorkspaceId, PageNumber = 1, PageSize = ids.Count },
                a => ids.Contains(a.Id), ct);
            details = page.Items.ToDictionary(i => i.Id);
        }

        var rows = top
            .Where(a => details.ContainsKey(a.Id))
            .Select(a =>
            {
                var item = details[a.Id];
                var owners = item.Assignees.Select(x => x.FullName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
                return new OfficeActionListRow
                {
                    Id = a.Id, ActionId = item.ActionId, Title = item.Title,
                    OwnerName = owners.FirstOrDefault(), OtherOwners = Math.Max(0, owners.Count - 1),
                    DueDate = a.DueDate, Status = item.Status, StatusLabel = item.StatusLabel, IsOverdue = a.IsOverdue,
                    DaysOverdue = ActionItemRules.DaysOverdue((ActionStatus)a.Status, a.DueDate, data.AsOf),
                    ProjectId = item.ProjectId, ProjectName = item.ProjectName,
                    DepartmentKey = PortfolioRefs.DepartmentKey(data, a.DepartmentId),
                    DepartmentName = PortfolioRefs.DepartmentName(data, a.DepartmentId),
                };
            })
            .ToList();

        return new OfficeActionsListData { Rows = rows, Total = open.Count, Overdue = open.Count(a => a.IsOverdue) };
    }
}
