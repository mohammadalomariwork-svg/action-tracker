using System.Globalization;
using System.Text.Json;
using static ActionTracker.Application.Features.ProjectMeetings.ProjectMeetingRules;

namespace ActionTracker.Application.Features.ProjectMeetings;

/// <summary>An attendee as the minutes list them (plain text).</summary>
public sealed record CheckedAttendee(
    string? EmployeeNumber, string? Name, string? Title, string? Department, string? Role,
    string? VotingStatus, bool IsGuest, bool IsPresent);

/// <summary>An agenda item as the minutes list it (plain text).</summary>
public sealed record CheckedAgendaItem(
    string? ItemNumber, string? Title, string? Presenter, string? ItemType, string? Description, bool WasDiscussed);

/// <summary>
/// A discussion item with its decision as written (plain text). <see cref="Decision"/>: 1 Approved,
/// 2 Pending, 3 Returned, 4 Rejected, 5 none (5 for anything else in the answer).
/// </summary>
public sealed record CheckedDiscussionItem(
    string? ItemNumber, string? AgendaItemNumber, string? Title, string? Category, string? Presenter,
    string? DiscussionSummary, int Decision, string? DecisionDetails);

/// <summary>
/// An action item as the minutes write it (plain text). <see cref="Status"/>: 1 Open, 2 In Progress,
/// 3 Completed, 4 Overdue (1 for anything else). <see cref="Priority"/>: "High", "Medium", "Low" or null.
/// </summary>
public sealed record CheckedActionItem(
    string? Number, string? Description, string? Owner, DateOnly? DueDate, int Status, string? Priority,
    string? RelatedDiscussionItem, string? Notes);

/// <summary>
/// The answer of the document service after checking (WO-2026-14 MM-2): every value plain text and
/// within its length, dates exact or null, codes within their ranges, lists at their caps. This is
/// what <c>ProjectMeeting.ExtractionJson</c> keeps.
/// </summary>
public sealed record CheckedMinutes
{
    public string? DocumentTitle { get; init; }
    public DateOnly? DocumentDate { get; init; }
    public string? DocumentSummary { get; init; }
    public bool IsConfidential { get; init; }

    public string? MeetingNumber { get; init; }
    public DateOnly? MeetingDate { get; init; }
    public string? MeetingTime { get; init; }
    public string? Location { get; init; }
    public string? Duration { get; init; }
    public DateOnly? NextMeetingDate { get; init; }

    public IReadOnlyList<CheckedAttendee> Attendees { get; init; } = Array.Empty<CheckedAttendee>();
    public IReadOnlyList<CheckedAgendaItem> AgendaItems { get; init; } = Array.Empty<CheckedAgendaItem>();
    public IReadOnlyList<CheckedDiscussionItem> DiscussionItems { get; init; } = Array.Empty<CheckedDiscussionItem>();
    public IReadOnlyList<CheckedActionItem> ActionItems { get; init; } = Array.Empty<CheckedActionItem>();

    /// <summary>What was left out at a cap, one sentence each.</summary>
    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>The stored checked answer; null when it cannot be read (a record from a later version, say).</summary>
    public static CheckedMinutes? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<CheckedMinutes>(json, JsonOptions); }
        catch (JsonException) { return null; }
    }
}

/// <summary>The outcome of reading an answer: the checked minutes, or the failure kind (<see cref="ProjectMeetingRules.Kinds"/>).</summary>
public sealed record MinutesReadResult(CheckedMinutes? Minutes, string? FailureKind)
{
    public static MinutesReadResult Ok(CheckedMinutes minutes) => new(minutes, null);
    public static MinutesReadResult Fail(string kind) => new(null, kind);
}

/// <summary>
/// Reads the model's JSON (<c>data</c>) tolerantly (WO-2026-14 MM-2, "Checking the answer"): a missing
/// field is its empty value, an unknown field is ignored, a wrong type empties that field and never
/// fails the import. Not minutes (Q7) and no usable JSON are the only failures. Nothing here logs.
/// </summary>
public static class MinutesReader
{
    private static readonly JsonDocumentOptions ParseOptions = new() { MaxDepth = 64 };

    public static MinutesReadResult Read(string? dataJson)
    {
        if (string.IsNullOrWhiteSpace(dataJson)) return MinutesReadResult.Fail(Kinds.EmptyAnswer);

        JsonDocument document;
        try { document = JsonDocument.Parse(dataJson, ParseOptions); }
        catch (JsonException) { return MinutesReadResult.Fail(Kinds.EmptyAnswer); }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return MinutesReadResult.Fail(Kinds.EmptyAnswer);

            if (Int(root, "document_type_id") != 2) return MinutesReadResult.Fail(Kinds.NotMinutes);
            if (!root.TryGetProperty("committee_meetings", out var meeting) || meeting.ValueKind != JsonValueKind.Object)
                return MinutesReadResult.Fail(Kinds.NotMinutes);

            var notes = new List<string>();

            var attendees = Items(meeting, "committee_meeting_attendees", MaxAttendees, "attendees", notes, a => new CheckedAttendee(
                Line(Str(a, "employee_num"), ListShortTextMax),
                Line(Str(a, "name"), ListShortTextMax),
                Line(Str(a, "title"), ListShortTextMax),
                Line(Str(a, "department"), ListShortTextMax),
                Line(Str(a, "role"), ListShortTextMax),
                Line(Str(a, "voting_status"), 10),
                Bool(a, "is_guest"),
                Bool(a, "is_present")));

            var agenda = Items(meeting, "committee_meeting_agenda_items", MaxAgendaItems, "agenda items", notes, a => new CheckedAgendaItem(
                Line(Str(a, "item_number"), ListShortTextMax),
                Line(Str(a, "title"), ListShortTextMax),
                Line(Str(a, "presenter"), ListShortTextMax),
                Line(Str(a, "item_type"), ListShortTextMax),
                Text(Str(a, "description"), ListLongTextMax),
                Bool(a, "was_discussed")));

            var discussion = Items(meeting, "committee_meeting_discussion_items", MaxDiscussionItems, "discussion items", notes, d => new CheckedDiscussionItem(
                Line(Str(d, "item_number"), ListShortTextMax),
                Line(Str(d, "agenda_item_number"), ListShortTextMax),
                Line(Str(d, "title"), ListShortTextMax),
                Line(Str(d, "category"), ListShortTextMax),
                Line(Str(d, "presenter"), ListShortTextMax),
                Text(Str(d, "discussion_summary"), ListLongTextMax),
                Int(d, "decision") is { } decision and >= 1 and <= 5 ? decision : 5,
                Text(Str(d, "decision_details"), ListLongTextMax)));

            var actions = Items(meeting, "committee_meeting_action_items", MaxActionItems, "action items", notes, a => new CheckedActionItem(
                Line(Str(a, "action_number"), ActionNumberMax),
                Text(Str(a, "action_description"), ExtractedTextMax),
                Line(Str(a, "owner"), OwnerMax),
                Date(a, "planned_closure_date"),
                Int(a, "status") is { } status and >= 1 and <= 4 ? status : 1,
                Priority(Str(a, "priority")),
                Line(Str(a, "related_discussion_item"), RelatedItemMax),
                Text(Str(a, "notes"), ExtractedTextMax)));

            return MinutesReadResult.Ok(new CheckedMinutes
            {
                DocumentTitle   = Line(Str(root, "document_title"), TitleMax),
                DocumentDate    = Date(root, "document_date"),
                DocumentSummary = Text(Str(root, "document_summary"), SummaryMax),
                IsConfidential  = Bool(root, "is_confidential"),

                MeetingNumber   = Line(Str(meeting, "meeting_number"), MeetingNumberMax),
                MeetingDate     = Date(meeting, "meeting_date"),
                MeetingTime     = Line(Str(meeting, "meeting_time"), MeetingTimeMax),
                Location        = Line(Str(meeting, "meeting_location"), LocationMax),
                Duration        = Line(Str(meeting, "meeting_duration"), DurationMax),
                NextMeetingDate = Date(meeting, "next_meeting"),

                Attendees       = attendees,
                AgendaItems     = agenda,
                DiscussionItems = discussion,
                ActionItems     = actions,
                Notes           = notes,
            });
        }
    }

    /// <summary>
    /// The objects of an array field, at most <paramref name="cap"/>; a missing or wrong-typed field is
    /// an empty list, an element that is not an object is skipped.
    /// </summary>
    private static List<T> Items<T>(JsonElement parent, string name, int cap, string label, List<string> notes, Func<JsonElement, T> read)
    {
        var list = new List<T>();
        if (!parent.TryGetProperty(name, out var array) || array.ValueKind != JsonValueKind.Array) return list;

        var objects = 0;
        foreach (var element in array.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object) continue;
            objects++;
            if (list.Count < cap) list.Add(read(element));
        }
        if (objects > cap)
            notes.Add($"The minutes list {objects} {label}; the first {cap} are kept.");
        return list;
    }

    /// <summary>A string field; any other type, a missing field or text that cannot be decoded (a lone escaped surrogate) is null.</summary>
    private static string? Str(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var v) || v.ValueKind != JsonValueKind.String) return null;
        try { return v.GetString(); }
        catch (InvalidOperationException) { return null; }
    }

    /// <summary>A whole number, or a string holding one; anything else is null.</summary>
    private static int? Int(JsonElement parent, string name)
    {
        if (!parent.TryGetProperty(name, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n)) return n;
        if (v.ValueKind == JsonValueKind.String
            && int.TryParse(v.GetString()?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var s)) return s;
        return null;
    }

    /// <summary>"High", "Medium" or "Low" (any case, trimmed); anything else is null.</summary>
    private static string? Priority(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "high"   => "High",
        "medium" => "Medium",
        "low"    => "Low",
        _        => null,
    };

    /// <summary>A JSON true; anything else is false.</summary>
    private static bool Bool(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>A date written exactly <c>yyyy-MM-dd</c>; anything else ("next week", a time, another format) is null.</summary>
    private static DateOnly? Date(JsonElement parent, string name)
    {
        var text = Str(parent, name)?.Trim();
        return text is not null
               && DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
            ? d : null;
    }
}
