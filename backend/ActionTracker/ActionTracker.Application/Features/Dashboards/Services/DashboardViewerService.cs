using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Helpers;
using ActionTracker.Application.Permissions.Services;
using ActionTracker.Domain.Entities;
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
    private Task<DashboardViewer?> LoadRequestViewerAsync(CancellationToken ct) =>
        string.IsNullOrEmpty(_db.CurrentUserId) ? Task.FromResult<DashboardViewer?>(null) : LoadViewerAsync(_db.CurrentUserId, ct);

    /// <inheritdoc />
    public async Task<DashboardViewer?> LoadViewerAsync(string userId, CancellationToken ct = default)
    {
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
    private Task<List<(Guid DashboardId, DashboardTargetType Via)>> MatchingAssignmentsAsync(
        DashboardViewer viewer, Guid? dashboardId, CancellationToken ct) =>
        MatchingAssignmentsInAsync(viewer, dashboardId is { } id ? new[] { id } : null, ct);

    private async Task<List<(Guid DashboardId, DashboardTargetType Via)>> MatchingAssignmentsInAsync(
        DashboardViewer viewer, IReadOnlyCollection<Guid>? dashboardIds, CancellationToken ct)
    {
        var keys = new List<string> { viewer.UserId, DashboardAudience.EveryoneId };
        keys.AddRange(viewer.RoleIds);
        keys.AddRange(viewer.GroupIds.Select(g => g.ToString()));

        var query = _db.DashboardAssignments.AsNoTracking().Where(a => keys.Contains(a.TargetId));
        if (dashboardIds is { Count: 1 }) { var id = dashboardIds.First(); query = query.Where(a => a.DashboardId == id); }
        else if (dashboardIds is not null) query = query.Where(a => dashboardIds.Contains(a.DashboardId));

        var rows = await query
            .Select(a => new { a.DashboardId, a.TargetType, a.TargetId })
            .ToListAsync(ct);

        return rows
            .Where(r => DashboardAudience.Matches(r.TargetType, r.TargetId, viewer))
            .Select(r => (r.DashboardId, r.TargetType))
            .ToList();
    }

    /// <summary>
    /// One entry per dashboard, with its best-ranked way to the viewer (User, then Group, then Role or
    /// Everyone — a role is named before everyone).
    /// </summary>
    private static Dictionary<Guid, DashboardTargetType> BestRanked(IEnumerable<(Guid DashboardId, DashboardTargetType Via)> matches) =>
        matches.GroupBy(m => m.DashboardId)
            .ToDictionary(g => g.Key, g => g.Select(m => m.Via).OrderBy(DashboardAudience.Rank).ThenBy(v => (int)v).First());

    // ─────────────────────────────────────────────────────────────────────────
    // Mine
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<List<DashboardViewDto>> GetMineAsync(CancellationToken ct = default)
    {
        var viewer = await LoadRequestViewerAsync(ct);
        if (viewer is null) return new List<DashboardViewDto>();
        return await DashboardsForAsync(viewer, await GrantedAsync(viewer.UserId), ownOrder: true, ct);
    }

    /// <inheritdoc />
    /// <remarks>WO-2026-15 DB-3: in the standard order — the builder's preview lays out the draft, not a person's own order.</remarks>
    public Task<List<DashboardViewDto>> GetDashboardsForAsync(
        DashboardViewer viewer, IReadOnlySet<string> granted, CancellationToken ct = default) =>
        DashboardsForAsync(viewer, granted, ownOrder: false, ct);

    private async Task<List<DashboardViewDto>> DashboardsForAsync(
        DashboardViewer viewer, IReadOnlySet<string> granted, bool ownOrder, CancellationToken ct)
    {
        // Each dashboard once, however many assignments reach the viewer.
        var assigned = BestRanked(await MatchingAssignmentsAsync(viewer, null, ct));

        return (await ResolveManyAsync(viewer, assigned, granted, ct, ownOrder: ownOrder))
            .Select(r => r.Dashboard)
            .OrderBy(d => DashboardAudience.Rank(d.AssignedVia))
            .ThenBy(d => d.SortOrder)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(d => d.Id)
            .ToList();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // One dashboard
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>A widget the caller's audience matches (visible, in the catalogue); <see cref="HasPermission"/> = they hold its required permission.</summary>
    private sealed record Candidate(
        Guid Id, string WidgetKey, string? Title, int SortOrder, int ColSpan, string ConfigJson,
        WidgetDefinition Definition, bool HasPermission);

    /// <param name="Candidates">In the order they are drawn: the caller's own when they saved one (WO-2026-15 DB-3), else the standard order.</param>
    /// <param name="StandardShownIds">The ids of the widgets shown to the caller (permission held), in the standard order.</param>
    private sealed record Resolved(
        DashboardViewer Viewer, DashboardViewDto Dashboard, IReadOnlyList<Candidate> Candidates, IReadOnlyList<Guid> StandardShownIds);

    /// <summary>The dashboard and the widgets shown to the caller, in their own order; 404 when it is not one of theirs.</summary>
    private async Task<Resolved> ResolveAsync(Guid dashboardId, CancellationToken ct)
    {
        var viewer = await LoadRequestViewerAsync(ct) ?? throw new KeyNotFoundException(NotFound);

        var assigned = BestRanked(await MatchingAssignmentsAsync(viewer, dashboardId, ct));
        return (await ResolveManyAsync(viewer, assigned, await GrantedAsync(viewer.UserId), ct, ownOrder: true)).SingleOrDefault()
               ?? throw new KeyNotFoundException(NotFound);
    }

    /// <summary>The same effective permissions the policy handler reads (role grants + overrides), as "Area.Action".</summary>
    private async Task<IReadOnlySet<string>> GrantedAsync(string userId) =>
        (await _permissions.GetEffectivePermissionsAsync(userId))
            .Where(p => p.IsAllowed)
            .Select(p => $"{p.AreaName}.{p.ActionName}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The active, live dashboards among <paramref name="assigned"/>, each with the widgets shown to the viewer.</summary>
    /// <param name="withTargets">
    /// WO-2026-12 F-8: also work out each dashboard's context settings, its drill targets limited to the dashboards the
    /// viewer has with at least one widget for them (false only for that inner look-up).
    /// </param>
    /// <param name="ownOrder">
    /// WO-2026-15 DB-3: draw each dashboard's widgets in the order the viewer saved (they must be the request user) —
    /// applied after every visibility rule, so it decides the order only. False = the standard order.
    /// </param>
    private async Task<List<Resolved>> ResolveManyAsync(
        DashboardViewer viewer, IReadOnlyDictionary<Guid, DashboardTargetType> assigned, IReadOnlySet<string> granted, CancellationToken ct,
        bool withTargets = true, bool ownOrder = false)
    {
        var ids = assigned.Keys.ToList();
        var dashboards = ids.Count == 0 ? new() : await _db.Dashboards.AsNoTracking()   // query filter: not deleted
            .Where(d => d.IsActive && ids.Contains(d.Id))
            .Select(d => new
            {
                d.Id, d.Name, d.Description, d.IsSystem, d.SystemKey, d.SortOrder,
                Context = DashboardContextSettingsDto.From(
                    d.FilterDepartments, d.FilterProjectType, d.FilterRag, d.FilterPeriod, d.RequiredParameter, d.PrintPaperSize,
                    d.DepartmentDashboardId, d.ProjectDashboardId, d.TrackerDashboardId, d.RoadmapDashboardId),
            })
            .ToListAsync(ct);
        if (dashboards.Count == 0) return new List<Resolved>();

        ids = dashboards.Select(d => d.Id).ToList();
        var widgets = await _db.DashboardWidgets.AsNoTracking()
            .Where(w => ids.Contains(w.DashboardId))
            .Select(w => new { w.Id, w.DashboardId, w.WidgetKey, w.Title, w.SortOrder, w.ColSpan, w.ConfigJson, w.IsVisible })
            .ToListAsync(ct);
        var widgetIds = widgets.Select(w => w.Id).ToList();
        var audience = (await _db.DashboardWidgetAudiences.AsNoTracking()
                .Where(a => widgetIds.Contains(a.DashboardWidgetId))
                .Select(a => new { a.DashboardWidgetId, a.TargetType, a.TargetId })
                .ToListAsync(ct))
            .ToLookup(a => a.DashboardWidgetId, a => (a.TargetType, a.TargetId));

        var candidates = widgets
            .Where(w => w.IsVisible)
            .Select(w => (Row: w, Definition: WidgetCatalog.Find(w.WidgetKey)))
            .Where(x => x.Definition is not null)
            .Where(x => DashboardAudience.WidgetShownTo(audience[x.Row.Id].ToList(), viewer))
            .OrderBy(x => x.Row.SortOrder).ThenBy(x => x.Row.Id)
            .ToLookup(x => x.Row.DashboardId, x => new Candidate(
                x.Row.Id, x.Row.WidgetKey, x.Row.Title, x.Row.SortOrder, x.Row.ColSpan, x.Row.ConfigJson,
                x.Definition!, granted.Contains(x.Definition!.RequiredPermission)));

        // WO-2026-15 DB-3: the viewer's own orders, read only for the request user (the rows are theirs alone).
        var saved = ownOrder && viewer.UserId == _db.CurrentUserId
            ? (await _db.DashboardUserLayouts.AsNoTracking()
                    .Where(l => l.UserId == viewer.UserId && ids.Contains(l.DashboardId))
                    .Select(l => new { l.DashboardId, l.OrderJson })
                    .ToListAsync(ct))
                .ToDictionary(l => l.DashboardId, l => DashboardUserLayoutRules.Parse(l.OrderJson))
            : new Dictionary<Guid, IReadOnlyList<Guid>>();

        var resolved = dashboards.Select(dashboard =>
        {
            var standard = candidates[dashboard.Id].ToList();
            var hasOwn = saved.TryGetValue(dashboard.Id, out var order);
            var own = hasOwn ? DashboardUserLayoutRules.Order(standard, c => c.Id, order) : standard;
            return new Resolved(viewer, new DashboardViewDto
            {
                Id = dashboard.Id, Name = dashboard.Name, Description = dashboard.Description,
                IsSystem = dashboard.IsSystem, SystemKey = dashboard.SystemKey, SortOrder = dashboard.SortOrder,
                AssignedVia = assigned[dashboard.Id],
                Widgets = own.Where(c => c.HasPermission).Select(View).ToList(),
                Context = dashboard.Context.IsDefault ? null : dashboard.Context,
                OwnOrder = hasOwn ? true : null,
            }, own, standard.Where(c => c.HasPermission).Select(c => c.Id).ToList());
        }).ToList();

        if (withTargets) await LimitDrillTargetsAsync(viewer, granted, resolved, ct);
        return resolved;
    }

    /// <summary>
    /// WO-2026-12 F-8: a drill target stays only when it is one of the viewer's dashboards with at least one widget for
    /// them — any other (not assigned, inactive, deleted, nothing on it for them) is left out, as if none were set, and
    /// the client falls back. Targets outside <paramref name="resolved"/> are resolved in one more look-up.
    /// </summary>
    private async Task LimitDrillTargetsAsync(
        DashboardViewer viewer, IReadOnlySet<string> granted, IReadOnlyList<Resolved> resolved, CancellationToken ct)
    {
        static IEnumerable<Guid?> Targets(DashboardDrillTargetsDto t) => new[] { t.Department, t.Project, t.Tracker, t.Roadmap };

        var withContext = resolved.Where(r => r.Dashboard.Context is not null).ToList();
        if (withContext.Count == 0) return;
        var wanted = withContext.SelectMany(r => Targets(r.Dashboard.Context!.DrillTargets))
            .Where(t => t is not null).Select(t => t!.Value).ToHashSet();
        if (wanted.Count == 0) return;

        var reachable = resolved.Where(r => r.Dashboard.Widgets.Count > 0).Select(r => r.Dashboard.Id).ToHashSet();
        var others = wanted.Where(id => resolved.All(r => r.Dashboard.Id != id)).ToList();
        if (others.Count > 0)
        {
            var assigned = BestRanked(await MatchingAssignmentsInAsync(viewer, others, ct));
            reachable.UnionWith((await ResolveManyAsync(viewer, assigned, granted, ct, withTargets: false))
                .Where(r => r.Dashboard.Widgets.Count > 0)
                .Select(r => r.Dashboard.Id));
        }

        Guid? Keep(Guid? target) => target is { } id && reachable.Contains(id) ? id : null;
        foreach (var r in withContext)
        {
            var targets = r.Dashboard.Context!.DrillTargets;
            r.Dashboard.Context.DrillTargets = new DashboardDrillTargetsDto
            {
                Department = Keep(targets.Department), Project = Keep(targets.Project),
                Tracker = Keep(targets.Tracker), Roadmap = Keep(targets.Roadmap),
            };
        }
    }

    private static DashboardViewWidgetDto View(Candidate c) => new()
    {
        Id          = c.Id,
        WidgetKey   = c.WidgetKey,
        Category    = c.Definition.Category,
        Title       = c.Title ?? c.Definition.Title,
        CustomTitle = c.Title,
        TakesYear   = c.Definition.TakesYear,
        WorkspaceFilter = c.Definition.WorkspaceFilter,
        ColSpan     = c.ColSpan,
        SortOrder   = c.SortOrder,
        Settings    = WidgetSettings.ToElement(c.ConfigJson),
    };

    public async Task<DashboardViewDto> GetAsync(Guid dashboardId, CancellationToken ct = default) =>
        (await ResolveAsync(dashboardId, ct)).Dashboard;

    // ─────────────────────────────────────────────────────────────────────────
    // WO-2026-15 DB-3: the caller's own widget order
    // ─────────────────────────────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<DashboardViewDto> SaveMyLayoutAsync(Guid dashboardId, IReadOnlyList<Guid> widgetIds, CancellationToken ct = default)
    {
        var resolved = await ResolveAsync(dashboardId, ct);   // 404 when it is not one of theirs
        // Only the widgets shown to them on this dashboard: any other id — hidden, of another dashboard, made up — is dropped.
        var store = DashboardUserLayoutRules.ToStore(resolved.StandardShownIds, widgetIds);
        await WriteLayoutAsync(dashboardId, resolved.Viewer.UserId, store, ct);
        return (await ResolveAsync(dashboardId, ct)).Dashboard;
    }

    /// <inheritdoc />
    public async Task<DashboardViewDto> ResetMyLayoutAsync(Guid dashboardId, CancellationToken ct = default)
    {
        var resolved = await ResolveAsync(dashboardId, ct);
        if (resolved.Dashboard.OwnOrder is null) return resolved.Dashboard;
        await WriteLayoutAsync(dashboardId, resolved.Viewer.UserId, null, ct);
        return (await ResolveAsync(dashboardId, ct)).Dashboard;
    }

    /// <summary>Stores the order (null = removes it). Two saves of the same user at once: the last one wins.</summary>
    private async Task WriteLayoutAsync(Guid dashboardId, string userId, IReadOnlyList<Guid>? order, CancellationToken ct)
    {
        for (var attempt = 0; ; attempt++)
        {
            var row = await _db.DashboardUserLayouts.FirstOrDefaultAsync(l => l.DashboardId == dashboardId && l.UserId == userId, ct);
            if (order is null)
            {
                if (row is null) return;
                _db.DashboardUserLayouts.Remove(row);
            }
            else
            {
                if (row is null)
                {
                    row = new DashboardUserLayout { DashboardId = dashboardId, UserId = userId };
                    _db.DashboardUserLayouts.Add(row);
                }
                row.OrderJson = DashboardUserLayoutRules.Serialize(order);
                row.UpdatedAt = DateTime.UtcNow;
            }

            try
            {
                await _db.SaveChangesAsync(ct);
                return;
            }
            catch (DbUpdateException) when (attempt == 0)
            {
                // Another request of theirs inserted or removed the row in between: forget this attempt, read it again.
                _db.DashboardUserLayouts.Entry(row).State = EntityState.Detached;
            }
        }
    }

    /// <inheritdoc />
    public async Task<DashboardContextSetup?> GetContextSetupAsync(Guid dashboardId, CancellationToken ct = default)
    {
        var userId = _db.CurrentUserId;
        if (string.IsNullOrEmpty(userId)) throw new KeyNotFoundException(NotFound);

        var settings = await _db.Dashboards.AsNoTracking()   // query filter: not deleted
            .Where(d => d.Id == dashboardId)
            .Select(d => DashboardContextSettingsDto.From(
                d.FilterDepartments, d.FilterProjectType, d.FilterRag, d.FilterPeriod, d.RequiredParameter, d.PrintPaperSize,
                d.DepartmentDashboardId, d.ProjectDashboardId, d.TrackerDashboardId, d.RoadmapDashboardId))
            .FirstOrDefaultAsync(ct);
        if (settings is null || !settings.UsesContext) return null;

        var scopes = await ScopesAsync(userId, dashboardId, new Guid?[] { null }, null, ct);
        return new DashboardContextSetup(settings, scopes[Guid.Empty].Covered);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Data scope (for D-2)
    // ─────────────────────────────────────────────────────────────────────────

    public async Task<DashboardDataScope> GetScopeAsync(Guid dashboardId, Guid? widgetId, CancellationToken ct = default)
    {
        var resolved = await ResolveAsync(dashboardId, ct);
        if (widgetId is { } wid && resolved.Dashboard.Widgets.All(w => w.Id != wid))
            throw new KeyNotFoundException(WidgetNotFound);
        var scopes = await ScopesAsync(resolved.Viewer.UserId, dashboardId, new Guid?[] { widgetId }, null, ct);
        return scopes[widgetId ?? Guid.Empty].Covered;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShownWidget>> GetShownWidgetsAsync(
        Guid dashboardId, Guid? widgetId, Guid? workspaceId = null, CancellationToken ct = default)
    {
        var resolved = await ResolveAsync(dashboardId, ct);

        List<Candidate> chosen;
        if (widgetId is { } wid)
        {
            // Not visible, not in the catalogue or not for this audience: 404. Shown to the
            // caller's audience but they lack its permission: 403 with the reason.
            var candidate = resolved.Candidates.FirstOrDefault(c => c.Id == wid)
                            ?? throw new KeyNotFoundException(WidgetNotFound);
            if (!candidate.HasPermission)
                throw new DashboardWidgetForbiddenException(candidate.Definition.RequiredPermission);
            chosen = new List<Candidate> { candidate };
        }
        else
        {
            chosen = resolved.Candidates.Where(c => c.HasPermission).ToList();
        }

        var scopes = await ScopesAsync(
            resolved.Viewer.UserId, dashboardId, chosen.Select(c => (Guid?)c.Id).ToList(), workspaceId, ct);
        return chosen
            .Select(c => new ShownWidget
            {
                Id = c.Id, WidgetKey = c.WidgetKey, ConfigJson = c.ConfigJson,
                Scope = scopes[c.Id].Scope, Covered = scopes[c.Id].Covered,
            })
            .ToList();
    }

    /// <summary>
    /// The data scope of the dashboard (key <see cref="Guid.Empty"/> for a null widget id) and
    /// of each given widget — as it stands (<c>Covered</c>) and narrowed to the workspace the caller
    /// chose (<c>Scope</c>; the same when none) — with the caller's access and the link rows read once.
    /// </summary>
    private async Task<Dictionary<Guid, (DashboardDataScope Scope, DashboardDataScope Covered)>> ScopesAsync(
        string userId, Guid dashboardId, IReadOnlyCollection<Guid?> widgetIds, Guid? workspaceId, CancellationToken ct)
    {
        // Link rows straight from their tables: no join to Workspace, so a link to a
        // private workspace is never lost (that would read as "no links" = everything).
        var dashboardLinks = await _db.DashboardWorkspaces.AsNoTracking()
            .Where(x => x.DashboardId == dashboardId)
            .Select(x => x.WorkspaceId)
            .ToListAsync(ct);
        var ids = widgetIds.Where(w => w.HasValue).Select(w => w!.Value).Distinct().ToList();
        var widgetLinks = ids.Count == 0
            ? new List<(Guid WidgetId, Guid WorkspaceId)>()
            : (await _db.DashboardWidgetWorkspaces.AsNoTracking()
                    .Where(x => ids.Contains(x.DashboardWidgetId))
                    .Select(x => new { x.DashboardWidgetId, x.WorkspaceId })
                    .ToListAsync(ct))
                .Select(x => (WidgetId: x.DashboardWidgetId, WorkspaceId: x.WorkspaceId))
                .ToList();

        var distinct = widgetIds.Distinct().ToList();
        var scopes = await ScopesForLinksAsync(
            userId, dashboardLinks,
            distinct.Select(w => (IReadOnlyCollection<Guid>)(w is { } id
                ? widgetLinks.Where(l => l.WidgetId == id).Select(l => l.WorkspaceId).ToList()
                : new List<Guid>())).ToList(),
            workspaceId, ct);

        var result = new Dictionary<Guid, (DashboardDataScope, DashboardDataScope)>();
        for (var i = 0; i < distinct.Count; i++) result[distinct[i] ?? Guid.Empty] = scopes[i];
        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<(DashboardDataScope Scope, DashboardDataScope Covered)>> GetCallerScopesAsync(
        IReadOnlyCollection<Guid> dashboardLinks, IReadOnlyList<IReadOnlyCollection<Guid>> widgetLinks, Guid? workspaceId,
        CancellationToken ct = default)
    {
        var userId = _db.CurrentUserId;
        if (string.IsNullOrEmpty(userId)) throw new KeyNotFoundException(NotFound);
        return await ScopesForLinksAsync(userId, dashboardLinks, widgetLinks, workspaceId, ct);
    }

    /// <summary>
    /// The scope of each widget (in order) for <paramref name="userId"/> under the given links — as it stands
    /// (<c>Covered</c>) and narrowed to the chosen workspace (<c>Scope</c>; the same when none) — with the
    /// user's access read once. The one place the scope rule is applied (WO-2026-11 D-1 … D-4).
    /// </summary>
    private async Task<List<(DashboardDataScope Scope, DashboardDataScope Covered)>> ScopesForLinksAsync(
        string userId, IReadOnlyCollection<Guid> dashboardLinks, IReadOnlyList<IReadOnlyCollection<Guid>> widgetLinks,
        Guid? workspaceId, CancellationToken ct)
    {
        // The caller's own access — the existing resolver, nothing new.
        var own = await _access.GetVisibleWorkspaceIdsAsync(userId);
        var roleProjectIds = await _access.GetProjectRoleProjectIdsAsync(userId);
        var roleProjects = roleProjectIds.Count == 0
            ? new List<(Guid Id, Guid WorkspaceId)>()
            : (await _db.Projects.AsNoTracking()   // query filters: live, visible to the caller
                    .Where(p => roleProjectIds.Contains(p.Id))
                    .Select(p => new { p.Id, p.WorkspaceId })
                    .ToListAsync(ct))
                .Select(p => (Id: p.Id, WorkspaceId: p.WorkspaceId))
                .ToList();

        // One computation per distinct set of links (most widgets of a dashboard share theirs).
        var known = new Dictionary<string, DashboardDataScope>();
        async Task<DashboardDataScope> ScopeOfAsync(HashSet<Guid>? linked)
        {
            var key = linked is null ? "all" : string.Join(',', linked.OrderBy(id => id));
            if (known.TryGetValue(key, out var computed)) return computed;

            List<Guid>? workspaceIds = linked is null
                ? own?.Distinct().OrderBy(id => id).ToList()   // not linked: exactly the resolver's answer
                : (await DashboardWorkspaceAccess.VisibleAsync(_db, own, userId, linked, ct)).OrderBy(id => id).ToList();

            // Projects the caller reaches only through a project role, inside the links.
            var projectIds = new List<Guid>();
            if (roleProjects.Count > 0)
            {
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

            return known[key] = new DashboardDataScope
            {
                WorkspaceIds = workspaceIds, ProjectIds = projectIds, IsLinked = linked is not null,
            };
        }

        var result = new List<(DashboardDataScope, DashboardDataScope)>();
        foreach (var ownLinks in widgetLinks)
        {
            var covered = await ScopeOfAsync(DashboardScopeRules.Links(dashboardLinks, ownLinks));
            var scope = workspaceId is null
                ? covered
                : await ScopeOfAsync(DashboardScopeRules.Links(dashboardLinks, ownLinks, workspaceId));
            result.Add((scope, covered));
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<List<DashboardWorkspaceOptionDto>> GetWorkspaceOptionsAsync(
        IReadOnlyCollection<ShownWidget> widgets, CancellationToken ct = default)
    {
        var userId = _db.CurrentUserId;
        // Every shown widget follows a chosen workspace — since WO-2026-15 DB-2 the strategy widgets too (before, they
        // were left out here, so a strategy-only dashboard offered no workspace).
        var scopes = widgets.Select(w => w.Covered).ToList();
        if (scopes.Count == 0 || string.IsNullOrEmpty(userId)) return new List<DashboardWorkspaceOptionDto>();

        // Reached through a project role only: the workspace of each such project (its title is on the project already).
        var projectIds = scopes.SelectMany(s => s.ProjectIds).Distinct().ToList();
        var reached = projectIds.Count == 0
            ? new List<Guid>()
            : await _db.Projects.AsNoTracking().Where(p => projectIds.Contains(p.Id)).Select(p => p.WorkspaceId).Distinct().ToListAsync(ct);

        // IgnoreQueryFilters: the rule is stated here — a workspace seen as a workspace, or one of the reached ones.
        var all = _db.Workspaces.IgnoreQueryFilters().AsNoTracking();
        var seen = all.WhereWorkspaceLevelVisibleTo(userId);
        if (scopes.All(s => s.WorkspaceIds is not null))
        {
            var ids = scopes.SelectMany(s => s.WorkspaceIds!).Distinct().ToList();
            seen = seen.Where(w => ids.Contains(w.Id));
        }

        var options = await seen.Select(w => new DashboardWorkspaceOptionDto { Id = w.Id, Title = w.Title }).ToListAsync(ct);
        if (reached.Count > 0)
            options.AddRange(await all.Where(w => reached.Contains(w.Id))
                .Select(w => new DashboardWorkspaceOptionDto { Id = w.Id, Title = w.Title }).ToListAsync(ct));

        return options.DistinctBy(o => o.Id)
            .OrderBy(o => o.Title, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.Id)
            .ToList();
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
            Settings = w.Settings.Select(WidgetSettingDto.From).ToList(),
        }).ToList();
}
