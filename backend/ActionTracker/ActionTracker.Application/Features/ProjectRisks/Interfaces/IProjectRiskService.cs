using ActionTracker.Application.Features.ProjectRisks.DTOs;
using ActionTracker.Application.Helpers;

namespace ActionTracker.Application.Features.ProjectRisks.Interfaces;

/// <summary>
/// Risks of one project. WO-2026-12 AM-9: every method works under a live project the caller sees and on a risk of
/// that project; otherwise it answers like a missing record (null / <see cref="KeyNotFoundException"/> → 404).
/// </summary>
public interface IProjectRiskService
{
    /// <param name="kind">WO-2026-12 F-1: "Risk" or "Issue" (any case); another value is refused (<see cref="ArgumentException"/>).</param>
    Task<PagedResult<ProjectRiskSummaryDto>> GetByProjectAsync(Guid projectId, int page, int pageSize, string? status, string? rating, string? category, string? kind = null, CancellationToken ct = default);
    Task<ProjectRiskDto?> GetByIdAsync(Guid projectId, Guid id, CancellationToken ct = default);
    Task<ProjectRiskDto> CreateAsync(CreateProjectRiskDto dto, string userId, string userDisplayName, CancellationToken ct = default);
    Task<ProjectRiskDto> UpdateAsync(Guid projectId, Guid id, UpdateProjectRiskDto dto, CancellationToken ct = default);
    Task SoftDeleteAsync(Guid projectId, Guid id, CancellationToken ct = default);
    Task RestoreAsync(Guid projectId, Guid id, CancellationToken ct = default);
    Task<ProjectRiskStatsDto> GetStatsAsync(Guid projectId, CancellationToken ct = default);
}
