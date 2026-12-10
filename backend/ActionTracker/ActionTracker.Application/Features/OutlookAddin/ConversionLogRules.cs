using ActionTracker.Application.Features.OutlookAddin.DTOs;

namespace ActionTracker.Application.Features.OutlookAddin;

/// <summary>
/// WO-2026-13 O-6: the one structured log line written for each conversion — who, which record, how
/// many files were attached and skipped, and from which Outlook client. <b>Nothing of the e-mail</b>:
/// no subject, text, sender, recipient, address, message or conversation id, file name — only the
/// values of <see cref="Template"/>.
/// </summary>
public static class ConversionLogRules
{
    /// <summary>The message template; its six properties are the only values the line carries.</summary>
    public const string Template =
        "Outlook add-in conversion: user {UserId} created {EntityType} {EntityId}; files attached {FilesAttached}, skipped {FilesSkipped}; client {Client}";

    /// <summary>The value logged when the pane names no client, or one that is not an Office platform.</summary>
    public const string UnknownClient = "unknown";

    /// <summary>
    /// The Office platforms the pane may report (<c>Office.context.diagnostics.platform</c> /
    /// <c>Office.PlatformType</c>): PC = classic Outlook for Windows, OfficeOnline = Outlook on the web and the
    /// new Outlook for Windows, Mac, Universal, iOS, Android.
    /// </summary>
    public static readonly IReadOnlyList<string> KnownClients = ["PC", "OfficeOnline", "Mac", "Universal", "iOS", "Android"];

    /// <summary>
    /// The client as logged: one of <see cref="KnownClients"/> in its own spelling (whatever the case
    /// sent), else <see cref="UnknownClient"/> — so a value sent by a caller never reaches the log as it is.
    /// </summary>
    public static string Client(string? client)
    {
        var value = client?.Trim();
        if (string.IsNullOrEmpty(value)) return UnknownClient;
        return KnownClients.FirstOrDefault(k => k.Equals(value, StringComparison.OrdinalIgnoreCase)) ?? UnknownClient;
    }

    /// <summary>How many of the files sent were attached and how many skipped.</summary>
    public static (int Attached, int Skipped) Files(IEnumerable<ConvertedFileDto> files)
    {
        var list = files.ToList();
        var attached = list.Count(f => f.Status == ConvertedFileStatus.Attached);
        return (attached, list.Count - attached);
    }
}
