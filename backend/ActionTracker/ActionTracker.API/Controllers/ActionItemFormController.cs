using ActionTracker.API.Models;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Calendars.DTOs;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// WO-2026-16 SW-2b: what the edit form of an existing action item needs from its workspace, reached through the
/// item — its assignees and creator often do not have the workspace in their list. An item the caller cannot see is
/// 404. Where the item is reached only through a project role (private workspace), and for the project's own people,
/// the project routes' <c>Projects.View</c> applies: these routes show nobody more than those do.
/// </summary>
[ApiController]
[Route("api/action-items/{id:guid}")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class ActionItemFormController : ControllerBase
{
    private readonly IProjectPeopleService _people;
    private readonly IWorkCalendarService _calendars;
    private readonly IAuthorizationService _authorization;

    public ActionItemFormController(IProjectPeopleService people, IWorkCalendarService calendars, IAuthorizationService authorization)
    {
        _people = people;
        _calendars = calendars;
        _authorization = authorization;
    }

    /// <summary>
    /// The working calendar of the item's workspace, for whoever can open the item — the shape, the window and the
    /// refusals of <c>GET /api/workspaces/{id}/calendar</c>.
    /// </summary>
    [HttpGet("calendar")]
    [ProducesResponseType(typeof(ApiResponse<WorkspaceCalendarDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Calendar(Guid id, [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, CancellationToken ct)
        => Run<WorkspaceCalendarDto>(async () =>
            await _calendars.GetWorkspaceCalendarAsync(await _people.GetItemWorkspaceAsync(id, await CanViewProjectsAsync()), from, to, ct));

    /// <summary>
    /// The assignee picker of the item and its sub-items, for whoever may work on the item (403 otherwise): the
    /// workspace's assignable users, for a project item with the project's team members.
    /// </summary>
    [HttpGet("assignable-users")]
    [ProducesResponseType(typeof(ApiResponse<List<AssignableUserDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> AssignableUsers(Guid id)
        => Run<List<AssignableUserDto>>(async () => await _people.GetAssignableUsersForItemAsync(id, await CanViewProjectsAsync()));

    private async Task<bool> CanViewProjectsAsync()
        => (await _authorization.AuthorizeAsync(User, PermissionPolicies.ProjectsView)).Succeeded;

    private async Task<IActionResult> Run<T>(Func<Task<T>> read)
    {
        try
        {
            return Ok(ApiResponse<T>.Ok(await read()));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<T>.Fail(ex.Message));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<T>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<T>.Fail(ex.Message));
        }
    }
}
