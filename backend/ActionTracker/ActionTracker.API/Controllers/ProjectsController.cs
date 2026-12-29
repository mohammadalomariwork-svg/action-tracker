using System.Security.Claims;
using ActionTracker.API.Filters;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Features.Projects.Interfaces;
using ActionTracker.Application.Features.Workspaces.DTOs;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

[ApiController]
[Route("api/projects")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
[WorkspaceLevelAccess] // strategic-objectives-for-workspace/{workspaceId}: the workspace list, and its Project Managers list (SW-2b)
public class ProjectsController : ControllerBase
{
    private readonly IProjectService _service;
    private readonly IWorkspaceAccessResolver _accessResolver;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ProjectsController> _logger;

    public ProjectsController(
        IProjectService service,
        IWorkspaceAccessResolver accessResolver,
        IServiceScopeFactory scopeFactory,
        ILogger<ProjectsController> logger)
    {
        _service        = service;
        _accessResolver = accessResolver;
        _scopeFactory   = scopeFactory;
        _logger         = logger;
    }

    /// <summary>Returns a paginated, filtered list of projects.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]   // WO-2026-11 P-2 (D11)
    [ProducesResponseType(typeof(ApiResponse<PagedResult<ProjectResponseDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<PagedResult<ProjectResponseDto>>>> GetAll(
        [FromQuery] ProjectFilterDto filter, CancellationToken ct)
    {
        var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;
        filter.VisibleWorkspaceIds = string.IsNullOrEmpty(userId)
            ? new List<Guid>()
            : await _accessResolver.GetVisibleWorkspaceIdsAsync(userId);
        // WO-2026-11 P-2: plus the projects where the caller holds a project role (never taken from the query string).
        filter.RoleProjectIds = string.IsNullOrEmpty(userId)
            ? new List<Guid>()
            : await _accessResolver.GetProjectRoleProjectIdsAsync(userId);

        var result = await _service.GetAllAsync(filter, ct);
        return Ok(ApiResponse<PagedResult<ProjectResponseDto>>.Ok(result));
    }

    /// <summary>Returns a single project by GUID.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]   // WO-2026-11 P-2 (D11)
    [ProducesResponseType(typeof(ApiResponse<ProjectResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<ProjectResponseDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<ProjectResponseDto>>> GetById(Guid id, CancellationToken ct)
    {
        // WO-2026-14 MM-5: this answer alone carries meetingCount (the project page's Meetings button).
        var project = await _service.GetByIdWithMeetingCountAsync(id, ct);
        if (project is null)
            return NotFound(ApiResponse<ProjectResponseDto>.Fail($"Project {id} not found."));

        return Ok(ApiResponse<ProjectResponseDto>.Ok(project));
    }

    /// <summary>Creates a new project. Status is always Draft on creation.</summary>
    [HttpPost]
    [Authorize(Policy = PermissionPolicies.ProjectsCreate)] // WO-2026-11 P-2 (D11)
    [ProducesResponseType(typeof(ApiResponse<ProjectResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApiResponse<ProjectResponseDto>>> Create(
        [FromBody] ProjectCreateDto dto, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        try
        {
            var userId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;
            var created = await _service.CreateAsync(dto, userId, ct);

            _logger.LogInformation("Project {ProjectCode} created", created.ProjectCode);

            // Fire-and-forget project creation notifications (new scope to avoid disposed DbContext)
            var capturedId = created.Id;
            _ = Task.Run(async () =>
            {
                using var scope = _scopeFactory.CreateScope();
                var wfService = scope.ServiceProvider.GetRequiredService<IProjectWorkflowService>();
                try { await wfService.SendProjectCreatedNotificationsAsync(capturedId, userId); }
                catch (Exception ex) { _logger.LogError(ex, "Error sending project creation notifications"); }
            });

            return Created(string.Empty, ApiResponse<ProjectResponseDto>.Ok(created));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<ProjectResponseDto>.Fail(ex.Message));
        }
    }

    /// <summary>Updates an existing project.</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]   // WO-2026-11 P-2 (D11)
    [ProducesResponseType(typeof(ApiResponse<ProjectResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<ProjectResponseDto>>> Update(
        Guid id, [FromBody] ProjectUpdateDto dto, CancellationToken ct)
    {
        try
        {
            var updated = await _service.UpdateAsync(id, dto, ct);
            return Ok(ApiResponse<ProjectResponseDto>.Ok(updated));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<ProjectResponseDto>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<ProjectResponseDto>.Fail(ex.Message));
        }
    }

    /// <summary>Returns aggregated stats for a project (milestones, action items, rates).</summary>
    [HttpGet("{id:guid}/stats")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]   // WO-2026-11 P-2 (D11)
    [ProducesResponseType(typeof(ApiResponse<ProjectStatsDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<ProjectStatsDto>>> GetStats(Guid id, CancellationToken ct)
    {
        var stats = await _service.GetStatsAsync(id, ct);
        return Ok(ApiResponse<ProjectStatsDto>.Ok(stats));
    }

    /// <summary>
    /// WO-2026-11 P-4 (rule 6): the project's existing records whose planned dates do not
    /// nest — milestones outside the project, action items outside their milestone — plus
    /// project items with no milestone (information). Read-only; 404 for a hidden project.
    /// </summary>
    [HttpGet("{id:guid}/date-conflicts")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDateConflictsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDateConflictsDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<ProjectDateConflictsDto>>> GetDateConflicts(Guid id, CancellationToken ct)
    {
        var result = await _service.GetDateConflictsAsync(id, ct);
        return result is null
            ? NotFound(ApiResponse<ProjectDateConflictsDto>.Fail($"Project {id} not found."))
            : Ok(ApiResponse<ProjectDateConflictsDto>.Ok(result));
    }

    /// <summary>
    /// WO-2026-11 P-4b (AM-6, rule 6): every change of a planned date made after the
    /// project's baseline — the project's own, its milestones' and its action items' — with
    /// who, when, old and new dates and the reason, newest first. 404 for a hidden project.
    /// </summary>
    [HttpGet("{id:guid}/schedule-changes")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectScheduleChangesDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<ProjectScheduleChangesDto>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<ProjectScheduleChangesDto>>> GetScheduleChanges(Guid id, CancellationToken ct)
    {
        var result = await _service.GetScheduleChangesAsync(id, ct);
        return result is null
            ? NotFound(ApiResponse<ProjectScheduleChangesDto>.Fail($"Project {id} not found."))
            : Ok(ApiResponse<ProjectScheduleChangesDto>.Ok(result));
    }

    /// <summary>
    /// WO-2026-12 F-6: the org units a project can be owned by — every live one, in tree order with level and code
    /// (the same list as <c>GET /api/workspaces/org-units</c>, which needs <c>Workspaces.View</c>; project managers
    /// hold <c>Projects.View</c>). The project forms' "Owning org unit" field.
    /// </summary>
    [HttpGet("org-unit-options")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<IEnumerable<OrgUnitDropdownItemDto>>), StatusCodes.Status200OK)]
    public async Task<ActionResult<ApiResponse<IEnumerable<OrgUnitDropdownItemDto>>>> GetOrgUnitOptions(
        [FromServices] IWorkspaceService workspaces) =>
        Ok(ApiResponse<IEnumerable<OrgUnitDropdownItemDto>>.Ok(await workspaces.GetOrgUnitsForDropdownAsync()));

    /// <summary>Returns strategic objectives scoped to the workspace's org unit (with parent fallback).</summary>
    [HttpGet("strategic-objectives-for-workspace/{workspaceId:guid}")]
    [ProjectManagersListMayRead]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]   // WO-2026-11 P-2 (D11)
    [ProducesResponseType(typeof(ApiResponse<List<StrategicObjectiveOptionDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<List<StrategicObjectiveOptionDto>>), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApiResponse<List<StrategicObjectiveOptionDto>>>> GetStrategicObjectivesForWorkspace(
        Guid workspaceId, CancellationToken ct)
    {
        try
        {
            var result = await _service.GetStrategicObjectivesForWorkspaceAsync(workspaceId, ct);
            return Ok(ApiResponse<List<StrategicObjectiveOptionDto>>.Ok(result));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<List<StrategicObjectiveOptionDto>>.Fail(ex.Message));
        }
    }

    /// <summary>Soft-deletes a project and its milestones and action items.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        try
        {
            await _service.DeleteAsync(id, ct);
            return NoContent();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>Restores a soft-deleted project and its milestones and action items.</summary>
    [HttpPatch("{id:guid}/restore")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Restore(Guid id, CancellationToken ct)
    {
        try
        {
            await _service.RestoreAsync(id, ct);
            return NoContent();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (InvalidOperationException ex) when (ex is not ProjectRuleConflictException)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }
}
