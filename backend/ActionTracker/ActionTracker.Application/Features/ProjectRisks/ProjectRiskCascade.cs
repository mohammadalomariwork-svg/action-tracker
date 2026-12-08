using ActionTracker.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.ProjectRisks;

/// <summary>
/// Risks follow their project (WO-2026-12 AM-9, the separate fix between F-6 step 1 and step 2). <b>Any code that
/// soft-deletes or restores a project must call these in the same save</b> (today: <c>ProjectService.DeleteAsync</c> /
/// <c>RestoreAsync</c>).
/// <para>
/// They reach past the query filter on purpose (<c>IgnoreQueryFilters</c>, nothing returned): every live risk of the
/// project goes with it. The save stamps each changed risk with the save's time (AppDbContext), the same stamp the
/// project gets, which is how a restore finds exactly the risks deleted with it — a risk deleted on its own earlier
/// carries another stamp and stays deleted. Risks of projects deleted before this fix were never marked: they stay
/// live in the table, every risk route answers 404 for their deleted project, and they are there again when the
/// project is restored, as before.
/// </para>
/// </summary>
public static class ProjectRiskCascade
{
    /// <summary>Marks every live risk of the project as deleted (not saved).</summary>
    public static async Task<int> DeleteWithProjectAsync(IAppDbContext db, Guid projectId, CancellationToken ct = default)
    {
        var rows = await db.ProjectRisks.IgnoreQueryFilters()
            .Where(r => r.ProjectId == projectId && !r.IsDeleted)
            .ToListAsync(ct);
        foreach (var r in rows) r.IsDeleted = true;
        return rows.Count;
    }

    /// <summary>
    /// Brings back the risks deleted together with the project — those carrying its delete stamp
    /// <paramref name="deletedAt"/> (not saved).
    /// </summary>
    public static async Task<int> RestoreWithProjectAsync(IAppDbContext db, Guid projectId, DateTime? deletedAt, CancellationToken ct = default)
    {
        if (deletedAt is not { } stamp) return 0;
        var rows = await db.ProjectRisks.IgnoreQueryFilters()
            .Where(r => r.ProjectId == projectId && r.IsDeleted && r.UpdatedAt == stamp)
            .ToListAsync(ct);
        foreach (var r in rows) r.IsDeleted = false;
        return rows.Count;
    }
}
