namespace ActionTracker.Domain.Entities;

/// <summary>
/// WO-2026-13 O-1: one record created from an e-mail through the Outlook add-in — which e-mail
/// (<see cref="InternetMessageId"/>, the conversation, subject, sender, received time) and which
/// record (<see cref="EntityType"/> <c>ActionItem</c> or <c>Project</c> + <see cref="EntityId"/>).
/// One row per record created (O-2 writes them); never changed afterwards.
/// <para>
/// No query filter of its own: a row is returned to a caller only after the linked record has been
/// loaded through that record's own query filters for the caller (deleted, private workspace), so
/// nobody learns of a record — or of an e-mail's subject or sender — they cannot see.
/// The e-mail values are data only: plain text, never rendered as HTML, never logged.
/// </para>
/// </summary>
public class EmailLink
{
    public Guid Id { get; set; }

    /// <summary>The e-mail's Internet message id (the <c>Message-ID</c> header), at most 500 characters.</summary>
    public string InternetMessageId { get; set; } = string.Empty;

    /// <summary>Outlook's conversation id, at most 500 characters.</summary>
    public string? ConversationId { get; set; }

    /// <summary>The e-mail's subject as received, at most 500 characters.</summary>
    public string? Subject { get; set; }

    /// <summary>The sender's display name, at most 200 characters.</summary>
    public string? SenderName { get; set; }

    /// <summary>The sender's address, at most 320 characters.</summary>
    public string? SenderEmail { get; set; }

    /// <summary>When the e-mail was received (UTC).</summary>
    public DateTime? ReceivedAt { get; set; }

    /// <summary>
    /// WO-2026-13 O-2 (AM-3): the e-mail's text — plain text, markup removed, line breaks normalised,
    /// at most 100,000 characters. Kept here instead of as a file; read only by someone who can see
    /// the linked record. Null when the e-mail had no text.
    /// </summary>
    public string? BodyText { get; set; }

    /// <summary><c>ActionItem</c> or <c>Project</c> (<c>EmailLinkEntityTypes</c>).</summary>
    public string EntityType { get; set; } = string.Empty;

    /// <summary>The id of the action item or project created from the e-mail.</summary>
    public Guid EntityId { get; set; }

    public string CreatedByUserId { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}
