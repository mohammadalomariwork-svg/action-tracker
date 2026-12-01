using ActionTracker.API.Models;
using ActionTracker.Application.Features.Dashboard.DTOs;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

[ApiController]
[Route("api/dashboard")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboardService;
    private readonly IDashboardAnalyticsService _analytics;
    private readonly ILogger<DashboardController> _logger;

    public DashboardController(
        IDashboardService dashboardService,
        IDashboardAnalyticsService analytics,
        ILogger<DashboardController> logger)
    {
        _dashboardService = dashboardService;
        _analytics        = analytics;
        _logger           = logger;
    }

    // -------------------------------------------------------------------------
    // GET api/dashboard/kpis   [Reports.View]
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns organisation-wide KPI metrics (private-workspace filters only). Called by
    /// the Reports page, so it needs the permission that page needs: <c>Reports.View</c>
    /// (WO-2026-11 D-1 step 2; was <c>Dashboard.View</c>, held by every user).
    /// </summary>
    [HttpGet("kpis")]
    [Authorize(Policy = PermissionPolicies.ReportsView)]
    [ProducesResponseType(typeof(ApiResponse<DashboardKpiDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ApiResponse<DashboardKpiDto>>> GetKpis(CancellationToken ct)
    {
        var kpis = await _dashboardService.GetKpisAsync(ct);

        _logger.LogInformation("KPI data requested");

        return Ok(ApiResponse<DashboardKpiDto>.Ok(kpis));
    }

    // -------------------------------------------------------------------------
    // GET api/dashboard/management   [ManagementDashboard.View]
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns the full management dashboard: KPIs, status breakdown, team workload,
    /// at-risk items, recent activity, and critical actions — organisation-wide
    /// (private-workspace filters only). Called by the <c>/management</c> page, so it
    /// needs that page's permission: <c>ManagementDashboard.View</c> (WO-2026-11 D-1
    /// step 2; was <c>Dashboard.View</c>, held by every user).
    /// </summary>
    [HttpGet("management")]
    [Authorize(Policy = PermissionPolicies.ManagementDashboardView)]
    [ProducesResponseType(typeof(ApiResponse<ManagementDashboardDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ApiResponse<ManagementDashboardDto>>> GetManagementDashboard(
        CancellationToken ct)
    {
        var dashboard = await _dashboardService.GetManagementDashboardAsync(ct);

        _logger.LogInformation("Management dashboard requested");

        return Ok(ApiResponse<ManagementDashboardDto>.Ok(dashboard));
    }

    // -------------------------------------------------------------------------
    // GET api/dashboard/team-workload   [ManagementDashboard.View]
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns organisation-wide per-user workload (private-workspace filters only). No
    /// screen calls it; it is part of the management dashboard's data, so it needs
    /// <c>ManagementDashboard.View</c> (WO-2026-11 D-1 step 2; had no policy).
    /// </summary>
    [HttpGet("team-workload")]
    [Authorize(Policy = PermissionPolicies.ManagementDashboardView)]
    [ProducesResponseType(typeof(ApiResponse<List<TeamWorkloadDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ApiResponse<List<TeamWorkloadDto>>>> GetTeamWorkload(
        CancellationToken ct)
    {
        var workload = await _dashboardService.GetTeamWorkloadAsync(ct);

        _logger.LogInformation("Team workload data requested");

        return Ok(ApiResponse<List<TeamWorkloadDto>>.Ok(workload));
    }

    // -------------------------------------------------------------------------
    // GET api/dashboard/status-breakdown   [Reports.View]
    // -------------------------------------------------------------------------

    /// <summary>
    /// Returns organisation-wide action-item counts by status (private-workspace filters
    /// only). Called by the Reports page, so it needs <c>Reports.View</c> (WO-2026-11 D-1
    /// step 2; had no policy).
    /// </summary>
    [HttpGet("status-breakdown")]
    [Authorize(Policy = PermissionPolicies.ReportsView)]
    [ProducesResponseType(typeof(ApiResponse<List<StatusBreakdownDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ApiResponse<List<StatusBreakdownDto>>>> GetStatusBreakdown(
        CancellationToken ct)
    {
        var breakdown = await _dashboardService.GetStatusBreakdownAsync(ct);

        _logger.LogInformation("Status breakdown data requested");

        return Ok(ApiResponse<List<StatusBreakdownDto>>.Ok(breakdown));
    }

    // =========================================================================
    // Analytics dashboards. Unlike the endpoints above, these are scoped to
    // what the caller may see (workspace membership / strategic org-unit scope).
    // =========================================================================

    /// <summary>Charts for the action items assigned to the caller.</summary>
    [HttpGet("my-actions")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<MyActionsDashboardDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<MyActionsDashboardDto>>> GetMyActions(CancellationToken ct) =>
        Ok(ApiResponse<MyActionsDashboardDto>.Ok(await _analytics.GetMyActionsAsync(ct)));

    /// <summary>Per-person action-item counts across visible workspaces, busiest first.</summary>
    [HttpGet("team-activity")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<List<TeamMemberActivityDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<List<TeamMemberActivityDto>>>> GetTeamActivity(CancellationToken ct) =>
        Ok(ApiResponse<List<TeamMemberActivityDto>>.Ok(await _analytics.GetTeamActivityAsync(ct)));

    /// <summary>Action-item performance: status, priority, due and age windows, weekly trend, workspaces, team.</summary>
    [HttpGet("action-items")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<ActionItemsDashboardDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<ActionItemsDashboardDto>>> GetActionItems(CancellationToken ct) =>
        Ok(ApiResponse<ActionItemsDashboardDto>.Ok(await _analytics.GetActionItemsAsync(ct)));

    /// <summary>Project portfolio: progress and health per project, plus late and upcoming milestones.</summary>
    [HttpGet("projects")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectsDashboardDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<ProjectsDashboardDto>>> GetProjects(CancellationToken ct) =>
        Ok(ApiResponse<ProjectsDashboardDto>.Ok(await _analytics.GetProjectsAsync(ct)));

    /// <summary>Strategy execution: plans, objectives, KPI achievement for a year, strategic projects.</summary>
    [HttpGet("strategy")]
    [Authorize(Policy = PermissionPolicies.StrategicPlansView)]
    [ProducesResponseType(typeof(ApiResponse<StrategyDashboardDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<StrategyDashboardDto>>> GetStrategy(
        [FromQuery] int? year, CancellationToken ct) =>
        Ok(ApiResponse<StrategyDashboardDto>.Ok(await _analytics.GetStrategyAsync(year, ct)));
}
