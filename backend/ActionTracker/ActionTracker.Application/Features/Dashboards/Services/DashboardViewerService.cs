using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Helpers;
using ActionTracker.Application.Permissions.Services;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboards.Services;

/// <inheritdoc />
public sealed class DashboardViewerService : IDashboardViewerService
{
    private const string NotFound       = "Dashboard not found.";
    private const string WidgetNotFound = "Widget not found.";

    private readonly IAppDbContext _db;
    private readonly IWorkspaceAccessResolver _access;
    private readonly IEffectivePermissionService _permissions;

    public DashboardViewerService(IAppDbContext db, IWorkspaceAccessResolver access, IEffectivePermissionService permissions)
    {
        _db          = db;
        _access      = access;
        _permissions = permissions;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Who is asking
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The request user as a viewer; null for no user, an unknown user or an inactive one (they see no dashboard).</summary>
    private async Task<DashboardViewer?> LoadViewerAsync(CancellationToken ct)
    {
        var userId = _db.CurrentUserId;
        if (string.IsNullOrEmpty(userId)) return null;

        var isActive = await _db.Users.AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => (bool?)u.IsActive)
            .FirstOrDefaultAsync(ct);
        if (isActive != true) return null;

        var roleIds = await _db.UserRoles.AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .Select(ur => ur.RoleId)
            .ToListAsync(ct);

        // Live groups only: the UserGroup query filter drops deleted ones.
        var groupIds = await _db.UserGroupMembers.AsNoTracking()
            .Where(m => m.UserId == userId)
            .Join(_db.UserGroups, m => m.UserGroupId, g => g.Id, (m, g) => g.Id)
            .ToListAsync(ct);

        return new DashboardViewer(userId, roleIds.ToHashSet(StringComparer.Ordinal), groupIds.ToHashSet());
    }

    /// <summary>
    /// Every assignment row that names the viewer (a dashboard can appear several times).
    /// The database narrows by id; <see cref="DashboardAudience.Matches"/> decides (type and id).
    /// </summary>
    private async Task<List<(Guid DashboardId, DashboardTargetType Via)>> MatchingAssignmentsAsync(
        DashboardViewer viewer, Guid? dashboardId, CancellationToken ct)
    {
        var keys = new List<string> { viewer.UserId };
        keys.AddRange(viewer.RoleIds);
        keys.AddRange(viewer.GroupIds.Select(g => g.ToString()));

        var query = _db.DashboardAssignments.AsNoTracking().Where(a => keys.Contains(a.TargetId));
        if (dashboardId is { } id) query = query.Where(a => a.DashboardId == id);

        var rows = await query
            .Select(a => new { a.DashboardId, a.TargetType, a.TargetId })
            .ToListAsync(ct);

        return rows
            .Where(r => DashboardAudience.Matches(r.TargetType, r.TargetId, viewer))
            .Select(r => (r.DashboardId, r.TargetType))
            .ToList();
    }

    /// <summary>One entry per dashboard, with its best-ranked way to the viewer (User, then Group, then Role).</summary>
    private static Dictionary<Guid, DashboardTargetType> BestRanked(IEnumerable<(Guid DashboardId, DashboardTargetType Via)> matches) =>
        matches.GroupBy(m => m.DashboardId)
            .ToDictionary(g => g.Key, g => g.Select(m => m.Via).MinBy(DashboardAudience.Rank));

    // ─────────────────────────────────────────────────────────────────────────
    // Mine
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<List<MyDashboardDto>> GetMineAsync(CancellationToken ct = default)
    {
        var viewer = await LoadViewerAsync(ct);
        if (viewer is null) return new List<MyDashboardDto>();

        var matches = await MatchingAssignmentsAsync(viewer, null, ct);
        var best = BestRanked(matches);
        if (best.Count == 0) return new List<MyDashboardDto>();

        var ids = best.Keys.ToList();
        var dashboards = await _db.Dashboards.AsNoTracking()   // query filter: not deleted
            .Where(d => d.IsActive && ids.Contains(d.Id))
            .Select(d => new { d.Id, d.Name, d.Description, d.IsSystem, d.SystemKey, d.SortOrder })
            .ToListAsync(ct);

        // Each dashboard once, however many assignments reach the viewer.
        var listed = dashboards.Select(d => (Dashboard: d, Via: best[d.Id]));

        return listed
            .Select(x => new MyDashboardDto
            {
                Id = x.Dashboard.Id, Name = x.Dashboard.Name, Description = x.Dashboard.Description,
                IsSystem = x.Dashboard.IsSystem, SystemKey = x.Dashboard.SystemKey, SortOrder = x.Dashboard.SortOrder,
                AssignedVia = x.Via,
            })
            .OrderBy(d => DashboardAudience.Rank(d.AssignedVia))
            .ThenBy(d => d.SortOrder)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.Id)
            .ToList();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // One dashboard
    // ─────────────────────────────────────────────────────────────────────────

    private sealed record Resolved(DashboardViewer Viewer, DashboardViewDto Dashboard);

    /// <summary>The dashboard and the widgets shown to the caller; 404 when it is not one of theirs.</summary>
    private async Task<Resolved> ResolveAsync(Guid dashboardId, CancellationToken ct)
    {
        var viewer = await LoadViewerAsync(ct) ?? throw new KeyNotFoundException(NotFound);

        var assigned = BestRanked(await MatchingAssignmentsAsync(viewer, dashboardId, ct));
        if (!assigned.TryGetValue(dashboardId, out var via)) throw new KeyNotFoundException(NotFound);

        var dashboard = await _db.Dashboards.AsNoTracking()   // query filter: not deleted
            .Where(d => d.Id == dashboardId && d.IsActive)
            .Select(d => new { d.Id, d.Name, d.Description, d.IsSystem, d.SystemKey, d.SortOrder })
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException(NotFound);

        var widgets = await _db.DashboardWidgets.AsNoTracking()
            .Where(w => w.DashboardId == dashboardId)
            .Select(w => new { w.Id, w.WidgetKey, w.Title, w.SortOrder, w.ColSpan, w.ConfigJson, w.IsVisible })
            .ToListAsync(ct);
        var widgetIds = widgets.Select(w => w.Id).ToList();
        var audience = (await _db.DashboardWidgetAudiences.AsNoTracking()
                .Where(a => widgetIds.Contains(a.DashboardWidgetId))
                .Select(a => new { a.DashboardWidgetId, a.TargetType, a.TargetId })
                .ToListAsync(ct))
            .ToLookup(a => a.DashboardWidgetId, a => (a.TargetType, a.TargetId));

        // The same effective permissions the policy handler reads (role grants + overrides).
        var granted = (await _permissions.GetEffectivePermissionsAsync(viewer.UserId))
            .Where(p => p.IsAllowed)
            .Select(p => $"{p.AreaName}.{p.ActionName}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var shown = widgets
            .Where(w => w.IsVisible)
            .Select(w => (Row: w, Definition: WidgetCatalog.Find(w.WidgetKey)))
            .Where(x => x.Definition is not null)
            .Where(x => DashboardAudience.WidgetShownTo(audience[x.Row.Id].ToList(), viewer))
            .Where(x => granted.Contains(x.Definition!.RequiredPermission))
            .OrderBy(x => x.Row.SortOrder).ThenBy(x => x.Row.Id)
            .Select(x => new DashboardViewWidgetDto
            {
                Id        = x.Row.Id,
                WidgetKey = x.Row.WidgetKey,
                Category  = x.Definition!.Category,
                Title     = x.Row.Title ?? x.Definition.Title,
                ColSpan   = x.Row.ColSpan,
                SortOrder = x.Row.SortOrder,
                Settings  = WidgetSettings.ToElement(x.Row.ConfigJson),
            })
            .ToList();

        return new Resolved(viewer, new DashboardViewDto
        {
            Id = dashboard.Id, Name = dashboard.Name, Description = dashboard.Description,
            IsSystem = dashboard.IsSystem, SystemKey = dashboard.SystemKey, SortOrder = dashboard.SortOrder,
            AssignedVia = via, Widgets = shown,
        });
    }

    public async Task<DashboardViewDto> GetAsync(Guid dashboardId, CancellationToken ct = default) =>
        (await ResolveAsync(dashboardId, ct)).Dashboard;

    // ─────────────────────────────────────────────────────────────────────────
    // Data scope (for D-2)
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<DashboardDataScope> GetScopeAsync(Guid dashboardId, Guid? widgetId, CancellationToken ct = default)
    {
        var resolved = await ResolveAsync(dashboardId, ct);
        if (widgetId is { } wid && resolved.Dashboard.Widgets.All(w => w.Id != wid))
            throw new KeyNotFoundException(WidgetNotFound);
        var userId = resolved.Viewer.UserId;

        // Link rows straight from their tables: no join to Workspace, so a link to a
        // private workspace is never lost (that would read as "no links" = everything).
        var dashboardLinks = await _db.DashboardWorkspaces.AsNoTracking()
            .Where(x => x.DashboardId == dashboardId)
            .Select(x => x.WorkspaceId)
            .ToListAsync(ct);
        var widgetLinks = widgetId is null
            ? new List<Guid>()
            : await _db.DashboardWidgetWorkspaces.AsNoTracking()
                .Where(x => x.DashboardWidgetId == widgetId)
                .Select(x => x.WorkspaceId)
                .ToListAsync(ct);
        var linked = DashboardScopeRules.Links(dashboardLinks, widgetLinks);

        // The caller's own access — the existing resolver, nothing new.
        var own = await _access.GetVisibleWorkspaceIdsAsync(userId);
        var roleProjectIds = await _access.GetProjectRoleProjectIdsAsync(userId);

        List<Guid>? workspaceIds = linked is null
            ? own?.Distinct().OrderBy(id => id).ToList()   // not linked: exactly the resolver's answer
            : (await DashboardWorkspaceAccess.VisibleAsync(_db, own, userId, linked, ct)).OrderBy(id => id).ToList();

        // Projects the caller reaches only through a project role, inside the links.
        var projectIds = new List<Guid>();
        if (roleProjectIds.Count > 0)
        {
            var roleProjects = await _db.Projects.AsNoTracking()   // query filters: live, visible to the caller
                .Where(p => roleProjectIds.Contains(p.Id))
                .Select(p => new { p.Id, p.WorkspaceId })
                .ToListAsync(ct);

            var covered = workspaceIds is not null
                ? workspaceIds.ToHashSet()
                : await DashboardWorkspaceAccess.VisibleAsync(_db, own, userId, roleProjects.Select(p => p.WorkspaceId), ct);

            projectIds = roleProjects
                .Where(p => !covered.Contains(p.WorkspaceId))
                .Where(p => linked is null || linked.Contains(p.WorkspaceId))
                .Select(p => p.Id)
                .Distinct()
                .OrderBy(id => id)
                .ToList();
        }

        return new DashboardDataScope { WorkspaceIds = workspaceIds, ProjectIds = projectIds };
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Catalogue
    // ─────────────────────────────────────────────────────────────────────────

    public List<WidgetCatalogEntryDto> GetCatalog() =>
        WidgetCatalog.All.Select(w => new WidgetCatalogEntryDto
        {
            Key                = w.Key,
            Category           = w.Category,
            Title              = w.Title,
            Description        = w.Description,
            RequiredPermission = w.RequiredPermission,
            DefaultColSpan     = w.DefaultColSpan,
            Settings = w.Settings.Select(s => new WidgetSettingDto
            {
                Name = s.Name, Label = s.Label, Type = s.Type, Min = s.Min, Max = s.Max, Default = s.Default,
            }).ToList(),
        }).ToList();
}
