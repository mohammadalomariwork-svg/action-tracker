namespace ActionTracker.Application.Features.Workspaces.Interfaces;

/// <summary>
/// Serialises the workspace writes the parent-link rules look at (WO-2026-16 SW-1): a workspace created under a
/// parent, a parent set or cleared, a workspace edited, deactivated or restored. Without it two writes at once
/// could each pass and together make a third level, or leave an active sub-workspace under an inactive parent. On SQL
/// Server a transaction holding an exclusive application lock; on the tests' InMemory provider nothing. Disposing
/// the claim without <see cref="IWorkspaceHierarchyWriteClaim.CommitAsync"/> rolls back.
/// </summary>
public interface IWorkspaceHierarchyWriteLock
{
    Task<IWorkspaceHierarchyWriteClaim> AcquireAsync(CancellationToken ct = default);
}

public interface IWorkspaceHierarchyWriteClaim : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
}
