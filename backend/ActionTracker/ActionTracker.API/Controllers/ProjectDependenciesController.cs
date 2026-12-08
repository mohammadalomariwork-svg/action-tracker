using System.Security.Claims;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.ProjectDependencies.DTOs;
using ActionTracker.Application.Features.ProjectDependencies.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// Cross-project dependencies (WO-2026-12 F-4) at <c>/api/projects/{projectId}/dependencies</c> —
/// <b>display only</b>: a dependency never moves a date.
/// <para>
/// Reads need <c>Projects.View</c> and a project the caller sees; a dependency is returned only when the
/// caller sees both its ends (no placeholder, no count). Add and delete need <c>Projects.Edit</c> and the
/// right to manage the successor's project while it is open; the candidates for the Add form need
/// <c>Projects.Edit</c> and the right to manage the route's project.
/// </para>
/// <para>
/// 404: the project cannot be seen, or the dependency is not one of its visible ones. 403: no right (the
/// reason in <c>message</c>). 409: the successor's project is Pending Approval, Completed or Cancelled;
/// the dependency already exists; it would close a loop (named). 400: the note (≤ 500), a self-link, a
/// General milestone, an end that is not found — a project the caller cannot see is answered exactly like
/// one that does not exist.
/// </para>
/// </summary>
[ApiController]
[Route("api/projects/{projectId:guid}/dependencies")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class ProjectDependenciesController : ControllerBase
{
    private readonly IProjectDependencyService _service;
    private readonly ILogger<ProjectDependenciesController> _logger;

    public ProjectDependenciesController(IProjectDependencyService service, ILogger<ProjectDependenciesController> logger)
    {
        _service = service;
        _logger  = logger;
    }

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    /// <summary>
    /// The project's dependencies — what it needs, what needs it, and those between its own milestones —
    /// with slack in working days and my right to delete each.
    /// </summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDependencyListDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetAll(Guid projectId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectDependencyListDto>.Ok(await _service.GetListAsync(projectId, ct))));

    /// <summary>
    /// Projects the Add form offers (this project first, with its milestones), matching <c>search</c> on
    /// code or name — the projects my project list shows; at most 50 (<c>hasMore</c> says there are more).
    /// </summary>
    [HttpGet("candidates")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<DependencyCandidateListDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetCandidates(Guid projectId, [FromQuery] string? search, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<DependencyCandidateListDto>.Ok(
            await _service.GetCandidatesAsync(projectId, search, CurrentUserId, ct))));

    /// <summary>Adds a dependency: this project (or one of its milestones) needs the predecessor. Nobody is notified.</summary>
    [HttpPost]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDependencyDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Create(Guid projectId, [FromBody] CreateProjectDependencyDto dto, CancellationToken ct) =>
        Run(async () => StatusCode(StatusCodes.Status201Created,
            ApiResponse<ProjectDependencyDto>.Ok(await _service.CreateAsync(projectId, dto, CurrentUserId, ct))));

    /// <summary>Deletes a dependency of this project (either direction; soft delete). The right is on the successor's project.</summary>
    [HttpDelete("{dependencyId:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete(Guid projectId, Guid dependencyId, CancellationToken ct) =>
        Run(async () =>
        {
            await _service.DeleteAsync(projectId, dependencyId, CurrentUserId, ct);
            return NoContent();
        });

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
            _logger.LogInformation("Dependency request refused (409): {Reason}", ex.Message);
            return Conflict(ApiResponse<object>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            _logger.LogInformation("Dependency request refused (400): {Reason}", ex.Message);
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }
}
