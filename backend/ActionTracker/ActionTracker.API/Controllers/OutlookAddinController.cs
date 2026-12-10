using System.Security.Claims;
using System.Text.Json;
using ActionTracker.API.Extensions;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.CreateTargets.DTOs;
using ActionTracker.Application.Features.CreateTargets.Interfaces;
using ActionTracker.Application.Features.CreateTargets.Services;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.OutlookAddin;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Application.Features.OutlookAddin.Interfaces;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Features.Tags;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace ActionTracker.API.Controllers;

/// <summary>
/// WO-2026-13 O-1 — the Outlook add-in's reads: the pane's context, where the caller may create
/// (workspaces, projects, a project's milestones, a place's assignee pool) and the records already
/// created from an e-mail. Every route needs <c>OutlookAddin.Use</c> (403 without it, 401 when not
/// signed in). The add-in is another door to the same rooms: <c>ActionItems.Create</c> /
/// <c>Projects.Create</c> are evaluated here with the web routes' own policies, the places come
/// from <c>IProjectAccessService</c>'s batch methods, and nothing here writes.
/// <para>
/// No route carries a workspace id in its path; the one that takes it in its body
/// (<c>POST targets/assignees</c>) answers only for a workspace where the caller may create
/// — which needs the workspace-level rule — and 404 with the same text for any other id, hidden
/// or not (the <c>[WorkspaceLevelAccess]</c> filter reads route values only).
/// </para>
/// <para>
/// WO-2026-13 O-2: the two convert routes write. Each needs <c>OutlookAddin.Use</c> <b>and</b> the
/// web create route's policy, builds the web route's create DTO from the <c>payload</c> part, runs
/// the same validation and the same service, and answers a refusal with the web route's status and
/// message. The record and its <c>EmailLink</c> are one save; files follow, each through
/// <c>DocumentService</c>, and a refused file never cancels the record (AM-3: a project takes none).
/// </para>
/// <para>
/// WO-2026-13 O-6: <c>links</c> is a POST with the message id in the body (owner decision 1 — kept out of
/// addresses and so out of server and proxy logs); the convert routes are rate limited
/// (<see cref="OutlookAddinRateLimiting"/>: 30 per user per 10 minutes, 429) and each conversion writes
/// one structured log line without any e-mail content (<see cref="ConversionLogRules"/>).
/// O-6-02: <c>targets/assignees</c> is a POST too — the e-mail's addresses travel in the body, never in
/// an address; no route of the add-in reads anything of the e-mail from a query string.
/// </para>
/// </summary>
[ApiController]
[Route("api/outlook-addin")]
[Authorize(Policy = PermissionPolicies.OutlookAddinUse)]
public class OutlookAddinController : ControllerBase
{
    public const string ForMustBeKnown = "'for' must be actionItem or project.";

    /// <summary>
    /// The largest convert request (payload and files together). Each file is held to
    /// <c>DocumentService</c>'s own limit after the record is saved; this only stops a request
    /// that could never be stored.
    /// </summary>
    public const long MaxConvertRequestBytes = 64L * 1024 * 1024;

    public const string PayloadRequired =
        "The payload is required: send the record's fields and 'email' as a JSON part named 'payload'.";
    public const string PayloadNotJson = "The payload is not valid JSON.";

    private readonly IOutlookAddinService _addin;
    private readonly ICreateTargetsService _targets;
    private readonly IEmailConversionService _conversion;
    private readonly IAuthorizationService _authorization;
    private readonly JsonSerializerOptions _json;
    private readonly ILogger<OutlookAddinController> _logger;

    public OutlookAddinController(
        IOutlookAddinService addin, ICreateTargetsService targets, IEmailConversionService conversion,
        IAuthorizationService authorization, IOptions<JsonOptions> json, ILogger<OutlookAddinController> logger)
    {
        _addin = addin;
        _targets = targets;
        _conversion = conversion;
        _authorization = authorization;
        // MVC's own options, so the payload reads exactly like the web route's [FromBody].
        _json = json.Value.JsonSerializerOptions;
        _logger = logger;
    }

    private string CurrentUserId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? string.Empty;

    /// <summary>The create policies of the web routes, evaluated for the caller.</summary>
    private async Task<CreatePermissions> CreatePermissionsAsync() => new(
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ActionItemsCreate)).Succeeded,
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ProjectsCreate)).Succeeded);

    /// <summary>The caller as <c>DocumentsController</c> builds it, so each file meets the upload route's rules.</summary>
    private async Task<DocumentCaller> DocumentCallerAsync() => new(
        CurrentUserId,
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ActionItemsView)).Succeeded,
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ActionItemsEdit)).Succeeded,
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ProjectsView)).Succeeded,
        (await _authorization.AuthorizeAsync(User, PermissionPolicies.ProjectsEdit)).Succeeded);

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
    /// as the web forms use it, and which of the given <c>emails</c> (each entry one address or a
    /// comma- / semicolon-separated list, at most 50 in all) are in it. An address outside the pool is
    /// answered "not assignable" only. 400 for neither / both / too many; 404 when the place is not a target.
    /// O-6-02: a read sent as a POST — the body <c>{ "workspaceId" | "projectId": "…", "emails": ["…"] }</c>
    /// carries the e-mail's addresses, so they never appear in an address (GET answers 405). Writes nothing.
    /// </summary>
    [HttpPost("targets/assignees")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ApiResponse<AssigneeTargetsDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Assignees(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] AssigneeTargetsQueryDto? query, CancellationToken ct)
    {
        try
        {
            return Ok(ApiResponse<AssigneeTargetsDto>.Ok(await _targets.GetAssigneesAsync(
                query?.WorkspaceId, query?.ProjectId, query?.Emails ?? Array.Empty<string>(), await CreatePermissionsAsync(), ct)));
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
    /// O-6: a read sent as a POST — the body <c>{ "internetMessageId": "…" }</c> carries the e-mail's
    /// message id, so it never appears in an address (owner decision 1). Writes nothing.
    /// </summary>
    [HttpPost("links")]
    [Consumes("application/json")]
    [ProducesResponseType(typeof(ApiResponse<List<EmailLinkRecordDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> Links(
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] EmailLinksQueryDto? query, CancellationToken ct)
    {
        try
        {
            return Ok(ApiResponse<List<EmailLinkRecordDto>>.Ok(
                await _addin.GetLinksAsync(query?.InternetMessageId, await ReadPermissionsAsync(), ct)));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }
    // -------------------------------------------------------------------------
    // WO-2026-13 O-2 — convert an e-mail
    // -------------------------------------------------------------------------

    /// <summary>
    /// Creates an action item from an e-mail. <c>multipart/form-data</c>: a part <c>payload</c> — the
    /// web create body (<c>POST /api/action-items</c>) with <c>email</c> { internetMessageId,
    /// conversationId, subject, senderName, senderEmail, receivedAt, bodyText } beside its fields — and
    /// file parts (any name). The item gets source Email, "&lt;sender&gt;, &lt;received day&gt;" and the
    /// received day; the description is cleaned and cut at its limit; the e-mail's text is kept on the
    /// link. 201 with the item as the web route answers it, the link id and each file attached or
    /// skipped with the reason. Rate limited with the project route: 429 after 30 in 10 minutes (O-6).
    /// </summary>
    [HttpPost("action-items")]
    [Authorize(Policy = PermissionPolicies.ActionItemsCreate)]
    [EnableRateLimiting(OutlookAddinRateLimiting.ConvertPolicy)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxConvertRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxConvertRequestBytes)]
    [ProducesResponseType(typeof(ApiResponse<EmailActionItemResultDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ConvertToActionItem([FromForm] string? payload, CancellationToken ct)
    {
        if (ReadPayload<ActionItemCreateDto>(payload, out var dto, out var email, out var client) is { } refused)
            return refused;

        var (description, descriptionCut) = _conversion.PrepareDescription(dto!.Description, EmailLinkEntityTypes.ActionItem);
        dto.Description = description!;
        if (!Validate(dto))
            return ValidationProblem(ModelState);

        EmailActionItemResultDto result;
        try
        {
            result = await _conversion.CreateActionItemAsync(
                dto, email!, descriptionCut, Request.Form.Files.ToList(), await DocumentCallerAsync(), ct);
        }
        // The web route's own answers (ActionItemsController.Create); everything else goes to the
        // exception middleware there and here alike.
        catch (NonWorkingDateException ex)
        {
            return BadRequest(ApiResponse<EmailActionItemResultDto>.Fail(ex.Message));
        }
        catch (TagRuleException ex)
        {
            return BadRequest(ApiResponse<EmailActionItemResultDto>.Fail(ex.Message));
        }
        catch (ActionSourceRuleException ex)
        {
            return BadRequest(ApiResponse<EmailActionItemResultDto>.Fail(ex.Message));
        }
        catch (TagsUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, ApiResponse<EmailActionItemResultDto>.Fail(ex.Message));
        }

        LogConversion(EmailLinkEntityTypes.ActionItem, result.ActionItem.Id, result.Files, client);
        return CreatedAtRoute(
            nameof(ActionItemsController.GetById),
            new { id = result.ActionItem.Id },
            ApiResponse<EmailActionItemResultDto>.Ok(result));
    }

    /// <summary>
    /// Creates a project from an e-mail. <c>multipart/form-data</c>: a part <c>payload</c> — the web
    /// create body (<c>POST /api/projects</c>) with the same <c>email</c> block. The description is
    /// cleaned and cut at its limit; the e-mail's text is kept on the link; the project-created
    /// notifications go out as on the web route. A project takes no files (AM-3): any file part is
    /// reported skipped with the upload route's reason. Rate limited with the action-item route (O-6).
    /// </summary>
    [HttpPost("projects")]
    [Authorize(Policy = PermissionPolicies.ProjectsCreate)]
    [EnableRateLimiting(OutlookAddinRateLimiting.ConvertPolicy)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxConvertRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxConvertRequestBytes)]
    [ProducesResponseType(typeof(ApiResponse<EmailProjectResultDto>), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ConvertToProject([FromForm] string? payload, CancellationToken ct)
    {
        if (ReadPayload<ProjectCreateDto>(payload, out var dto, out var email, out var client) is { } refused)
            return refused;

        var (description, descriptionCut) = _conversion.PrepareDescription(dto!.Description, EmailLinkEntityTypes.Project);
        dto.Description = description;
        if (!Validate(dto))
            return ValidationProblem(ModelState);

        try
        {
            var result = await _conversion.CreateProjectAsync(
                dto, email!, descriptionCut, Request.Form.Files.ToList(), await DocumentCallerAsync(), ct);
            LogConversion(EmailLinkEntityTypes.Project, result.Project.Id, result.Files, client);
            return Created($"/api/projects/{result.Project.Id}", ApiResponse<EmailProjectResultDto>.Ok(result));
        }
        // The web route's own answer (ProjectsController.Create).
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<EmailProjectResultDto>.Fail(ex.Message));
        }
    }

    /// <summary>
    /// O-6: the one log line of a conversion — the six values of <see cref="ConversionLogRules.Template"/>
    /// and nothing of the e-mail (no subject, text, address, message id or file name).
    /// </summary>
    private void LogConversion(string entityType, Guid entityId, IEnumerable<ConvertedFileDto> files, string? client)
    {
        var (attached, skipped) = ConversionLogRules.Files(files);
        _logger.LogInformation(ConversionLogRules.Template,
            CurrentUserId, entityType, entityId, attached, skipped, ConversionLogRules.Client(client));
    }

    /// <summary>
    /// Reads the payload into the web route's create DTO, the <c>email</c> block and the pane's
    /// <c>client</c> (the Office platform, for the log line only; unknown fields are ignored, as on the
    /// web route); null when both are usable, else the 400 to answer.
    /// </summary>
    private IActionResult? ReadPayload<T>(
        string? payload, out T? dto, out EmailConversionRules.EmailOrigin? email, out string? client)
        where T : class
    {
        dto = null;
        email = null;
        client = null;
        if (string.IsNullOrWhiteSpace(payload))
            return BadRequest(ApiResponse<object>.Fail(PayloadRequired));

        EmailEnvelope? envelope;
        try
        {
            dto = JsonSerializer.Deserialize<T>(payload, _json);
            envelope = JsonSerializer.Deserialize<EmailEnvelope>(payload, _json);
        }
        catch (JsonException ex)
        {
            // The same shape as the web route's answer to a body it cannot read.
            ModelState.AddModelError(ex.Path is { Length: > 0 } path ? path : "payload", PayloadNotJson);
            return ValidationProblem(ModelState);
        }
        if (dto is null)
            return BadRequest(ApiResponse<object>.Fail(PayloadRequired));
        client = envelope?.Client;

        try
        {
            email = EmailConversionRules.Check(envelope?.Email);
        }
        catch (EmailConversionRuleException ex)
        {
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
        return null;
    }

    /// <summary>The web route's model validation (data annotations and FluentValidation), run on the DTO.</summary>
    private bool Validate(object dto)
    {
        ModelState.Clear();
        return TryValidateModel(dto);
    }

    private sealed class EmailEnvelope
    {
        public EmailMessageDto? Email { get; set; }

        /// <summary>O-6: the Office platform the pane runs in (<c>Office.context.diagnostics.platform</c>), for the log line.</summary>
        public string? Client { get; set; }
    }
}
