using System.Linq.Expressions;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboards.Snapshots;

/// <summary>
/// The read side of the weekly snapshots (WO-2026-12 F-7), for the dashboards' history and trend (W-1, W-3).
/// Everything goes through the caller's visibility — the query filters (private workspaces, deleted projects)
/// plus the dashboards' own scope (<see cref="DashboardScopeQueries.InDashboardScope(IQueryable{Project}, List{Guid}?, List{Guid})"/>,
/// narrowed to a widget's links when given): a project the caller cannot see has no history and no previous
/// week, exactly like a project that does not exist. Without a signed-in user nothing is returned.
/// </summary>
public interface IProjectSnapshotReader
{
    /// <summary>
    /// The project's recorded weeks of the last <paramref name="weeks"/> weeks (<see cref="SnapshotRules.HistoryWeeks"/>),
    /// ending with the current week; null when the caller cannot see the project or it does not exist.
    /// </summary>
    Task<ProjectSnapshotHistoryDto?> GetHistoryAsync(
        Guid projectId, int? weeks = null, DashboardNarrowing? covered = null, CancellationToken ct = default);

    /// <summary>
    /// The previous week's row (<see cref="SnapshotRules.PreviousWeekEnding"/>) of each given project the caller sees
    /// and the job recorded that week; every other project is absent (no trend).
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ProjectSnapshotDto>> GetPreviousWeekAsync(
        IReadOnlyCollection<Guid> projectIds, DashboardNarrowing? covered = null, CancellationToken ct = default);
}

public sealed class ProjectSnapshotReader : IProjectSnapshotReader
{
    private readonly IAppDbContext _db;
    private readonly IWorkspaceAccessResolver _access;
    private readonly TimeProvider _clock;

    public ProjectSnapshotReader(IAppDbContext db, IWorkspaceAccessResolver access, TimeProvider? clock = null)
    {
        _db     = db;
        _access = access;
        _clock  = clock ?? TimeProvider.System;
    }

    public async Task<ProjectSnapshotHistoryDto?> GetHistoryAsync(
        Guid projectId, int? weeks = null, DashboardNarrowing? covered = null, CancellationToken ct = default)
    {
        var visible = await VisibleProjectIdsAsync(covered);
        if (visible is null || !await visible.AnyAsync(id => id == projectId, ct)) return null;

        var today = _clock.GetUtcNow().UtcDateTime;
        var to    = SnapshotRules.WeekEnding(today);
        var from  = SnapshotRules.HistoryFrom(today, weeks);
        var rows  = _db.ProjectSnapshots.AsNoTracking()   // query filter: the project's visibility
            .Where(s => s.ProjectId == projectId);

        return new ProjectSnapshotHistoryDto
        {
            ProjectId = projectId,
            HistoryStartsOn = await rows.OrderBy(s => s.SnapshotDate).Select(s => (DateOnly?)s.SnapshotDate).FirstOrDefaultAsync(ct),
            From = from,
            To = to,
            Weeks = await rows
                .Where(s => s.SnapshotDate >= from && s.SnapshotDate <= to)
                .OrderBy(s => s.SnapshotDate)
                .Select(ToDto)
                .ToListAsync(ct),
        };
    }

    public async Task<IReadOnlyDictionary<Guid, ProjectSnapshotDto>> GetPreviousWeekAsync(
        IReadOnlyCollection<Guid> projectIds, DashboardNarrowing? covered = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(projectIds);
        var empty = new Dictionary<Guid, ProjectSnapshotDto>();
        if (projectIds.Count == 0) return empty;
        var visible = await VisibleProjectIdsAsync(covered);
        if (visible is null) return empty;

        var ids  = projectIds.Distinct().ToList();
        var week = SnapshotRules.PreviousWeekEnding(_clock.GetUtcNow().UtcDateTime);
        return await _db.ProjectSnapshots.AsNoTracking()   // query filter: the project's visibility
            .Where(s => s.SnapshotDate == week && ids.Contains(s.ProjectId) && visible.Contains(s.ProjectId))
            .Select(ToDto)
            .ToDictionaryAsync(s => s.ProjectId, ct);
    }

    /// <summary>The ids of the projects the caller sees on a dashboard (null = none: no user, or no scope at all).</summary>
    private async Task<IQueryable<Guid>?> VisibleProjectIdsAsync(DashboardNarrowing? covered)
    {
        var userId = _db.CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return null;
        var workspaces = await _access.GetVisibleWorkspaceIdsAsync(userId);
        var roles      = await _access.GetProjectRoleProjectIdsAsync(userId);
        if (workspaces is { Count: 0 } && roles.Count == 0) return null;
        return _db.Projects.AsNoTracking()   // query filters: live, private workspaces, project roles
            .InDashboardScope(workspaces, roles)
            .NarrowedTo(covered)
            .Select(p => p.Id);
    }

    private static readonly Expression<Func<ProjectSnapshot, ProjectSnapshotDto>> ToDto = s => new ProjectSnapshotDto
    {
        ProjectId = s.ProjectId, SnapshotDate = s.SnapshotDate,
        PercentComplete = s.PercentComplete, PlannedPercent = s.PlannedPercent, Rag = s.Rag,
        PlannedEndDate = s.PlannedEndDate, VarianceWorkingDays = s.VarianceWorkingDays,
        OpenActions = s.OpenActions, OverdueActions = s.OverdueActions, ActiveHighRisks = s.ActiveHighRisks,
        PendingDecisions = s.PendingDecisions,
        MilestonesTotal = s.MilestonesTotal, MilestonesDone = s.MilestonesDone, MilestonesLate = s.MilestonesLate,
        RecordedAt = s.UpdatedAt ?? s.CreatedAt,
    };
}
