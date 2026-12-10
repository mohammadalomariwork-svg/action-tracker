using ActionTracker.API.Models;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Tags;
using ActionTracker.Application.Helpers;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// Dashboards as the signed-in user sees them (WO-2026-11 D-1). An assignment decides
/// what is shown, never what data can be read. A dashboard that is not assigned to the
/// caller — or is inactive or deleted — is 404. The existing <c>/api/dashboard/…</c>
/// endpoints are unchanged.
/// <para>
/// WO-2026-11 D-2: the widget data routes. The dashboard, the widget and its data scope are
/// worked out by the server for the caller; nothing in the request widens them. 404 for a
/// dashboard or widget not shown to the caller, 403 (with the reason) when the widget's
/// audience matches but the caller lacks its required permission.
/// </para>
/// </summary>
[ApiController]
[Route("api/dashboards")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class DashboardsController : ControllerBase
{
    private readonly IDashboardViewerService _viewer;
    private readonly IWidgetDataService _data;
    private readonly IWidgetDrillService _drill;
    private readonly IAuthorizationService _authorization;

    public DashboardsController(
        IDashboardViewerService viewer, IWidgetDataService data, IWidgetDrillService drill, IAuthorizationService authorization)
    {
        _viewer        = viewer;
        _data          = data;
        _drill         = drill;
        _authorization = authorization;
    }

    /// <summary>
    /// The caller's active dashboards — assigned to them directly, through a group, through a role
    /// or to everyone — each once, ordered User, Group, Role / Everyone, then sort order, then name,
    /// with the widgets shown to the caller. One without widgets has nothing for them: the client
    /// shows no tab for it.
    /// </summary>
    [HttpGet("mine")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<List<DashboardViewDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetMine(CancellationToken ct) =>
        Ok(ApiResponse<List<DashboardViewDto>>.Ok(await _viewer.GetMineAsync(ct)));

    /// <summary>
    /// One of the caller's dashboards with only the widgets shown to them: visible, in
    /// the catalogue, audience matching, and the widget's required permission held.
    /// </summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<DashboardViewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        try
        {
            return Ok(ApiResponse<DashboardViewDto>.Ok(await _viewer.GetAsync(id, ct)));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<string>.Fail(ex.Message));
        }
    }

    /// <summary>
    /// WO-2026-15 DB-3 (Q8): saves the caller's own order of the widgets of one of their dashboards — the standard ones
    /// too — and answers the dashboard in that order (<c>ownOrder: true</c>). Only ids of widgets shown to the caller on
    /// this dashboard count; any other id is ignored, never refused. Shown widgets left out follow in the standard
    /// order; the standard order itself removes the saved one. Changes nothing of the dashboard and nothing for anyone
    /// else. 404 as <c>GET /{id}</c>.
    /// </summary>
    [HttpPut("{id:guid}/my-layout")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<DashboardViewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> SaveMyLayout(Guid id, [FromBody] DashboardMyLayoutDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardViewDto>.Ok(await _viewer.SaveMyLayoutAsync(id, dto.WidgetIds!, ct))));

    /// <summary>WO-2026-15 DB-3: "Reset to the standard order" — removes the caller's own order and answers the dashboard. 404 as <c>GET /{id}</c>.</summary>
    [HttpDelete("{id:guid}/my-layout")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<DashboardViewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> ResetMyLayout(Guid id, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardViewDto>.Ok(await _viewer.ResetMyLayoutAsync(id, ct))));

    /// <summary>The widget catalogue for the dashboard builder: keys, categories, required permissions, default widths, settings.</summary>
    [HttpGet("widget-catalog")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementView)]
    [ProducesResponseType(typeof(ApiResponse<List<WidgetCatalogEntryDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult GetWidgetCatalog() =>
        Ok(ApiResponse<List<WidgetCatalogEntryDto>>.Ok(_viewer.GetCatalog()));

    // ── Widget data (WO-2026-11 D-2) ─────────────────────────────────────────

    /// <summary>
    /// The data of every widget shown to the caller, in sort order, with each source computed
    /// once per scope. <c>year</c> (default: the current year) is what the strategy widgets measure;
    /// <c>workspaceId</c> narrows the figures to one workspace and never widens them (an unknown or
    /// hidden one leaves nothing). <c>workspaces</c> lists what can be chosen. A widget whose data
    /// cannot be loaded comes back with <c>failed</c>.
    /// <para>
    /// WO-2026-12 F-8 — the dashboard context: <c>departmentId</c> (a department's id or <c>other</c>), <c>projectId</c>,
    /// <c>projectType</c> (Strategic / Operational), <c>rag</c> (Red / Amber / Green) and <c>period</c> (thisMonth /
    /// thisQuarter / thisYear / <c>yyyy-MM-dd..yyyy-MM-dd</c>, at most three years; none = this quarter). Each narrows the
    /// portfolio widgets and never widens anything; the other widgets ignore them. A department or project that is
    /// unknown or hidden from the caller is answered exactly alike (<c>context.departmentUnavailable</c> /
    /// <c>projectUnavailable</c>, nothing counted). 400 for a value that is not one. <c>context</c> is in the answer only
    /// for a dashboard that shows a filter-bar control or requires a parameter.
    /// </para>
    /// </summary>
    [HttpGet("{id:guid}/data")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDataDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetDashboardData(
        Guid id, [FromQuery] int? year, [FromQuery] Guid? workspaceId,
        [FromQuery] string? departmentId, [FromQuery] Guid? projectId, [FromQuery] string? projectType,
        [FromQuery] string? rag, [FromQuery] string? period, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDataDto>.Ok(await _data.GetDashboardDataAsync(
            id, year, workspaceId, Context(departmentId, projectId, projectType, rag, period), ct))));

    /// <summary>
    /// One widget's data (<c>year</c>, <c>workspaceId</c> and the F-8 context as above). 403 with the reason when the
    /// caller lacks the widget's permission.
    /// </summary>
    [HttpGet("{id:guid}/widgets/{widgetId:guid}/data")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<WidgetDataDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetWidgetData(
        Guid id, Guid widgetId, [FromQuery] int? year, [FromQuery] Guid? workspaceId,
        [FromQuery] string? departmentId, [FromQuery] Guid? projectId, [FromQuery] string? projectType,
        [FromQuery] string? rag, [FromQuery] string? period, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<WidgetDataDto>.Ok(await _data.GetWidgetDataAsync(
            id, widgetId, year, workspaceId, Context(departmentId, projectId, projectType, rag, period), ct))));

    /// <summary>
    /// WO-2026-12 W-7: a scenario on the portfolio roadmap (<c>roadmap.gantt</c>): up to 200 moves (<c>projectId</c> — the
    /// planned end — or <c>milestoneId</c> — a gate's or key milestone's planned due day — with <c>newDate</c>). Answers every
    /// roadmap widget shown on the dashboard, computed like <c>/data</c> (the query values as there) on a copy of the rows with
    /// the moves applied. <b>Writes nothing</b>, is never cached (<c>Cache-Control: no-store</c>), and needs no edit right: a
    /// move naming a record not on the caller's roadmap is ignored exactly like a made-up id. 404 / 403 as the widget's data
    /// route; 400 for another widget or a request that is not one.
    /// </summary>
    [HttpPost("{id:guid}/widgets/{widgetId:guid}/scenario")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<RoadmapScenarioDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> RunScenario(
        Guid id, Guid widgetId, [FromBody] RoadmapScenarioRequestDto dto, [FromQuery] Guid? workspaceId,
        [FromQuery] string? departmentId, [FromQuery] Guid? projectId, [FromQuery] string? projectType,
        [FromQuery] string? rag, [FromQuery] string? period, CancellationToken ct)
    {
        Response.Headers.CacheControl = "no-store";
        return Run(async () => Ok(ApiResponse<RoadmapScenarioDto>.Ok(await _data.GetScenarioDataAsync(
            id, widgetId, dto.Moves?.Select(m => (m.ProjectId, m.MilestoneId, m.NewDate)).ToList(), workspaceId,
            Context(departmentId, projectId, projectType, rag, period), ct))));
    }

    /// <summary>
    /// The action items behind a widget's figure (its drill-down): the filters of
    /// <c>GET /api/action-items</c> (<c>mine=true</c>: of <c>/my-actions</c>) under the widget's
    /// scope. A filter can only narrow; the tag filter needs <c>ActionItems.View</c>.
    /// WO-2026-11 D-5: <c>measure</c> (<c>assigned</c>, <c>completed</c>, <c>onTime</c>, <c>late</c>,
    /// <c>notJudged</c>, <c>noActualEnd</c>) lists the items behind a staff figure over the period stored on
    /// the widget — 400 for a widget without a period; <c>sortBy=statusDue</c> groups the rows by status.
    /// WO-2026-12 F-8: <c>departmentId</c>, <c>projectType</c>, <c>rag</c> and <c>period</c> as on <c>/data</c> (the
    /// filter's <c>projectId</c> is the context's project) — for a portfolio widget the list is the rows its figure
    /// counted; the other widgets ignore them.
    /// </summary>
    [HttpGet("{id:guid}/widgets/{widgetId:guid}/items")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ActionItemResponseDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetWidgetItems(
        Guid id, Guid widgetId, [FromQuery] ActionItemFilterDto filter, [FromQuery] bool mine,
        [FromQuery] string? measure, [FromQuery] string? departmentId, [FromQuery] string? projectType,
        [FromQuery] string? rag, [FromQuery] string? period, CancellationToken ct)
    {
        if (await TagFilterRefusedAsync(filter) is { } refused) return refused;

        return await Run(async () =>
        {
            try
            {
                return Ok(ApiResponse<PagedResult<ActionItemResponseDto>>.Ok(await _data.GetDrilldownItemsAsync(
                    id, widgetId, filter, mine, measure, Context(departmentId, null, projectType, rag, period), ct)));
            }
            catch (TagsUnavailableException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, ApiResponse<string>.Fail(ex.Message));
            }
        });
    }

    /// <summary>
    /// WO-2026-11 D-5: the rows of <c>/items</c> for the same query counted per status, in status order
    /// (statuses with none left out) — the group headers of a "by status" drill-down. Same rules as <c>/items</c>.
    /// </summary>
    [HttpGet("{id:guid}/widgets/{widgetId:guid}/items/status-counts")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<List<ActionItemStatusCountDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> GetWidgetItemStatusCounts(
        Guid id, Guid widgetId, [FromQuery] ActionItemFilterDto filter, [FromQuery] bool mine,
        [FromQuery] string? measure, [FromQuery] string? departmentId, [FromQuery] string? projectType,
        [FromQuery] string? rag, [FromQuery] string? period, CancellationToken ct)
    {
        if (await TagFilterRefusedAsync(filter) is { } refused) return refused;

        return await Run(async () =>
        {
            try
            {
                return Ok(ApiResponse<List<ActionItemStatusCountDto>>.Ok(await _data.GetDrilldownStatusCountsAsync(
                    id, widgetId, filter, mine, measure, Context(departmentId, null, projectType, rag, period), ct)));
            }
            catch (TagsUnavailableException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, ApiResponse<string>.Fail(ex.Message));
            }
        });
    }

    /// <summary>
    /// WO-2026-11 D-5: a project row's milestones (live, not Cancelled — its <c>milestonesTotal</c>), each with
    /// <c>actionCount</c> = the rows of <c>/items?projectId=&amp;milestoneId=</c> (same <c>workspaceId</c>).
    /// Needs <c>Milestones.View</c> (403 with the reason); 404 unless the project is in the widget's scope.
    /// </summary>
    [HttpGet("{id:guid}/widgets/{widgetId:guid}/projects/{projectId:guid}/milestones")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<DrillProjectMilestonesDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProjectMilestones(
        Guid id, Guid widgetId, Guid projectId, [FromQuery] Guid? workspaceId, CancellationToken ct)
    {
        if (!(await _authorization.AuthorizeAsync(User, PermissionPolicies.MilestonesView)).Succeeded)
            return StatusCode(StatusCodes.Status403Forbidden,
                ApiResponse<string>.Fail("You need the Milestones.View permission to see a project's milestones."));

        return await Run(async () => Ok(ApiResponse<DrillProjectMilestonesDto>.Ok(
            await _drill.GetProjectMilestonesAsync(id, widgetId, projectId, workspaceId, ct))));
    }

    /// <summary>
    /// WO-2026-11 D-5: the targets and actuals a KPI row counted for <c>year</c> (default: the current year).
    /// Targets need <c>KPIs.View</c>, actuals <c>KpiActuals.View</c> — a list the caller may not open is null
    /// with the reason, neither is 403. 404 unless the KPI is among the widget's strategy figures — WO-2026-15 DB-2:
    /// <c>workspaceId</c> narrows as on the data routes (the plans linked to the widget's workspaces).
    /// </summary>
    [HttpGet("{id:guid}/widgets/{widgetId:guid}/kpis/{kpiId:guid}/measures")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<DrillKpiMeasuresDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetKpiMeasures(
        Guid id, Guid widgetId, Guid kpiId, [FromQuery] int? year, [FromQuery] Guid? workspaceId, CancellationToken ct)
    {
        var targets = (await _authorization.AuthorizeAsync(User, PermissionPolicies.KPIsView)).Succeeded;
        var actuals = (await _authorization.AuthorizeAsync(User, PermissionPolicies.KpiActualsView)).Succeeded;
        if (!targets && !actuals)
            return StatusCode(StatusCodes.Status403Forbidden,
                ApiResponse<string>.Fail("You need the KPIs.View or KpiActuals.View permission to see a KPI's targets and actuals."));

        return await Run(async () => Ok(ApiResponse<DrillKpiMeasuresDto>.Ok(
            await _drill.GetKpiMeasuresAsync(id, widgetId, kpiId, year, targets, actuals, workspaceId, ct))));
    }

    /// <summary>The same rule as the action-item list (WO-2026-11 A-5): the tag filter needs ActionItems.View.</summary>
    private async Task<IActionResult?> TagFilterRefusedAsync(ActionItemFilterDto filter) =>
        filter.TagIds is { Count: > 0 }
        && !(await _authorization.AuthorizeAsync(User, PermissionPolicies.ActionItemsView)).Succeeded
            ? StatusCode(StatusCodes.Status403Forbidden,
                ApiResponse<string>.Fail("You need the ActionItems.View permission to filter by tag."))
            : null;

    /// <summary>The F-8 context as the request sent it (parsed — and refused with 400 — by the service).</summary>
    private static DashboardContextQuery Context(
        string? departmentId, Guid? projectId, string? projectType, string? rag, string? period) => new()
    {
        DepartmentId = departmentId, ProjectId = projectId, ProjectType = projectType, Rag = rag, Period = period,
    };

    /// <summary>404 for what is not shown to the caller, 403 with the reason for a missing widget permission.</summary>
    private static async Task<IActionResult> Run(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (KeyNotFoundException ex)
        {
            return new NotFoundObjectResult(ApiResponse<string>.Fail(ex.Message));
        }
        catch (DashboardWidgetForbiddenException ex)
        {
            return new ObjectResult(ApiResponse<string>.Fail(ex.Message)) { StatusCode = StatusCodes.Status403Forbidden };
        }
        catch (DashboardDrillRequestException ex)   // WO-2026-11 D-5
        {
            return new BadRequestObjectResult(ApiResponse<string>.Fail(ex.Message));
        }
        catch (DashboardContextRequestException ex)   // WO-2026-12 F-8
        {
            return new BadRequestObjectResult(ApiResponse<string>.Fail(ex.Message));
        }
        catch (RoadmapScenarioRequestException ex)   // WO-2026-12 W-7
        {
            return new BadRequestObjectResult(ApiResponse<string>.Fail(ex.Message));
        }
    }
}
