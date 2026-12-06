using System.Security.Claims;
using ActionTracker.API.Filters;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// Dashboards Management (WO-2026-11 D-1): dashboard definitions, their widgets,
/// assignments and workspace links. Every route needs a <c>DashboardManagement</c>
/// permission (Admin only by default). 404 for an unknown or deleted dashboard /
/// widget, 400 for a broken rule, 409 for a duplicate name and for any change to a
/// system dashboard other than its assignments. Linked workspaces the caller cannot
/// see are counted, never named, and a write never removes them.
/// </summary>
[ApiController]
[Route("api/admin/dashboards")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class AdminDashboardsController : ControllerBase
{
    private readonly IDashboardAdminService _service;
    private readonly IDashboardPreviewService _preview;

    public AdminDashboardsController(IDashboardAdminService service, IDashboardPreviewService preview)
    {
        _service = service;
        _preview = preview;
    }

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    // ── Definitions ──────────────────────────────────────────────────────────

    /// <summary>Every dashboard with widget, assignment and workspace counts; <c>includeDeleted</c> adds deleted ones.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.DashboardManagementView)]
    [ProducesResponseType(typeof(ApiResponse<List<DashboardSummaryDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> GetAll([FromQuery] bool includeDeleted, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<List<DashboardSummaryDto>>.Ok(await _service.GetAllAsync(includeDeleted, CurrentUserId, ct))));

    /// <summary>One dashboard with its widgets (audience, workspaces), assignments and workspaces.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementView)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.GetAsync(id, CurrentUserId, ct))));

    /// <summary>Creates a dashboard (no widgets, no assignments — nobody sees it yet).</summary>
    [HttpPost]
    [Authorize(Policy = PermissionPolicies.DashboardManagementCreate)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Create([FromBody] CreateDashboardDto dto, CancellationToken ct) =>
        Run(async () => StatusCode(StatusCodes.Status201Created,
            ApiResponse<DashboardDetailDto>.Ok(await _service.CreateAsync(dto, CurrentUserId, ct))));

    /// <summary>Name, description and sort order. 409 on a system dashboard.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Update(Guid id, [FromBody] UpdateDashboardDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.UpdateAsync(id, dto, CurrentUserId, ct))));

    /// <summary>Activates or deactivates (an inactive dashboard is shown to nobody). 409 on a system dashboard.</summary>
    [HttpPut("{id:guid}/active")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> SetActive(Guid id, [FromBody] SetDashboardActiveDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.SetActiveAsync(id, dto, CurrentUserId, ct))));

    /// <summary>Soft delete. 409 on a system dashboard.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        Run(async () =>
        {
            await _service.DeleteAsync(id, CurrentUserId, ct);
            return NoContent();
        });

    /// <summary>Restores a deleted dashboard. 409 when a live dashboard has taken its name.</summary>
    [HttpPatch("{id:guid}/restore")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Restore(Guid id, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.RestoreAsync(id, CurrentUserId, ct))));

    /// <summary>
    /// A new, non-system dashboard with the same widgets, widget audiences and workspace
    /// links (also links the caller cannot see); not the assignments. Name "Copy of …"
    /// unless one is given.
    /// </summary>
    [HttpPost("{id:guid}/clone")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementCreate)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Clone(Guid id, [FromBody] CloneDashboardDto? dto, CancellationToken ct) =>
        Run(async () => StatusCode(StatusCodes.Status201Created,
            ApiResponse<DashboardDetailDto>.Ok(await _service.CloneAsync(id, dto ?? new CloneDashboardDto(), CurrentUserId, ct))));

    // ── Widgets ──────────────────────────────────────────────────────────────

    /// <summary>Adds a catalogue widget at the end; settings are checked against the key's schema. 409 on a system dashboard.</summary>
    [HttpPost("{id:guid}/widgets")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> AddWidget(Guid id, [FromBody] AddDashboardWidgetDto dto, CancellationToken ct) =>
        Run(async () => StatusCode(StatusCodes.Status201Created,
            ApiResponse<DashboardDetailDto>.Ok(await _service.AddWidgetAsync(id, dto, CurrentUserId, ct))));

    /// <summary>Sets every widget's position: <c>widgetIds</c> lists each widget once. 409 on a system dashboard.</summary>
    [HttpPut("{id:guid}/widgets/reorder")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> ReorderWidgets(Guid id, [FromBody] ReorderDashboardWidgetsDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.ReorderWidgetsAsync(id, dto, CurrentUserId, ct))));

    /// <summary>Title, width, settings and show / hide of one widget. 409 on a system dashboard.</summary>
    [HttpPut("{id:guid}/widgets/{widgetId:guid}")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> UpdateWidget(Guid id, Guid widgetId, [FromBody] UpdateDashboardWidgetDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.UpdateWidgetAsync(id, widgetId, dto, CurrentUserId, ct))));

    /// <summary>Removes a widget with its audience and workspace links. 409 on a system dashboard.</summary>
    [HttpDelete("{id:guid}/widgets/{widgetId:guid}")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> DeleteWidget(Guid id, Guid widgetId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.DeleteWidgetAsync(id, widgetId, CurrentUserId, ct))));

    /// <summary>
    /// Who the widget is shown to — the full list of roles, users and groups; empty =
    /// everyone who sees the dashboard. 409 on a system dashboard.
    /// </summary>
    [HttpPut("{id:guid}/widgets/{widgetId:guid}/audience")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementAssign)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> SetWidgetAudience(Guid id, Guid widgetId, [FromBody] DashboardTargetsDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.SetWidgetAudienceAsync(id, widgetId, dto, CurrentUserId, ct))));

    /// <summary>
    /// Narrows one widget to some of the dashboard's workspaces (the ones the caller can
    /// see; hidden links are kept). 409 on a system dashboard.
    /// </summary>
    [HttpPut("{id:guid}/widgets/{widgetId:guid}/workspaces")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> SetWidgetWorkspaces(Guid id, Guid widgetId, [FromBody] DashboardWorkspacesDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.SetWidgetWorkspacesAsync(id, widgetId, dto, CurrentUserId, ct))));

    // ── Assignments and workspaces ───────────────────────────────────────────

    /// <summary>
    /// The full list of roles (<c>AspNetRoles.Id</c>), users and groups the dashboard is
    /// assigned to. Allowed on a system dashboard. A new target must be an existing role,
    /// an active user or a live group; one the dashboard already has is kept as it is.
    /// </summary>
    [HttpPut("{id:guid}/assignments")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementAssign)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> SetAssignments(Guid id, [FromBody] DashboardTargetsDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.SetAssignmentsAsync(id, dto, CurrentUserId, ct))));

    /// <summary>
    /// Limits the dashboard to workspaces (the ones the caller can see; hidden links are
    /// kept). Empty = everything each viewer may already see. A link grants nothing.
    /// 409 on a system dashboard.
    /// </summary>
    [HttpPut("{id:guid}/workspaces")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> SetWorkspaces(Guid id, [FromBody] DashboardWorkspacesDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.SetWorkspacesAsync(id, dto, CurrentUserId, ct))));

    // ── The builder (WO-2026-11 D-4) ─────────────────────────────────────────

    /// <summary>
    /// Saves the whole builder in one transaction — details, active flag, workspaces, assignments and the widgets
    /// in order (a stored widget left out is removed) — with the rules of the routes above, all or nothing.
    /// <c>version</c> must still be the stored one: checked by a conditional update inside the transaction, so of
    /// two saves built on the same version only one succeeds (409 for the other). The route needs
    /// DashboardManagement.View; what the save changes decides the rest — details, active flag, layout, settings
    /// and workspaces need Edit, assignments and widget audiences need Assign (403 with the reason; a holder of
    /// neither always gets 403). A system dashboard accepts only assignment changes (409).
    /// </summary>
    [HttpPut("{id:guid}/definition")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementView)]
    [DashboardSaveAccess]
    [ProducesResponseType(typeof(ApiResponse<DashboardDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> SaveDefinition(Guid id, [FromBody] SaveDashboardDefinitionDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardDetailDto>.Ok(await _service.SaveDefinitionAsync(id, dto, CurrentUserId, ct))));

    /// <summary>
    /// Draws a draft — saved or not — with the caller's own figures (the caller's access narrowed by the draft's
    /// links and by the stored links the caller cannot see). With <c>as</c> (a role: needs Roles.View; a user:
    /// needs UserManagement.View) the layout is theirs — their tabs and which widgets they would get, and why
    /// not — but every figure is still the caller's; nothing is computed for the person previewed. A read: it
    /// changes nothing.
    /// </summary>
    [HttpPost("preview")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementView)]
    [ProducesResponseType(typeof(ApiResponse<DashboardPreviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Preview([FromBody] DashboardPreviewRequestDto dto, [FromQuery] int? year, [FromQuery] Guid? workspaceId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DashboardPreviewDto>.Ok(await _preview.PreviewAsync(dto, year, workspaceId, ct))));

    /// <summary>Maps the service's exceptions; the reason always comes back as <c>ApiResponse.message</c>.</summary>
    private async Task<IActionResult> Run(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<string>.Fail(ex.Message));
        }
        catch (DashboardConflictException ex)
        {
            return Conflict(ApiResponse<string>.Fail(ex.Message));
        }
        catch (DashboardManagementForbiddenException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<string>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<string>.Fail(ex.Message));
        }
    }
}
