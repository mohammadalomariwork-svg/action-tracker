using ActionTracker.Application.Features.PlanningPeriods;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

// WO-2026-12 W-5 — what the roadmap widgets read besides the F-6 row set. Portfolio widgets only (like PortfolioDataAsync).
// Each is computed once per request and key, so the three roadmap widgets of one dashboard share one query of each.

public partial interface IWidgetSources
{
    /// <summary>
    /// The live dependencies (F-4) whose two ends are both among <paramref name="projectIds"/> — the roadmap's own rows, which
    /// hold only projects the viewer sees. Read through the <c>ProjectDependency</c> query filter (both ends live and visible)
    /// as well, so a dependency with an end the viewer cannot see is never read.
    /// </summary>
    Task<List<RoadmapDependencyLink>> RoadmapDependenciesAsync(IReadOnlyCollection<Guid> projectIds, CancellationToken ct);

    /// <summary>
    /// The active planning periods (F-4, both kinds) that reach into <paramref name="from"/> … <paramref name="to"/> and apply to
    /// one of <paramref name="calendarIds"/> (<see cref="PlanningPeriodRules.AppliesTo"/>: set for that calendar, or for every one).
    /// </summary>
    Task<List<RoadmapPeriodRow>> RoadmapPeriodsAsync(
        IReadOnlyCollection<Guid> calendarIds, DateOnly from, DateOnly to, CancellationToken ct);
}

/// <summary>A dependency between two roadmap projects (WO-2026-12 W-5): its ends, nothing else.</summary>
public sealed record RoadmapDependencyLink(
    Guid Id, Guid PredecessorProjectId, Guid? PredecessorMilestoneId, Guid SuccessorProjectId, Guid? SuccessorMilestoneId);

/// <summary>A planning period as the roadmap reads it (WO-2026-12 W-5).</summary>
public sealed record RoadmapPeriodRow(
    Guid Id, string Name, DateOnly StartDate, DateOnly EndDate, PlanningPeriodKind Kind, Guid? WorkCalendarId);

internal sealed partial class WidgetSources
{
    public Task<List<RoadmapDependencyLink>> RoadmapDependenciesAsync(IReadOnlyCollection<Guid> projectIds, CancellationToken ct)
    {
        EnsurePortfolioWidget("The roadmap's dependencies");
        var ids = projectIds.Distinct().OrderBy(id => id).ToList();
        return Once($"roadmap-dependencies:{string.Join(",", ids)}", async () =>
        {
            if (ids.Count == 0) return new List<RoadmapDependencyLink>();
            return await _db.ProjectDependencies.AsNoTracking()   // query filter: live, both ends live and visible
                .Where(d => ids.Contains(d.PredecessorProjectId) && ids.Contains(d.SuccessorProjectId))
                .OrderBy(d => d.CreatedAt).ThenBy(d => d.Id)
                .Select(d => new RoadmapDependencyLink(
                    d.Id, d.PredecessorProjectId, d.PredecessorMilestoneId, d.SuccessorProjectId, d.SuccessorMilestoneId))
                .ToListAsync(ct);
        });
    }

    public Task<List<RoadmapPeriodRow>> RoadmapPeriodsAsync(
        IReadOnlyCollection<Guid> calendarIds, DateOnly from, DateOnly to, CancellationToken ct)
    {
        EnsurePortfolioWidget("The roadmap's planning periods");
        var calendars = calendarIds.Distinct().OrderBy(id => id).ToList();
        return Once($"roadmap-periods:{string.Join(",", calendars)}:{from:yyyy-MM-dd}..{to:yyyy-MM-dd}", async () =>
        {
            if (calendars.Count == 0) return new List<RoadmapPeriodRow>();
            // The periods are few: the window in the database, which calendar they apply to by the rule itself.
            var inWindow = await _db.PlanningPeriods.AsNoTracking()   // query filter: not deleted
                .Where(PlanningPeriodRules.OverlapsPredicate(from, to))
                .ToListAsync(ct);
            return inWindow
                .Where(p => calendars.Any(c => PlanningPeriodRules.AppliesTo(p, c)))
                .OrderBy(p => p.StartDate).ThenBy(p => p.EndDate).ThenBy(p => p.Name, StringComparer.Ordinal).ThenBy(p => p.Id)
                .Select(p => new RoadmapPeriodRow(p.Id, p.Name, p.StartDate, p.EndDate, p.Kind, p.WorkCalendarId))
                .ToList();
        });
    }
}
