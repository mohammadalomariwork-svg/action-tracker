using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboard;

/// <summary>
/// WO-2026-12 W-7 — the roadmap's scenario mode (<c>roadmap.gantt</c>): what a scenario request may hold and where a move
/// lands. A scenario is a list of moves — a project's planned end (its forecast finish) or a gate's or key milestone's planned
/// due day — that the server applies to a copy of the viewer's roadmap rows and recomputes with <see cref="PortfolioRules"/>
/// (<c>PortfolioScenario.Apply</c>). <b>Nothing is saved, cached or recorded</b>, and a viewer without any edit right may run one.
/// <para>
/// A move that names a record not on the viewer's roadmap — unknown, hidden, not Active / On Hold, not a gate or key milestone,
/// the General milestone — is ignored exactly like a made-up id: the answer is the one without that move. A move lands inside
/// the roadmap's months on a working day of the project's own workspace calendar (<see cref="Place"/>); a project's end never
/// before its planned start. A milestone's planned start moves with its due day by the same number of working days.
/// </para>
/// The client keeps a copy of <see cref="Place"/> and <see cref="SignedWorkingDays"/> (<c>shared/utils/roadmap-scenario.util.ts</c>) —
/// change both together.
/// </summary>
public static class RoadmapScenarioRules
{
    /// <summary>The one widget that runs a scenario.</summary>
    public const string GanttKey = "roadmap.gantt";

    /// <summary>The widgets a scenario answer recomputes: every roadmap widget shown on the dashboard.</summary>
    public const string KeyPrefix = "roadmap.";

    /// <summary>The most moves one scenario holds.</summary>
    public const int MaxMoves = 200;

    public const string NotTheRoadmapMessage = "Only the portfolio roadmap runs a scenario.";
    public const string OneRecordMessage = "Each move names either a project (projectId) or a milestone (milestoneId).";
    public const string NewDateMessage = "Each move needs its new date (newDate).";
    public const string DuplicateMessage = "A scenario moves each project and each milestone at most once.";
    public static readonly string TooManyMessage = $"A scenario holds at most {MaxMoves} moves.";

    /// <summary>One move: a project's new planned end, or a milestone's new planned due day.</summary>
    public sealed record Move(Guid? ProjectId, Guid? MilestoneId, DateOnly NewDate);

    /// <summary>
    /// The moves of a request, checked (400 — <see cref="RoadmapScenarioRequestException"/> — for a request that is not one):
    /// at most <see cref="MaxMoves"/>, each naming exactly one record and a date, no record twice. Nothing here depends on what
    /// the caller can see: a move naming a hidden record passes and is ignored later, like a made-up id.
    /// </summary>
    public static List<Move> Validate(IReadOnlyList<(Guid? ProjectId, Guid? MilestoneId, DateOnly? NewDate)>? moves)
    {
        if (moves is null) return new List<Move>();
        if (moves.Count > MaxMoves) throw new RoadmapScenarioRequestException(TooManyMessage);

        var result = new List<Move>(moves.Count);
        var projects = new HashSet<Guid>();
        var milestones = new HashSet<Guid>();
        foreach (var (projectId, milestoneId, newDate) in moves)
        {
            if ((projectId is null) == (milestoneId is null)) throw new RoadmapScenarioRequestException(OneRecordMessage);
            if (newDate is not { } date) throw new RoadmapScenarioRequestException(NewDateMessage);
            var fresh = projectId is { } p ? projects.Add(p) : milestones.Add(milestoneId!.Value);
            if (!fresh) throw new RoadmapScenarioRequestException(DuplicateMessage);
            result.Add(new Move(projectId, milestoneId, date));
        }
        return result;
    }

    /// <summary>A project the scenario can move: one on the roadmap (Active, On Hold).</summary>
    public static bool CanMoveProject(ProjectStatus status) => RoadmapRules.IsOnRoadmap(status);

    /// <summary>A milestone the scenario can move: a gate or key milestone the roadmap marks — never the General one or a Cancelled one.</summary>
    public static bool CanMoveMilestone(MilestoneStatus status, bool isGate, bool isKeyMilestone, bool isGeneral) =>
        !isGeneral && status != MilestoneStatus.Cancelled && (isGate || isKeyMilestone);

    /// <summary>
    /// Where a move lands: the day asked, kept within <paramref name="lowest"/> … <paramref name="highest"/>, on a working day —
    /// the nearest one on or before it, else the nearest after it. Null when the bounds hold no working day (the move is ignored).
    /// </summary>
    public static DateOnly? Place(DateOnly requested, DateOnly lowest, DateOnly highest, Func<DateOnly, bool> isWorkingDay)
    {
        ArgumentNullException.ThrowIfNull(isWorkingDay);
        if (lowest > highest) return null;
        var day = requested < lowest ? lowest : requested > highest ? highest : requested;
        for (var d = day; d >= lowest; d = d.AddDays(-1))
            if (isWorkingDay(d)) return d;
        for (var d = day.AddDays(1); d <= highest; d = d.AddDays(1))
            if (isWorkingDay(d)) return d;
        return null;
    }

    /// <summary>
    /// The working days that take <paramref name="from"/> to <paramref name="to"/> (negative backwards, 0 for the same day):
    /// the working days after <paramref name="from"/> up to <paramref name="to"/> — the count a milestone move shifts its
    /// planned start by (as the project Gantt moves a milestone's items).
    /// </summary>
    public static int SignedWorkingDays(Func<DateOnly, bool> isWorkingDay, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(isWorkingDay);
        var count = 0;
        if (to > from)
        {
            for (var d = from.AddDays(1); d <= to; d = d.AddDays(1))
                if (isWorkingDay(d)) count++;
            return count;
        }
        for (var d = to; d < from; d = d.AddDays(1))
            if (isWorkingDay(d)) count++;
        return -count;
    }
}

/// <summary>A scenario request that is not one (400 with the reason).</summary>
public sealed class RoadmapScenarioRequestException : ArgumentException, IUserFacingException
{
    public RoadmapScenarioRequestException(string message) : base(message) { }
}
