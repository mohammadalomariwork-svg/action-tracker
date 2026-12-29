using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Domain.Constants;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Helpers;

/// <summary>
/// WO-2026-16 SW-2b — the one copy of "which workspaces a person has in their workspace list": every one for the
/// <see cref="PrivilegedRoles"/>, otherwise the ones they are an admin or member of, directly or through the
/// division (<c>InheritedWorkspaceAccess</c>). Read it through <see cref="IWorkspaceAccessResolver"/>, or — for the
/// flag on project and action-item responses — <c>IProjectAccessService.GetListedWorkspaceIdsAsync</c>. The
/// private-workspace rule (<c>WhereWorkspaceLevelVisibleTo</c>) applies on top, for every role.
/// </summary>
public static class WorkspaceListAccess
{
    /// <summary>Roles that have every workspace in their list, whatever their links.</summary>
    public static readonly string[] PrivilegedRoles = { AppRoles.Admin, AppRoles.PmoHead, AppRoles.PmoAnalyst };

    public static bool SeesEvery(IEnumerable<string> roles)
        => roles.Any(r => PrivilegedRoles.Contains(r, StringComparer.OrdinalIgnoreCase));

    /// <summary>The workspaces <paramref name="userId"/> is an admin or member of, then the inherited ones.</summary>
    public static async Task<List<Guid>> LinkedAsync(IAppDbContext db, string userId)
    {
        var adminIds  = db.WorkspaceAdmins.Where(a => a.AdminUserId == userId).Select(a => a.WorkspaceId);
        var memberIds = db.WorkspaceMembers.Where(m => m.UserId == userId).Select(m => m.WorkspaceId);

        var own = await adminIds.Concat(memberIds).Distinct().ToListAsync();

        // WO-2026-16 SW-2: and the sub-workspaces of the divisions they are an admin or member of.
        var inherited = db.InheritedWorkspacesOf(userId);
        own.AddRange(inherited.AdminOf.Concat(inherited.MemberOf).Except(own).OrderBy(id => id).ToList());
        return own;
    }
}
