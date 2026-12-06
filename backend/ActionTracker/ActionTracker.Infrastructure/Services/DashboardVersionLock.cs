using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ActionTracker.Infrastructure.Services;

/// <summary>
/// The version check of a dashboard builder save (WO-2026-11 D-4). On SQL Server it opens the save's
/// transaction and stamps the dashboard row with a conditional update —
/// <c>UPDATE Dashboards SET UpdatedAt = @now … WHERE Id = @id AND IsDeleted = 0 AND COALESCE(UpdatedAt, CreatedAt) = @expected</c> —
/// so the row stays locked until the save commits or rolls back. A second save built on the same version
/// waits on that lock and then matches no row: exactly one of them succeeds. Disposing the claim without a
/// commit rolls the stamp back with everything else.
/// <para>
/// The EF InMemory provider of the tests has neither transactions nor <c>ExecuteUpdate</c>: there the versions
/// are only compared (no concurrency guarantee is needed there).
/// </para>
/// </summary>
public sealed class DashboardVersionLock : IDashboardVersionLock
{
    private readonly IAppDbContext _db;

    public DashboardVersionLock(IAppDbContext db) => _db = db;

    public async Task<IDashboardSaveClaim> ClaimAsync(
        Guid dashboardId, DateTime expectedVersion, string userId, CancellationToken ct = default)
    {
        var context = (DbContext)_db;
        if (!context.Database.IsRelational())
        {
            var stored = await _db.Dashboards.AsNoTracking()   // query filter: not deleted
                .Where(d => d.Id == dashboardId)
                .Select(d => (DateTime?)(d.UpdatedAt ?? d.CreatedAt))
                .FirstOrDefaultAsync(ct);
            return new Claim(
                stored is null ? DashboardClaimResult.NotFound
                : stored.Value.Ticks == expectedVersion.Ticks ? DashboardClaimResult.Claimed
                : DashboardClaimResult.Stale,
                transaction: null);
        }

        var transaction = await context.Database.BeginTransactionAsync(ct);
        try
        {
            var expected = new DateTime(expectedVersion.Ticks, DateTimeKind.Unspecified);
            var now = DateTime.UtcNow;
            var stamped = await _db.Dashboards   // query filter: not deleted
                .Where(d => d.Id == dashboardId && (d.UpdatedAt ?? d.CreatedAt) == expected)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.UpdatedAt, now)
                    .SetProperty(d => d.UpdatedByUserId, userId), ct);
            if (stamped == 1) return new Claim(DashboardClaimResult.Claimed, transaction);

            var exists = await _db.Dashboards.AsNoTracking().AnyAsync(d => d.Id == dashboardId, ct);
            await transaction.RollbackAsync(ct);
            await transaction.DisposeAsync();
            return new Claim(exists ? DashboardClaimResult.Stale : DashboardClaimResult.NotFound, transaction: null);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private sealed class Claim : IDashboardSaveClaim
    {
        private IDbContextTransaction? _transaction;

        public Claim(DashboardClaimResult result, IDbContextTransaction? transaction)
        {
            Result = result;
            _transaction = transaction;
        }

        public DashboardClaimResult Result { get; }

        public async Task CommitAsync(CancellationToken ct = default)
        {
            if (Result != DashboardClaimResult.Claimed)
                throw new InvalidOperationException("Only a claimed save can be committed.");
            if (_transaction is not null) await _transaction.CommitAsync(ct);
        }

        /// <summary>Without a commit the transaction rolls back (stamp included). Safe to call twice.</summary>
        public async ValueTask DisposeAsync()
        {
            var transaction = _transaction;
            _transaction = null;
            if (transaction is not null) await transaction.DisposeAsync();
        }
    }
}
