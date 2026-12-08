using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.Dashboards.Services;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Constants;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboard.Services;

/// <summary>
/// WO-2026-12 F-5: the sets <see cref="OfficeActionRules"/> tests against, read in a few queries.
/// <list type="bullet">
/// <item>The office workspace must be one the caller sees as a workspace
/// (<see cref="DashboardWorkspaceAccess"/>: the resolver's workspaces and the private-workspace rule;
/// a project role never counts) — otherwise null, exactly as for an id that does not exist, so the
/// filter can never be used to learn about a workspace the caller cannot open.</item>
/// <item>Root = the workspace's org unit when it is live; the subtree = the root and its live
/// descendants (<see cref="IOrgUnitScopeResolver.GetDescendantOrgUnitIdsAsync"/>).</item>
/// <item>Sub-workspaces are derived (AM-1, no parent link): every workspace whose org unit lies in the
/// subtree — read past the query filters, because the scope is structural; the list's own
/// visibility rules decide what the caller sees of them.</item>
/// <item>Office creators: holders of the VP role now (AspNetUserRoles, by normalized role name) and the
/// workspace's listed office staff (<c>WorkspaceOfficeStaff</c>, F-6 — owner decision of 2026-12-08,
/// replacing AM-6's "items created by office staff do not count"), each only while they are an admin or
/// member of the office workspace.</item>
/// </list>
/// </summary>
public sealed class OfficeScopeService : IOfficeScopeService
{
    private static readonly string VpNormalized = AppRoles.VP.ToUpperInvariant();

    private readonly IAppDbContext _db;
    private readonly IWorkspaceAccessResolver _access;
    private readonly IOrgUnitScopeResolver _orgUnits;

    public OfficeScopeService(IAppDbContext db, IWorkspaceAccessResolver access, IOrgUnitScopeResolver orgUnits)
    {
        _db = db;
        _access = access;
        _orgUnits = orgUnits;
    }

    public async Task<OfficeScope?> ResolveAsync(Guid officeWorkspaceId, CancellationToken ct = default)
    {
        var userId = _db.CurrentUserId;
        if (userId is not null)
        {
            var own = await _access.GetVisibleWorkspaceIdsAsync(userId);
            var seen = await DashboardWorkspaceAccess.VisibleAsync(_db, own, userId, new[] { officeWorkspaceId }, ct);
            if (!seen.Contains(officeWorkspaceId)) return null;
        }

        var office = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.Id == officeWorkspaceId)
            .Select(w => new { w.Id, w.OrgUnitId })
            .FirstOrDefaultAsync(ct);
        if (office is null) return null;

        Guid? root = office.OrgUnitId is { } orgUnitId
                     && await _db.OrgUnits.AsNoTracking().AnyAsync(o => o.Id == orgUnitId && !o.IsDeleted, ct)
            ? orgUnitId
            : null;

        var orgUnitIds = new HashSet<Guid>();
        var workspaceIds = new HashSet<Guid> { office.Id };
        if (root is { } rootId)
        {
            orgUnitIds.Add(rootId);
            orgUnitIds.UnionWith(await _orgUnits.GetDescendantOrgUnitIdsAsync(rootId));
            var subtree = orgUnitIds.ToList();
            workspaceIds.UnionWith(await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
                .Where(w => w.OrgUnitId != null && subtree.Contains(w.OrgUnitId.Value))
                .Select(w => w.Id)
                .ToListAsync(ct));
        }

        var people = await _db.WorkspaceAdmins.AsNoTracking()
            .Where(a => a.WorkspaceId == office.Id).Select(a => a.AdminUserId)
            .ToListAsync(ct);
        people.AddRange(await _db.WorkspaceMembers.AsNoTracking()
            .Where(m => m.WorkspaceId == office.Id).Select(m => m.UserId)
            .ToListAsync(ct));
        var vpHolders = await _db.UserRoles.AsNoTracking()
            .Join(_db.Roles.AsNoTracking(), ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, r.NormalizedName })
            .Where(x => x.NormalizedName == VpNormalized)
            .Select(x => x.UserId)
            .ToListAsync(ct);
        var officeStaff = await _db.WorkspaceOfficeStaff.AsNoTracking()
            .Where(s => s.WorkspaceId == office.Id).Select(s => s.UserId)
            .ToListAsync(ct);
        var creators = vpHolders.Concat(officeStaff)
            .Intersect(people, StringComparer.OrdinalIgnoreCase)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        return new OfficeScope(office.Id, root, orgUnitIds, workspaceIds, creators);
    }
}
