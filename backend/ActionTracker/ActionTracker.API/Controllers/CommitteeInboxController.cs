using ActionTracker.API.Models;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.CommitteeInbox;
using ActionTracker.Application.Features.CommitteeInbox.DTOs;
using ActionTracker.Application.Features.CommitteeInbox.Interfaces;
using ActionTracker.Application.Features.CreateTargets.DTOs;
using ActionTracker.Application.Features.CreateTargets.Interfaces;
using ActionTracker.Application.Features.CreateTargets.Services;
using ActionTracker.Application.Features.Tags;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ActionTracker.API.Controllers;

/// <summary>
/// WO-2026-15 CM-1 — the committee inbox: the committee actions the committees management system
/// writes into its table <c>dbo.CMT_ActionsInbox</c> for a person, turned into action items (Create
/// action) or set aside (Dismiss). Every inbox route needs <c>ActionItems.Create</c>;
/// <c>committee-origin</c> needs <c>ActionItems.View</c>.
/// <para>
/// A caller sees only their own open rows; any other row id is answered like a made-up one (404). The
/// places offered are <c>ICreateTargetsService</c>'s, narrowed to those whose assignee pool holds the
/// caller (Q3) — a place left out is answered like any other place that is not a target. Convert
/// builds the web create DTO, runs the same validation and <c>IActionItemService.CreateAsync</c>, and
/// answers a refusal with the web route's status and message; a refusal leaves the row unread and
/// unchanged. No route carries a workspace id in its path.
/// </para>
/// </summary>
[ApiController]
[Authorize]
public class CommitteeInboxController : ControllerBase
{
    private readonly ICommitteeInboxService _inbox;
    private readonly ICreateTargetsService _targets;
    private readonly IAuthorizationService _authorization;

    public CommitteeInboxController(
        ICommitteeInboxService inbox, ICreateTargetsService targets, IAuthorizationService authorization)
    {
        _inbox = inbox;
        _targets = targets;
        _authorization = authorization;
    }

    /// <summary>The create policies of the web routes, evaluated for the caller.</summary>
    private async Task<CreatePermissions> CreatePermissionsAsync() => new(
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ActionItemsCreate)).Succeeded,
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ProjectsCreate)).Succeeded);

    // ── The inbox ────────────────────────────────────────────────────────────

    /// <summary>
    /// The caller's open committee actions (unread, not converted or dismissed), newest first, one page
    /// (default 20, at most 50), with the values the Create form starts from. <c>available</c> false =
    /// the committees system's table cannot be read (the list is empty).
    /// </summary>
    [HttpGet("api/committee-inbox")]
    [Authorize(Policy = PermissionPolicies.ActionItemsCreate)]
    [ProducesResponseType(typeof(ApiResponse<CommitteeInboxPageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1, [FromQuery] int pageSize = CommitteeInboxRules.DefaultPageSize, CancellationToken ct = default) =>
        Ok(ApiResponse<CommitteeInboxPageDto>.Ok(await _inbox.GetMineAsync(page, pageSize, ct)));

    /// <summary>How many open committee actions the caller has (the My Actions badge).</summary>
    [HttpGet("api/committee-inbox/count")]
    [Authorize(Policy = PermissionPolicies.ActionItemsCreate)]
    [ProducesResponseType(typeof(ApiResponse<CommitteeInboxCountDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Count(CancellationToken ct) =>
        Ok(ApiResponse<CommitteeInboxCountDto>.Ok(await _inbox.CountMineAsync(ct)));

    // ── Where the item may go (Q3) ───────────────────────────────────────────

    /// <summary>The active workspaces where the caller may create a standalone action item and be assigned, by title.</summary>
    [HttpGet("api/committee-inbox/targets/workspaces")]
    [Authorize(Policy = PermissionPolicies.ActionItemsCreate)]
    [ProducesResponseType(typeof(ApiResponse<List<WorkspaceTargetDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> WorkspaceTargets(CancellationToken ct) =>
        Ok(ApiResponse<List<WorkspaceTargetDto>>.Ok(await _targets.GetWorkspaceTargetsAsync(
            CreateTargetKind.ActionItem, await CreatePermissionsAsync(), ct, CreateTargetAssignee.Caller)));

    /// <summary>
    /// The projects the caller may add an action item to today and be assigned in, searched by code or
    /// name, one page (default 20, at most 50).
    /// </summary>
    [HttpGet("api/committee-inbox/targets/projects")]
    [Authorize(Policy = PermissionPolicies.ActionItemsCreate)]
    [ProducesResponseType(typeof(ApiResponse<ProjectTargetPageDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> ProjectTargets(
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = CreateTargetsService.DefaultPageSize,
        CancellationToken ct = default)
    {
        try
        {
            return Ok(ApiResponse<ProjectTargetPageDto>.Ok(await _targets.GetProjectTargetsAsync(
                search, page, pageSize, await CreatePermissionsAsync(), ct, CreateTargetAssignee.Caller)));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>The live milestones of a project target with their planned windows. 404 when it is not a target for the caller.</summary>
    [HttpGet("api/committee-inbox/targets/projects/{projectId:guid}/milestones")]
    [Authorize(Policy = PermissionPolicies.ActionItemsCreate)]
    [ProducesResponseType(typeof(ApiResponse<ProjectTargetMilestonesDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Milestones(Guid projectId, CancellationToken ct)
    {
        try
        {
            return Ok(ApiResponse<ProjectTargetMilestonesDto>.Ok(await _targets.GetMilestonesAsync(
                projectId, await CreatePermissionsAsync(), ct, CreateTargetAssignee.Caller)));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>
    /// The assignee pool of one place — <c>workspaceId</c> (a standalone item) or <c>projectId</c> — as
    /// the web forms offer it; the caller is in it. 400 for neither / both; 404 when the place is not a
    /// target for the caller.
    /// </summary>
    [HttpGet("api/committee-inbox/targets/assignees")]
    [Authorize(Policy = PermissionPolicies.ActionItemsCreate)]
    [ProducesResponseType(typeof(ApiResponse<List<AssignableUserDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Assignees([FromQuery] Guid? workspaceId, [FromQuery] Guid? projectId, CancellationToken ct)
    {
        try
        {
            var targets = await _targets.GetAssigneesAsync(
                workspaceId, projectId, Array.Empty<string>(), await CreatePermissionsAsync(), ct, CreateTargetAssignee.Caller);
            return Ok(ApiResponse<List<AssignableUserDto>>.Ok(targets.Pool));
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

    // ── Create action / Dismiss ──────────────────────────────────────────────

    /// <summary>
    /// Creates an action item from one of the caller's open committee actions: the caller is the first
    /// assignee; source Meeting, the committee / meeting reference and the meeting date. In one
    /// transaction the row is marked read (<c>ReadDate</c> set) and a line
    /// <c>KUMMAND_ACTION_ID=…;CODE=…;BY=…;AT=…</c> is appended to its notes. 201 with the item as
    /// <c>GET /api/action-items/{id}</c> answers it. 404: not the caller's row, or a place that is not a
    /// target for them; 409: already converted or dismissed (also when another request won); 400 /
    /// 403 / 409 / 422 / 503 of the web create route otherwise — the row then stays unread and unchanged.
    /// </summary>
    [HttpPost("api/committee-inbox/{inboxId:int}/convert")]
    [Authorize(Policy = PermissionPolicies.ActionItemsCreate)]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ApiResponse<CommitteeInboxConvertResultDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Convert(int inboxId, [FromBody] CommitteeInboxConvertDto body, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        ActionItemCreateDto dto;
        try
        {
            dto = await _inbox.PrepareConversionAsync(inboxId, body, await CreatePermissionsAsync(), ct);
        }
        catch (Exception ex) when (InboxAnswer(ex) is { } answer)
        {
            return answer;
        }

        // The web route's model validation (data annotations and FluentValidation), on its own DTO.
        ModelState.Clear();
        if (!TryValidateModel(dto))
            return ValidationProblem(ModelState);

        CommitteeInboxConvertResultDto result;
        try
        {
            result = await _inbox.ConvertAsync(inboxId, dto, ct);
        }
        catch (CommitteeInboxHandledException ex)
        {
            return Conflict(ApiResponse<object>.Fail(ex.Message));
        }
        // The web route's own answers (ActionItemsController.Create); everything else goes to the
        // exception middleware there and here alike.
        catch (NonWorkingDateException ex)
        {
            return BadRequest(ApiResponse<CommitteeInboxConvertResultDto>.Fail(ex.Message));
        }
        catch (TagRuleException ex)
        {
            return BadRequest(ApiResponse<CommitteeInboxConvertResultDto>.Fail(ex.Message));
        }
        catch (ActionSourceRuleException ex)
        {
            return BadRequest(ApiResponse<CommitteeInboxConvertResultDto>.Fail(ex.Message));
        }
        catch (TagsUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, ApiResponse<CommitteeInboxConvertResultDto>.Fail(ex.Message));
        }

        return CreatedAtRoute(
            nameof(ActionItemsController.GetById),
            new { id = result.ActionItem.Id },
            ApiResponse<CommitteeInboxConvertResultDto>.Ok(result));
    }

    /// <summary>
    /// Sets one of the caller's open committee actions aside without an action item (Q5): marks it read
    /// (<c>ReadDate</c> set) and appends <c>KUMMAND_DISMISSED;BY=…;AT=…;REASON=…</c> to its notes. The
    /// reason is optional (at most 200 characters, one line). 204; 404 / 409 / 400 / 503 as convert.
    /// </summary>
    [HttpPost("api/committee-inbox/{inboxId:int}/dismiss")]
    [Authorize(Policy = PermissionPolicies.ActionItemsCreate)]
    [Consumes("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Dismiss(
        int inboxId, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CommitteeInboxDismissDto? body, CancellationToken ct)
    {
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);
        try
        {
            await _inbox.DismissAsync(inboxId, body?.Reason, ct);
            return NoContent();
        }
        catch (Exception ex) when (InboxAnswer(ex) is { } answer)
        {
            return answer;
        }
    }

    // ── Where an item came from ──────────────────────────────────────────────

    /// <summary>
    /// The committee and meeting an action item was created from in the committee inbox, for anyone who
    /// sees the item. 404 — one text — for an unknown or hidden item, an item not from a meeting, or one
    /// whose inbox row is not found.
    /// </summary>
    [HttpGet("api/action-items/{id:guid}/committee-origin")]
    [Authorize(Policy = PermissionPolicies.ActionItemsView)]
    [ProducesResponseType(typeof(ApiResponse<CommitteeOriginDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Origin(Guid id, CancellationToken ct)
    {
        try
        {
            return Ok(ApiResponse<CommitteeOriginDto>.Ok(await _inbox.GetOriginAsync(id, ct)));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
    }

    /// <summary>The inbox's own refusals before anything is written: 404, 409, 400, 503.</summary>
    private IActionResult? InboxAnswer(Exception ex) => ex switch
    {
        KeyNotFoundException => NotFound(ApiResponse<object>.Fail(ex.Message)),
        CommitteeInboxHandledException => Conflict(ApiResponse<object>.Fail(ex.Message)),
        CommitteeInboxUnavailableException => StatusCode(StatusCodes.Status503ServiceUnavailable, ApiResponse<object>.Fail(ex.Message)),
        ArgumentException => BadRequest(ApiResponse<object>.Fail(ex.Message)),
        _ => null,
    };
}
