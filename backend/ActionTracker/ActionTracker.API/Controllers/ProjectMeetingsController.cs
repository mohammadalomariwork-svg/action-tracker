using System.Globalization;
using System.Security.Claims;
using ActionTracker.API.Models;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.ProjectMeetings;
using ActionTracker.Application.Features.ProjectMeetings.DTOs;
using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Infrastructure.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ActionTracker.API.Controllers;

/// <summary>
/// The meetings of a project, read from uploaded minutes (WO-2026-14 MM-2), at
/// <c>/api/projects/{projectId}/meetings</c>.
/// <para>
/// Reads need <c>Projects.View</c> and a project the caller sees. Upload and retry need
/// <c>Projects.Edit</c>, the right to manage the project and a project that accepts items (Draft,
/// Active, On Hold); retry only for the uploader of a failed import. Remove needs <c>Projects.Edit</c>
/// and the manage right.
/// </para>
/// <para>
/// 404: the project cannot be seen, or the meeting is not one of its live ones. 403: no right (the
/// reason in <c>message</c>). 409: the project is closed, an import is already running on it, the
/// same file was imported before (<c>data</c> says by whom and when; send <c>confirmDuplicate</c>),
/// a retry of an import that did not fail. 429: the caller's imports of the last hour reached the
/// limit (<c>Retry-After</c>). 400: the file. 503: AI document parsing is off or not set up.
/// Upload and retry answer 202 with the record at once; the minutes are read in the background.
/// </para>
/// </summary>
[ApiController]
[Route("api/projects/{projectId:guid}/meetings")]
[Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]
public class ProjectMeetingsController : ControllerBase
{
    /// <summary>The 10 MB file plus the form's other fields.</summary>
    public const long RequestLimitBytes = 11 * 1024 * 1024;

    private readonly IProjectMeetingService _service;
    private readonly ILogger<ProjectMeetingsController> _logger;

    public ProjectMeetingsController(IProjectMeetingService service, ILogger<ProjectMeetingsController> logger)
    {
        _service = service;
        _logger  = logger;
    }

    private string CurrentUserId => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? string.Empty;

    /// <summary>The project's meetings, newest meeting date first, with my rights.</summary>
    [HttpGet]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectMeetingListDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> GetAll(Guid projectId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectMeetingListDto>.Ok(await _service.GetListAsync(projectId, CurrentUserId, ct))));

    /// <summary>One meeting: what was read from its minutes (plain text), the statistics and the proposed actions.</summary>
    [HttpGet("{meetingId:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsView)]
    [ProducesResponseType(typeof(ApiResponse<ProjectMeetingDetailDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public Task<IActionResult> Get(Guid projectId, Guid meetingId, CancellationToken ct) =>
        Run(async () => Ok(ApiResponse<ProjectMeetingDetailDto>.Ok(await _service.GetAsync(projectId, meetingId, CurrentUserId, ct))));

    /// <summary>
    /// Imports minutes (<c>multipart/form-data</c>: <c>file</c> — PDF or Word .docx, up to 10 MB —,
    /// optional <c>title</c>, <c>confirmDuplicate</c>). Answers 202 with the record (Processing).
    /// </summary>
    [HttpPost]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(RequestLimitBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = RequestLimitBytes)]
    [ProducesResponseType(typeof(ApiResponse<ProjectMeetingDetailDto>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<ProjectMeetingDuplicateDto>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> Upload(Guid projectId, IFormFile? file, [FromForm] ProjectMeetingUploadDto form, CancellationToken ct) =>
        Run(async () =>
        {
            var meeting = await _service.UploadAsync(projectId, file, form, CurrentUserId, ct);
            return Accepted(ApiResponse<ProjectMeetingDetailDto>.Ok(meeting));
        });

    /// <summary>Reads a failed import's stored file again (its uploader only). Answers 202 with the record.</summary>
    [HttpPost("{meetingId:guid}/retry")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(typeof(ApiResponse<ProjectMeetingDetailDto>), StatusCodes.Status202Accepted)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status503ServiceUnavailable)]
    public Task<IActionResult> Retry(Guid projectId, Guid meetingId, CancellationToken ct) =>
        Run(async () => Accepted(ApiResponse<ProjectMeetingDetailDto>.Ok(await _service.RetryAsync(projectId, meetingId, CurrentUserId, ct))));

    /// <summary>Removes the meeting record (soft delete). Action items already created from it stay.</summary>
    [HttpDelete("{meetingId:guid}")]
    [Authorize(Policy = PermissionPolicies.ProjectsEdit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    public Task<IActionResult> Delete(Guid projectId, Guid meetingId, CancellationToken ct) =>
        Run(async () =>
        {
            await _service.DeleteAsync(projectId, meetingId, CurrentUserId, ct);
            return NoContent();
        });

    /// <summary>
    /// Maps the service's error contract. A <c>ProjectAccessDeniedException</c> (403) is left to the
    /// exception middleware, which keeps its message. Logs name the kind of refusal only — never a
    /// file name, a title or anything of a document.
    /// </summary>
    private async Task<IActionResult> Run(Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (DocumentAiUnavailableException ex)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, ApiResponse<object>.Fail(ex.Message));
        }
        catch (KeyNotFoundException ex)
        {
            return NotFound(ApiResponse<object>.Fail(ex.Message));
        }
        catch (ProjectMeetingLimitException ex)
        {
            var seconds = Math.Max(1, (int)Math.Ceiling((ex.FreesAt - DateTime.UtcNow).TotalSeconds));
            Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
            _logger.LogInformation("Meeting import refused (429): hourly limit");
            return StatusCode(StatusCodes.Status429TooManyRequests, ApiResponse<object>.Fail(ex.Message));
        }
        catch (ProjectMeetingDuplicateFileException ex)
        {
            _logger.LogInformation("Meeting import refused (409): the same file is already a meeting of the project");
            return Conflict(new ApiResponse<ProjectMeetingDuplicateDto>
            {
                Success = false,
                Message = ex.Message,
                Data = new ProjectMeetingDuplicateDto
                {
                    MeetingId = ex.MeetingId, UploadedByName = ex.UploadedByName, UploadedAt = ex.UploadedAt,
                },
            });
        }
        catch (ProjectRuleConflictException ex)
        {
            _logger.LogInformation("Meeting request refused (409): {Kind}", ex.GetType().Name);
            return Conflict(ApiResponse<object>.Fail(ex.Message));
        }
        catch (ArgumentException ex)
        {
            _logger.LogInformation("Meeting request refused (400): {Kind}", ex.GetType().Name);
            return BadRequest(ApiResponse<object>.Fail(ex.Message));
        }
    }
}
