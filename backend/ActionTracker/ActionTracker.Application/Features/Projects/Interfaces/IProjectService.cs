using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Helpers;

namespace ActionTracker.Application.Features.Projects.Interfaces;

public interface IProjectService
{
    Task<PagedResult<ProjectResponseDto>> GetAllAsync(ProjectFilterDto filter, CancellationToken ct);
    Task<ProjectResponseDto?> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>
    /// WO-2026-14 MM-5: <see cref="GetByIdAsync"/> plus <see cref="ProjectResponseDto.MeetingCount"/> — the answer of
    /// <c>GET /api/projects/{id}</c> only; null when the caller cannot see the project.
    /// </summary>
    Task<ProjectResponseDto?> GetByIdWithMeetingCountAsync(Guid id, CancellationToken ct);
    Task<ProjectResponseDto> CreateAsync(ProjectCreateDto dto, string userId, CancellationToken ct);
    Task<ProjectResponseDto> UpdateAsync(Guid id, ProjectUpdateDto dto, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
    Task RestoreAsync(Guid id, CancellationToken ct);
    Task<List<StrategicObjectiveOptionDto>> GetStrategicObjectivesForWorkspaceAsync(Guid workspaceId, CancellationToken ct);
    Task<ProjectStatsDto> GetStatsAsync(Guid projectId, CancellationToken ct);

    /// <summary>
    /// WO-2026-11 P-4, rule 6: the project's existing records that break the
    /// planned-date nesting rule, read-only; null when the project is hidden or missing.
    /// </summary>
    Task<ProjectDateConflictsDto?> GetDateConflictsAsync(Guid projectId, CancellationToken ct);

    /// <summary>
    /// WO-2026-11 P-4b (rule 6): the project's schedule changes after its baseline, newest
    /// first; null when the caller cannot see the project (404).
    /// </summary>
    Task<ProjectScheduleChangesDto?> GetScheduleChangesAsync(Guid projectId, CancellationToken ct);
}
