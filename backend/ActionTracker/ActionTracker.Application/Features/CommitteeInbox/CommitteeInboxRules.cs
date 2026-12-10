using System.Globalization;
using System.Linq.Expressions;
using System.Text;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.CommitteeInbox;

/// <summary>
/// WO-2026-15 CM-1 — the rules of the committee inbox (<c>dbo.CMT_ActionsInbox</c>, owned by the
/// committees management system), in one place:
/// <list type="bullet">
/// <item><b>Whose row</b> (Q2): the row's <c>UserEmail</c> is the caller's account e-mail (any case,
/// trimmed); else its <c>EmpNo</c> is the caller's employee number in <c>ku_employee_info</c> (found by
/// the caller's e-mail) <i>and</i> the row's e-mail belongs to no active account. Nobody else sees it —
/// Admin included. <see cref="AddressedTo"/> (the query) and <see cref="IsAddressedTo"/> (the function)
/// are the same rule: <b>change both together</b>.</item>
/// <item><b>Open</b>: unread and not marked by KUMMAND Center (<see cref="ConvertedMarker"/> /
/// <see cref="DismissedMarker"/>) — a marked row is never offered again, even if the committees system
/// resets its read flag. <see cref="Open"/> and <see cref="IsOpen"/>: change both together.</item>
/// <item><b>What is written back</b> (Q4 / Q5): the read flag and <c>ReadDate</c> (<c>SYSDATETIME()</c>,
/// the server's local time as their <c>SentDate</c>), and one line appended to the notes on a new line
/// (CRLF) — <see cref="ConvertedLine"/> / <see cref="DismissedLine"/>; earlier notes are kept.</item>
/// <item><b>Text</b>: plain text, control characters removed; the suggested title is the first line of
/// the action's text (the table has no title), the suggested description the text cut at the item's
/// limit with the remainder noted.</item>
/// <item><b>Source</b> (Q6): Meeting; the reference "&lt;committee code&gt;, Meeting &lt;n&gt;, Action
/// &lt;n&gt;" (≤ 200); the meeting date unless it is after today.</item>
/// </list>
/// </summary>
public static class CommitteeInboxRules
{
    public const int TitleMaxLength       = 255;    // ActionItemCreateDto.Title
    public const int DescriptionMaxLength = 5000;   // ActionItemCreateDto.Description
    public const int ReferenceMaxLength   = 200;    // ActionItemSourceRules.ReferenceMaxLength
    public const int DismissReasonMaxLength = 200;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize     = 50;

    /// <summary>The start of the line written when a row becomes an action item (Q4).</summary>
    public const string ConvertedMarker = "KUMMAND_ACTION_ID=";

    /// <summary>The start of the line written when a row is dismissed (Q5).</summary>
    public const string DismissedMarker = "KUMMAND_DISMISSED";

    public const string NotesSeparator = "\r\n";

    public const string RowNotFound = "This committee action is not in your inbox.";
    public const string AlreadyConverted = "This committee action has already been converted to an action item.";
    public const string AlreadyDismissed = "This committee action has already been dismissed.";
    public const string AlreadyHandled = "This committee action has already been converted or dismissed.";
    public const string Unavailable = "The committee inbox cannot be read right now. Try again later.";
    public const string AssigneeNotInPool = "Every assignee must be someone who can be assigned in the place you chose.";
    public const string NoOrigin = "No committee origin was found for this action item.";
    public static string ReasonTooLong => $"The reason is at most {DismissReasonMaxLength} characters.";

    // ── Whose row (Q2) ───────────────────────────────────────────────────────

    /// <summary>
    /// The rows addressed to the caller. <paramref name="email"/>: the caller's account e-mail, lower
    /// case and trimmed (never empty); <paramref name="empNos"/>: the caller's employee numbers in
    /// <c>ku_employee_info</c>, trimmed. Same rule as <see cref="IsAddressedTo"/>.
    /// </summary>
    public static Expression<Func<CommitteeInboxRow, bool>> AddressedTo(
        string email, IReadOnlyCollection<string> empNos, IQueryable<ApplicationUser> users) =>
        r => r.UserEmail.Trim().ToLower() == email
          || (r.EmpNo != null
              && empNos.Contains(r.EmpNo.Trim())
              && !users.Any(u => u.IsActive && u.Email != null && u.Email.Trim().ToLower() == r.UserEmail.Trim().ToLower()));

    /// <summary>
    /// The function of <see cref="AddressedTo"/>. <paramref name="emailOfActiveUser"/> answers whether
    /// an address (lower case, trimmed) belongs to an active account.
    /// </summary>
    public static bool IsAddressedTo(
        CommitteeInboxRow row, string email, IReadOnlyCollection<string> empNos, Func<string, bool> emailOfActiveUser)
    {
        var address = (row.UserEmail ?? string.Empty).Trim().ToLowerInvariant();
        if (address == email) return true;
        return row.EmpNo is { } empNo
            && empNos.Contains(empNo.Trim())
            && !emailOfActiveUser(address);
    }

    /// <summary>The caller's address as the rule compares it; null when there is none.</summary>
    public static string? NormalizeEmail(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    // ── Open rows ────────────────────────────────────────────────────────────

    /// <summary>Unread and not marked by KUMMAND Center. Same rule as <see cref="IsOpen"/>.</summary>
    public static readonly Expression<Func<CommitteeInboxRow, bool>> Open =
        r => !r.IsRead && (r.Notes == null || (!r.Notes.Contains(ConvertedMarker) && !r.Notes.Contains(DismissedMarker)));

    /// <summary>The function of <see cref="Open"/>.</summary>
    public static bool IsOpen(CommitteeInboxRow row) => !row.IsRead && !IsMarked(row.Notes);

    /// <summary>The notes already carry a line written by KUMMAND Center.</summary>
    public static bool IsMarked(string? notes) =>
        notes is not null
        && (notes.Contains(ConvertedMarker, StringComparison.OrdinalIgnoreCase)
            || notes.Contains(DismissedMarker, StringComparison.OrdinalIgnoreCase));

    /// <summary>Why a row of the caller cannot be converted or dismissed any more (409).</summary>
    public static string HandledReason(CommitteeInboxRow row) =>
        row.Notes is { } notes && notes.Contains(ConvertedMarker, StringComparison.OrdinalIgnoreCase) ? AlreadyConverted
        : row.Notes is { } n && n.Contains(DismissedMarker, StringComparison.OrdinalIgnoreCase) ? AlreadyDismissed
        : AlreadyHandled;

    // ── Written back (Q4 / Q5) ───────────────────────────────────────────────

    /// <summary><c>KUMMAND_ACTION_ID=&lt;id&gt;;CODE=&lt;code&gt;;BY=&lt;user id&gt;;AT=&lt;UTC&gt;</c></summary>
    public static string ConvertedLine(Guid actionItemId, string code, string userId, DateTime utcNow) =>
        $"{ConvertedMarker}{actionItemId};CODE={code};BY={userId};AT={Utc(utcNow)}";

    /// <summary><c>KUMMAND_DISMISSED;BY=&lt;user id&gt;;AT=&lt;UTC&gt;;REASON=&lt;reason&gt;</c> — the reason last, on one line.</summary>
    public static string DismissedLine(string userId, DateTime utcNow, string? reason) =>
        $"{DismissedMarker};BY={userId};AT={Utc(utcNow)};REASON={CleanReason(reason)}";

    /// <summary>The part of the converted line that finds the row of an action item again (committee-origin).</summary>
    public static string OriginMarker(Guid actionItemId) => $"{ConvertedMarker}{actionItemId};";

    /// <summary>The notes after a line is appended: existing notes kept, the line on a new line.</summary>
    public static string AppendNotes(string? notes, string line) =>
        string.IsNullOrEmpty(notes) ? line : notes + NotesSeparator + line;

    /// <summary>The dismiss reason as written: one line, control characters removed, spaces collapsed; 400 above 200.</summary>
    public static string CleanReason(string? reason)
    {
        var cleaned = Collapse(RemoveControl(reason ?? string.Empty, keepLineBreaks: false));
        if (cleaned.Length > DismissReasonMaxLength)
            throw new ArgumentException(ReasonTooLong);
        return cleaned;
    }

    private static string Utc(DateTime utcNow) =>
        DateTime.SpecifyKind(utcNow, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    // ── Text ─────────────────────────────────────────────────────────────────

    /// <summary>The action's text as plain text: line breaks kept (as \n), every other control character removed, trimmed.</summary>
    public static string CleanText(string? text) =>
        RemoveControl((text ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n'), keepLineBreaks: true).Trim();

    /// <summary>
    /// The title offered for the action item: the first non-empty line of the text, spaces collapsed,
    /// cut at a word boundary with "…" above 255; "Committee action &lt;number&gt;" when the text is empty.
    /// </summary>
    public static string SuggestedTitle(string? text, string? actionNumber)
    {
        var first = CleanText(text).Split('\n').Select(l => Collapse(l)).FirstOrDefault(l => l.Length > 0);
        if (first is null)
            return string.IsNullOrWhiteSpace(actionNumber) ? "Committee action" : $"Committee action {Collapse(actionNumber)}";
        if (first.Length <= TitleMaxLength) return first;

        var room = TitleMaxLength - 1;   // the ellipsis
        var cut = first.LastIndexOf(' ', room);
        var head = cut > room / 2 ? first[..cut] : first[..room];
        return head.TrimEnd() + "…";
    }

    /// <summary>
    /// The description offered: the cleaned text, cut so that it and a note of what was left out fit the
    /// item's 5,000 characters. <c>Cut</c> is true when something was left out.
    /// </summary>
    public static (string Text, bool Cut) SuggestedDescription(string? text)
    {
        var clean = CleanText(text);
        if (clean.Length <= DescriptionMaxLength) return (clean, false);

        var keep = DescriptionMaxLength;
        string note;
        do
        {
            note = $"\n\n[{(clean.Length - keep).ToString("N0", CultureInfo.InvariantCulture)} more characters are in the committees system.]";
            var fit = DescriptionMaxLength - note.Length;
            if (fit == keep) break;
            keep = fit;
        } while (true);
        return (clean[..keep].TrimEnd() + note, true);
    }

    /// <summary>Their priority word as one of ours (Low, Medium, High, Critical — any case); null otherwise.</summary>
    public static ActionPriority? SuggestedPriority(string? priority)
    {
        var word = priority?.Trim();
        if (string.IsNullOrEmpty(word)) return null;
        foreach (var name in Enum.GetNames<ActionPriority>())
            if (string.Equals(name, word, StringComparison.OrdinalIgnoreCase))
                return Enum.Parse<ActionPriority>(name);
        return null;
    }

    // ── Source (Q6) ──────────────────────────────────────────────────────────

    /// <summary>"&lt;committee code&gt;, Meeting &lt;n&gt;, Action &lt;n&gt;" — parts without a value left out; at most 200.</summary>
    public static string SourceReference(CommitteeInboxRow row)
    {
        var parts = new List<string>();
        void Add(string prefix, string? value)
        {
            var v = Collapse(RemoveControl(value ?? string.Empty, keepLineBreaks: false));
            if (v.Length > 0) parts.Add(prefix + v);
        }
        Add("", row.CommitteeCode);
        Add("Meeting ", row.MeetingNumber);
        Add("Action ", row.ActionNumber);
        var reference = parts.Count > 0 ? string.Join(", ", parts) : "Committee action";
        return reference.Length <= ReferenceMaxLength ? reference : reference[..ReferenceMaxLength].TrimEnd();
    }

    /// <summary>The meeting's date as the item's source date; none when it is after <paramref name="today"/> (the source rule refuses a future date).</summary>
    public static DateTime? SourceDate(DateTime meetingDate, DateTime today) =>
        meetingDate.Date <= today.Date ? meetingDate.Date : null;

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static string RemoveControl(string value, bool keepLineBreaks)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var c in value)
        {
            if (c == '\n' && keepLineBreaks) sb.Append(c);
            else if (c == '\t' || c == '\n' || c == '\r') sb.Append(' ');
            else if (!char.IsControl(c)) sb.Append(c);
        }
        return sb.ToString();
    }

    private static string Collapse(string value) =>
        string.Join(' ', value.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
