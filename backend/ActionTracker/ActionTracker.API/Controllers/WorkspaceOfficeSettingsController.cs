using ActionTracker.API.Filters;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.WorkspaceOffice.DTOs;
using ActionTracker.Application.Features.WorkspaceOffice.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// Two office settings of a workspace (WO-2026-12 F-6), both on Workspace Settings:
/// <list type="bullet">
/// <item><b>Project health thresholds</b> (AM-3) — amber from N working days behind the baseline, red above N;
/// null = the system defaults (<c>Portfolio:AmberFromWorkingDays</c> / <c>RedAboveWorkingDays</c>). A project's
/// RAG uses its own workspace's pair.</item>
/// <item><b>Office staff</b> (owner decision of 2026-12-08, replacing AM-6's "items created by office staff do not
/// count") — people whose created action items count as the office's office actions, like a VP's, while they are
/// an admin or member of the workspace.</item>
/// </list>
/// Reads need <c>Workspaces.View</c> and a workspace the caller sees at workspace level (404 otherwise); writes
/// need <c>Workspaces.Edit</c> and are for the workspace's admins and the Admin role (403 with the reason for
/// others who see it). The reason of a refusal is <c>ApiResponse.message</c>.
/// </summary>
[ApiController]
[Route("api/workspaces/{workspaceId:guid}")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
[WorkspaceLevelAccess]
public class WorkspaceOfficeSettingsController : ControllerBase
{
    private readonly IWorkspaceOfficeSettingsService _service;

    public WorkspaceOfficeSettingsController(IWorkspaceOfficeSettingsService service) => _service = service;

    /// <summary>The workspace's own thresholds (null = system defaults), the system defaults and the pair in use.</summary>
    [HttpGet("health-thresholds")]
    [Authorize(Policy = PermissionPolicies.WorkspacesView)]
    [ProducesResponseType(typeof(ApiResponse<WorkspaceHealthThresholdsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetHealthThresholds(Guid workspaceId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<WorkspaceHealthThresholdsDto>.Ok(
            await _service.GetHealthThresholdsAsync(workspaceId, ct))));

    /// <summary>
    /// Saves both thresholds, or clears both ("Use system defaults"). Each 0–365 working days, amber below red;
    /// 400 with the reason otherwise.
    /// </summary>
    [HttpPut("health-thresholds")]
    [WorkspaceSettingsAccess]   // this workspace's admins or an Admin
    [Authorize(Policy = PermissionPolicies.WorkspacesEdit)]
    [ProducesResponseType(typeof(ApiResponse<WorkspaceHealthThresholdsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> SetHealthThresholds(
        Guid workspaceId, [FromBody] SetWorkspaceHealthThresholdsDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<WorkspaceHealthThresholdsDto>.Ok(
            await _service.SetHealthThresholdsAsync(workspaceId, dto, ct))));

    /// <summary>The office staff list by name; <c>counts</c> = still an admin or member of the workspace.</summary>
    [HttpGet("office-staff")]
    [Authorize(Policy = PermissionPolicies.WorkspacesView)]
    [ProducesResponseType(typeof(ApiResponse<List<WorkspaceOfficeStaffDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetOfficeStaff(Guid workspaceId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<List<WorkspaceOfficeStaffDto>>.Ok(
            await _service.GetOfficeStaffAsync(workspaceId, ct))));

    /// <summary>
    /// Adds an active admin or member of the workspace to the list (400 otherwise, 404 for an unknown user,
    /// 409 when already listed). Notifies nobody.
    /// </summary>
    [HttpPost("office-staff")]
    [WorkspaceSettingsAccess]   // this workspace's admins or an Admin
    [Authorize(Policy = PermissionPolicies.WorkspacesEdit)]
    [ProducesResponseType(typeof(ApiResponse<WorkspaceOfficeStaffDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> AddOfficeStaff(
        Guid workspaceId, [FromBody] AddWorkspaceOfficeStaffDto dto, CancellationToken ct) =>
        Run(async () => StatusCode(StatusCodes.Status201Created, ApiResponse<WorkspaceOfficeStaffDto>.Ok(
            await _service.AddOfficeStaffAsync(workspaceId, dto, ct))));

    /// <summary>Removes a person from the list. 404 when they are not on it.</summary>
    [HttpDelete("office-staff/{userId}")]
    [WorkspaceSettingsAccess]   // this workspace's admins or an Admin
    [Authorize(Policy = PermissionPolicies.WorkspacesEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> RemoveOfficeStaff(Guid workspaceId, string userId, CancellationToken ct) =>
        Run(async () =>
        {
            await _service.RemoveOfficeStaffAsync(workspaceId, userId, ct);
            return NoContent();
        });

    /// <summary>
    /// Maps the service's refusals; <c>ProjectAccessDeniedException</c> (403) is left to the exception
    /// middleware, which keeps its message.
    /// </summary>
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
        catch (WorkspaceOfficeStaffConflictException ex)
        {
            return Conflict(ApiResponse<string>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<string>.Fail(ex.Message));
        }
    }
}
