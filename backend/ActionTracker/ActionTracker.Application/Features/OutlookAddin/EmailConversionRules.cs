using System.Text;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Application.Features.OutlookAddin.Services;
using ActionTracker.Application.Features.Projects;

namespace ActionTracker.Application.Features.OutlookAddin;

/// <summary>
/// WO-2026-13 O-2: the rules of the conversion itself — the e-mail block, the kept text (AM-3), the
/// description cut and the action item's source reference. Everything about the record is decided by
/// the record's own service and validators (the add-in copies none of them).
/// <list type="bullet">
/// <item>Identifiers are refused when too long (400): the message id (required, ≤ 500), the conversation
/// id (≤ 500), the sender's address (≤ 320) — a cut identifier would no longer match. The subject
/// (≤ 500) and the sender's name (≤ 200) are text: put on one line and cut.</item>
/// <item>The e-mail's text: <see cref="EmailText.Clean"/>, at most <see cref="BodyTextMaxLength"/>
/// characters, cut with <see cref="BodyTextCutMarker"/>.</item>
/// <item>The description: cleaned the same way, cut at the description column's limit with
/// <see cref="DescriptionCutMarker"/> (Q6; the full text is on the link — AM-3).</item>
/// <item>Source (action items): <c>Email</c>; reference "&lt;sender&gt;, &lt;received day&gt;" (the name,
/// else the address), at most the source reference's 200 characters; date = the received day.</item>
/// </list>
/// </summary>
public static class EmailConversionRules
{
    public const int ConversationIdMaxLength = 500;
    public const int SubjectMaxLength = 500;
    public const int SenderNameMaxLength = 200;
    public const int SenderEmailMaxLength = 320;
    public const int BodyTextMaxLength = 100_000;

    public const string DescriptionCutMarker = "… (continued in the e-mail text kept with this record)";
    public const string BodyTextCutMarker = "… (the e-mail text was cut at 100,000 characters)";

    public const string EmailRequired = "The e-mail is required: send it as 'email' in the payload.";
    public static string ConversationIdTooLong => $"The e-mail's conversation id is at most {ConversationIdMaxLength} characters.";
    public static string SenderEmailTooLong => $"The sender's address is at most {SenderEmailMaxLength} characters.";

    /// <summary>The e-mail as it is kept on the link.</summary>
    public sealed record EmailOrigin(
        string InternetMessageId,
        string? ConversationId,
        string? Subject,
        string? SenderName,
        string? SenderEmail,
        DateTime? ReceivedAtUtc,
        string? BodyText,
        bool BodyTextCut);

    /// <summary>The e-mail block checked and cleaned; 400 (<see cref="EmailConversionRuleException"/>) with the reason.</summary>
    public static EmailOrigin Check(EmailMessageDto? email)
    {
        if (email is null) throw new EmailConversionRuleException(EmailRequired);

        var messageId = email.InternetMessageId?.Trim();
        if (string.IsNullOrEmpty(messageId))
            throw new EmailConversionRuleException(OutlookAddinService.MessageIdRequired);
        if (messageId.Length > EmailLinkEntityTypes.InternetMessageIdMaxLength)
            throw new EmailConversionRuleException(OutlookAddinService.MessageIdTooLong);

        var conversationId = Blank(email.ConversationId?.Trim());
        if (conversationId?.Length > ConversationIdMaxLength)
            throw new EmailConversionRuleException(ConversationIdTooLong);

        var senderEmail = Blank(email.SenderEmail?.Trim());
        if (senderEmail?.Length > SenderEmailMaxLength)
            throw new EmailConversionRuleException(SenderEmailTooLong);

        var text = EmailText.Clean(email.BodyText);
        var keptText = Blank(EmailText.Cut(text, BodyTextMaxLength, BodyTextCutMarker));

        return new EmailOrigin(
            messageId,
            conversationId,
            Blank(OneLine(email.Subject, SubjectMaxLength)),
            Blank(OneLine(email.SenderName, SenderNameMaxLength)),
            senderEmail,
            email.ReceivedAt is { } at ? ToUtc(at) : null,
            keptText,
            text.Length > BodyTextMaxLength);
    }

    /// <summary>
    /// The description as kept: cleaned, and cut at <paramref name="maxLength"/> with the marker. A
    /// missing description stays missing, so the create DTO's own rules answer it as on the web route.
    /// </summary>
    public static (string? Text, bool Cut) Description(string? text, int maxLength)
    {
        if (text is null) return (null, false);
        var clean = EmailText.Clean(text);
        return (EmailText.Cut(clean, maxLength, DescriptionCutMarker), clean.Length > maxLength);
    }

    /// <summary>
    /// "&lt;sender&gt;, &lt;received day&gt;" — the sender's name (else the address) and the day as
    /// yyyy-MM-dd, either alone when the other is missing; null when both are. At most the source
    /// reference's limit (the sender part is cut).
    /// </summary>
    public static string? SourceReference(EmailOrigin email, DateTime? receivedDay)
    {
        var sender = email.SenderName ?? email.SenderEmail;
        var day = receivedDay?.ToString("yyyy-MM-dd");
        if (sender is null) return day;
        if (day is null) return Fit(sender, ActionItemSourceRules.ReferenceMaxLength);
        var suffix = ", " + day;
        return Fit(sender, ActionItemSourceRules.ReferenceMaxLength - suffix.Length) + suffix;
    }

    private static string Fit(string value, int max)
    {
        if (value.Length <= max) return value;
        var keep = max;
        if (keep > 0 && char.IsHighSurrogate(value[keep - 1])) keep--;
        return value[..keep].TrimEnd();
    }

    /// <summary>Control characters and line breaks become spaces, runs of spaces one, trimmed and cut.</summary>
    private static string OneLine(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        var sb = new StringBuilder(value.Length);
        var space = false;
        foreach (var ch in value)
        {
            var isSpace = char.IsWhiteSpace(ch) || char.IsControl(ch);
            if (isSpace && space) continue;
            sb.Append(isSpace ? ' ' : ch);
            space = isSpace;
        }
        return Fit(sb.ToString().Trim(), max);
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static DateTime ToUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc   => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _                  => DateTime.SpecifyKind(value, DateTimeKind.Utc),
    };
}

/// <summary>A refused e-mail block (WO-2026-13 O-2) — 400 with the reason, in every environment.</summary>
public sealed class EmailConversionRuleException : ArgumentException, IUserFacingException
{
    public EmailConversionRuleException(string message) : base(message) { }
}
