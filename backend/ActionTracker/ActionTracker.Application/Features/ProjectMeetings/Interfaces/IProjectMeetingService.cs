using ActionTracker.Application.Features.ProjectMeetings.DTOs;
using Microsoft.AspNetCore.Http;

namespace ActionTracker.Application.Features.ProjectMeetings.Interfaces;

/// <summary>
/// The meetings of a project and the import of their minutes (WO-2026-14 MM-2). 404 for a project
/// the caller cannot see and for a meeting that is not one of its live ones; 403 / 409 from
/// <c>IProjectAccessService</c> and <c>ProjectContentRules</c>; 503 while the feature is off.
/// </summary>
public interface IProjectMeetingService
{
    Task<ProjectMeetingListDto> GetListAsync(Guid projectId, string userId, CancellationToken ct = default);

    Task<ProjectMeetingDetailDto> GetAsync(Guid projectId, Guid meetingId, string userId, CancellationToken ct = default);

    /// <summary>
    /// Checks in this order: the feature (503) → the project visible (404) → manage right (403) and
    /// the project accepting items (409) → one import in progress per project (409) → the caller's
    /// hourly limit (429) → the file (400) → the same file already on the project without
    /// <see cref="ProjectMeetingUploadDto.ConfirmDuplicate"/> (409). Then the meeting (Processing)
    /// and its file in one save, then the extraction is queued. Never waits for the document service.
    /// </summary>
    Task<ProjectMeetingDetailDto> UploadAsync(Guid projectId, IFormFile? file, ProjectMeetingUploadDto form, string userId, CancellationToken ct = default);

    /// <summary>A failed import again, by its uploader, under the upload's checks and limits; the stored file is sent.</summary>
    Task<ProjectMeetingDetailDto> RetryAsync(Guid projectId, Guid meetingId, string userId, CancellationToken ct = default);

    /// <summary>Soft delete, by whoever manages the project, in any status.</summary>
    Task DeleteAsync(Guid projectId, Guid meetingId, string userId, CancellationToken ct = default);
}

/// <summary>
/// Runs the extraction of a meeting's minutes in the background (Infrastructure: Hangfire; tests: a
/// recording queue). Each step is one short run of <see cref="IMeetingExtractionJob"/>.
/// </summary>
public interface IMeetingExtractionQueue
{
    /// <summary>The first step of an attempt, as soon as a worker is free.</summary>
    void Enqueue(Guid meetingId, int attempt);

    /// <summary>The next step after <paramref name="delay"/> (asking the document service about its job).</summary>
    void Schedule(Guid meetingId, int attempt, TimeSpan delay);
}

/// <summary>One step of a meeting's extraction. Runs without a signed-in user; refused inside an HTTP request.</summary>
public interface IMeetingExtractionJob
{
    Task RunAsync(Guid meetingId, int attempt, CancellationToken ct = default);
}

/// <summary>
/// Serialises imports of one user and of one project (Infrastructure: <c>sp_getapplock</c> in the
/// save's transaction; InMemory: nothing), so two uploads at the same moment cannot both pass the
/// in-progress and hourly checks.
/// </summary>
public interface IProjectMeetingImportLock
{
    Task<IProjectMeetingImportClaim> AcquireAsync(Guid projectId, string userId, CancellationToken ct = default);
}

public interface IProjectMeetingImportClaim : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
}
