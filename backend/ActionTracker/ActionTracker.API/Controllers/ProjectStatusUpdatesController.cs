using System.Security.Claims;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.ProjectStatusUpdates.DTOs;
using ActionTracker.Application.Features.ProjectStatusUpdates.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// Project status updates (WO-2026-12 F-2) at <c>/api/projects/{projectId}/status-updates</c>.
/// <para>
/// Reads need <c>Projects.View</c> and a project the caller sees; writes need <c>Projects.Edit</c>
/// and the right to manage the project, each on the caller's own draft; "Request status update"
/// needs <c>Projects.View</c> and a sponsor, viewer or manager of the project (Q8).
/// A list holds every submitted update plus the caller's own draft.
/// </para>
/// <para>
/// 404: the project cannot be seen (deleted, or in a private workspace the caller has no part
/// in), or the update is not visible — someone else's draft is never revealed. 403: no right
/// (the reason in <c>message</c>). 409: a change to a submitted update (every role, Admin
/// included), a second draft, a request within 24 hours of the last one (naming its time), a
/// request on a project that is not Active / On Hold, nobody to ask. 400: the field rules, a
/// report date after today.
/// </para>
/// </summary>
[ApiController]
[Route("api/projects/{projectId:guid}/status-updates")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class ProjectStatusUpdatesController : ControllerBase
{
    private readonly IProjectStatusUpdateService _service;
    private readonly ILogger<ProjectStatusUpdatesController> _logger;

    public ProjectStatusUpdatesController(IProjectStatusUpdateService service, ILogger<ProjectStatusUpdatesController> logger)
    {
        _service = service;
        _logger  = logger;
    }

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    /// <summary>Submitted updates (newest first) after my draft, with the stale state, the last request and my rights.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectStatusUpdateListDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetAll(Guid projectId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectStatusUpdateListDto>.Ok(await _service.GetAsync(projectId, ct))));

    /// <summary>The latest submitted update (<c>latest</c> missing when there is none) with the project's state.</summary>
    [HttpGet("latest")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectStatusUpdateLatestDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetLatest(Guid projectId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectStatusUpdateLatestDto>.Ok(await _service.GetLatestAsync(projectId, ct))));

    /// <summary>Saves my draft, or submits at once when <c>submit</c> is true.</summary>
    [HttpPost]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<ProjectStatusUpdateDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Create(Guid projectId, [FromBody] CreateProjectStatusUpdateDto dto, CancellationToken ct) =>
        Run(async () => StatusCode(StatusCodes.Status201Created,
            ApiResponse<ProjectStatusUpdateDto>.Ok(await _service.CreateAsync(projectId, dto, CurrentUserId, ct))));

    /// <summary>Edits my draft (every field replaced).</summary>
    [HttpPut("{updateId:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<ProjectStatusUpdateDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Edit(Guid projectId, Guid updateId, [FromBody] EditProjectStatusUpdateDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectStatusUpdateDto>.Ok(
            await _service.EditAsync(projectId, updateId, dto, CurrentUserId, ct))));

    /// <summary>Submits my draft. One-way: it cannot be changed or deleted afterwards.</summary>
    [HttpPost("{updateId:guid}/submit")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<ProjectStatusUpdateDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Submit(Guid projectId, Guid updateId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectStatusUpdateDto>.Ok(
            await _service.SubmitAsync(projectId, updateId, CurrentUserId, ct))));

    /// <summary>Deletes my draft.</summary>
    [HttpDelete("{updateId:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete(Guid projectId, Guid updateId, CancellationToken ct) =>
        Run(async () =>
        {
            await _service.DeleteAsync(projectId, updateId, CurrentUserId, ct);
            return NoContent();
        });

    /// <summary>
    /// Asks the project's managers for a status update (in-app + e-mail to the lead and additional
    /// PMs, never the requester). Once per project in 24 hours; returns the project's state.
    /// </summary>
    [HttpPost("request")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectStatusUpdateStateDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> RequestUpdate(Guid projectId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectStatusUpdateStateDto>.Ok(await _service.RequestAsync(projectId, CurrentUserId, ct))));

    /// <summary>
    /// Maps the service's error contract; messages are returned so the user sees the reason. A
    /// <c>ProjectAccessDeniedException</c> (403) is left to the exception middleware, which keeps its message.
    /// </summary>
    private async Task<IActionResult> Run(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (ProjectRuleConflictException ex)
        {
            _logger.LogInformation("Status update request refused (409): {Reason}", ex.Message);
            return Conflict(ApiResponse<object>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            _logger.LogInformation("Status update request refused (400): {Reason}", ex.Message);
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }
}
