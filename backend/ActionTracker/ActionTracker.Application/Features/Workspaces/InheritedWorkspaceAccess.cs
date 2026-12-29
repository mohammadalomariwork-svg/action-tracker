using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Workspaces;

/// <summary>
/// The sub-workspaces a user reaches through their division (WO-2026-16 SW-2): inherited admin of
/// <see cref="AdminOf"/>, inherited member (reads only) of <see cref="MemberOf"/>. An id is in one of the two,
/// never in both; it says nothing about the user's own admin or member row in the sub-workspace.
/// </summary>
public sealed record InheritedWorkspaces(IReadOnlySet<Guid> AdminOf, IReadOnlySet<Guid> MemberOf)
{
    public static readonly InheritedWorkspaces None = new(new HashSet<Guid>(), new HashSet<Guid>());

    public bool Contains(Guid workspaceId) => AdminOf.Contains(workspaceId) || MemberOf.Contains(workspaceId);
}

/// <summary>A person of the division and what they are in its sub-workspace.</summary>
public sealed record InheritedPerson(string UserId, bool IsAdmin);

/// <summary>
/// WO-2026-16 SW-2 — the one place that knows how access comes down from a division workspace to its
/// sub-workspaces: an admin of the parent is an admin of the sub-workspace, a member of the parent reads it.
/// Downward only, one level (the hierarchy has two), and never where either side is private — a link SW-1
/// refuses, so a row changed by hand gives nothing.
/// <para>Request code reads it through <see cref="IAppDbContext.InheritedWorkspacesOf"/> (one query per request).
/// It gives <b>rights, not a place on a list</b>: assignee pools, people pickers, office creators and notification
/// recipients read the direct rows. Which is which: BACKEND_OVERVIEW.md → "Who counts as admin or member of a workspace".</para>
/// </summary>
public static class InheritedWorkspaceAccess
{
    /// <summary>Links that give access: sub-workspace → its division, past the query filters (they are about private workspaces only).</summary>
    private static IQueryable<Link> Links(IQueryable<Workspace> workspaces)
    {
        var all = workspaces.IgnoreQueryFilters().AsNoTracking().Where(w => !w.IsPrivate);
        return all.Join(all, sub => sub.ParentWorkspaceId, parent => (Guid?)parent.Id, (sub, parent) => new Link { SubId = sub.Id, Parent = parent });
    }

    private sealed class Link
    {
        public Guid SubId { get; init; }
        public Workspace Parent { get; init; } = null!;
    }

    /// <summary>What <paramref name="userId"/> inherits. One query.</summary>
    public static InheritedWorkspaces Load(IQueryable<Workspace> workspaces, string userId)
    {
        var rows = Links(workspaces)
            .Select(l => new
            {
                l.SubId,
                IsAdmin  = l.Parent.Admins.Any(a => a.AdminUserId == userId),
                IsMember = l.Parent.Members.Any(m => m.UserId == userId),
            })
            .Where(r => r.IsAdmin || r.IsMember)
            .ToList();
        return rows.Count == 0
            ? InheritedWorkspaces.None
            : new InheritedWorkspaces(
                rows.Where(r => r.IsAdmin).Select(r => r.SubId).ToHashSet(),
                rows.Where(r => !r.IsAdmin).Select(r => r.SubId).ToHashSet());
    }

    /// <summary>The same rule from the other side: the people <paramref name="workspaceId"/> gets from its division, each once.</summary>
    public static async Task<List<InheritedPerson>> PeopleAsync(IAppDbContext db, Guid workspaceId, CancellationToken ct = default)
    {
        var links = Links(db.Workspaces).Where(l => l.SubId == workspaceId);
        var admins = await links.SelectMany(l => l.Parent.Admins).Select(a => a.AdminUserId).ToListAsync(ct);
        var members = await links.SelectMany(l => l.Parent.Members).Select(m => m.UserId).ToListAsync(ct);
        return admins.Select(id => new InheritedPerson(id, true))
            .Concat(members.Select(id => new InheritedPerson(id, false)))
            .DistinctBy(p => p.UserId, StringComparer.OrdinalIgnoreCase)   // admins first: they win
            .ToList();
    }
}
