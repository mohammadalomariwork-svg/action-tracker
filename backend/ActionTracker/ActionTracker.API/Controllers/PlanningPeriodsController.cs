using System.Security.Claims;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.PlanningPeriods.DTOs;
using ActionTracker.Application.Features.PlanningPeriods.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// Planning periods (WO-2026-12 F-4) at <c>/api/planning-periods</c> — change freezes and periods for
/// information, managed with the <c>Calendars</c> permissions (Calendars admin page → Planning periods).
/// They do not change working-day maths. 404: not found. 400: the field rules, an unknown calendar, a
/// window whose end is before its start.
/// </summary>
[ApiController]
[Route("api/planning-periods")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class PlanningPeriodsController : ControllerBase
{
    private readonly IPlanningPeriodService _service;

    public PlanningPeriodsController(IPlanningPeriodService service) => _service = service;

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    /// <summary>Periods overlapping <c>from</c>..<c>to</c> (either may be left out), by start date; <c>includeDeleted</c> adds the deleted ones.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.CalendarsView)]
    [ProducesResponseType(typeof(ApiResponse<List<PlanningPeriodDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> GetAll([FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] bool includeDeleted, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<List<PlanningPeriodDto>>.Ok(await _service.GetAllAsync(from, to, includeDeleted, ct))));

    [HttpGet("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.CalendarsView)]
    [ProducesResponseType(typeof(ApiResponse<PlanningPeriodDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<PlanningPeriodDto>.Ok(await _service.GetAsync(id, ct))));

    [HttpPost]
    [Authorize(Policy = PermissionPolicies.CalendarsCreate)]
    [ProducesResponseType(typeof(ApiResponse<PlanningPeriodDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> Create([FromBody] PlanningPeriodInputDto dto, CancellationToken ct) =>
        Run(async () => StatusCode(StatusCodes.Status201Created,
            ApiResponse<PlanningPeriodDto>.Ok(await _service.CreateAsync(dto, CurrentUserId, ct))));

    /// <summary>Replaces every field (name, dates, kind, calendar, active).</summary>
    [HttpPut("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.CalendarsEdit)]
    [ProducesResponseType(typeof(ApiResponse<PlanningPeriodDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Update(Guid id, [FromBody] PlanningPeriodInputDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<PlanningPeriodDto>.Ok(await _service.UpdateAsync(id, dto, CurrentUserId, ct))));

    /// <summary>Soft delete.</summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.CalendarsDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        Run(async () =>
        {
            await _service.DeleteAsync(id, CurrentUserId, ct);
            return NoContent();
        });

    /// <summary>Restores a deleted period (the calendar restore's permission).</summary>
    [HttpPatch("{id:guid}/restore")]
    [Authorize(Policy = PermissionPolicies.CalendarsEdit)]
    [ProducesResponseType(typeof(ApiResponse<PlanningPeriodDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Restore(Guid id, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<PlanningPeriodDto>.Ok(await _service.RestoreAsync(id, CurrentUserId, ct))));

    internal static async Task<IActionResult> RunWith(ControllerBase c, Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (KeyNotFoundException ex)
        {
            return c.NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return c.BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    private Task<IActionResult> Run(Func<Task<IActionResult>> action) => RunWith(this, action);
}

/// <summary>
/// The planning periods that apply to one project (WO-2026-12 F-4), for the project Gantt's freeze bands —
/// reached through the project so its people need neither <c>Calendars.View</c> nor the workspace.
/// </summary>
[ApiController]
[Route("api/projects/{projectId:guid}/planning-periods")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class ProjectPlanningPeriodsController : ControllerBase
{
    private readonly IPlanningPeriodService _service;

    public ProjectPlanningPeriodsController(IPlanningPeriodService service) => _service = service;

    /// <summary>
    /// The active periods of the project's calendar (its workspace's, else the default) or of every calendar,
    /// overlapping <c>from</c>..<c>to</c> (the window of <c>GET /api/projects/{id}/calendar</c>). 404 when the
    /// project cannot be seen.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<List<ProjectPlanningPeriodDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetAll(Guid projectId, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct) =>
        PlanningPeriodsController.RunWith(this, async () =>
            Ok(ApiResponse<List<ProjectPlanningPeriodDto>>.Ok(await _service.GetForProjectAsync(projectId, from, to, ct))));
}
