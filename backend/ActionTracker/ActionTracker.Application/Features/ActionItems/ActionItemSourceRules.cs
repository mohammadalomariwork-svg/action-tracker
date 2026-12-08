using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ActionItems;

/// <summary>
/// The source of an action item (WO-2026-12 F-5): <see cref="ActionSource"/>, a short reference
/// ("MoM 03-Nov") and the day of the meeting or e-mail.
/// <list type="bullet">
/// <item>Chosen on create (missing = Manual); correctable by whoever may work on the item — the
/// PUT's own access check. A Done item refuses it like any field (422), so does a closed project
/// (409, <see cref="ActionItemEditScope"/>).</item>
/// <item>The reference is trimmed, at most 200 characters; blank = none.</item>
/// <item>The source date is a recorded fact like the actual dates: not after today (the
/// workspace calendar's time zone), outside the working-day rule and the date workflows.
/// Stored as a calendar day at midnight.</item>
/// <item>PUT: a missing field keeps its value; a blank reference removes it; <c>clearSourceDate</c>
/// removes the date.</item>
/// </list>
/// Client copy: <c>shared/utils/action-source.util.ts</c> — <b>change both together</b>.
/// </summary>
public static class ActionItemSourceRules
{
    public const int ReferenceMaxLength = 200;

    public const string ReferenceTooLong = "Source reference must not exceed 200 characters.";
    public const string UnknownSource = "Source must be Manual, Meeting, Email or ProjectMilestone.";
    public const string DateAndClear = "Send either sourceDate or clearSourceDate, not both.";

    public static string FutureDateMessage(DateTime today) =>
        $"The source date cannot be after today ({today:yyyy-MM-dd}).";

    /// <summary>The reference as stored: trimmed, null when blank.</summary>
    public static string? CleanReference(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static bool ReferenceFits(string? value) => value is null || value.Trim().Length <= ReferenceMaxLength;

    public static bool IsKnown(ActionSource source) => Enum.IsDefined(source);

    /// <summary>True when the payload would change the stored source, reference or date.</summary>
    public static bool Changes(ActionItem item, ActionItemUpdateDto dto) =>
        (dto.Source is { } source && source != item.Source)
        || (dto.SourceReference is not null && CleanReference(dto.SourceReference) != item.SourceReference)
        || (dto.SourceDate is { } date && (item.SourceDate is null || date.Date != item.SourceDate.Value.Date))
        || (dto.ClearSourceDate == true && item.SourceDate is not null);

    /// <summary>The source of a new item, checked. <paramref name="today"/> matters only with a date.</summary>
    public static (ActionSource Source, string? Reference, DateTime? Date) ForCreate(
        ActionSource source, string? reference, DateTime? date, DateTime today)
    {
        EnsureKnown(source);
        EnsureReference(reference);
        return (source, CleanReference(reference), CheckedDate(date, today));
    }

    /// <summary>The source an item keeps after a PUT, checked; the stored values where the payload is silent.</summary>
    public static (ActionSource Source, string? Reference, DateTime? Date) AfterUpdate(
        ActionItem item, ActionItemUpdateDto dto, DateTime today)
    {
        if (dto.SourceDate is not null && dto.ClearSourceDate == true)
            throw new ActionSourceRuleException(DateAndClear);
        var source = dto.Source ?? item.Source;
        EnsureKnown(source);
        EnsureReference(dto.SourceReference);
        var reference = dto.SourceReference is null ? item.SourceReference : CleanReference(dto.SourceReference);
        var date = dto.ClearSourceDate == true
            ? null
            : dto.SourceDate is { } sent && (item.SourceDate is null || sent.Date != item.SourceDate.Value.Date)
                ? CheckedDate(sent, today)    // only a changed day is checked, as the planned dates
                : item.SourceDate;
        return (source, reference, date);
    }

    private static void EnsureKnown(ActionSource source)
    {
        if (!IsKnown(source)) throw new ActionSourceRuleException(UnknownSource);
    }

    private static void EnsureReference(string? reference)
    {
        if (!ReferenceFits(reference)) throw new ActionSourceRuleException(ReferenceTooLong);
    }

    private static DateTime? CheckedDate(DateTime? date, DateTime today)
    {
        if (date is not { } value) return null;
        var day = DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);
        if (day > today.Date) throw new ActionSourceRuleException(FutureDateMessage(today));
        return day;
    }
}

/// <summary>A refused source value (WO-2026-12 F-5) — 400 with the reason, in every environment.</summary>
public sealed class ActionSourceRuleException : ArgumentException, IUserFacingException
{
    public ActionSourceRuleException(string message) : base(message) { }
}
