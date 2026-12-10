namespace ActionTracker.Application.Features.CommitteeInbox.Interfaces;

/// <summary>
/// WO-2026-15 CM-1 — <b>the only code that writes to <c>dbo.CMT_ActionsInbox</c></b>, the committees
/// system's table. Two writes, nothing else in the row is touched: the read flag with
/// <c>ReadDate = SYSDATETIME()</c> in the same statement, and one line appended to the notes.
/// Each statement only acts on an open row (unread, no KUMMAND line), so of two requests on the same
/// row exactly one succeeds. On SQL Server they run in the caller's transaction when there is one.
/// </summary>
public interface ICommitteeInboxWriter
{
    /// <summary>
    /// Claims an open row for a conversion: marks it read (SQL Server: one conditional UPDATE, rolled
    /// back with the caller's transaction). False when the row is no longer open.
    /// </summary>
    Task<bool> TryClaimAsync(int inboxId, CancellationToken ct);

    /// <summary>Appends the converted line to the notes of the row claimed by <see cref="TryClaimAsync"/>.</summary>
    Task CompleteConversionAsync(int inboxId, string line, CancellationToken ct);

    /// <summary>Marks an open row read and appends the dismissed line, in one statement. False when it is no longer open.</summary>
    Task<bool> TryDismissAsync(int inboxId, string line, CancellationToken ct);
}
