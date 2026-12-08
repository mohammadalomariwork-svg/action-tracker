using ActionTracker.Application.Features.ProjectDependencies.DTOs;

namespace ActionTracker.Application.Features.ProjectDependencies.Interfaces;

/// <summary>
/// Cross-project dependencies (WO-2026-12 F-4) — display only, they never move a date.
/// <para>
/// 404: the route's project cannot be seen, or the dependency is not one of its visible ones.
/// 403: the caller may not manage the successor's project. 409: the successor's project is closed,
/// the dependency already exists, or it would close a loop (named, over what the caller sees).
/// 400: the note, a self-link, a General milestone, an end that is not found (a hidden project is
/// answered exactly like one that does not exist).
/// </para>
/// </summary>
public interface IProjectDependencyService
{
    /// <summary>The project's dependencies whose both ends the caller sees, in three lists, with the caller's rights.</summary>
    Task<ProjectDependencyListDto> GetListAsync(Guid projectId, CancellationToken ct = default);

    /// <summary>
    /// The projects the Add form offers — the projects the caller's project list shows (workspace
    /// membership and project roles; privileged roles: every project), this project first — matching
    /// <paramref name="search"/> on code or name, at most <see cref="MaxCandidates"/>.
    /// Needs the right to manage the project.
    /// </summary>
    Task<DependencyCandidateListDto> GetCandidatesAsync(Guid projectId, string? search, string userId, CancellationToken ct = default);

    /// <summary>Adds a dependency: the route's project (or one of its milestones) needs the predecessor.</summary>
    Task<ProjectDependencyDto> CreateAsync(Guid projectId, CreateProjectDependencyDto dto, string userId, CancellationToken ct = default);

    /// <summary>Deletes (soft) a dependency of the project — either direction; the right is on the successor.</summary>
    Task DeleteAsync(Guid projectId, Guid dependencyId, string userId, CancellationToken ct = default);

    public const int MaxCandidates = 50;
}

/// <summary>
/// Serialises dependency creations (F-4) so the loop check and the insert see the same graph: on SQL
/// Server a transaction holding an exclusive application lock; on the tests' InMemory provider nothing
/// (no concurrency there). Disposing the claim without <see cref="IProjectDependencyWriteClaim.CommitAsync"/>
/// rolls back.
/// </summary>
public interface IProjectDependencyWriteLock
{
    Task<IProjectDependencyWriteClaim> AcquireAsync(CancellationToken ct = default);
}

public interface IProjectDependencyWriteClaim : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
}
