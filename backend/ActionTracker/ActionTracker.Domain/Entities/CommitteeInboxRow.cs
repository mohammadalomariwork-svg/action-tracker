namespace ActionTracker.Domain.Entities;

/// <summary>
/// WO-2026-15 CM-1 — one row of <c>dbo.CMT_ActionsInbox</c>, the table the committees management
/// system fills with the committee actions it sends to a person. <b>The table belongs to that
/// system</b>: it is mapped excluded from migrations (the application never creates, alters or drops
/// it) and only the columns used here are mapped. The application reads it and makes exactly two
/// writes, both through <c>ICommitteeInboxWriter</c>: marking a row read (<see cref="IsRead"/>,
/// <see cref="ReadDate"/>) and appending one line to <see cref="Notes"/>.
/// </summary>
public class CommitteeInboxRow
{
    /// <summary>Their identity key.</summary>
    public int InboxId { get; set; }

    /// <summary>The committees system's own id of the action (unique in their table).</summary>
    public int ActionId { get; set; }

    /// <summary>The person the action is for (nvarchar(256), required).</summary>
    public string UserEmail { get; set; } = string.Empty;

    /// <summary>The person's employee number as in <c>ku_employee_info.EmpNo</c>.</summary>
    public string? EmpNo { get; set; }

    public string CommitteeCode { get; set; } = string.Empty;
    public string CommitteeName { get; set; } = string.Empty;
    public string? MeetingNumber { get; set; }

    /// <summary>A <c>date</c> column.</summary>
    public DateTime MeetingDate { get; set; }

    public string? ActionNumber { get; set; }

    /// <summary>The action's text (nvarchar(max), required). The table has no title.</summary>
    public string ActionDescription { get; set; } = string.Empty;

    /// <summary>The owner's name as the committees system writes it.</summary>
    public string? ActionOwner { get; set; }

    /// <summary>A <c>date</c> column.</summary>
    public DateTime? DueDate { get; set; }

    public string? StatusName { get; set; }

    /// <summary>Their priority word (free text).</summary>
    public string? Priority { get; set; }

    public string? Notes { get; set; }

    /// <summary>When their system sent the row — the server's local time (<c>SYSDATETIME()</c>).</summary>
    public DateTime SentDate { get; set; }

    public bool IsRead { get; set; }

    /// <summary>Set with <see cref="IsRead"/> — the server's local time, as <see cref="SentDate"/>.</summary>
    public DateTime? ReadDate { get; set; }
}
