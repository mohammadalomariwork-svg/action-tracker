using ActionTracker.Application.Features.WorkspaceOffice.DTOs;

namespace ActionTracker.Application.Features.WorkspaceOffice.Interfaces;

/// <summary>
/// The two office settings of a workspace (WO-2026-12 F-6): its RAG thresholds (AM-3) and its office staff
/// list (owner decision of 2026-12-08). Reads: whoever sees the workspace at workspace level and through the
/// workspace resolver (404 otherwise). Writes: the workspace's admins and the Admin role
/// (<c>IProjectAccessService.EnsureCanManageWorkspaceAsync</c> — 404 when hidden, 403 otherwise).
/// </summary>
public interface IWorkspaceOfficeSettingsService
{
    Task<WorkspaceHealthThresholdsDto> GetHealthThresholdsAsync(Guid workspaceId, CancellationToken ct = default);

    /// <summary>Saves the pair, or clears it when both are null. 400 (<see cref="ArgumentException"/>) with the reason.</summary>
    Task<WorkspaceHealthThresholdsDto> SetHealthThresholdsAsync(
        Guid workspaceId, SetWorkspaceHealthThresholdsDto dto, CancellationToken ct = default);

    /// <summary>The list by name, each with whether the person counts now.</summary>
    Task<List<WorkspaceOfficeStaffDto>> GetOfficeStaffAsync(Guid workspaceId, CancellationToken ct = default);

    /// <summary>
    /// Adds an active admin or member of the workspace (400 otherwise; 404 for an unknown user;
    /// 409 <see cref="WorkspaceOfficeStaffConflictException"/> when already listed). Notifies nobody.
    /// </summary>
    Task<WorkspaceOfficeStaffDto> AddOfficeStaffAsync(
        Guid workspaceId, AddWorkspaceOfficeStaffDto dto, CancellationToken ct = default);

    /// <summary>Removes a person from the list (the row is deleted). 404 when not listed.</summary>
    Task RemoveOfficeStaffAsync(Guid workspaceId, string userId, CancellationToken ct = default);
}

/// <summary>409: the person is already on the workspace's office staff list.</summary>
public sealed class WorkspaceOfficeStaffConflictException : Exception
{
    public WorkspaceOfficeStaffConflictException(string message) : base(message) { }
}
