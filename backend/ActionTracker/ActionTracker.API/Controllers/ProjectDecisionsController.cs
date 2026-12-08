using System.Security.Claims;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.ProjectDecisions.DTOs;
using ActionTracker.Application.Features.ProjectDecisions.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// Project decisions (WO-2026-12 F-3) at <c>/api/projects/{projectId}/decisions</c>.
/// <para>
/// Reads need <c>Projects.View</c> and a project the caller sees. Raise, edit, withdraw, delete and
/// restore need <c>Projects.Edit</c> and the right to manage the project. Decide needs
/// <c>Projects.View</c> and to be the decision owner, a sponsor of the project or an Admin — a
/// sponsor usually holds no <c>Projects.Edit</c>.
/// </para>
/// <para>
/// 404: the project cannot be seen (deleted, or in a private workspace the caller has no part in),
/// or the decision is not one of its live ones. 403: no right (the reason in <c>message</c>).
/// 409: any change to a decided or withdrawn decision (every role, Admin included); raise, edit,
/// delete or restore while the project is Pending Approval, Completed or Cancelled (decide and
/// withdraw are allowed in every status). 400: the field rules, an owner who does not see the
/// project, a milestone of another project, a needed-by date that is not a working day, an unknown
/// status filter.
/// </para>
/// </summary>
[ApiController]
[Route("api/projects/{projectId:guid}/decisions")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class ProjectDecisionsController : ControllerBase
{
    private readonly IProjectDecisionService _service;
    private readonly ILogger<ProjectDecisionsController> _logger;

    public ProjectDecisionsController(IProjectDecisionService service, ILogger<ProjectDecisionsController> logger)
    {
        _service = service;
        _logger  = logger;
    }

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    /// <summary>
    /// The project's decisions — pending first — with my rights. <c>status</c>: Pending, Decided or
    /// Withdrawn. <c>deleted=true</c>: the deleted ones instead (for those who manage the project).
    /// </summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDecisionListDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetAll(Guid projectId, [FromQuery] string? status, [FromQuery] bool deleted, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectDecisionListDto>.Ok(await _service.GetListAsync(projectId, status, deleted, ct))));

    /// <summary>Counts of the project's live decisions — equal to the list's rows for the same caller.</summary>
    [HttpGet("stats")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDecisionStatsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetStats(Guid projectId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectDecisionStatsDto>.Ok(await _service.GetStatsAsync(projectId, ct))));

    /// <summary>
    /// Who may be chosen as decision owner (Q7): people who already see the project. A caller who
    /// reaches the project only through a project role gets the project's own people.
    /// </summary>
    [HttpGet("owner-candidates")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<List<DecisionOwnerOptionDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetOwnerCandidates(Guid projectId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<List<DecisionOwnerOptionDto>>.Ok(await _service.GetOwnerCandidatesAsync(projectId, ct))));

    [HttpGet("{decisionId:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDecisionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Get(Guid projectId, Guid decisionId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectDecisionDto>.Ok(await _service.GetAsync(projectId, decisionId, ct))));

    /// <summary>Raises a decision (DEC-NNN). The owner is told (in-app and e-mail) unless they raised it.</summary>
    [HttpPost]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDecisionDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Create(Guid projectId, [FromBody] CreateProjectDecisionDto dto, CancellationToken ct) =>
        Run(async () => StatusCode(StatusCodes.Status201Created,
            ApiResponse<ProjectDecisionDto>.Ok(await _service.CreateAsync(projectId, dto, CurrentUserId, ct))));

    /// <summary>Edits a pending decision (every field replaced). A new owner is told.</summary>
    [HttpPut("{decisionId:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDecisionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Update(Guid projectId, Guid decisionId, [FromBody] UpdateProjectDecisionDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectDecisionDto>.Ok(
            await _service.UpdateAsync(projectId, decisionId, dto, CurrentUserId, ct))));

    /// <summary>Withdraws a pending decision (any project status). The owner is told in-app unless they withdrew it.</summary>
    [HttpPost("{decisionId:guid}/withdraw")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDecisionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Withdraw(Guid projectId, Guid decisionId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectDecisionDto>.Ok(
            await _service.WithdrawAsync(projectId, decisionId, CurrentUserId, ct))));

    /// <summary>
    /// Records the decision (text required; any project status). The person who raised it and the
    /// project's managers are told (in-app and e-mail), never the decider.
    /// </summary>
    [HttpPost("{decisionId:guid}/decide")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDecisionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Decide(Guid projectId, Guid decisionId, [FromBody] DecideProjectDecisionDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectDecisionDto>.Ok(
            await _service.DecideAsync(projectId, decisionId, dto, CurrentUserId, ct))));

    /// <summary>Deletes a pending decision (soft delete; its code is never reused).</summary>
    [HttpDelete("{decisionId:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete(Guid projectId, Guid decisionId, CancellationToken ct) =>
        Run(async () =>
        {
            await _service.DeleteAsync(projectId, decisionId, CurrentUserId, ct);
            return NoContent();
        });

    /// <summary>Restores a deleted decision.</summary>
    [HttpPatch("{decisionId:guid}/restore")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<ProjectDecisionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Restore(Guid projectId, Guid decisionId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectDecisionDto>.Ok(
            await _service.RestoreAsync(projectId, decisionId, CurrentUserId, ct))));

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
            _logger.LogInformation("Decision request refused (409): {Reason}", ex.Message);
            return Conflict(ApiResponse<object>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            _logger.LogInformation("Decision request refused (400): {Reason}", ex.Message);
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }
}

/// <summary>
/// The caller's decisions across projects (WO-2026-12 F-3) — My Approvals → Decisions.
/// </summary>
[ApiController]
[Route("api/decisions")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class DecisionsController : ControllerBase
{
    private readonly IProjectDecisionService _service;

    public DecisionsController(IProjectDecisionService service) => _service = service;

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    /// <summary>
    /// My pending decisions as decision owner, over the projects I see (a decision of a project I no
    /// longer see is left out), needed-by date first.
    /// </summary>
    [HttpGet("mine")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<List<ProjectDecisionDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetMine(CancellationToken ct) =>
        Ok(ApiResponse<List<ProjectDecisionDto>>.Ok(await _service.GetMineAsync(CurrentUserId, ct)));
}
