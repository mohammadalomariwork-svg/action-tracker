using System.Globalization;
using System.Text;
using ActionTracker.Application.Features.Documents.Services;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectMeetings;

/// <summary>
/// The rules of project meetings and their import (WO-2026-14 MM-2): column lengths and list caps,
/// the file rules, plain-text cleaning, the failure kinds with the application's sentences, and the
/// flags. Pure — no database, no clock of its own.
/// </summary>
public static class ProjectMeetingRules
{
    // ── Column lengths (the EF configuration reads these) ───────────────────
    public const int TitleMax          = 255;
    public const int MeetingNumberMax  = 50;
    public const int MeetingTimeMax    = 50;
    public const int LocationMax       = 255;
    public const int DurationMax       = 50;
    public const int SummaryMax        = 4000;
    public const int FailureKindMax    = 40;
    public const int FailureMessageMax = 500;
    public const int Sha256Length      = 64;
    public const int JobIdMax          = 100;
    public const int WarningMax        = 2000;
    public const int ModelMax          = 200;
    public const int PromptVersionMax  = 50;

    public const int ActionNumberMax       = 50;
    public const int ActionTitleMax        = 255;   // the action item's title
    public const int ActionDescriptionMax  = 5000;  // the action item's description
    public const int ExtractedTextMax      = 4000;
    public const int OwnerMax              = 255;
    public const int PriorityTextMax       = 10;
    public const int RelatedItemMax        = 100;
    public const int LastErrorMax          = 500;

    /// <summary>Short texts of the lists kept in <c>ExtractionJson</c> (names, titles, numbers).</summary>
    public const int ListShortTextMax = 255;

    /// <summary>Long texts of the lists kept in <c>ExtractionJson</c> (descriptions, summaries, decision details).</summary>
    public const int ListLongTextMax = 4000;

    // ── List caps ───────────────────────────────────────────────────────────
    public const int MaxActionItems     = 200;
    public const int MaxDiscussionItems = 200;
    public const int MaxAttendees       = 300;
    public const int MaxAgendaItems     = 200;

    // ── Timing ──────────────────────────────────────────────────────────────
    /// <summary>How long the job waits between two GetJob calls (Appendix A: every 5–10 seconds, not faster).</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A meeting still Processing this long after its attempt started is no longer an import in
    /// progress: the job stopped without an outcome (e.g. its retries ran out). The longest wait
    /// the settings allow (120 minutes) plus 15. Such a meeting is marked Failed (time-out) when
    /// its project's meetings are next read or imported.
    /// </summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(DocumentAiRules.MaxWaitMinutesMax + 15);

    public static bool IsStale(ProjectMeetingStatus status, DateTime attemptStartedAt, DateTime nowUtc) =>
        status == ProjectMeetingStatus.Processing && attemptStartedAt <= nowUtc - StaleAfter;

    /// <summary>An import that still counts as running (the one-per-project rule, Q13).</summary>
    public static bool IsInProgress(ProjectMeetingStatus status, DateTime attemptStartedAt, DateTime nowUtc) =>
        status == ProjectMeetingStatus.Processing && !IsStale(status, attemptStartedAt, nowUtc);

    /// <summary>The window of the per-user limit (Q13: a rolling hour).</summary>
    public static readonly TimeSpan LimitWindow = TimeSpan.FromHours(1);

    /// <summary>When the oldest import in the window leaves it — the minute the next one may start.</summary>
    public static DateTime LimitFreesAt(DateTime oldestAttemptInWindowUtc) => oldestAttemptInWindowUtc + LimitWindow;

    // ── Files (Q5) ──────────────────────────────────────────────────────────
    /// <summary>The overlap of what the document service reads and <see cref="DocumentService"/> stores.</summary>
    public static readonly IReadOnlyList<string> MeetingExtensions = new[] { ".pdf", ".docx" };

    public const string FileMissingMessage = "Choose the minutes file to import.";
    public const string FileEmptyMessage = "The file is empty.";
    public const string FileTypeMessage = "Only PDF and Word (.docx) files can be imported as minutes.";
    public const string FileContentMessage = "The file is not a readable PDF or Word (.docx) document.";

    public static string FileSizeMessage => $"The file is larger than {DocumentService.MaxFileSizeBytes / (1024 * 1024)} MB.";

    /// <summary>
    /// 400 reason, or null when the file may be imported: a <c>.pdf</c> or <c>.docx</c> that
    /// <see cref="DocumentService"/> also accepts (extension, content type, size — its own lists, not
    /// a copy) and whose first bytes are a PDF (<c>%PDF-</c>) or a Word package (<c>PK\x03\x04</c>).
    /// </summary>
    public static string? FileProblem(string? fileName, string? contentType, long length, ReadOnlySpan<byte> head)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return FileMissingMessage;
        if (length <= 0) return FileEmptyMessage;
        if (length > DocumentService.MaxFileSizeBytes) return FileSizeMessage;

        var ext = Extension(fileName);
        if (ext is null
            || !MeetingExtensions.Contains(ext)
            || !DocumentService.AllowedFileExtensions.Contains(ext, StringComparer.OrdinalIgnoreCase))
            return FileTypeMessage;
        if (contentType is null
            || !DocumentService.AllowedFileContentTypes.Contains(contentType, StringComparer.OrdinalIgnoreCase))
            return FileTypeMessage;

        return ext == ".pdf"
            ? (StartsWith(head, "%PDF-"u8) ? null : FileContentMessage)
            : (StartsWith(head, "PK\u0003\u0004"u8) ? null : FileContentMessage);
    }

    /// <summary>The extension in lower case with its dot, or null.</summary>
    public static string? Extension(string fileName)
    {
        var ext = Path.GetExtension(fileName);
        return string.IsNullOrEmpty(ext) ? null : ext.ToLowerInvariant();
    }

    /// <summary>
    /// The file name the document service gets: neutral (<c>minutes.pdf</c> / <c>minutes.docx</c>) — the
    /// user's own file name stays with the stored document and is not sent.
    /// </summary>
    public static string ServiceFileName(string storedFileName) => "minutes" + (Extension(storedFileName) ?? ".pdf");

    private static bool StartsWith(ReadOnlySpan<byte> head, ReadOnlySpan<byte> magic) =>
        head.Length >= magic.Length && head[..magic.Length].SequenceEqual(magic);

    /// <summary>Lower-case hex SHA-256 of the file.</summary>
    public static string Sha256Hex(byte[] content) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content)).ToLowerInvariant();

    // ── Failure kinds and sentences (Appendix A, Q7, Q14) ───────────────────
    /// <summary>The application's own kinds beside <see cref="ConverterFailureKind"/>'s names.</summary>
    public static class Kinds
    {
        /// <summary>Q7: <c>document_type_id</c> ≠ 2 or no <c>committee_meetings</c>.</summary>
        public const string NotMinutes = "NotMinutes";
        /// <summary>The answer carried no usable JSON in <c>data</c>.</summary>
        public const string EmptyAnswer = "EmptyAnswer";
        /// <summary>The longest wait (<c>MaxWaitMinutes</c>) passed, or the job stopped without an outcome.</summary>
        public const string WaitExceeded = "WaitExceeded";
        /// <summary>The file was being sent when the job stopped: it is never sent again by a re-run.</summary>
        public const string Interrupted = "Interrupted";
        /// <summary>The service restarted and failed its unfinished jobs ("The server restarted …").</summary>
        public const string ServiceRestarted = "ServiceRestarted";
        /// <summary>The feature was switched off or its settings stopped working before the file was read.</summary>
        public const string FeatureOff = "FeatureOff";
        /// <summary>The background job could not be queued.</summary>
        public const string NotQueued = "NotQueued";
        /// <summary>The meeting's stored file was not found when it was to be sent.</summary>
        public const string NoFile = "NoFile";
    }

    public const string NotMinutesMessage = "This document was not recognised as meeting minutes.";
    public const string EmptyAnswerMessage = "The document service gave no usable answer for this document. Press Retry.";
    public const string InterruptedMessage = "The import was interrupted while the file was being sent. Press Retry.";
    public const string ServiceRestartedMessage = "The document service restarted before it finished reading the document. Press Retry.";
    public const string FeatureOffMessage = "Reading meeting minutes was switched off before this document was read. Press Retry once it is available again.";
    public const string NotQueuedMessage = "The import could not be started. Press Retry.";
    public const string NoFileMessage = "The minutes file of this meeting was not found. Import the file again as a new meeting.";

    /// <summary>The application's sentence for a stored failure kind — never the service's own text.</summary>
    public static string FailureSentence(string kind) => kind switch
    {
        Kinds.NotMinutes       => NotMinutesMessage,
        Kinds.EmptyAnswer      => EmptyAnswerMessage,
        Kinds.WaitExceeded     => ConverterMessages.TimedOutDuringImport,
        Kinds.Interrupted      => InterruptedMessage,
        Kinds.ServiceRestarted => ServiceRestartedMessage,
        Kinds.FeatureOff       => FeatureOffMessage,
        Kinds.NotQueued        => NotQueuedMessage,
        Kinds.NoFile           => NoFileMessage,
        _ when Enum.TryParse<ConverterFailureKind>(kind, out var k) && Enum.IsDefined(k) => ConverterMessages.For(k),
        _ => ConverterMessages.For(ConverterFailureKind.ModelFailed),
    };

    /// <summary>The job's failed status carries the service's restart text (Appendix A).</summary>
    public static bool IsServiceRestart(string? jobError) =>
        jobError is not null && jobError.Contains("server restarted", StringComparison.OrdinalIgnoreCase);

    // ── Messages of the routes ──────────────────────────────────────────────
    public const string InProgressMessage =
        "Minutes are already being read for this project. Wait until that import has finished, then import the next file.";
    public const string RetryNotFailedMessage = "Only an import that failed can be retried.";
    public const string RetryUploaderOnlyMessage = "Only the person who imported these minutes can retry the import.";
    public const string ChangedMeanwhileMessage = "This meeting was changed at the same moment. Reload it and try again.";

    public static string LimitMessage(int limit, DateTime freesAtUtc) =>
        $"You can import at most {limit} minutes files an hour. The next import can start at {freesAtUtc.ToString("HH:mm", CultureInfo.InvariantCulture)} UTC.";

    public static string DuplicateMessage(string uploaderName, DateTime uploadedAtUtc) =>
        $"This file was already imported to this project by {uploaderName} on " +
        $"{uploadedAtUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC. Confirm to import it again.";

    // ── Flags ───────────────────────────────────────────────────────────────
    /// <summary>Import minutes (Q4): whoever manages the project while it accepts items.</summary>
    public static bool CanImport(ProjectAccess access) => access.CanManageItems;

    /// <summary>Retry: the uploader of a failed import who may still import into the project.</summary>
    public static bool CanRetry(ProjectAccess access, ProjectMeetingStatus status, string uploadedByUserId, string? callerId) =>
        status == ProjectMeetingStatus.Failed
        && callerId is not null
        && string.Equals(uploadedByUserId, callerId, StringComparison.OrdinalIgnoreCase)
        && CanImport(access);

    /// <summary>Remove the meeting record: whoever manages the project, in any status of either.</summary>
    public static bool CanDelete(ProjectAccess access) => access.CanManage;

    // ── Plain text ──────────────────────────────────────────────────────────
    /// <summary>
    /// One line of plain text: control characters and line breaks become spaces, runs of white space
    /// one space, bidirectional embedding / override / isolate characters and unpaired surrogates are
    /// removed; trimmed; cut at <paramref name="max"/> characters (never inside a surrogate pair).
    /// Empty → null. Markup stays literal text.
    /// </summary>
    public static string? Line(string? value, int max) => Clean(value, max, multiline: false);

    /// <summary>
    /// Plain text that keeps its line breaks (<c>\n</c>; CR LF and CR become <c>\n</c>, at most one empty
    /// line in a row); every other rule of <see cref="Line"/>.
    /// </summary>
    public static string? Text(string? value, int max) => Clean(value, max, multiline: true);

    private static string? Clean(string? value, int max, bool multiline)
    {
        if (string.IsNullOrEmpty(value)) return null;

        var sb = new StringBuilder(Math.Min(value.Length, 4096));
        var pendingSpace = false;
        var newlines = 0;
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];

            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    Flush(sb, ref pendingSpace, ref newlines);
                    sb.Append(c).Append(value[i + 1]);
                    i++;
                }
                continue;                                  // unpaired: dropped
            }
            if (char.IsLowSurrogate(c)) continue;          // unpaired: dropped
            if (IsBidiControl(c)) continue;

            var isBreak = c is '\n' or '\r' or '\u2028' or '\u2029' or '\u0085';
            if (isBreak)
            {
                if (c == '\r' && i + 1 < value.Length && value[i + 1] == '\n') i++;
                if (multiline) { newlines++; pendingSpace = false; }
                else pendingSpace = sb.Length > 0;
                continue;
            }
            if (char.IsControl(c) || char.IsWhiteSpace(c))
            {
                if (newlines == 0) pendingSpace = sb.Length > 0;
                continue;
            }
            Flush(sb, ref pendingSpace, ref newlines);
            sb.Append(c);
        }

        var text = sb.ToString();
        if (text.Length == 0) return null;
        return Cut(text, max);

        static void Flush(StringBuilder sb, ref bool pendingSpace, ref int newlines)
        {
            if (sb.Length > 0 && newlines > 0) sb.Append(newlines > 1 ? "\n\n" : "\n");
            else if (sb.Length > 0 && pendingSpace) sb.Append(' ');
            pendingSpace = false;
            newlines = 0;
        }
    }

    /// <summary>U+202A–U+202E and U+2066–U+2069: can make text display other than it reads.</summary>
    private static bool IsBidiControl(char c) => c is >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069';

    /// <summary>At most <paramref name="max"/> characters, never ending on the first half of a surrogate pair; trailing white space removed.</summary>
    public static string Cut(string text, int max)
    {
        if (text.Length <= max) return text;
        var end = max;
        if (end > 0 && char.IsHighSurrogate(text[end - 1])) end--;
        return text[..end].TrimEnd();
    }

    /// <summary>
    /// The proposed action's title: the description on one line, cut at a word boundary to
    /// <see cref="ActionTitleMax"/> with "…" when longer; "Action &lt;n&gt;" when there is no description.
    /// </summary>
    public static string ActionTitle(string? description, int position)
    {
        var line = Line(description, int.MaxValue);
        if (line is null) return $"Action {position}";
        if (line.Length <= ActionTitleMax) return line;

        var room = ActionTitleMax - 1;                     // the "…"
        var head = Cut(line, room);
        var space = head.LastIndexOf(' ');
        if (space >= room / 2) head = head[..space];
        return head.TrimEnd() + "…";
    }

    /// <summary>
    /// The proposed action's description: the full description, then the notes, then where it came
    /// from — "From the minutes of &lt;title&gt; (&lt;date&gt;)" and the related discussion item's number
    /// and title. Cut at <see cref="ActionDescriptionMax"/>; the source line is always kept whole.
    /// </summary>
    public static string ActionDescription(
        string? description, string? notes, string meetingTitle, DateOnly? meetingDate,
        string? relatedItemNumber, string? relatedItemTitle)
    {
        var source = "From the minutes of " + meetingTitle
                     + (meetingDate is { } d ? $" ({d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)})" : string.Empty);
        if (relatedItemNumber is not null)
            source += ", discussion item " + relatedItemNumber + (relatedItemTitle is null ? string.Empty : ": " + relatedItemTitle);
        source = Cut(source + ".", 600);

        var body = string.Join("\n\n", new[] { description, notes is null ? null : "Notes: " + notes }
            .Where(s => !string.IsNullOrEmpty(s)));
        if (body.Length == 0) return source;

        var room = ActionDescriptionMax - source.Length - 2;
        if (body.Length > room) body = Cut(body, room - 1) + "…";
        return body + "\n\n" + source;
    }

    /// <summary>A text that names the meeting in a notification (one line, short).</summary>
    public static string NotificationTitle(string title) => Line(title, 150) ?? "a meeting";

    /// <summary>The link of a notification: the project's Meetings view, this meeting open.</summary>
    public static string MeetingUrl(Guid projectId, Guid meetingId) => $"/projects/{projectId}?view=meetings&meeting={meetingId}";

    /// <summary>The priority the reviewer starts from: High / Medium / Low as written, else Medium.</summary>
    public static ActionPriority ReviewerPriority(string? extractedPriority) => extractedPriority switch
    {
        "High" => ActionPriority.High,
        "Low"  => ActionPriority.Low,
        _      => ActionPriority.Medium,
    };

    /// <summary>The counts of a meeting's proposed actions by state.</summary>
    public static (int Proposed, int Created, int Skipped) CountStates(IEnumerable<ProjectMeetingActionState> states)
    {
        int p = 0, c = 0, s = 0;
        foreach (var st in states)
        {
            if (st == ProjectMeetingActionState.Created) c++;
            else if (st == ProjectMeetingActionState.Skipped) s++;
            else p++;
        }
        return (p, c, s);
    }

    /// <summary>A meeting record back to the start of a new attempt (upload or retry).</summary>
    public static void ResetForAttempt(ProjectMeeting meeting, DateTime nowUtc)
    {
        meeting.Status = ProjectMeetingStatus.Processing;
        meeting.FailureKind = null;
        meeting.FailureMessage = null;
        meeting.ConverterJobId = null;
        meeting.FileSentAt = null;
        meeting.PagesDone = null;
        meeting.PagesTotal = null;
        meeting.Warning = null;
        meeting.Model = null;
        meeting.InputTokens = null;
        meeting.OutputTokens = null;
        meeting.Cost = null;
        meeting.DurationMs = null;
        meeting.ExtractionJson = null;
        meeting.ReadyAt = null;
        meeting.AttemptStartedAt = nowUtc;
        meeting.PromptVersion = MeetingExtractionPrompts.Version;
    }

    /// <summary>The meeting ends as Failed with the application's sentence; nothing is proposed.</summary>
    public static void MarkFailed(ProjectMeeting meeting, string kind)
    {
        meeting.Status = ProjectMeetingStatus.Failed;
        meeting.FailureKind = Cut(kind, FailureKindMax);
        meeting.FailureMessage = Cut(FailureSentence(kind), FailureMessageMax);
    }
}
