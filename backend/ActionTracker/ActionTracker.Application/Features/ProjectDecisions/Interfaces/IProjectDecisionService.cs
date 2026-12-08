using ActionTracker.Application.Features.ProjectDecisions.DTOs;

namespace ActionTracker.Application.Features.ProjectDecisions.Interfaces;

/// <summary>
/// Project decisions (WO-2026-12 F-3). Every method answers 404 (<see cref="KeyNotFoundException"/>)
/// for a project the caller cannot see or a decision that is not one of the project's live ones;
/// 403 (<c>ProjectAccessDeniedException</c>) without the right; 409 for a decided or withdrawn
/// decision (every role) and for raise / edit / delete / restore on a closed project; 400 for the
/// field rules, an unknown decision owner, a milestone of another project and a needed-by date
/// that is not a working day.
/// </summary>
public interface IProjectDecisionService
{
    /// <summary>
    /// The project's decisions; <paramref name="status"/> = Pending, Decided or Withdrawn (any case;
    /// another value is 400). <paramref name="deleted"/>: the deleted ones instead — for those who
    /// manage the project (403 otherwise).
    /// </summary>
    Task<ProjectDecisionListDto> GetListAsync(Guid projectId, string? status, bool deleted, CancellationToken ct = default);

    Task<ProjectDecisionDto> GetAsync(Guid projectId, Guid decisionId, CancellationToken ct = default);

    /// <summary>Counts by the list's rules — equal to the list's rows for the same caller.</summary>
    Task<ProjectDecisionStatsDto> GetStatsAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>Who may be chosen as decision owner (Q7) — for those who manage the project.</summary>
    Task<List<DecisionOwnerOptionDto>> GetOwnerCandidatesAsync(Guid projectId, CancellationToken ct = default);

    Task<ProjectDecisionDto> CreateAsync(Guid projectId, CreateProjectDecisionDto dto, string userId, CancellationToken ct = default);

    Task<ProjectDecisionDto> UpdateAsync(Guid projectId, Guid decisionId, UpdateProjectDecisionDto dto, string userId, CancellationToken ct = default);

    Task<ProjectDecisionDto> WithdrawAsync(Guid projectId, Guid decisionId, string userId, CancellationToken ct = default);

    Task<ProjectDecisionDto> DecideAsync(Guid projectId, Guid decisionId, DecideProjectDecisionDto dto, string userId, CancellationToken ct = default);

    Task DeleteAsync(Guid projectId, Guid decisionId, string userId, CancellationToken ct = default);

    Task<ProjectDecisionDto> RestoreAsync(Guid projectId, Guid decisionId, string userId, CancellationToken ct = default);

    /// <summary>The caller's pending decisions as decision owner, over the projects they see.</summary>
    Task<List<ProjectDecisionDto>> GetMineAsync(string userId, CancellationToken ct = default);
}
