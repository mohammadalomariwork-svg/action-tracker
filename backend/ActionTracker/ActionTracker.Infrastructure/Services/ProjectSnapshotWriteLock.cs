using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboards.Snapshots;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ActionTracker.Infrastructure.Services;

/// <summary>
/// Serialises the weekly snapshot job's writes (WO-2026-12 F-7) across API instances: on SQL Server it opens
/// the write's transaction and takes an exclusive application lock owned by it
/// (<c>sp_getapplock @Resource = 'ActionTracker.ProjectSnapshots'</c>), so a second writer reads the first one's
/// rows and updates them. Commit or rollback releases the lock. On the tests' InMemory provider the claim does
/// nothing. The same pattern as <see cref="ProjectDependencyWriteLock"/>.
/// </summary>
public sealed class ProjectSnapshotWriteLock : IProjectSnapshotWriteLock
{
    public const string Resource = "ActionTracker.ProjectSnapshots";

    /// <summary>How long a run waits for another instance's write to finish before it fails (ms).</summary>
    public const int TimeoutMs = 60000;

    private readonly IAppDbContext _db;

    public ProjectSnapshotWriteLock(IAppDbContext db) => _db = db;

    public async Task<IProjectSnapshotWriteClaim> AcquireAsync(CancellationToken ct = default)
    {
        var context = (DbContext)_db;
        if (!context.Database.IsRelational() || context.Database.CurrentTransaction is not null)
            return new Claim(transaction: null);

        var transaction = await context.Database.BeginTransactionAsync(ct);
        try
        {
            await context.Database.ExecuteSqlRawAsync(
                "DECLARE @result int; " +
                "EXEC @result = sp_getapplock @Resource = {0}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = {1}; " +
                "IF @result < 0 THROW 50042, N'Another snapshot run is writing. Try again.', 1;",
                new object[] { Resource, TimeoutMs }, ct);
            return new Claim(transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private sealed class Claim : IProjectSnapshotWriteClaim
    {
        private IDbContextTransaction? _transaction;

        public Claim(IDbContextTransaction? transaction) => _transaction = transaction;

        public async Task CommitAsync(CancellationToken ct = default)
        {
            if (_transaction is null) return;
            await _transaction.CommitAsync(ct);
            await _transaction.DisposeAsync();
            _transaction = null;
        }

        public async ValueTask DisposeAsync()
        {
            if (_transaction is null) return;
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }
}
