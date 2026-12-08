using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ProjectDependencies.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ActionTracker.Infrastructure.Services;

/// <summary>
/// Serialises dependency creations (WO-2026-12 F-4). On SQL Server it opens the create's transaction and
/// takes an exclusive application lock owned by that transaction
/// (<c>sp_getapplock @Resource = 'ActionTracker.ProjectDependencies'</c>), so the loop check reads the graph
/// and the insert writes it with no other creation in between: two simultaneous creations of A → B and
/// B → A cannot both pass. Commit or rollback releases the lock. On the tests' InMemory provider (no
/// transactions, no concurrency) the claim does nothing.
/// </summary>
public sealed class ProjectDependencyWriteLock : IProjectDependencyWriteLock
{
    public const string Resource = "ActionTracker.ProjectDependencies";

    /// <summary>How long a creation waits for another one to finish before it fails (ms).</summary>
    public const int TimeoutMs = 15000;

    private readonly IAppDbContext _db;

    public ProjectDependencyWriteLock(IAppDbContext db) => _db = db;

    public async Task<IProjectDependencyWriteClaim> AcquireAsync(CancellationToken ct = default)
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
                "IF @result < 0 THROW 50041, N'Another dependency is being saved. Try again.', 1;",
                new object[] { Resource, TimeoutMs }, ct);
            return new Claim(transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private sealed class Claim : IProjectDependencyWriteClaim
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
            // Not committed: everything of the create is rolled back and the lock released.
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }
}
