using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Milestones;

/// <summary>
/// WO-2026-11 P-4 (AM-2, decision D5): the project's General milestone — where an
/// action item added to a project without a milestone goes. Found by
/// <see cref="Milestone.IsGeneral"/> only (it can be renamed and edited freely);
/// at most one live per project (filtered unique index).
///
/// Created on demand, tracked only — it is saved with the caller's save, so a
/// refused save leaves no milestone behind:
/// name "General", no phase, Not started, last in the project's order, and the
/// project's planned dates moved inward to working days of the workspace calendar
/// (C-3: dates the system sets are working days too). No Milestone.Created e-mail.
///
/// Its dates widen (never narrow) to hold an item while the project is Draft, and —
/// WO-2026-11 P-4b (AM-6, rule 5) — on an Active or On Hold project when the caller
/// manages the project (within the project's dates); otherwise an item outside them is
/// refused. It also follows a change of the project's dates (<see cref="FollowProjectDates"/>;
/// P-4b D7: also on an Active or On Hold project). After the project's baseline each such
/// change is recorded as a schedule change.
/// </summary>
public static class GeneralMilestone
{
    public const string DefaultName = "General";

    /// <summary>
    /// What the placement needs to know about the project. P-4b: <paramref name="HasBaseline"/>
    /// (changes are recorded) and <paramref name="CallerManages"/> (may widen General on an
    /// Active or On Hold project).
    /// </summary>
    public sealed record ProjectDates(
        Guid Id, Guid WorkspaceId, ProjectStatus Status, DateTime Start, DateTime End,
        bool HasBaseline = false, bool CallerManages = false);

    /// <summary>The project's live General milestone (tracked), or null.</summary>
    public static Task<Milestone?> FindAsync(IAppDbContext db, Guid projectId, CancellationToken ct) =>
        db.Milestones.FirstOrDefaultAsync(m => m.ProjectId == projectId && m.IsGeneral, ct);

    /// <summary>
    /// The General milestone an item with these planned dates goes into: the live one,
    /// widened in Draft when needed, or a new one. <paramref name="checkDates"/> false
    /// (a restore — dates unchanged, conflicts are reported, not refused) skips rule 5.
    /// Throws <see cref="PlannedDatesOutsideException"/> for an item outside the
    /// project, or outside a frozen General milestone.
    /// </summary>
    public static async Task<Placement> PlaceAsync(
        IAppDbContext db, IWorkCalendarService calendars, ProjectDates project,
        DateTime? itemStart, DateTime itemEnd, bool checkDates, CancellationToken ct)
    {
        if (checkDates && PlannedDateRules.ItemOutsideProjectProblem(itemStart, itemEnd, project.Start, project.End) is { } outside)
            throw new PlannedDatesOutsideException(outside);

        var existing = await FindAsync(db, project.Id, ct);
        var general = existing ?? await CreateAsync(db, calendars, project, ct);
        if (checkDates) Hold(db, general, project, itemStart, itemEnd, record: existing is not null);
        return new Placement(general, Created: existing is null);
    }

    /// <summary>The milestone an item was placed into, and whether it was created for it.</summary>
    public sealed record Placement(Milestone Milestone, bool Created);

    /// <summary>On an Active / On Hold project General widens only for someone who manages the project.</summary>
    public const string WidenManagersOnly =
        "On an active or on-hold project only the project's managers can widen this milestone.";

    /// <summary>On a closed project General's dates do not change.</summary>
    public const string WidenClosed =
        "The milestone's dates cannot change while the project does not accept changes.";

    /// <summary>
    /// Makes the General milestone hold the item's dates: widened where the caller may change
    /// planned dates (<see cref="ProjectContentRules.PlannedDatesEditable"/> — Draft, or an
    /// Active / On Hold project they manage), refused otherwise. A widening after the
    /// project's baseline is recorded (<paramref name="record"/> false for a General
    /// milestone created in this save — it is new, not changed).
    /// </summary>
    public static void Hold(
        IAppDbContext db, Milestone general, ProjectDates project, DateTime? itemStart, DateTime itemEnd, bool record = true)
    {
        var widened = PlannedDateRules.WidenToHold(general.PlannedStartDate, general.PlannedDueDate, itemStart, itemEnd);
        if (widened is null) return;

        if (!ProjectContentRules.PlannedDatesEditable(project.Status, project.CallerManages))
        {
            var reason = PlannedDateRules.ItemProblem(itemStart, itemEnd, Ref(general))!;
            throw new PlannedDatesOutsideException(
                $"{reason} {(ProjectContentRules.IsOpen(project.Status) ? WidenManagersOnly : WidenClosed)}");
        }

        var (oldStart, oldDue) = (general.PlannedStartDate, general.PlannedDueDate);
        (general.PlannedStartDate, general.PlannedDueDate) = widened.Value;
        if (record)
            ScheduleChangeLog.Record(db, project.HasBaseline, project.Id,
                ScheduleChangeRecordType.Milestone, general.Id, general.MilestoneCode, general.Name,
                oldStart, oldDue, general.PlannedStartDate, general.PlannedDueDate,
                ScheduleChangeCause.WidenedForItem, reason: null);
    }

    /// <summary>A new General milestone, added to the context (not saved).</summary>
    public static async Task<Milestone> CreateAsync(
        IAppDbContext db, IWorkCalendarService calendars, ProjectDates project, CancellationToken ct)
    {
        var (start, due) = await WorkingRangeAsync(calendars, project, ct);
        var lastOrder = await db.Milestones
            .Where(m => m.ProjectId == project.Id)
            .MaxAsync(m => (int?)m.SequenceOrder, ct) ?? 0;

        var general = new Milestone
        {
            Id                   = Guid.NewGuid(),
            MilestoneCode        = await MilestoneCodes.NextAsync(db, ct),
            Name                 = DefaultName,
            ProjectId            = project.Id,
            SequenceOrder        = lastOrder + 1,
            Phase                = null,
            IsGeneral            = true,
            PlannedStartDate     = start,
            PlannedDueDate       = due,
            Status               = MilestoneStatus.NotStarted,
            CompletionPercentage = 0m,
            CreatedAt            = DateTime.UtcNow,
        };
        db.Milestones.Add(general);
        return general;
    }

    /// <summary>
    /// A change of the project's planned dates moves each bound of the General milestone
    /// that was equal to the project's (by day) — in Draft, and since P-4b (D7) on an Active
    /// or On Hold project too (the caller records it). A bound someone set by hand stays.
    /// Returns true when the dates changed.
    /// </summary>
    public static bool FollowProjectDates(Milestone general, DateTime oldStart, DateTime oldEnd, DateTime newStart, DateTime newEnd)
    {
        var changed = false;
        if (PlannedDateRules.Day(general.PlannedStartDate) == PlannedDateRules.Day(oldStart)
            && PlannedDateRules.Day(oldStart) != PlannedDateRules.Day(newStart))
        {
            general.PlannedStartDate = PlannedDateRules.StoredDay(newStart);
            changed = true;
        }
        if (PlannedDateRules.Day(general.PlannedDueDate) == PlannedDateRules.Day(oldEnd)
            && PlannedDateRules.Day(oldEnd) != PlannedDateRules.Day(newEnd))
        {
            general.PlannedDueDate = PlannedDateRules.StoredDay(newEnd);
            changed = true;
        }
        return changed;
    }

    public static PlannedDateRules.MilestoneRef Ref(Milestone m) =>
        new(m.MilestoneCode, m.Name, m.PlannedStartDate, m.PlannedDueDate);

    /// <summary>
    /// The project's planned dates moved inward to working days. Without a calendar
    /// (none configured) or with no working day inside, the project's dates as they are.
    /// </summary>
    private static async Task<(DateTime Start, DateTime Due)> WorkingRangeAsync(
        IWorkCalendarService calendars, ProjectDates project, CancellationToken ct)
    {
        var fallback = (PlannedDateRules.StoredDay(project.Start), PlannedDateRules.StoredDay(project.End));
        ResolvedWorkCalendar? calendar;
        try
        {
            calendar = await calendars.GetForWorkspaceAsync(project.WorkspaceId, ct);
        }
        catch (InvalidOperationException)
        {
            return fallback;   // no calendar configured: the working-day rule stands aside
        }
        if (calendar is null) return fallback;

        try
        {
            var start = calendar.NextWorkingDay(PlannedDateRules.Day(project.Start));
            var due   = calendar.PreviousWorkingDay(PlannedDateRules.Day(project.End));
            return start <= due
                ? (PlannedDateRules.StoredDay(start), PlannedDateRules.StoredDay(due))
                : fallback;
        }
        catch (InvalidOperationException)
        {
            return fallback;   // no working day within the calendar's search window
        }
    }
}
