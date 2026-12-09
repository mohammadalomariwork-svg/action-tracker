using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace ActionTracker.Application.Features.OutlookAddin;

/// <summary>
/// WO-2026-13 O-2 (Q6, AM-3): e-mail text as it is kept — plain text only. The pane sends the body
/// as plain text; whatever markup is left is removed here, so e-mail HTML is never stored.
/// <list type="bullet">
/// <item><c>&lt;script&gt;</c> / <c>&lt;style&gt;</c> blocks and comments go with their content; any other
/// tag (<c>&lt;</c> followed by a letter, <c>/</c> or <c>!</c>, up to <c>&gt;</c>) is removed. Text such as
/// "a &lt; b" is not a tag and stays.</item>
/// <item>Only when a tag was removed are character references decoded (<c>&amp;amp;</c> → &amp;) — the text
/// was HTML then; a plain text that mentions "&amp;lt;" keeps it.</item>
/// <item>Line breaks become <c>\n</c>; other control characters (but tab) are dropped; trailing spaces
/// of each line are removed; more than one empty line in a row becomes one; the whole is trimmed.</item>
/// </list>
/// </summary>
public static class EmailText
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);
    private const char NoBreakSpace = (char)0xA0;

    private static readonly Regex BlockTags = new(
        @"<(script|style)\b[^>]*>.*?</\1\s*>|<!--.*?-->",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant, Timeout);

    private static readonly Regex BreakTags = new(
        @"<\s*(br|/p|/div|/li|/tr|/h[1-6])\b[^>]*>",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Timeout);

    private static readonly Regex AnyTag = new(
        @"<[A-Za-z/!][^<>]*>",
        RegexOptions.CultureInvariant, Timeout);

    private static readonly Regex ManyEmptyLines = new(@"\n{3,}", RegexOptions.CultureInvariant, Timeout);

    /// <summary>The text as kept: markup removed, line breaks normalised, trimmed. Null or blank → empty.</summary>
    public static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;

        var value = text.Replace("\r\n", "\n").Replace('\r', '\n');

        var withoutBlocks = BlockTags.Replace(value, string.Empty);
        var withBreaks = BreakTags.Replace(withoutBlocks, "\n");
        var withoutTags = AnyTag.Replace(withBreaks, string.Empty);
        var hadMarkup = withoutBlocks != value || withBreaks != withoutBlocks || withoutTags != withBreaks;
        value = hadMarkup ? WebUtility.HtmlDecode(withoutTags) : withoutTags;
        // A decoded &nbsp; is a no-break space: kept as a plain space.
        value = value.Replace(NoBreakSpace, ' ');

        var sb = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            if (ch == '\n' || ch == '\t' || !char.IsControl(ch))
                sb.Append(ch);
        }

        var lines = sb.ToString().Split('\n').Select(l => l.TrimEnd());
        value = string.Join('\n', lines);
        value = ManyEmptyLines.Replace(value, "\n\n");
        return value.Trim();
    }

    /// <summary>
    /// <paramref name="text"/> when it fits in <paramref name="maxLength"/>; otherwise its start and
    /// <paramref name="marker"/>, together exactly <paramref name="maxLength"/> characters at most
    /// (never splitting a surrogate pair).
    /// </summary>
    public static string Cut(string text, int maxLength, string marker)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length <= maxLength) return text;
        var keep = Math.Max(0, maxLength - marker.Length);
        if (keep > 0 && char.IsHighSurrogate(text[keep - 1])) keep--;
        return text[..keep].TrimEnd() + marker;
    }
}
