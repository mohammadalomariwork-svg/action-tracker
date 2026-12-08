using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectDependencies;

/// <summary>One end of a dependency: a project, or one of its milestones.</summary>
public readonly record struct DependencyEnd(Guid ProjectId, Guid? MilestoneId);

/// <summary>A dependency as the cycle check sees it: the successor needs the predecessor to finish first.</summary>
public sealed record DependencyLink(Guid Id, DependencyEnd Predecessor, DependencyEnd Successor);

/// <summary>
/// Write rules of project dependencies (WO-2026-12 F-4). Who may act is
/// <see cref="IProjectAccessService"/>'s job (<see cref="IProjectAccessService.EnsureCanManageDependencyAsync"/>);
/// these are the rules of the ends and of the graph, the same for every caller. Display only: nothing
/// here moves a date (slack is <c>DependencyRules</c> in DashboardRules.cs).
/// </summary>
public static class ProjectDependencyRules
{
    public const int NoteMaxLength = 500;

    public const string NoteTooLong = "Note must be 500 characters or fewer.";
    public const string PredecessorRequired = "Choose the project this one needs.";
    public const string SelfLink =
        "A dependency joins two different things. Inside one project, link one milestone to another milestone.";
    public const string GeneralMilestoneEnd =
        "The General milestone follows its project's dates and cannot be a dependency end. Choose the project itself instead.";
    public const string PredecessorNotFound = "The project this one needs was not found.";
    public const string PredecessorMilestoneNotFound = "That milestone was not found in the project this one needs.";
    public const string SuccessorMilestoneNotFound = "That milestone was not found in this project.";
    public const string Duplicate = "This dependency already exists.";

    // ── Open project (owner's F-4 go-ahead: creating and deleting need an open project, like milestones) ──

    public const string PendingApprovalLocked =
        "This project is waiting for approval: dependencies cannot be added or removed until the request is approved or rejected.";
    public const string CompletedLocked = "This project is completed: dependencies cannot be added or removed.";
    public const string CancelledLocked = "This project is cancelled: dependencies cannot be added or removed.";

    /// <summary>The reason a closed successor project refuses a dependency change; null when it is open (Draft, Active, On Hold).</summary>
    public static string? ClosedReason(ProjectStatus status) =>
        ProjectContentRules.IsOpen(status) ? null : status switch
        {
            ProjectStatus.PendingApproval => PendingApprovalLocked,
            ProjectStatus.Completed       => CompletedLocked,
            _                             => CancelledLocked,
        };

    /// <summary>409 (<see cref="ProjectClosedForChangesException"/>) when the successor's project is closed.</summary>
    public static void EnsureOpen(ProjectStatus status)
    {
        if (ClosedReason(status) is { } reason)
            throw new ProjectClosedForChangesException(reason);
    }

    /// <summary>
    /// May add a dependency to this project, or delete one whose successor is this project: whoever
    /// manages it (<see cref="ProjectAccess.CanManage"/>) while it is open. The response flags
    /// (<c>canAdd</c>, <c>canDelete</c>) are this; the guard throws for its negation.
    /// </summary>
    public static bool CanChange(ProjectAccess successorAccess) =>
        successorAccess.CanManage && ProjectContentRules.IsOpen(successorAccess.Status);

    // ── The values ───────────────────────────────────────────────────────────

    /// <summary>400 when the note is longer than <see cref="NoteMaxLength"/> (trimmed).</summary>
    public static void EnsureNote(string? note)
    {
        if (note is not null && note.Trim().Length > NoteMaxLength)
            throw new ProjectRuleViolationException(NoteTooLong);
    }

    /// <summary>
    /// The two ends differ. Inside one project a dependency links one milestone to another; a project
    /// to itself, a project to one of its own milestones (either way) and a milestone to itself are
    /// refused (400).
    /// </summary>
    public static bool IsSelfLink(DependencyEnd predecessor, DependencyEnd successor) =>
        predecessor.ProjectId == successor.ProjectId
        && (predecessor.MilestoneId is null || successor.MilestoneId is null || predecessor.MilestoneId == successor.MilestoneId);

    public static void EnsureNotSelfLink(DependencyEnd predecessor, DependencyEnd successor)
    {
        if (IsSelfLink(predecessor, successor))
            throw new ProjectRuleViolationException(SelfLink);
    }

    // ── The graph ────────────────────────────────────────────────────────────

    /// <summary>
    /// The dependencies that, with <paramref name="added"/>, would form a loop — <paramref name="added"/>
    /// first, then the others in the order the loop runs — or null when there is none.
    /// <para>
    /// Worked on start / finish events: a dependency means the predecessor finishes (a milestone's due
    /// day, else the project's end) before the successor starts (a milestone's start, else the
    /// project's start), and every milestone lies inside its project (the project starts before the
    /// milestone starts; the milestone finishes before the project finishes). A loop is a way back
    /// from the new dependency's successor start to its predecessor finish. So A → B → A is a loop,
    /// and so is A → B with B's milestone → A (that milestone lies inside B, which starts after A ends);
    /// interleaved hand-offs (A.m1 → B.m1 and B.m2 → A.m2) are not.
    /// </para>
    /// <para>
    /// <paramref name="existing"/> is what the caller can see (the dependency query filter): a loop
    /// through a project the caller cannot see is not found — a refusal would hint at it (Section 6.4).
    /// A two-project loop is always found (its other dependency has the same two ends).
    /// </para>
    /// </summary>
    public static IReadOnlyList<DependencyLink>? FindCycle(IReadOnlyCollection<DependencyLink> existing, DependencyLink added)
    {
        ArgumentNullException.ThrowIfNull(existing);
        ArgumentNullException.ThrowIfNull(added);

        var links = existing.Where(l => l.Id != added.Id).ToList();
        var byPredecessor = links.GroupBy(l => l.Predecessor).ToDictionary(g => g.Key, g => g.ToList());
        var milestonesOf = links.Concat(new[] { added })
            .SelectMany(l => new[] { l.Predecessor, l.Successor })
            .Where(e => e.MilestoneId is not null)
            .Distinct()
            .GroupBy(e => e.ProjectId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var start  = new Event(added.Successor, Finish: false);
        var target = new Event(added.Predecessor, Finish: true);

        // Breadth-first from the new successor's start; each event remembers how it was reached.
        var cameFrom = new Dictionary<Event, (Event From, DependencyLink? Via)> { [start] = (start, null) };
        var queue = new Queue<Event>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == target)
            {
                var path = new List<DependencyLink>();
                for (var e = current; e != start; e = cameFrom[e].From)
                    if (cameFrom[e].Via is { } via) path.Add(via);
                path.Reverse();
                path.Insert(0, added);
                return path;
            }

            foreach (var (next, via) in Next(current, byPredecessor, milestonesOf))
            {
                if (cameFrom.ContainsKey(next)) continue;
                cameFrom[next] = (current, via);
                queue.Enqueue(next);
            }
        }
        return null;
    }

    private readonly record struct Event(DependencyEnd End, bool Finish);

    /// <summary>The events that come no earlier than <paramref name="e"/>, and the dependency that leads there (if any).</summary>
    private static IEnumerable<(Event Next, DependencyLink? Via)> Next(
        Event e,
        IReadOnlyDictionary<DependencyEnd, List<DependencyLink>> byPredecessor,
        IReadOnlyDictionary<Guid, List<DependencyEnd>> milestonesOf)
    {
        var end = e.End;
        if (!e.Finish)
        {
            // A start comes before its own finish …
            yield return (new Event(end, Finish: true), null);
            // … and a project's start before the start of each of its milestones.
            if (end.MilestoneId is null && milestonesOf.TryGetValue(end.ProjectId, out var milestones))
                foreach (var m in milestones)
                    yield return (new Event(m, Finish: false), null);
            yield break;
        }

        // A milestone finishes before its project does.
        if (end.MilestoneId is not null)
            yield return (new Event(new DependencyEnd(end.ProjectId, null), Finish: true), null);
        // A finish comes before the start of whatever depends on it.
        if (byPredecessor.TryGetValue(end, out var successors))
            foreach (var link in successors)
                yield return (new Event(link.Successor, Finish: false), link);
    }

    /// <summary>
    /// The loop in words, dependencies in order, each "predecessor → successor", a shared end written
    /// once: "PRJ-2026-001 → PRJ-2026-002 → PRJ-2026-001".
    /// </summary>
    public static string DescribeCycle(IReadOnlyList<DependencyLink> cycle, Func<DependencyEnd, string> label)
    {
        var text = new System.Text.StringBuilder();
        DependencyEnd? last = null;
        foreach (var link in cycle)
        {
            if (last is null) text.Append(label(link.Predecessor));
            else if (last.Value != link.Predecessor) text.Append(", ").Append(label(link.Predecessor));
            text.Append(" → ").Append(label(link.Successor));
            last = link.Successor;
        }
        return text.ToString();
    }

    public static string CycleMessage(string loop) =>
        $"This dependency would close a loop: {loop}. A chain of dependencies cannot lead back to where it starts.";
}

/// <summary>A dependency refused because of the other dependencies (duplicate, loop) — 409.</summary>
public sealed class ProjectDependencyConflictException : ProjectRuleConflictException
{
    public ProjectDependencyConflictException(string message) : base(message) { }
}
