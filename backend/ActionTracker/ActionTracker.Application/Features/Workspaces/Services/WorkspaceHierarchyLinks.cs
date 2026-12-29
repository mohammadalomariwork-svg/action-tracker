using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.Workspaces.DTOs;
using ActionTracker.Application.Helpers;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Workspaces.Services;

/// <summary>
/// WO-2026-16 SW-1 — reads the parent links (<c>Workspace.ParentWorkspaceId</c>) for the rules
/// (<see cref="WorkspaceHierarchyRules"/>) and the responses. Created from the db context like
/// <c>WorkspaceStrategyLinks</c>.
/// <para>The facts for the rules are read past the query filters: a rule holds whoever asks. What a response
/// shows is limited to the workspaces the caller sees in the workspace list
/// (<see cref="IWorkspaceAccessResolver"/> and the private-workspace rule) — <see cref="SeenAsync"/>.</para>
/// </summary>
public sealed class WorkspaceHierarchyLinks
{
    private readonly IAppDbContext _db;

    public WorkspaceHierarchyLinks(IAppDbContext db) => _db = db;

    /// <summary>The workspaces as the rules need them; an id that does not exist is left out.</summary>
    public async Task<Dictionary<Guid, WorkspaceNode>> NodesAsync(IReadOnlyCollection<Guid> workspaceIds, CancellationToken ct = default)
    {
        var ids = workspaceIds.Distinct().ToList();
        if (ids.Count == 0) return new();
        var rows = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
            .Where(w => ids.Contains(w.Id))
            .Select(w => new { w.Id, w.Title, w.OrgUnitId, w.IsPrivate, w.IsActive, w.ParentWorkspaceId })
            .ToListAsync(ct);
        var children = (await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
                .Where(w => w.ParentWorkspaceId != null && ids.Contains(w.ParentWorkspaceId.Value))
                .Select(w => new { Parent = w.ParentWorkspaceId!.Value, w.IsActive })
                .ToListAsync(ct))
            .ToLookup(c => c.Parent, c => c.IsActive);
        return rows.ToDictionary(w => w.Id, w => new WorkspaceNode(
            w.Id, w.Title, w.OrgUnitId, w.IsPrivate, w.IsActive, w.ParentWorkspaceId,
            children[w.Id].Count(), children[w.Id].Count(active => active)));
    }

    public async Task<WorkspaceNode?> NodeAsync(Guid workspaceId, CancellationToken ct = default) =>
        (await NodesAsync(new[] { workspaceId }, ct)).GetValueOrDefault(workspaceId);

    /// <summary>The org units of a workspace's sub-workspaces, inactive ones included.</summary>
    public Task<List<Guid?>> SubWorkspaceUnitsAsync(Guid workspaceId, CancellationToken ct = default) =>
        _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.ParentWorkspaceId == workspaceId)
            .Select(w => w.OrgUnitId)
            .ToListAsync(ct);

    /// <summary>Every live org unit: id → parent id.</summary>
    public async Task<IReadOnlyDictionary<Guid, Guid?>> LiveUnitsAsync(CancellationToken ct = default) =>
        await _db.OrgUnits.AsNoTracking()
            .Where(o => !o.IsDeleted)
            .Select(o => new { o.Id, o.ParentId })
            .ToDictionaryAsync(o => o.Id, o => o.ParentId, ct);

    /// <summary>
    /// Of <paramref name="workspaceIds"/>, those the caller sees in the workspace list.
    /// <paramref name="visibleIds"/> = <see cref="IWorkspaceAccessResolver.GetVisibleWorkspaceIdsAsync"/> (null = not restricted).
    /// </summary>
    public async Task<HashSet<Guid>> SeenAsync(
        IReadOnlyCollection<Guid> workspaceIds, IReadOnlyCollection<Guid>? visibleIds, CancellationToken ct = default)
    {
        var ids = workspaceIds.Where(id => visibleIds is null || visibleIds.Contains(id)).Distinct().ToList();
        if (ids.Count == 0) return new();
        return (await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
            .Where(w => ids.Contains(w.Id))
            .WhereWorkspaceLevelVisibleTo(_db.CurrentUserId)
            .Select(w => w.Id)
            .ToListAsync(ct)).ToHashSet();
    }

    /// <summary>Fills the parent-link fields and <c>accessVia</c> of workspace responses for the caller.</summary>
    public async Task FillAsync(
        IReadOnlyCollection<IWorkspaceHierarchyFields> responses, IProjectAccessService access,
        IReadOnlyCollection<Guid>? visibleIds, CancellationToken ct = default)
    {
        if (responses.Count == 0) return;
        var ids = responses.Select(r => r.Id).Distinct().ToList();
        var links = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.ParentWorkspaceId != null && (ids.Contains(w.Id) || ids.Contains(w.ParentWorkspaceId.Value)))
            .Select(w => new { w.Id, ParentId = w.ParentWorkspaceId!.Value, w.OrgUnitId, w.IsActive })
            .ToListAsync(ct);
        var rights = await access.GetWorkspaceParentRightsAsync(ids);

        var seen = await SeenAsync(links.SelectMany(l => new[] { l.Id, l.ParentId }).ToList(), visibleIds, ct);
        var parents = await NodesAsync(links.Where(l => ids.Contains(l.Id)).Select(l => l.ParentId).Where(seen.Contains).ToList(), ct);
        var units = parents.Count == 0 ? new Dictionary<Guid, Guid?>() : await LiveUnitsAsync(ct);

        var userId = _db.CurrentUserId;
        var inherited = _db.InheritedWorkspacesOf(userId);
        var direct = userId is null ? new HashSet<Guid>() : (await _db.WorkspaceAdmins.AsNoTracking()
                .Where(a => a.AdminUserId == userId && ids.Contains(a.WorkspaceId)).Select(a => a.WorkspaceId)
                .Union(_db.WorkspaceMembers.AsNoTracking()
                    .Where(m => m.UserId == userId && ids.Contains(m.WorkspaceId)).Select(m => m.WorkspaceId))
                .ToListAsync(ct)).ToHashSet();

        foreach (var r in responses)
        {
            r.AccessVia = direct.Contains(r.Id) ? WorkspaceAccessVia.Direct
                : inherited.Contains(r.Id) ? WorkspaceAccessVia.Parent : null;
            (r.CanAddSubWorkspace, r.CanChangeParent) = rights.TryGetValue(r.Id, out var right)
                ? (right.CanAddSubWorkspace, right.CanChangeParent) : (false, false);
            // Only for who sees the division itself: opened by id by someone else, the count of what they do see under it
            // would tell a department's admin which division theirs belongs to (SW-2).
            r.SubWorkspaceCount = seen.Contains(r.Id) ? links.Count(l => l.ParentId == r.Id && l.IsActive && seen.Contains(l.Id)) : 0;
            if (links.FirstOrDefault(l => l.Id == r.Id) is not { } link || !parents.TryGetValue(link.ParentId, out var parent)) continue;
            r.ParentWorkspaceId = parent.Id;
            r.ParentWorkspaceTitle = parent.Title;
            r.OrgUnitOutsideParent = WorkspaceHierarchyRules.OrgUnitOutsideParent(link.OrgUnitId, parent.OrgUnitId, units);
        }
    }
}
