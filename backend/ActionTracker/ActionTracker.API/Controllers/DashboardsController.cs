using ActionTracker.API.Models;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// Dashboards as the signed-in user sees them (WO-2026-11 D-1). An assignment decides
/// what is shown, never what data can be read. A dashboard that is not assigned to the
/// caller — or is inactive or deleted — is 404. The existing <c>/api/dashboard/…</c>
/// endpoints are unchanged.
/// </summary>
[ApiController]
[Route("api/dashboards")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class DashboardsController : ControllerBase
{
    private readonly IDashboardViewerService _viewer;

    public DashboardsController(IDashboardViewerService viewer) => _viewer = viewer;

    /// <summary>
    /// The caller's active dashboards — assigned to them directly, through a group or
    /// through a role — each once, ordered User, Group, Role, then sort order, then name.
    /// </summary>
    [HttpGet("mine")]
    [Authorize(Policy = PermissionPolicies.DashboardView)]
    [ProducesResponseType(typeof(ApiResponse<List<MyDashboardDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetMine(CancellationToken ct) =>
        Ok(ApiResponse<List<MyDashboardDto>>.Ok(await _viewer.GetMineAsync(ct)));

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

    /// <summary>The widget catalogue for the dashboard builder: keys, categories, required permissions, default widths, settings.</summary>
    [HttpGet("widget-catalog")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementView)]
    [ProducesResponseType(typeof(ApiResponse<List<WidgetCatalogEntryDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public IActionResult GetWidgetCatalog() =>
        Ok(ApiResponse<List<WidgetCatalogEntryDto>>.Ok(_viewer.GetCatalog()));
}
