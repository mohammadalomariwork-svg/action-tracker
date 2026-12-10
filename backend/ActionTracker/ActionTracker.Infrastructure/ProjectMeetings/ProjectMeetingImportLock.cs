using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ActionTracker.Infrastructure.ProjectMeetings;

/// <summary>
/// Serialises minutes imports (WO-2026-14 MM-2). On SQL Server it opens the import's transaction and
/// takes two exclusive application locks owned by it — first the user's, then the project's, always
/// in that order (no deadlock) — so the in-progress check, the hourly count and the insert see no
/// other import of the same user or project in between. Commit or rollback releases them. On the
/// tests' InMemory provider the claim does nothing.
/// </summary>
public sealed class ProjectMeetingImportLock : IProjectMeetingImportLock
{
    public const string UserResourcePrefix = "ActionTracker.MeetingImport.User:";
    public const string ProjectResourcePrefix = "ActionTracker.MeetingImport.Project:";

    /// <summary>How long an import waits for another one to finish its checks before it fails (ms).</summary>
    public const int TimeoutMs = 15000;

    private readonly IAppDbContext _db;

    public ProjectMeetingImportLock(IAppDbContext db) => _db = db;

    public async Task<IProjectMeetingImportClaim> AcquireAsync(Guid projectId, string userId, CancellationToken ct = default)
    {
        var context = (DbContext)_db;
        if (!context.Database.IsRelational() || context.Database.CurrentTransaction is not null)
            return new Claim(transaction: null);

        var transaction = await context.Database.BeginTransactionAsync(ct);
        try
        {
            // sp_getapplock resources are at most 255 characters: a user id is at most 450, so it is hashed.
            var userResource = UserResourcePrefix + Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(userId.ToLowerInvariant())));
            await GetLockAsync(context, userResource, ct);
            await GetLockAsync(context, ProjectResourcePrefix + projectId.ToString("N"), ct);
            return new Claim(transaction);
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private static Task GetLockAsync(DbContext context, string resource, CancellationToken ct) =>
        context.Database.ExecuteSqlRawAsync(
            "DECLARE @result int; " +
            "EXEC @result = sp_getapplock @Resource = {0}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = {1}; " +
            "IF @result < 0 THROW 50042, N'Another import of these minutes is being saved. Try again.', 1;",
            new object[] { resource, TimeoutMs }, ct);

    private sealed class Claim : IProjectMeetingImportClaim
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
