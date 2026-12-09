using ActionTracker.API.Models;
using ActionTracker.Application.Features.CreateTargets.DTOs;
using ActionTracker.Application.Features.CreateTargets.Interfaces;
using ActionTracker.Application.Features.CreateTargets.Services;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Application.Features.OutlookAddin.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// WO-2026-13 O-1 — the Outlook add-in's reads: the pane's context, where the caller may create
/// (workspaces, projects, a project's milestones, a place's assignee pool) and the records already
/// created from an e-mail. Every route needs <c>OutlookAddin.Use</c> (403 without it, 401 when not
/// signed in). The add-in is another door to the same rooms: <c>ActionItems.Create</c> /
/// <c>Projects.Create</c> are evaluated here with the web routes' own policies, the places come
/// from <c>IProjectAccessService</c>'s batch methods, and nothing here writes.
/// <para>
/// No route carries a workspace id in its path; the one that takes it as a query value
/// (<c>targets/assignees?workspaceId=</c>) answers only for a workspace where the caller may create
/// — which needs the workspace-level rule — and 404 with the same text for any other id, hidden
/// or not (the <c>[WorkspaceLevelAccess]</c> filter reads route values only).
/// </para>
/// </summary>
[ApiController]
[Route("api/outlook-addin")]
[Authorize(Policy = PermissionPolicies.OutlookAddinUse)]
public class OutlookAddinController : ControllerBase
{
    public const string ForMustBeKnown = "'for' must be actionItem or project.";

    private readonly IOutlookAddinService _addin;
    private readonly ICreateTargetsService _targets;
    private readonly IAuthorizationService _authorization;

    public OutlookAddinController(IOutlookAddinService addin, ICreateTargetsService targets, IAuthorizationService authorization)
    {
        _addin = addin;
        _targets = targets;
        _authorization = authorization;
    }

    /// <summary>The create policies of the web routes, evaluated for the caller.</summary>
    private async Task<CreatePermissions> CreatePermissionsAsync() => new(
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ActionItemsCreate)).Succeeded,
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ProjectsCreate)).Succeeded);

    /// <summary>The read policies of the records' own routes, evaluated for the caller.</summary>
    private async Task<LinkReadPermissions> ReadPermissionsAsync() => new(
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ActionItemsView)).Succeeded,
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ProjectsView)).Succeeded);

    /// <summary>
    /// The signed-in user; <c>canCreateActionItem</c>, <c>canCreateProject</c>, <c>canAddToProject</c>
    /// (each true only when at least one target exists); the upload rules; the web app's address.
    /// </summary>
    [HttpGet("context")]
    [ProducesResponseType(typeof(ApiResponse<OutlookAddinContextDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Context(CancellationToken ct) =>
        Ok(ApiResponse<OutlookAddinContextDto>.Ok(await _addin.GetContextAsync(await CreatePermissionsAsync(), ct)));

    /// <summary>
    /// The active workspaces where the create would be accepted: <c>for=actionItem</c> (a standalone
    /// action item) or <c>for=project</c> (also whether the caller is on the Project Managers list and
    /// whether a strategic project is possible there).
    /// </summary>
    [HttpGet("targets/workspaces")]
    [ProducesResponseType(typeof(ApiResponse<List<WorkspaceTargetDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> WorkspaceTargets([FromQuery(Name = "for")] string? kind, CancellationToken ct)
    {
        CreateTargetKind? parsed = kind?.Trim().ToLowerInvariant() switch
        {
            "actionitem" => CreateTargetKind.ActionItem,
            "project"    => CreateTargetKind.Project,
            _            => null,
        };
        if (parsed is null)
            return BadRequest(ApiResponse<object>.Fail(ForMustBeKnown));
        return Ok(ApiResponse<List<WorkspaceTargetDto>>.Ok(
            await _targets.GetWorkspaceTargetsAsync(parsed.Value, await CreatePermissionsAsync(), ct)));
    }

    /// <summary>
    /// The projects the caller may add an action item to today (manages it; Draft, Active or On Hold),
    /// searched by code or name, one page (default 20, at most 50). <c>canOpenWorkspace</c> false =
    /// reached only through a project role: use the project's own routes, never a workspace route.
    /// </summary>
    [HttpGet("targets/projects")]
    [ProducesResponseType(typeof(ApiResponse<ProjectTargetPageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ProjectTargets(
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = CreateTargetsService.DefaultPageSize,
        CancellationToken ct = default)
    {
        try
        {
            return Ok(ApiResponse<ProjectTargetPageDto>.Ok(
                await _targets.GetProjectTargetsAsync(search, page, pageSize, await CreatePermissionsAsync(), ct)));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>The live milestones of a project target with their planned windows; the General milestone marked. 404 when it is not a target.</summary>
    [HttpGet("targets/projects/{projectId:guid}/milestones")]
    [ProducesResponseType(typeof(ApiResponse<ProjectTargetMilestonesDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Milestones(Guid projectId, CancellationToken ct)
    {
        try
        {
            return Ok(ApiResponse<ProjectTargetMilestonesDto>.Ok(
                await _targets.GetMilestonesAsync(projectId, await CreatePermissionsAsync(), ct)));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>
    /// The assignee pool of one target — <c>workspaceId</c> (a standalone item) or <c>projectId</c> —
    /// as the web forms use it, and which of the given <c>emails</c> (repeated or comma-separated,
    /// at most 50) are in it. An address outside the pool is answered "not assignable" only.
    /// 400 for neither / both / too many; 404 when the place is not a target.
    /// </summary>
    [HttpGet("targets/assignees")]
    [ProducesResponseType(typeof(ApiResponse<AssigneeTargetsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Assignees(
        [FromQuery] Guid? workspaceId, [FromQuery] Guid? projectId, [FromQuery] string[]? emails, CancellationToken ct)
    {
        try
        {
            return Ok(ApiResponse<AssigneeTargetsDto>.Ok(await _targets.GetAssigneesAsync(
                workspaceId, projectId, emails ?? Array.Empty<string>(), await CreatePermissionsAsync(), ct)));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>
    /// The records created from this e-mail that the caller may see (each through its own query
    /// filters and read permission): type, code, title, status and address; newest first.
    /// </summary>
    [HttpGet("links")]
    [ProducesResponseType(typeof(ApiResponse<List<EmailLinkRecordDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Links([FromQuery] string? internetMessageId, CancellationToken ct)
    {
        try
        {
            return Ok(ApiResponse<List<EmailLinkRecordDto>>.Ok(
                await _addin.GetLinksAsync(internetMessageId, await ReadPermissionsAsync(), ct)));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }
}
