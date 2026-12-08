using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.ProjectDependencies;

/// <summary>
/// Dependencies follow the projects and milestones they join (WO-2026-12 F-4). <b>Any code that
/// soft-deletes or restores a project, or soft-deletes a milestone, must call these in the same save</b>
/// (today: <c>ProjectService.DeleteAsync</c> / <c>RestoreAsync</c>, <c>MilestoneService.DeleteAsync</c>).
/// <para>
/// They reach past the query filter on purpose (<c>IgnoreQueryFilters</c> without re-applying the
/// private-workspace rule): every live dependency of the project goes, including one whose other end
/// the caller cannot see — it is the project's own data, deleted with it, and nothing of it is returned.
/// The save stamps each changed dependency with the save's time (AppDbContext), the same stamp the
/// project gets, which is how a restore finds exactly the dependencies deleted with it.
/// </para>
/// </summary>
public static class ProjectDependencyCascade
{
    /// <summary>Marks every live dependency with an end in the project as deleted (not saved).</summary>
    public static async Task<int> DeleteWithProjectAsync(IAppDbContext db, Guid projectId, string? userId, CancellationToken ct = default)
    {
        var rows = await db.ProjectDependencies.IgnoreQueryFilters()
            .Where(d => !d.IsDeleted && (d.PredecessorProjectId == projectId || d.SuccessorProjectId == projectId))
            .ToListAsync(ct);
        MarkDeleted(rows, userId);
        return rows.Count;
    }

    /// <summary>Marks every live dependency with an end at the milestone as deleted (not saved).</summary>
    public static async Task<int> DeleteWithMilestoneAsync(IAppDbContext db, Guid milestoneId, string? userId, CancellationToken ct = default)
    {
        var rows = await db.ProjectDependencies.IgnoreQueryFilters()
            .Where(d => !d.IsDeleted && (d.PredecessorMilestoneId == milestoneId || d.SuccessorMilestoneId == milestoneId))
            .ToListAsync(ct);
        MarkDeleted(rows, userId);
        return rows.Count;
    }

    /// <summary>
    /// Brings back the dependencies deleted together with the project — those carrying its delete
    /// stamp <paramref name="deletedAt"/> (not saved). One deleted on its own earlier, or with a
    /// milestone earlier, has another stamp and stays deleted. Not checked for loops again: restore
    /// brings back exactly what was there.
    /// </summary>
    public static async Task<int> RestoreWithProjectAsync(IAppDbContext db, Guid projectId, DateTime? deletedAt, CancellationToken ct = default)
    {
        if (deletedAt is null) return 0;
        var rows = await db.ProjectDependencies.IgnoreQueryFilters()
            .Where(d => d.IsDeleted && (d.PredecessorProjectId == projectId || d.SuccessorProjectId == projectId)
                && d.UpdatedAt == deletedAt)
            .ToListAsync(ct);
        foreach (var d in rows)
        {
            d.IsDeleted = false;
            d.DeletedByUserId = null;
        }
        return rows.Count;
    }

    private static void MarkDeleted(IEnumerable<ProjectDependency> rows, string? userId)
    {
        foreach (var d in rows)
        {
            d.IsDeleted = true;
            d.DeletedByUserId = userId;
        }
    }
}
