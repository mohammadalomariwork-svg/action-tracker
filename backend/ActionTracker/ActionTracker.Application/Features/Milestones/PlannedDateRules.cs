using System.Globalization;

namespace ActionTracker.Application.Features.Milestones;

/// <summary>
/// WO-2026-11 P-4, rule 5 (Q17): planned dates nest. An action item in a milestone
/// has every planned date it carries (its start when set, its end always) within the
/// milestone's planned start..due; a milestone's planned dates lie within its
/// project's planned start..end. All comparisons are by calendar day.
///
/// Pure rules and the wording of the refusals. The services decide when they apply
/// (on create, and on a change of the dates or the parent only — legacy rows stay
/// editable) and report existing conflicts read-only (date-conflicts). There is no
/// client copy: the forms show the server's message.
/// </summary>
public static class PlannedDateRules
{
    /// <summary>At most this many records are named in one refusal.</summary>
    public const int MaxNamed = 10;

    /// <summary>A milestone as it is named in messages.</summary>
    public sealed record MilestoneRef(string Code, string Name, DateTime Start, DateTime Due);

    /// <summary>An action item as it is named in messages.</summary>
    public sealed record ItemRef(string ActionId, string Title, DateTime? Start, DateTime Due);

    // ── Item inside its milestone ─────────────────────────────────────────────

    /// <summary>Which bounds of the milestone the item's dates cross (none = inside).</summary>
    public sealed record ItemSides(bool StartBeforeMilestone, bool StartAfterMilestone, bool EndBeforeMilestone, bool EndAfterMilestone)
    {
        public bool Any => StartBeforeMilestone || StartAfterMilestone || EndBeforeMilestone || EndAfterMilestone;
    }

    public static ItemSides ItemAgainstMilestone(DateTime? start, DateTime end, DateTime milestoneStart, DateTime milestoneDue)
    {
        var s  = start.HasValue ? Day(start.Value) : (DateOnly?)null;
        var e  = Day(end);
        var ms = Day(milestoneStart);
        var md = Day(milestoneDue);
        return new ItemSides(
            StartBeforeMilestone: s.HasValue && s.Value < ms,
            StartAfterMilestone:  s.HasValue && s.Value > md,
            EndBeforeMilestone:   e < ms,
            EndAfterMilestone:    e > md);
    }

    public static bool IsItemOutside(DateTime? start, DateTime end, DateTime milestoneStart, DateTime milestoneDue) =>
        ItemAgainstMilestone(start, end, milestoneStart, milestoneDue).Any;

    /// <summary>The first broken bound as a sentence, or null when the item's dates lie inside.</summary>
    public static string? ItemProblem(
        DateTime? start, DateTime end, MilestoneRef milestone,
        string startField = "Planned start", string endField = "Planned end")
    {
        var sides = ItemAgainstMilestone(start, end, milestone.Start, milestone.Due);
        if (!sides.Any) return null;

        var label = Label(milestone);
        string first =
            sides.StartBeforeMilestone ? $"{startField} {Format(start!.Value)} is before the start of milestone {label}, {Format(milestone.Start)}."
          : sides.StartAfterMilestone  ? $"{startField} {Format(start!.Value)} is after the end of milestone {label}, {Format(milestone.Due)}."
          : sides.EndBeforeMilestone   ? $"{endField} {Format(end)} is before the start of milestone {label}, {Format(milestone.Start)}."
          :                              $"{endField} {Format(end)} is after the end of milestone {label}, {Format(milestone.Due)}.";
        return $"{first} An action item's planned dates must lie within its milestone's planned dates " +
               $"({Format(milestone.Start)} to {Format(milestone.Due)}).";
    }

    // ── Milestone inside its project ──────────────────────────────────────────

    public static bool IsMilestoneOutside(DateTime start, DateTime due, DateTime projectStart, DateTime projectEnd) =>
        Day(start) < Day(projectStart) || Day(due) > Day(projectEnd);

    /// <summary>The first broken bound as a sentence, or null when the milestone lies inside the project.</summary>
    public static string? MilestoneProblem(DateTime start, DateTime due, DateTime projectStart, DateTime projectEnd)
    {
        string? first =
            Day(start) < Day(projectStart) ? $"Planned start date {Format(start)} is before the project's planned start date {Format(projectStart)}."
          : Day(start) > Day(projectEnd)   ? $"Planned start date {Format(start)} is after the project's planned end date {Format(projectEnd)}."
          : Day(due) < Day(projectStart)   ? $"Planned due date {Format(due)} is before the project's planned start date {Format(projectStart)}."
          : Day(due) > Day(projectEnd)     ? $"Planned due date {Format(due)} is after the project's planned end date {Format(projectEnd)}."
          : null;
        return first is null ? null
            : $"{first} A milestone's planned dates must lie within its project's planned dates " +
              $"({Format(projectStart)} to {Format(projectEnd)}).";
    }

    /// <summary>An item placed into the General milestone falls outside the project itself (cannot be held by widening).</summary>
    public static string? ItemOutsideProjectProblem(DateTime? start, DateTime end, DateTime projectStart, DateTime projectEnd)
    {
        var ps = Day(projectStart);
        var pe = Day(projectEnd);
        string? first =
            start.HasValue && Day(start.Value) < ps ? $"Planned start {Format(start.Value)} is before the project's planned start date {Format(projectStart)}."
          : start.HasValue && Day(start.Value) > pe ? $"Planned start {Format(start.Value)} is after the project's planned end date {Format(projectEnd)}."
          : Day(end) < ps                           ? $"Planned end {Format(end)} is before the project's planned start date {Format(projectStart)}."
          : Day(end) > pe                           ? $"Planned end {Format(end)} is after the project's planned end date {Format(projectEnd)}."
          : null;
        return first is null ? null
            : $"{first} An action item added to the project without a milestone goes into its General milestone, " +
              $"which lies within the project's planned dates ({Format(projectStart)} to {Format(projectEnd)}).";
    }

    // ── Changes that would leave children outside ────────────────────────────

    /// <summary>Refusal of a milestone date change that leaves live items outside, naming them.</summary>
    public static string ItemsLeftOutsideMessage(MilestoneRef milestone, IReadOnlyList<ItemRef> items, bool followsProject = false)
    {
        var what = followsProject
            ? $"the General milestone {Label(milestone)}, which follows the project's dates"
            : $"milestone {Label(milestone)}";
        return $"These dates would leave {Count(items.Count, "action item")} outside {what}: " +
               $"{Names(items.Select(i => $"{i.ActionId} \"{i.Title}\" ({Range(i.Start, i.Due)})").ToList())}. " +
               "Change the action items' planned dates first.";
    }

    /// <summary>Refusal of a project date change that leaves live milestones outside, naming them.</summary>
    public static string MilestonesLeftOutsideMessage(IReadOnlyList<MilestoneRef> milestones) =>
        $"These dates would leave {Count(milestones.Count, "milestone")} outside the project: " +
        $"{Names(milestones.Select(m => $"{Label(m)} ({Range(m.Start, m.Due)})").ToList())}. " +
        "Change the milestones' planned dates first.";

    // ── The General milestone ─────────────────────────────────────────────────

    /// <summary>
    /// The smallest widening of the General milestone's dates that holds the item —
    /// never narrower than it is (owner default, D5). Null when no widening is
    /// needed. The caller checks first that the item lies within the project.
    /// </summary>
    public static (DateTime Start, DateTime Due)? WidenToHold(DateTime generalStart, DateTime generalDue, DateTime? itemStart, DateTime itemEnd)
    {
        if (!IsItemOutside(itemStart, itemEnd, generalStart, generalDue)) return null;

        var earliest = itemStart.HasValue && itemStart.Value.Date < itemEnd.Date ? itemStart.Value : itemEnd;
        var latest   = itemStart.HasValue && itemStart.Value.Date > itemEnd.Date ? itemStart.Value : itemEnd;
        var start    = Day(earliest) < Day(generalStart) ? StoredDay(earliest) : generalStart;
        var due      = Day(latest) > Day(generalDue)     ? StoredDay(latest)   : generalDue;
        return (start, due);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    public static string Label(MilestoneRef m) => $"{m.Code} \"{m.Name}\"";

    public static string Format(DateTime value) =>
        Day(value).ToString("yyyy-MM-dd '('dddd')'", CultureInfo.InvariantCulture);

    /// <summary>The calendar day at midnight (UTC kind), the way planned dates are stored.</summary>
    public static DateTime StoredDay(DateTime value) => DateTime.SpecifyKind(value.Date, DateTimeKind.Utc);

    public static DateTime StoredDay(DateOnly value) => DateTime.SpecifyKind(value.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc);

    public static DateOnly Day(DateTime value) => DateOnly.FromDateTime(value);

    private static string Range(DateTime? start, DateTime end) =>
        start.HasValue
            ? $"{Iso(start.Value)} to {Iso(end)}"
            : $"planned end {Iso(end)}";

    private static string Iso(DateTime value) => Day(value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Count(int n, string noun) => n == 1 ? $"1 {noun}" : $"{n} {noun}s";

    private static string Names(IReadOnlyList<string> names) =>
        names.Count <= MaxNamed
            ? string.Join(", ", names)
            : $"{string.Join(", ", names.Take(MaxNamed))} and {names.Count - MaxNamed} more";
}
