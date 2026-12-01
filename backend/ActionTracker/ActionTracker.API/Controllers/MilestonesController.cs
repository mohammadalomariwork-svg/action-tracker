using ActionTracker.API.Models;
using ActionTracker.Application.Features.Milestones.DTOs;
using ActionTracker.Application.Features.Milestones.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

[ApiController]
[Route("api/projects/{projectId:guid}/milestones")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class MilestonesController : ControllerBase
{
    private readonly IMilestoneService _service;
    private readonly ILogger<MilestonesController> _logger;
    private readonly IAuthorizationService _authorization;

    public MilestonesController(IMilestoneService service, ILogger<MilestonesController> logger, IAuthorizationService authorization)
    {
        _service = service;
        _logger = logger;
        _authorization = authorization;
    }

    /// <summary>WO-2026-11 P-3 (item 7): moving the action items with the milestone changes them — the items' own edit policy.</summary>
    public const string MoveItemsNeedsEdit =
        "Moving the milestone's action items with it needs the permission to edit action items (ActionItems.Edit).";

    /// <summary>Returns all milestones for a project, ordered by sequence.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.MilestonesView)]     // WO-2026-11 P-2 (D11)
    [ProducesResponseType(typeof(ApiResponse<List<MilestoneResponseDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetByProject(Guid projectId, CancellationToken ct)
    {
        var milestones = await _service.GetByProjectAsync(projectId, ct);
        return Ok(ApiResponse<List<MilestoneResponseDto>>.Ok(milestones));
    }

    /// <summary>Returns a single milestone by ID.</summary>
    [HttpGet("{milestoneId:guid}")]
    [Authorize(Policy = PermissionPolicies.MilestonesView)]     // WO-2026-11 P-2 (D11)
    [ProducesResponseType(typeof(ApiResponse<MilestoneResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid projectId, Guid milestoneId, CancellationToken ct)
    {
        var milestone = await _service.GetByIdAsync(milestoneId, ct);
        if (milestone is null)
            return NotFound(ApiResponse<MilestoneResponseDto>.Fail($"Milestone {milestoneId} not found."));

        return Ok(ApiResponse<MilestoneResponseDto>.Ok(milestone));
    }

    /// <summary>Creates a new milestone for the project.</summary>
    [HttpPost]
    [Authorize(Policy = PermissionPolicies.MilestonesCreate)]   // WO-2026-11 P-2 (D11): UI gate Projects.Create; every holder has it
    [ProducesResponseType(typeof(ApiResponse<MilestoneResponseDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(Guid projectId, [FromBody] MilestoneCreateDto dto, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        try
        {
            var created = await _service.CreateAsync(projectId, dto, ct);
            _logger.LogInformation("Milestone {Code} created for project {ProjectId}", created.MilestoneCode, projectId);
            return Created(string.Empty, ApiResponse<MilestoneResponseDto>.Ok(created));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<MilestoneResponseDto>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<MilestoneResponseDto>.Fail(ex.Message));
        }
    }

    /// <summary>Updates an existing milestone.</summary>
    [HttpPut("{milestoneId:guid}")]
    // WO-2026-11 P-2 (D11): no policy on purpose — the milestone detail page offers Edit to
    // every user, and 1,673 active users (Team Member) lack Milestones.Edit in production.
    // WO-2026-11 P-3 (item 7): `moveActionItems: true` moves the milestone's items with it and
    // then needs ActionItems.Edit (the policy of an item's own PUT) — 403 otherwise.
    [ProducesResponseType(typeof(ApiResponse<MilestoneResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid projectId, Guid milestoneId, [FromBody] MilestoneUpdateDto dto, CancellationToken ct)
    {
        if (dto.MoveActionItems && !(await _authorization.AuthorizeAsync(User, PermissionPolicies.ActionItemsEdit)).Succeeded)
            return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<MilestoneResponseDto>.Fail(MoveItemsNeedsEdit));

        try
        {
            var updated = await _service.UpdateAsync(projectId, milestoneId, dto, ct);
            return Ok(ApiResponse<MilestoneResponseDto>.Ok(updated));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<MilestoneResponseDto>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<MilestoneResponseDto>.Fail(ex.Message));
        }
    }

    /// <summary>Soft-deletes a milestone.</summary>
    [HttpDelete("{milestoneId:guid}")]
    [Authorize(Policy = PermissionPolicies.MilestonesDelete)]   // WO-2026-11 P-2 (D11): UI gate Projects.Delete; every holder has it
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid projectId, Guid milestoneId, CancellationToken ct)
    {
        try
        {
            await _service.DeleteAsync(projectId, milestoneId, ct);
            return NoContent();
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>Returns action-item stats for a specific milestone.</summary>
    [HttpGet("{milestoneId:guid}/stats")]
    [Authorize(Policy = PermissionPolicies.MilestonesView)]     // WO-2026-11 P-2 (D11)
    [ProducesResponseType(typeof(ApiResponse<MilestoneStatsDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMilestoneStats(Guid projectId, Guid milestoneId, CancellationToken ct)
    {
        var stats = await _service.GetMilestoneStatsAsync(milestoneId, ct);
        return Ok(ApiResponse<MilestoneStatsDto>.Ok(stats));
    }

    // WO-2026-11 P-4b (D6): POST /baseline was removed. It overwrote every milestone's
    // baseline with its current dates (re-baselining); the baseline is now taken once, on
    // approval (operational: submit), for the project, its milestones and its items.
}
