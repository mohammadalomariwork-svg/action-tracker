using ActionTracker.API.Models;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Application.Features.OutlookAddin.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// WO-2026-13 O-2 (AM-3): the e-mails a record was created from, with their kept text — for the web
/// application's record pages (O-6), so it needs no <c>OutlookAddin.Use</c>. One route serves both
/// record types, so their read policies (<c>ActionItems.View</c> / <c>Projects.View</c>) are evaluated
/// here and passed on (403 without the type's); the record must load through its own query filters
/// for the caller, else 404 with one text — hidden, deleted and unknown alike.
/// </summary>
[ApiController]
[Route("api/email-links")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class EmailLinksController : ControllerBase
{
    private readonly IOutlookAddinService _addin;
    private readonly IAuthorizationService _authorization;

    public EmailLinksController(IOutlookAddinService addin, IAuthorizationService authorization)
    {
        _addin = addin;
        _authorization = authorization;
    }

    /// <summary>
    /// <c>?entityType=ActionItem|Project&amp;entityId=</c> — the record's e-mail links, newest first:
    /// subject, sender, received, the e-mail's text, who created the record from it and when.
    /// </summary>
    [HttpGet]
    [ProducesResponseType(typeof(ApiResponse<List<EmailLinkDetailDto>>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ForRecord([FromQuery] string? entityType, [FromQuery] Guid entityId, CancellationToken ct)
    {
        var permissions = new LinkReadPermissions(
            (await _authorization.AuthorizeAsync(User, PermissionPolicies.ActionItemsView)).Succeeded,
            (await _authorization.AuthorizeAsync(User, PermissionPolicies.ProjectsView)).Succeeded);
        try
        {
            return Ok(ApiResponse<List<EmailLinkDetailDto>>.Ok(
                await _addin.GetRecordLinksAsync(entityType, entityId, permissions, ct)));
        }
        catch (UnauthorizedAccessException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, ApiResponse<object>.Fail(ex.Message));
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
}
