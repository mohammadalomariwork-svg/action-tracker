using ActionTracker.API.Models;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ProjectMeetings.DTOs;
using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// The review of a meeting's proposed actions and the action items created from them (WO-2026-14 MM-3),
/// under <c>/api/projects/{projectId}/meetings/{meetingId}</c>, and <c>GET /api/action-items/{id}/meeting</c>.
/// <para>
/// Every review route needs <c>Projects.Edit</c> and the right to manage the project; the convert also
/// <c>ActionItems.Create</c>, the item route <c>ActionItems.View</c>. Changes need a project that accepts
/// items (Draft, Active, On Hold) and a meeting ready for review; Complete only the latter; Re-open a
/// finished review of a project that accepts items.
/// </para>
/// <para>
/// 404: the project cannot be seen, or the meeting is not one of its live ones (the item route: one
/// answer for everything that is not a meeting the caller sees). 403: no right (reason in
/// <c>message</c>). 409: the project does not accept items, the meeting is not ready for review or is
/// finished, the row was created, it changed meanwhile. 400: a value, or the meeting's date as the
/// items' source date. The convert answers 200 with every chosen row — created, or refused with the
/// web create route's status and message — and the review as it now stands.
/// </para>
/// </summary>
[ApiController]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class ProjectMeetingReviewController : ControllerBase
{
    private const string MeetingRoute = "api/projects/{projectId:guid}/meetings/{meetingId:guid}";

    private readonly IProjectMeetingReviewService _review;
    private readonly IAuthorizationService _authorization;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<ProjectMeetingReviewController> _logger;

    public ProjectMeetingReviewController(
        IProjectMeetingReviewService review,
        IAuthorizationService authorization,
        IHostEnvironment environment,
        ILogger<ProjectMeetingReviewController> logger)
    {
        _review        = review;
        _authorization = authorization;
        _environment   = environment;
        _logger        = logger;
    }

    /// <summary>The caller holds <c>ActionItems.Create</c> (the review's <c>canConvert</c>).</summary>
    private async Task<bool> HoldsCreateAsync() =>
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ActionItemsCreate)).Succeeded;

    /// <summary>The proposed actions with owner suggestions and flags, the milestones and the assignable people.</summary>
    [HttpGet(MeetingRoute + "/review")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<MeetingReviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> GetReview(Guid projectId, Guid meetingId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<MeetingReviewDto>.Ok(
            await _review.GetReviewAsync(projectId, meetingId, await HoldsCreateAsync(), ct))));

    /// <summary>The reviewer's corrections of the meeting's title, number and date (all three replaced).</summary>
    [HttpPut(MeetingRoute)]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<MeetingReviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> UpdateMeeting(Guid projectId, Guid meetingId, [FromBody] MeetingReviewMeetingUpdateDto body, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<MeetingReviewDto>.Ok(
            await _review.UpdateMeetingAsync(projectId, meetingId, body, await HoldsCreateAsync(), ct))));

    /// <summary>The reviewer's fields of one proposed action (all replaced); a created one is read-only (409).</summary>
    [HttpPut(MeetingRoute + "/actions/{actionId:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<MeetingReviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> UpdateAction(
        Guid projectId, Guid meetingId, Guid actionId, [FromBody] MeetingReviewActionUpdateDto body, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<MeetingReviewDto>.Ok(
            await _review.UpdateActionAsync(projectId, meetingId, actionId, body, await HoldsCreateAsync(), ct))));

    /// <summary>Skip a proposed action (no item is created from it). Skipping the last one left finishes the review.</summary>
    [HttpPatch(MeetingRoute + "/actions/{actionId:guid}/skip")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<MeetingReviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Skip(Guid projectId, Guid meetingId, Guid actionId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<MeetingReviewDto>.Ok(
            await _review.SetSkippedAsync(projectId, meetingId, actionId, skip: true, await HoldsCreateAsync(), ct))));

    /// <summary>Restore a skipped proposed action.</summary>
    [HttpPatch(MeetingRoute + "/actions/{actionId:guid}/unskip")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<MeetingReviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Unskip(Guid projectId, Guid meetingId, Guid actionId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<MeetingReviewDto>.Ok(
            await _review.SetSkippedAsync(projectId, meetingId, actionId, skip: false, await HoldsCreateAsync(), ct))));

    /// <summary>Finish the review: the proposed actions left become skipped.</summary>
    [HttpPost(MeetingRoute + "/complete")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<MeetingReviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Complete(Guid projectId, Guid meetingId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<MeetingReviewDto>.Ok(
            await _review.CompleteAsync(projectId, meetingId, await HoldsCreateAsync(), ct))));

    /// <summary>Re-open a finished review (the skipped rows stay skipped until restored).</summary>
    [HttpPost(MeetingRoute + "/reopen")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<MeetingReviewDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Reopen(Guid projectId, Guid meetingId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<MeetingReviewDto>.Ok(
            await _review.ReopenAsync(projectId, meetingId, await HoldsCreateAsync(), ct))));

    /// <summary>
    /// Create the action items of the chosen proposed actions, each through the web create as the caller,
    /// each row in its own transaction. 200 with every row's outcome; a whole-request refusal (no row
    /// chosen, the meeting's date missing or after today) is 400 and creates nothing.
    /// </summary>
    [HttpPost(MeetingRoute + "/convert")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [Authorize(Policy = PermissionPolicies.ActionItemsCreate)]
    [ProducesResponseType(typeof(ApiResponse<MeetingConvertResultDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Convert(Guid projectId, Guid meetingId, [FromBody] MeetingConvertRequestDto body, CancellationToken ct) =>
        Run(async () =>
        {
            var hooks = new MeetingConvertHooks(
                Validate: ValidateLikeTheWebRoute,
                RefusalOf: ex => ActionItemCreateRefusals.Of(ex, _environment.IsProduction()),
                HoldsActionItemsCreate: true);
            return Ok(ApiResponse<MeetingConvertResultDto>.Ok(await _review.ConvertAsync(projectId, meetingId, body, hooks, ct)));
        });

    /// <summary>
    /// The web create route's model validation of the DTO built for one row (its [ApiController] answer:
    /// 400, the validation title and the field messages) — null when it passes.
    /// </summary>
    private MeetingConvertRefusal? ValidateLikeTheWebRoute(ActionItemCreateDto dto)
    {
        ModelState.Clear();
        if (TryValidateModel(dto)) return null;
        var problem = new ValidationProblemDetails(ModelState);
        ModelState.Clear();
        return new MeetingConvertRefusal(StatusCodes.Status400BadRequest, problem.Title ?? "Bad Request",
            problem.Errors.ToDictionary(kv => kv.Key, kv => kv.Value));
    }

    /// <summary>
    /// The meeting an action item was created from — only while the caller sees that meeting. Everything
    /// else (a made-up id, a hidden item, an item not made from a meeting, a removed or hidden meeting)
    /// gets the same 404.
    /// </summary>
    [HttpGet("api/action-items/{id:guid}/meeting")]
    [Authorize(Policy = PermissionPolicies.ActionItemsView)]
    [ProducesResponseType(typeof(ApiResponse<ActionItemMeetingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetItemMeeting(Guid id, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ActionItemMeetingDto>.Ok(await _review.GetItemMeetingAsync(id, ct))));

    /// <summary>
    /// The service's error contract. A <c>ProjectAccessDeniedException</c> (403) is left to the exception
    /// middleware, which keeps its message. Logs name the kind of refusal only.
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
            _logger.LogInformation("Meeting review refused (409): {Kind}", ex.GetType().Name);
            return Conflict(ApiResponse<object>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            _logger.LogInformation("Meeting review refused (400): {Kind}", ex.GetType().Name);
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }
}
