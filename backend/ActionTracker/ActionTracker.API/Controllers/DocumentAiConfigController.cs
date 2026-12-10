using System.Security.Claims;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.DocumentAi.DTOs;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// AI document parsing settings — the ConverterAPI connection (WO-2026-14 MM-1). The key is
/// written here and never read back: responses carry only <c>hasApiKey</c>.
/// </summary>
[ApiController]
[Route("api/document-ai-config")]
public class DocumentAiConfigController : ControllerBase
{
    private readonly IDocumentAiConfigService _service;

    public DocumentAiConfigController(IDocumentAiConfigService service) => _service = service;

    private string? UserId => User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

    /// <summary>The settings (defaults when none are saved) and why the feature cannot be on. Never the key.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.DocumentAiView)]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        Ok(ApiResponse<DocumentAiConfigDto>.Ok(await _service.GetAsync(ct)));

    /// <summary>
    /// Saves. Missing fields keep their value; a missing or blank <c>apiKey</c> keeps the saved key.
    /// 400 — a field breaks its rule; 422 — a new key while this server cannot protect it, or the
    /// feature left on while it cannot work (the reason says which); 409 — two first saves at once.
    /// </summary>
    [HttpPut]
    [Authorize(Policy = PermissionPolicies.DocumentAiEdit)]
    public async Task<IActionResult> Update([FromBody] UpdateDocumentAiConfigDto dto, CancellationToken ct)
    {
        if (dto is null)
            return BadRequest(ApiResponse<string>.Fail("Request body is required."));
        try
        {
            var saved = await _service.UpdateAsync(dto, UserId, ct);
            return Ok(ApiResponse<DocumentAiConfigDto>.Ok(saved, "AI document parsing settings saved."));
        }
        catch (DocumentAiConfigRefusedException ex)
        {
            return UnprocessableEntity(ApiResponse<string>.Fail(ex.Message));
        }
        catch (DocumentAiConfigConflictException ex)
        {
            return Conflict(ApiResponse<string>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ApiResponse<string>.Fail(ex.Message));
        }
    }

    /// <summary>
    /// GetServerTime (no key), then GetCapabilities with the saved key — no document is sent. Works
    /// whether or not the feature is switched on. Each step's outcome in the application's words.
    /// </summary>
    [HttpPost("test")]
    [Authorize(Policy = PermissionPolicies.DocumentAiEdit)]
    public async Task<IActionResult> Test(CancellationToken ct) =>
        Ok(ApiResponse<DocumentAiTestResultDto>.Ok(await _service.TestAsync(UserId, ct)));
}

/// <summary>Whether importing minutes is offered — any signed-in user, <c>{ enabled }</c> only (WO-2026-14 MM-1).</summary>
[ApiController]
[Route("api/document-ai")]
[Authorize]
public class DocumentAiStatusController : ControllerBase
{
    private readonly IDocumentAiConfigService _service;

    public DocumentAiStatusController(IDocumentAiConfigService service) => _service = service;

    [HttpGet("status")]
    public async Task<IActionResult> Status(CancellationToken ct) =>
        Ok(ApiResponse<DocumentAiStatusDto>.Ok(new DocumentAiStatusDto { Enabled = await _service.IsActiveAsync(ct) }));
}
