using ActionTracker.Application.Features.ProjectStatusUpdates.DTOs;

namespace ActionTracker.Application.Features.ProjectStatusUpdates.Interfaces;

/// <summary>
/// Project status updates (WO-2026-12 F-2). Reads: whoever sees the project. Writes:
/// whoever may manage it (<c>IProjectAccessService.EnsureCanManageAsync</c>), each on
/// their own draft. Requests: <c>IProjectAccessService.EnsureCanRequestStatusUpdateAsync</c>.
/// <para>
/// Errors: <see cref="KeyNotFoundException"/> (404) when the project cannot be seen
/// (deleted, or in a private workspace the caller has no part in) or the update is not
/// visible to the caller — someone else's draft included, so its existence is never
/// revealed; <c>ProjectAccessDeniedException</c> (403) without the right;
/// <see cref="ProjectStatusUpdateLockedException"/> (409) for an edit, submit or delete of
/// a submitted update, for every role; <see cref="ProjectStatusUpdateConflictException"/>
/// (409) for a second draft, a request within 24 hours of the last one (naming its time),
/// a project that is not Active / On Hold, or nobody to ask; 400 for the field rules and a
/// report date after today.
/// </para>
/// </summary>
public interface IProjectStatusUpdateService
{
    /// <summary>Submitted updates (newest submitted first) after the caller's own draft, with the project's state.</summary>
    Task<ProjectStatusUpdateListDto> GetAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>The latest submitted update (or none) with the project's state.</summary>
    Task<ProjectStatusUpdateLatestDto> GetLatestAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>Creates the caller's draft, or a submitted update when <c>dto.Submit</c> is true (then notifies).</summary>
    Task<ProjectStatusUpdateDto> CreateAsync(Guid projectId, CreateProjectStatusUpdateDto dto, string userId, CancellationToken ct = default);

    /// <summary>Replaces the fields of the caller's own draft.</summary>
    Task<ProjectStatusUpdateDto> EditAsync(Guid projectId, Guid updateId, EditProjectStatusUpdateDto dto, string userId, CancellationToken ct = default);

    /// <summary>Submits the caller's own draft (one-way), then notifies.</summary>
    Task<ProjectStatusUpdateDto> SubmitAsync(Guid projectId, Guid updateId, string userId, CancellationToken ct = default);

    /// <summary>Soft-deletes the caller's own draft.</summary>
    Task DeleteAsync(Guid projectId, Guid updateId, string userId, CancellationToken ct = default);

    /// <summary>
    /// Records a "Request status update" and notifies the lead and additional PMs (never the
    /// requester). Refused (409) when another request was made in the last 24 hours — nothing is
    /// recorded or sent then. Returns the project's state after the request.
    /// </summary>
    Task<ProjectStatusUpdateStateDto> RequestAsync(Guid projectId, string userId, CancellationToken ct = default);
}

/// <summary>
/// The once-per-project-in-24-hours rule of "Request status update" (WO-2026-12 F-2), as one
/// atomic step: the request is recorded only when no request for the project lies after
/// <c>blockingAfter</c>. On SQL Server a conditional insert under an update-range lock, so of two
/// simultaneous requests exactly one is recorded; on the InMemory test provider a check, then the insert.
/// </summary>
public interface IStatusUpdateRequestRecorder
{
    /// <summary>True when the request was recorded; false when a blocking one exists (nothing written).</summary>
    Task<bool> TryRecordAsync(
        Guid requestId, Guid projectId, string userId, DateTime requestedAt, DateTime blockingAfter, CancellationToken ct = default);
}
