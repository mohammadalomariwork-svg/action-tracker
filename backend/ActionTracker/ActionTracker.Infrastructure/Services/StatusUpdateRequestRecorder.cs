using System.Data;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ProjectStatusUpdates.Interfaces;
using ActionTracker.Domain.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Infrastructure.Services;

/// <summary>
/// The once-per-project-in-24-hours rule of "Request status update" (WO-2026-12 F-2). On SQL
/// Server it is one statement —
/// <c>INSERT … SELECT … WHERE NOT EXISTS (SELECT 1 FROM ProjectStatusUpdateRequests WITH (UPDLOCK, HOLDLOCK) WHERE ProjectId = @p AND RequestedAt &gt; @after)</c>
/// — whose update-range lock on (ProjectId, RequestedAt) makes a second request at the same
/// moment wait and then find the first: exactly one is recorded (D-4's version lock is the
/// precedent). The EF InMemory provider of the tests has no locks: there it checks, then inserts.
/// </summary>
public sealed class StatusUpdateRequestRecorder : IStatusUpdateRequestRecorder
{
    private readonly IAppDbContext _db;

    public StatusUpdateRequestRecorder(IAppDbContext db) => _db = db;

    public async Task<bool> TryRecordAsync(
        Guid requestId, Guid projectId, string userId, DateTime requestedAt, DateTime blockingAfter, CancellationToken ct = default)
    {
        var context = (DbContext)_db;
        if (!context.Database.IsRelational())
        {
            var blocked = await _db.ProjectStatusUpdateRequests.IgnoreQueryFilters().AsNoTracking()
                .AnyAsync(r => r.ProjectId == projectId && r.RequestedAt > blockingAfter, ct);
            if (blocked) return false;
            _db.ProjectStatusUpdateRequests.Add(new ProjectStatusUpdateRequest
            {
                Id = requestId, ProjectId = projectId, RequestedByUserId = userId, RequestedAt = requestedAt,
            });
            await _db.SaveChangesAsync(ct);
            return true;
        }

        var inserted = await context.Database.ExecuteSqlRawAsync(
            """
            INSERT INTO [ProjectStatusUpdateRequests] ([Id], [ProjectId], [RequestedByUserId], [RequestedAt])
            SELECT @id, @projectId, @userId, @requestedAt
            WHERE NOT EXISTS (
                SELECT 1 FROM [ProjectStatusUpdateRequests] WITH (UPDLOCK, HOLDLOCK)
                WHERE [ProjectId] = @projectId AND [RequestedAt] > @blockingAfter)
            """,
            new object[]
            {
                new SqlParameter("@id", SqlDbType.UniqueIdentifier) { Value = requestId },
                new SqlParameter("@projectId", SqlDbType.UniqueIdentifier) { Value = projectId },
                new SqlParameter("@userId", SqlDbType.NVarChar, 450) { Value = userId },
                new SqlParameter("@requestedAt", SqlDbType.DateTime2) { Value = requestedAt },
                new SqlParameter("@blockingAfter", SqlDbType.DateTime2) { Value = blockingAfter },
            },
            ct);
        return inserted == 1;
    }
}
