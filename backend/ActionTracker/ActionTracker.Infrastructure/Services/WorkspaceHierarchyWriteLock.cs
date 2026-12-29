using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ActionTracker.Infrastructure.Services;

/// <summary>
/// Serialises the workspace writes the parent-link rules look at (WO-2026-16 SW-1). On SQL Server it opens the
/// write's transaction and takes an exclusive application lock owned by it
/// (<c>sp_getapplock @Resource = 'ActionTracker.WorkspaceHierarchy'</c>), so the rules read the links and the save
/// changes them with no other such write in between. Commit or rollback releases the lock. On the tests' InMemory
/// provider (no transactions, no concurrency) the claim does nothing. The same pattern as
/// <see cref="ProjectDependencyWriteLock"/>.
/// </summary>
public sealed class WorkspaceHierarchyWriteLock : IWorkspaceHierarchyWriteLock
{
    public const string Resource = "ActionTracker.WorkspaceHierarchy";

    /// <summary>How long a write waits for another one to finish before it fails (ms).</summary>
    public const int TimeoutMs = 15000;

    private readonly IAppDbContext _db;

    public WorkspaceHierarchyWriteLock(IAppDbContext db) => _db = db;

    public async Task<IWorkspaceHierarchyWriteClaim> AcquireAsync(CancellationToken ct = default)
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
                "IF @result < 0 THROW 50043, N'Another workspace is being saved. Try again.', 1;",
                new object[] { Resource, TimeoutMs }, ct);
            return new Claim(transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private sealed class Claim : IWorkspaceHierarchyWriteClaim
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
            // Not committed: everything of the write is rolled back and the lock released.
            await _transaction.DisposeAsync();
            _transaction = null;
        }
    }
}
