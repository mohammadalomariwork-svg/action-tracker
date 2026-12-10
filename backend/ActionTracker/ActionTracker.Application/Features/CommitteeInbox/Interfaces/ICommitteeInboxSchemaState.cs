namespace ActionTracker.Application.Features.CommitteeInbox.Interfaces;

/// <summary>
/// WO-2026-15 CM-1 — whether <c>dbo.CMT_ActionsInbox</c> and every column CM-1 maps exist. The table
/// belongs to the committees system and can be missing (another database) or change; while it cannot
/// be read, the inbox lists nothing (count 0), convert and dismiss answer 503 and committee-origin 404 —
/// nothing else in the application reads the table. The answer is kept for at most a minute either
/// way, so a change on their side is seen without a restart.
/// </summary>
public interface ICommitteeInboxSchemaState
{
    Task<bool> IsAvailableAsync(CancellationToken ct = default);
}
