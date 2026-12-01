using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Helpers;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboards.Services;

/// <summary>
/// Which of some workspaces a person sees as workspaces (WO-2026-11 D-1): those
/// <c>IWorkspaceAccessResolver</c> gives them (all when it says "unrestricted") that
/// also pass the workspace-level rule (a private workspace only for its admins and
/// members — <see cref="PrivateWorkspaceQueryExtensions.WhereWorkspaceLevelVisibleTo"/>).
/// The one rule for a dashboard's data scope and for naming linked workspaces to an
/// administrator. A project role never makes its workspace visible here.
/// </summary>
internal static class DashboardWorkspaceAccess
{
    public static async Task<HashSet<Guid>> VisibleAsync(
        IAppDbContext db, IReadOnlyCollection<Guid>? ownWorkspaceIds, string userId,
        IEnumerable<Guid> candidateIds, CancellationToken ct)
    {
        var candidates = candidateIds.Distinct().ToList();
        if (ownWorkspaceIds is not null)
        {
            var own = ownWorkspaceIds.ToHashSet();
            candidates = candidates.Where(own.Contains).ToList();
        }
        if (candidates.Count == 0) return new HashSet<Guid>();

        // IgnoreQueryFilters: the Workspace filter also lets project people's workspaces
        // through (P-2); the workspace-level rule is re-applied explicitly instead.
        var visible = await db.Workspaces.IgnoreQueryFilters().AsNoTracking()
            .Where(w => candidates.Contains(w.Id))
            .WhereWorkspaceLevelVisibleTo(userId)
            .Select(w => w.Id)
            .ToListAsync(ct);
        return visible.ToHashSet();
    }
}
