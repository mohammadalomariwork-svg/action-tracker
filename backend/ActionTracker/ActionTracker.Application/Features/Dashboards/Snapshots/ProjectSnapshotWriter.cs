using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboards.Snapshots;

/// <summary>What one run wrote: the week, the rows added and the rows a later run of the week replaced.</summary>
internal sealed record ProjectSnapshotWriteResult(DateOnly WeekEnding, int Added, int Updated);

/// <summary>
/// Upserts one row per project for the week of the figures (WO-2026-12 F-7, <see cref="SnapshotRules.WeekEnding"/>):
/// a project with a row for that week gets the new figures (<see cref="ProjectSnapshot.UpdatedAt"/> set), one
/// without gets a row. Under the write lock, in one save, so two runs at once leave one row per project.
/// Rows of other weeks and of projects no longer recorded are never touched.
/// </summary>
internal sealed class ProjectSnapshotWriter
{
    private readonly IAppDbContext _db;
    private readonly IProjectSnapshotWriteLock _lock;

    public ProjectSnapshotWriter(IAppDbContext db, IProjectSnapshotWriteLock writeLock)
    {
        _db   = db;
        _lock = writeLock;
    }

    public async Task<ProjectSnapshotWriteResult> WriteAsync(PortfolioSnapshotFigures figures, CancellationToken ct)
    {
        var week = SnapshotRules.WeekEnding(figures.AsOf);
        var ids  = figures.Projects.Select(f => f.ProjectId).ToList();

        await using var claim = await _lock.AcquireAsync(ct);
        var existing = ids.Count == 0
            ? new Dictionary<Guid, ProjectSnapshot>()
            : await _db.ProjectSnapshots
                .Where(s => s.SnapshotDate == week && ids.Contains(s.ProjectId))
                .ToDictionaryAsync(s => s.ProjectId, ct);

        int added = 0, updated = 0;
        foreach (var f in figures.Projects)
        {
            if (existing.TryGetValue(f.ProjectId, out var row))
            {
                Copy(f, row);
                row.UpdatedAt = figures.AsOf;
                updated++;
            }
            else
            {
                row = new ProjectSnapshot { Id = Guid.NewGuid(), ProjectId = f.ProjectId, SnapshotDate = week, CreatedAt = figures.AsOf };
                Copy(f, row);
                _db.ProjectSnapshots.Add(row);
                added++;
            }
        }

        await _db.SaveChangesAsync(ct);
        await claim.CommitAsync(ct);
        return new ProjectSnapshotWriteResult(week, added, updated);
    }

    private static void Copy(ProjectSnapshotFigures f, ProjectSnapshot row)
    {
        row.PercentComplete     = f.PercentComplete;
        row.PlannedPercent      = f.PlannedPercent;
        row.Rag                 = f.Rag;
        row.PlannedEndDate      = f.PlannedEndDate;
        row.VarianceWorkingDays = f.VarianceWorkingDays;
        row.OpenActions         = f.OpenActions;
        row.OverdueActions      = f.OverdueActions;
        row.ActiveHighRisks     = f.ActiveHighRisks;
        row.PendingDecisions    = f.PendingDecisions;
        row.MilestonesTotal     = f.MilestonesTotal;
        row.MilestonesDone      = f.MilestonesDone;
        row.MilestonesLate      = f.MilestonesLate;
    }
}
