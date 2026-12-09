namespace ActionTracker.Application.Features.Dashboards.Snapshots;

/// <summary>
/// Serialises the snapshot job's writes (WO-2026-12 F-7) when several API instances run it at once: on
/// SQL Server a transaction holding an exclusive application lock, so the second writer reads the first
/// one's rows and updates them instead of inserting duplicates; on the tests' InMemory provider nothing.
/// Disposing the claim without <see cref="IProjectSnapshotWriteClaim.CommitAsync"/> rolls back.
/// </summary>
public interface IProjectSnapshotWriteLock
{
    Task<IProjectSnapshotWriteClaim> AcquireAsync(CancellationToken ct = default);
}

public interface IProjectSnapshotWriteClaim : IAsyncDisposable
{
    Task CommitAsync(CancellationToken ct = default);
}
