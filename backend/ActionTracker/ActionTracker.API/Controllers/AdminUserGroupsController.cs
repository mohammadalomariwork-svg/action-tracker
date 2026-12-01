using System.Security.Claims;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// User groups (WO-2026-11 D-1, Q1): named lists of users that dashboards and widgets
/// can be assigned to. Managed under the <c>DashboardManagement</c> permissions (Admin
/// only by default); no Azure AD sync. 404 for an unknown or deleted group, 400 for a
/// broken rule, 409 for a duplicate name.
/// </summary>
[ApiController]
[Route("api/admin/user-groups")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class AdminUserGroupsController : ControllerBase
{
    private readonly IUserGroupService _service;

    public AdminUserGroupsController(IUserGroupService service) => _service = service;

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    /// <summary>Every group with member and dashboard counts; <c>includeDeleted</c> adds deleted ones.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.DashboardManagementView)]
    [ProducesResponseType(typeof(ApiResponse<List<UserGroupSummaryDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public Task<IActionResult> GetAll([FromQuery] bool includeDeleted, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<List<UserGroupSummaryDto>>.Ok(await _service.GetAllAsync(includeDeleted, ct))));

    /// <summary>One live group with its members.</summary>
    [HttpGet("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementView)]
    [ProducesResponseType(typeof(ApiResponse<UserGroupDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Get(Guid id, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<UserGroupDetailDto>.Ok(await _service.GetAsync(id, ct))));

    [HttpPost]
    [Authorize(Policy = PermissionPolicies.DashboardManagementCreate)]
    [ProducesResponseType(typeof(ApiResponse<UserGroupDetailDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Create([FromBody] CreateUserGroupDto dto, CancellationToken ct) =>
        Run(async () => StatusCode(StatusCodes.Status201Created,
            ApiResponse<UserGroupDetailDto>.Ok(await _service.CreateAsync(dto, CurrentUserId, ct))));

    [HttpPut("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<UserGroupDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Update(Guid id, [FromBody] UpdateUserGroupDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<UserGroupDetailDto>.Ok(await _service.UpdateAsync(id, dto, CurrentUserId, ct))));

    /// <summary>
    /// Soft delete. Assignments and widget audiences that name the group stay and match
    /// nobody until it is restored.
    /// </summary>
    [HttpDelete("{id:guid}")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementDelete)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> Delete(Guid id, CancellationToken ct) =>
        Run(async () =>
        {
            await _service.DeleteAsync(id, CurrentUserId, ct);
            return NoContent();
        });

    /// <summary>Restores a deleted group (its assignments and audiences match again). 409 when a live group has taken its name.</summary>
    [HttpPatch("{id:guid}/restore")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<UserGroupDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Restore(Guid id, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<UserGroupDetailDto>.Ok(await _service.RestoreAsync(id, CurrentUserId, ct))));

    /// <summary>Adds active users (people already in the group are skipped).</summary>
    [HttpPost("{id:guid}/members")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<UserGroupDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> AddMembers(Guid id, [FromBody] AddUserGroupMembersDto dto, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<UserGroupDetailDto>.Ok(await _service.AddMembersAsync(id, dto, CurrentUserId, ct))));

    /// <summary>Removes a member; what the group showed them ends on their next request.</summary>
    [HttpDelete("{id:guid}/members/{userId}")]
    [Authorize(Policy = PermissionPolicies.DashboardManagementEdit)]
    [ProducesResponseType(typeof(ApiResponse<UserGroupDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<string>), StatusCodes.Status404NotFound)]
    public Task<IActionResult> RemoveMember(Guid id, string userId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<UserGroupDetailDto>.Ok(await _service.RemoveMemberAsync(id, userId, CurrentUserId, ct))));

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
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<string>.Fail(ex.Message));
        }
    }
}
