using ActionTracker.Application.Common.Extensions;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>
/// The deeper levels of a widget's drill-down (WO-2026-11 D-5) that no widget's data holds:
/// a project's milestones and a KPI's targets and actuals. Each level is worked out for the request
/// user under the widget's scope (<see cref="IDashboardViewerService.GetShownWidgetsAsync"/>: 404 for
/// what is not shown, 403 for a missing widget permission) and lists exactly the rows the figure it
/// was opened from counted — never a record the caller could not open.
/// </summary>
public interface IWidgetDrillService
{
    /// <summary>
    /// The milestones a project row counted (<c>milestonesTotal</c>: live, not Cancelled), each with the
    /// rows of the widget's list for it. 404 unless the project is in the widget's scope
    /// (<paramref name="workspaceId"/> narrows as on the data routes); 400 for a widget without project rows.
    /// </summary>
    Task<DrillProjectMilestonesDto> GetProjectMilestonesAsync(
        Guid dashboardId, Guid widgetId, Guid projectId, Guid? workspaceId, CancellationToken ct = default);

    /// <summary>
    /// The targets and actuals a KPI row counted (<c>targetCount</c> / <c>actualCount</c>) for
    /// <paramref name="year"/>. 404 unless the KPI is among the widget's strategy figures — since WO-2026-15 DB-2 the
    /// plans of its workspaces when it is limited to some, <paramref name="workspaceId"/> narrowing as on the data
    /// routes; 400 for a widget that is not a strategy widget. A list the caller may not open is left out with the reason.
    /// </summary>
    Task<DrillKpiMeasuresDto> GetKpiMeasuresAsync(
        Guid dashboardId, Guid widgetId, Guid kpiId, int? year, bool canOpenTargets, bool canOpenActuals,
        Guid? workspaceId = null, CancellationToken ct = default);
}

public sealed class WidgetDrillService : IWidgetDrillService
{
    public const string TargetsPermissionNote = "You need the KPIs.View permission to see a KPI's targets.";
    public const string ActualsPermissionNote = "You need the KpiActuals.View permission to see a KPI's actuals.";

    private readonly IDashboardViewerService _viewer;
    private readonly IDashboardAnalyticsService _analytics;
    private readonly IActionItemService _actions;
    private readonly IWorkspaceAccessResolver _access;
    private readonly IAppDbContext _db;

    public WidgetDrillService(
        IDashboardViewerService viewer, IDashboardAnalyticsService analytics, IActionItemService actions,
        IWorkspaceAccessResolver access, IAppDbContext db)
    {
        _viewer = viewer; _analytics = analytics; _actions = actions; _access = access; _db = db;
    }

    /// <summary>Widgets whose rows are projects of the dashboard's scope (project and strategy widgets but the portfolio cards).</summary>
    public static bool ListsProjects(string widgetKey) =>
        WidgetCatalog.Find(widgetKey) is { } d
        && (d.Category == WidgetCategory.Projects || d.Category == WidgetCategory.Strategy)
        && d.Key != "projects.portfolio";

    /// <summary>Widgets whose rows are KPIs (the strategy widgets).</summary>
    public static bool ListsKpis(string widgetKey) =>
        WidgetCatalog.Find(widgetKey) is { Category: WidgetCategory.Strategy };

    public async Task<DrillProjectMilestonesDto> GetProjectMilestonesAsync(
        Guid dashboardId, Guid widgetId, Guid projectId, Guid? workspaceId, CancellationToken ct = default)
    {
        var widget = (await _viewer.GetShownWidgetsAsync(dashboardId, widgetId, workspaceId, ct)).Single();
        if (!ListsProjects(widget.WidgetKey))
            throw new DashboardDrillRequestException($"Widget \"{widget.WidgetKey}\" lists no projects.");
        var narrowing = WidgetDataService.NarrowingOf(widget.Scope);

        // The project must be one the widget counts: today's dashboard scope (query filters, resolver
        // workspaces, project-role projects), then the widget's narrowing — as BuildProjectRowsAsync.
        var userId = _db.CurrentUserId;
        var workspaces = string.IsNullOrEmpty(userId) ? new List<Guid>() : await _access.GetVisibleWorkspaceIdsAsync(userId);
        var roleProjects = string.IsNullOrEmpty(userId) ? new List<Guid>() : await _access.GetProjectRoleProjectIdsAsync(userId);
        var project = workspaces is { Count: 0 } && roleProjects.Count == 0
            ? null
            : await _db.Projects.AsNoTracking()
                .InDashboardScope(workspaces, roleProjects)
                .NarrowedTo(narrowing)
                .Where(p => p.Id == projectId)
                .Select(p => new { p.Id, p.ProjectCode, p.Name })
                .SingleOrDefaultAsync(ct);
        if (project is null) throw new KeyNotFoundException("Project not found.");

        var today = DateTime.UtcNow.Date;
        var milestones = await _db.Milestones.AsNoTracking()   // query filter: live, the project's visibility
            .Where(m => m.ProjectId == project.Id && m.Status != MilestoneStatus.Cancelled)
            .Select(m => new
            {
                m.Id, m.MilestoneCode, m.Name, m.IsGeneral, m.Status, m.PlannedDueDate, m.CompletionPercentage,
            })
            .ToListAsync(ct);

        // The rows of /items?projectId=&milestoneId= for this widget: the same filter, counted.
        var filter = new ActionItemFilterDto { ProjectId = project.Id, WorkspaceId = workspaceId };
        await WidgetScopeFilters.ApplyListScopeAsync(filter, userId, mine: false, narrowing, _access);
        var counts = await _actions.CountByMilestoneAsync(filter, ct);

        return new DrillProjectMilestonesDto
        {
            ProjectId = project.Id, ProjectCode = project.ProjectCode, ProjectName = project.Name,
            Milestones = milestones
                .OrderBy(m => m.PlannedDueDate).ThenBy(m => m.MilestoneCode, StringComparer.Ordinal).ThenBy(m => m.Id)
                .Select(m => new DrillMilestoneRowDto
                {
                    Id = m.Id, Code = m.MilestoneCode, Name = m.Name, ProjectId = project.Id, IsGeneral = m.IsGeneral,
                    Status = m.Status, StatusLabel = m.Status.GetDescription(), PlannedDueDate = m.PlannedDueDate,
                    Completion = m.CompletionPercentage,
                    IsLate = ProjectRules.IsMilestoneLate(m.Status, m.PlannedDueDate, today),
                    ActionCount = counts.GetValueOrDefault(m.Id),
                })
                .ToList(),
        };
    }

    public async Task<DrillKpiMeasuresDto> GetKpiMeasuresAsync(
        Guid dashboardId, Guid widgetId, Guid kpiId, int? year, bool canOpenTargets, bool canOpenActuals,
        Guid? workspaceId = null, CancellationToken ct = default)
    {
        var widget = (await _viewer.GetShownWidgetsAsync(dashboardId, widgetId, workspaceId, ct)).Single();
        if (!ListsKpis(widget.WidgetKey))
            throw new DashboardDrillRequestException($"Widget \"{widget.WidgetKey}\" lists no KPIs.");

        // WO-2026-15 DB-2: the KPI is one of the widget's figures — the same plans in view as its data (the viewer's
        // strategic scope ∩ the plans linked to the widget's workspaces when it is limited to some).
        var measures = await _analytics.GetKpiMeasuresAsync(kpiId, year, WidgetDataService.NarrowingOf(widget.Scope), ct)
                       ?? throw new KeyNotFoundException("KPI not found.");

        return new DrillKpiMeasuresDto
        {
            KpiId = measures.KpiId, KpiNumber = measures.KpiNumber, Name = measures.Name, Unit = measures.Unit,
            ObjectiveId = measures.ObjectiveId, ObjectiveCode = measures.ObjectiveCode, Year = measures.Year,
            Targets = canOpenTargets ? measures.Targets : null,
            TargetsNote = canOpenTargets ? null : TargetsPermissionNote,
            Actuals = canOpenActuals ? measures.Actuals : null,
            ActualsNote = canOpenActuals ? null : ActualsPermissionNote,
        };
    }
}
