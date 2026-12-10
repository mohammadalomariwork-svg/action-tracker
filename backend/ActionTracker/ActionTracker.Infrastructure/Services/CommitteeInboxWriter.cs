using System.Data;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.CommitteeInbox;
using ActionTracker.Application.Features.CommitteeInbox.Interfaces;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data.Configurations;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Infrastructure.Services;

/// <summary>
/// <see cref="ICommitteeInboxWriter"/> (WO-2026-15 CM-1) — <b>the only writes to
/// <c>dbo.CMT_ActionsInbox</c></b>, the committees system's table. On SQL Server each is one
/// statement that acts only on an open row (unread, no KUMMAND line) and touches nothing but
/// <c>IsRead</c>, <c>ReadDate</c> (<c>SYSDATETIME()</c>, their clock) and <c>Notes</c>; it runs in the
/// caller's transaction, so a claim is rolled back with a refused create, and its row lock makes a second
/// claim wait for the first and then find the row read — exactly one conversion. The EF InMemory provider
/// of the tests has no transactions or locks: there the claim only checks, and the conversion's
/// read flag, date and notes are written together at the end.
/// </summary>
public sealed class CommitteeInboxWriter : ICommitteeInboxWriter
{
    private const string Table = "[" + CommitteeInboxRowConfiguration.Schema + "].[" + CommitteeInboxRowConfiguration.Table + "]";

    /// <summary>The SQL of <see cref="CommitteeInboxRules.Open"/> — change both together.</summary>
    public const string OpenCondition =
        "[IsRead] = 0 AND ([Notes] IS NULL OR (CHARINDEX(N'" + CommitteeInboxRules.ConvertedMarker + "', [Notes]) = 0"
        + " AND CHARINDEX(N'" + CommitteeInboxRules.DismissedMarker + "', [Notes]) = 0))";

    /// <summary>The SQL of <see cref="CommitteeInboxRules.AppendNotes"/> — existing notes kept, the line after CRLF.</summary>
    public const string AppendedNotes =
        "CASE WHEN [Notes] IS NULL OR [Notes] = N'' THEN @line ELSE [Notes] + NCHAR(13) + NCHAR(10) + @line END";

    public const string ClaimSql =
        "UPDATE " + Table + " SET [IsRead] = 1, [ReadDate] = SYSDATETIME() WHERE [InboxId] = @id AND " + OpenCondition;

    public const string CompleteSql =
        "UPDATE " + Table + " SET [Notes] = " + AppendedNotes + " WHERE [InboxId] = @id AND [IsRead] = 1";

    public const string DismissSql =
        "UPDATE " + Table + " SET [IsRead] = 1, [ReadDate] = SYSDATETIME(), [Notes] = " + AppendedNotes
        + " WHERE [InboxId] = @id AND " + OpenCondition;

    private readonly IAppDbContext _db;

    public CommitteeInboxWriter(IAppDbContext db) => _db = db;

    private DbContext Context => (DbContext)_db;

    public async Task<bool> TryClaimAsync(int inboxId, CancellationToken ct)
    {
        if (!Context.Database.IsRelational())
            return await Context.Set<CommitteeInboxRow>().AsNoTracking()
                .Where(r => r.InboxId == inboxId).Where(CommitteeInboxRules.Open).AnyAsync(ct);

        return await Context.Database.ExecuteSqlRawAsync(ClaimSql, new object[] { Id(inboxId) }, ct) == 1;
    }

    public async Task CompleteConversionAsync(int inboxId, string line, CancellationToken ct)
    {
        if (!Context.Database.IsRelational())
        {
            var row = await Context.Set<CommitteeInboxRow>().FirstAsync(r => r.InboxId == inboxId, ct);
            if (!CommitteeInboxRules.IsOpen(row))
                throw new CommitteeInboxHandledException(CommitteeInboxRules.AlreadyHandled);
            MarkRead(row, line);
            await Context.SaveChangesAsync(ct);
            return;
        }

        var updated = await Context.Database.ExecuteSqlRawAsync(CompleteSql, new object[] { Id(inboxId), Line(line) }, ct);
        if (updated != 1)
            throw new InvalidOperationException($"Committee inbox row {inboxId} could not be marked after its conversion.");
    }

    public async Task<bool> TryDismissAsync(int inboxId, string line, CancellationToken ct)
    {
        if (!Context.Database.IsRelational())
        {
            var row = await Context.Set<CommitteeInboxRow>().FirstOrDefaultAsync(r => r.InboxId == inboxId, ct);
            if (row is null || !CommitteeInboxRules.IsOpen(row)) return false;
            MarkRead(row, line);
            await Context.SaveChangesAsync(ct);
            return true;
        }

        return await Context.Database.ExecuteSqlRawAsync(DismissSql, new object[] { Id(inboxId), Line(line) }, ct) == 1;
    }

    /// <summary>InMemory only: what the SQL statements write.</summary>
    private static void MarkRead(CommitteeInboxRow row, string line)
    {
        row.IsRead = true;
        row.ReadDate = DateTime.Now;   // SYSDATETIME(): the server's local time
        row.Notes = CommitteeInboxRules.AppendNotes(row.Notes, line);
    }

    private static SqlParameter Id(int inboxId) => new("@id", SqlDbType.Int) { Value = inboxId };

    private static SqlParameter Line(string line) => new("@line", SqlDbType.NVarChar, -1) { Value = line };
}
