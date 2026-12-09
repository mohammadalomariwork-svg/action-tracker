using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Projects;

/// <summary>
/// WO-2026-15 PC-1: a project's Completion (<see cref="ProjectRules.TimeCompletion"/>) for many projects at
/// once. Each project counts working days by its own workspace's calendar
/// (<see cref="IWorkCalendarService.GetForWorkspaceAsync"/>), and each workspace's calendar is resolved
/// once per call, however many projects the list holds.
/// </summary>
public sealed class ProjectTimeCompletion
{
    private readonly IReadOnlyDictionary<Guid, Func<DateOnly, bool>> _workingDays;

    /// <summary>The day the figures are worked out for: today's UTC date, as the portfolio figures count days.</summary>
    public DateTime AsOf { get; }

    private ProjectTimeCompletion(IReadOnlyDictionary<Guid, Func<DateOnly, bool>> workingDays, DateTime asOf)
    {
        _workingDays = workingDays;
        AsOf = asOf;
    }

    /// <summary>Resolves the calendar of each distinct workspace once.</summary>
    public static async Task<ProjectTimeCompletion> ForWorkspacesAsync(
        IWorkCalendarService calendars, IEnumerable<Guid> workspaceIds, DateTime utcNow, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(calendars);
        ArgumentNullException.ThrowIfNull(workspaceIds);
        var workingDays = new Dictionary<Guid, Func<DateOnly, bool>>();
        foreach (var workspaceId in workspaceIds.Distinct())
        {
            // GetForWorkspaceAsync never answers null in the application (it throws when no default calendar
            // exists — the seeder keeps one); the fallback is only for test doubles that answer nothing.
            var calendar = await calendars.GetForWorkspaceAsync(workspaceId, ct);
            workingDays[workspaceId] = calendar is null ? EveryDay : calendar.IsWorkingDay;
        }
        return new ProjectTimeCompletion(workingDays, utcNow.Date);
    }

    /// <summary>The Completion of one project of a workspace passed to <see cref="ForWorkspacesAsync"/>.</summary>
    public decimal Of(Guid workspaceId, ProjectStatus status, DateTime plannedStart, DateTime plannedEnd) =>
        ProjectRules.TimeCompletion(status, _workingDays[workspaceId], AsOf, plannedStart, plannedEnd);

    private static bool EveryDay(DateOnly _) => true;
}
