using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Helpers;
using ActionTracker.Application.Permissions.Services;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboards.Services;

/// <summary>
/// The builder's preview (WO-2026-11 D-4). A draft — saved or not — drawn with the <b>caller's own</b> figures:
/// the scope is the caller's access narrowed by the draft's links (plus the stored links the caller cannot see,
/// which still narrow), exactly as <c>/api/dashboards/{id}/data</c> would compute it for them. With a role or a
/// user ("preview as") only the <b>layout</b> becomes theirs — which tabs they would get and which widgets, and why
/// not — and nothing is computed for them: no figure, no workspace list, no drill-down.
/// <para>
/// Decision 3 (b): previewing as a role needs <c>Roles.View</c>, as a user <c>UserManagement.View</c> (the
/// permissions their pickers need); that a user lacks a widget's permission is said only to a holder of
/// <c>PermissionsManagement.View</c> — anyone else reads "not shown to them".
/// </para>
/// </summary>
public sealed class DashboardPreviewService : IDashboardPreviewService
{
    /// <summary>The user id of a role preview: a person who holds only that role. Matches no user assignment.</summary>
    private const string RoleViewerId = "\u0001preview-role";

    private readonly IAppDbContext _db;
    private readonly IDashboardViewerService _viewer;
    private readonly IWidgetDataService _data;
    private readonly IEffectivePermissionService _permissions;
    private readonly IWorkspaceAccessResolver _access;

    public DashboardPreviewService(
        IAppDbContext db, IDashboardViewerService viewer, IWidgetDataService data,
        IEffectivePermissionService permissions, IWorkspaceAccessResolver access)
    {
        _db          = db;
        _viewer      = viewer;
        _data        = data;
        _permissions = permissions;
        _access      = access;
    }

    /// <summary>One widget of the draft after the checks.</summary>
    private sealed record DraftWidget(
        int Index, Guid? StoredId, string Key, WidgetDefinition? Definition, string? Title, int ColSpan, string ConfigJson,
        bool IsVisible, List<Guid> Links, List<(DashboardTargetType Type, string TargetId)> Audience);

    private sealed record Subject(
        DashboardTargetViewDto View, DashboardViewer? Viewer, IReadOnlySet<string> Granted, bool RevealPermission);

    public async Task<DashboardPreviewDto> PreviewAsync(
        DashboardPreviewRequestDto request, int? year, Guid? workspaceId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var callerId = _db.CurrentUserId;
        if (string.IsNullOrEmpty(callerId)) throw new KeyNotFoundException("Dashboard not found.");

        // ── The stored dashboard the draft replaces ───────────────────────────────
        Guid? storedId = null;
        var storedWidgetIds = new HashSet<Guid>();
        if (request.DashboardId is { } dashboardId)
        {
            if (!await _db.Dashboards.AsNoTracking().AnyAsync(d => d.Id == dashboardId, ct))   // query filter: not deleted
                throw new KeyNotFoundException("Dashboard not found.");
            storedId = dashboardId;
            storedWidgetIds = (await _db.DashboardWidgets.AsNoTracking()
                .Where(w => w.DashboardId == dashboardId).Select(w => w.Id).ToListAsync(ct)).ToHashSet();
        }

        var draft = CheckWidgets(request.Widgets, storedWidgetIds);

        // ── Who the layout is for ─────────────────────────────────────────────────
        var subject = request.As is null ? null : await SubjectAsync(callerId, request.As, ct);

        // ── Each widget: shown or not, and why ────────────────────────────────────
        var result = new DashboardPreviewDto { Year = year ?? DateTime.UtcNow.Year, As = subject?.View };
        foreach (var w in draft)
        {
            var reason = HiddenReason(w, subject);
            result.Widgets.Add(new DashboardPreviewWidgetDto
            {
                Index = w.Index, WidgetId = w.StoredId, WidgetKey = w.Key, Category = w.Definition?.Category,
                Title = w.Title ?? w.Definition?.Title ?? w.Key, CustomTitle = w.Title,
                TakesYear = w.Definition?.TakesYear ?? false, WorkspaceFilter = w.Definition?.WorkspaceFilter, ColSpan = w.ColSpan,
                Settings = WidgetSettings.ToElement(w.ConfigJson),
                Shown = reason is null, HiddenReason = reason,
                RequiredPermission = reason == DashboardPreviewHiddenReason.Permission ? w.Definition!.RequiredPermission : null,
            });
        }

        // ── "Preview as": their tabs, with this draft in place of the stored dashboard ──
        if (subject is not null)
        {
            var shownCount = result.Widgets.Count(x => x.Shown);
            var via = subject.Viewer is null ? null : BestRank(request.Assignments, subject.Viewer);
            result.GetsThisDashboard = subject.Viewer is not null && request.IsActive && via is not null && shownCount > 0;
            result.NotShownReason =
                subject.Viewer is null ? "This user is inactive: they see no dashboard."
                : !request.IsActive ? "This dashboard is switched off: it is shown to nobody."
                : via is null ? "This dashboard is not assigned to them."
                : shownCount == 0 ? "Nothing on this dashboard is for them, so they get no tab for it."
                : null;

            if (subject.Viewer is not null)
            {
                var tabs = (await _viewer.GetDashboardsForAsync(subject.Viewer, subject.Granted, ct))
                    .Where(d => d.Id != storedId && d.Widgets.Count > 0)
                    .Select(d => new DashboardPreviewTabDto
                    {
                        DashboardId = d.Id, Name = d.Name, IsSystem = d.IsSystem, SystemKey = d.SystemKey,
                        AssignedVia = d.AssignedVia, WidgetCount = d.Widgets.Count, IsThis = false,
                    })
                    .Select(t => (Tab: t, Sort: 0, Id: t.DashboardId!.Value))
                    .ToList();
                // The stored dashboards' sort orders, for the order of the tabs.
                var sortOrders = await _db.Dashboards.AsNoTracking()
                    .Where(d => tabs.Select(t => t.Id).Contains(d.Id))
                    .Select(d => new { d.Id, d.SortOrder }).ToDictionaryAsync(d => d.Id, d => d.SortOrder, ct);
                tabs = tabs.Select(t => (t.Tab, sortOrders.GetValueOrDefault(t.Id), t.Id)).ToList();

                if (result.GetsThisDashboard == true)
                {
                    var stored = storedId is { } sid
                        ? await _db.Dashboards.AsNoTracking().Where(d => d.Id == sid).Select(d => new { d.IsSystem, d.SystemKey }).FirstAsync(ct)
                        : null;
                    tabs.Add((new DashboardPreviewTabDto
                    {
                        DashboardId = storedId, Name = DashboardNameRules.Clean(request.Name), IsSystem = stored?.IsSystem ?? false,
                        SystemKey = stored?.SystemKey, AssignedVia = via!.Value, WidgetCount = shownCount, IsThis = true,
                    }, request.SortOrder, storedId ?? Guid.Empty));
                }

                result.Tabs = tabs
                    .OrderBy(t => DashboardAudience.Rank(t.Tab.AssignedVia))
                    .ThenBy(t => t.Sort)
                    .ThenBy(t => t.Tab.Name, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(t => t.Id)
                    .Select(t => t.Tab)
                    .ToList();
            }
        }

        // ── The caller's own figures, for the widgets drawn ───────────────────────
        var callerGranted = await GrantedAsync(callerId);
        var toLoad = draft
            .Where(w => result.Widgets[w.Index].Shown)
            .ToList();
        foreach (var w in toLoad.Where(w => !callerGranted.Contains(w.Definition!.RequiredPermission)))
            result.Widgets[w.Index].Note =
                $"You don't hold the {w.Definition!.RequiredPermission} permission, so this preview cannot show its figures.";
        toLoad = toLoad.Where(w => callerGranted.Contains(w.Definition!.RequiredPermission)).ToList();

        if (toLoad.Count > 0)
        {
            var (dashboardLinks, widgetLinks) = await LinksAsync(callerId, storedId, request.WorkspaceIds, toLoad, ct);
            var scopes = await _viewer.GetCallerScopesAsync(dashboardLinks, widgetLinks, workspaceId, ct);
            var shown = toLoad.Select((w, i) => new ShownWidget
            {
                Id = Guid.NewGuid(),   // a request-only id: only maps the data back to the draft widget
                WidgetKey = w.Key, ConfigJson = w.ConfigJson, Scope = scopes[i].Scope, Covered = scopes[i].Covered,
            }).ToList();

            // WO-2026-12 F-6: the portfolio widgets' office — the draft's pin (or the stored one it keeps), else the chosen
            // workspace, else the only one offered. Read only when a portfolio widget asks.
            var office = new PortfolioOfficeChoice(
                async c => request.ClearOfficeWorkspace ? null
                    : request.OfficeWorkspaceId ?? (storedId is { } sid
                        ? await _db.Dashboards.AsNoTracking().Where(d => d.Id == sid).Select(d => d.OfficeWorkspaceId).FirstOrDefaultAsync(c)
                        : null),
                workspaceId,
                async c => (await _viewer.GetWorkspaceOptionsAsync(shown, c)).Select(o => o.Id).ToList());
            var data = await _data.GetDataAsync(shown, year, office, ct);
            for (var i = 0; i < toLoad.Count; i++)
            {
                var target = result.Widgets[toLoad[i].Index];
                var loaded = data[i];
                target.DataShown = true;
                target.Data = loaded.Data;
                target.Note = loaded.Note;
                target.Failed = loaded.Failed;
            }
            result.Workspaces = await _viewer.GetWorkspaceOptionsAsync(shown, ct);
        }
        return result;
    }

    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>The draft's widgets, checked with the rules of a save (400 naming the widget otherwise).</summary>
    private static List<DraftWidget> CheckWidgets(List<DashboardDefinitionWidgetDto>? widgets, HashSet<Guid> storedWidgetIds)
    {
        var list = widgets ?? new List<DashboardDefinitionWidgetDto>();
        if (list.Count > DashboardAdminService.MaxWidgets)
            throw new ArgumentException($"A dashboard can hold at most {DashboardAdminService.MaxWidgets} widgets.");

        var result = new List<DraftWidget>();
        for (var i = 0; i < list.Count; i++)
        {
            var w = list[i] ?? throw new ArgumentException($"Widget {i + 1} is empty.");
            var key = w.WidgetKey?.Trim() ?? string.Empty;
            var definition = WidgetCatalog.Find(key);
            try
            {
                if (w.ColSpan < WidgetCatalog.MinColSpan || w.ColSpan > WidgetCatalog.MaxColSpan)
                    throw new ArgumentException($"A widget spans {WidgetCatalog.MinColSpan} to {WidgetCatalog.MaxColSpan} columns.");
                var title = DashboardNameRules.CleanTitleOrThrow(w.Title);
                var config = definition is null ? WidgetSettings.Empty : WidgetSettings.Normalize(definition, w.Settings);
                if (w.Audience?.Any(t => t.TargetType == DashboardTargetType.Everyone) == true)
                    throw new ArgumentException("leave the audience empty to show a widget to everyone who sees the dashboard.");
                var audience = (w.Audience ?? new List<DashboardTargetInputDto>())
                    .Select(t => (Type: t.TargetType, Id: DashboardAudience.NormalizeTargetId(t.TargetType, t.TargetId)))
                    .Where(t => t.Id is not null)
                    .Select(t => (t.Type, t.Id!))
                    .Distinct()
                    .ToList();
                result.Add(new DraftWidget(
                    i, w.Id is { } id && storedWidgetIds.Contains(id) ? id : null, key, definition, title, w.ColSpan, config,
                    w.IsVisible, (w.WorkspaceIds ?? new List<Guid>()).Distinct().ToList(), audience));
            }
            catch (ArgumentException ex)
            {
                throw new ArgumentException($"Widget {i + 1} (\"{definition?.Title ?? key}\"): {ex.Message}");
            }
        }
        return result;
    }

    /// <summary>Why a widget is not drawn for the subject (null = drawn). Without a subject: switched off or out of the catalogue.</summary>
    private static DashboardPreviewHiddenReason? HiddenReason(DraftWidget w, Subject? subject)
    {
        if (!w.IsVisible) return DashboardPreviewHiddenReason.SwitchedOff;
        if (w.Definition is null) return DashboardPreviewHiddenReason.NotInCatalog;
        if (subject is null) return null;
        if (subject.Viewer is null) return DashboardPreviewHiddenReason.NotShown;   // an inactive user sees nothing
        if (!DashboardAudience.WidgetShownTo(w.Audience, subject.Viewer)) return DashboardPreviewHiddenReason.Audience;
        if (!subject.Granted.Contains(w.Definition.RequiredPermission))
            return subject.RevealPermission ? DashboardPreviewHiddenReason.Permission : DashboardPreviewHiddenReason.NotShown;
        return null;
    }

    /// <summary>The best-ranked draft assignment that names the viewer (User, Group, Role / Everyone); null = none.</summary>
    private static DashboardTargetType? BestRank(List<DashboardTargetInputDto>? assignments, DashboardViewer viewer) =>
        (assignments ?? new List<DashboardTargetInputDto>())
            .Select(a => (a.TargetType, Id: DashboardAudience.NormalizeTargetId(a.TargetType, a.TargetId)))
            .Where(a => a.Id is not null && DashboardAudience.Matches(a.TargetType, a.Id, viewer))
            .Select(a => (DashboardTargetType?)a.TargetType)
            .OrderBy(t => DashboardAudience.Rank(t!.Value)).ThenBy(t => (int)t!.Value)
            .FirstOrDefault();

    private async Task<Subject> SubjectAsync(string callerId, DashboardTargetInputDto who, CancellationToken ct)
    {
        switch (who.TargetType)
        {
            case DashboardTargetType.Role:
            {
                if (!await _permissions.HasPermissionAsync(callerId, "Roles", "View"))
                    throw new DashboardManagementForbiddenException("Previewing a dashboard as a role needs the Roles.View permission.");
                var roleId = who.TargetId?.Trim() ?? string.Empty;
                var role = await _db.Roles.AsNoTracking().Where(r => r.Id == roleId).Select(r => new { r.Id, r.Name }).FirstOrDefaultAsync(ct)
                           ?? throw new KeyNotFoundException("Role not found.");
                var roleName = role.Name ?? role.Id;
                var granted = (await _db.RolePermissions.AsNoTracking()
                        .Where(p => p.RoleName == roleName && p.IsActive && !p.IsDeleted)
                        .Select(p => p.AreaName + "." + p.ActionName)
                        .ToListAsync(ct))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                return new Subject(
                    new DashboardTargetViewDto { TargetType = DashboardTargetType.Role, TargetId = role.Id, Name = roleName, IsAvailable = true },
                    new DashboardViewer(RoleViewerId, new HashSet<string>(StringComparer.Ordinal) { role.Id }, new HashSet<Guid>()),
                    granted, RevealPermission: true);
            }
            case DashboardTargetType.User:
            {
                if (!await _permissions.HasPermissionAsync(callerId, "UserManagement", "View"))
                    throw new DashboardManagementForbiddenException("Previewing a dashboard as a user needs the UserManagement.View permission.");
                var userId = who.TargetId?.Trim() ?? string.Empty;
                var user = await _db.Users.AsNoTracking().Where(u => u.Id == userId)
                               .Select(u => new { u.Id, u.FirstName, u.LastName, u.Email, u.IsActive }).FirstOrDefaultAsync(ct)
                           ?? throw new KeyNotFoundException("User not found.");
                var viewer = await _viewer.LoadViewerAsync(user.Id, ct);   // null when inactive
                var granted = viewer is null ? new HashSet<string>() : await GrantedAsync(user.Id);
                return new Subject(
                    new DashboardTargetViewDto
                    {
                        TargetType = DashboardTargetType.User, TargetId = user.Id, Name = $"{user.FirstName} {user.LastName}".Trim(),
                        Email = user.Email, IsAvailable = user.IsActive, Note = user.IsActive ? null : "This user is inactive.",
                    },
                    viewer, granted,
                    RevealPermission: await _permissions.HasPermissionAsync(callerId, "PermissionsManagement", "View"));
            }
            default:
                throw new ArgumentException("A dashboard can be previewed as a role or as a user.");
        }
    }

    /// <summary>
    /// The links that narrow the caller's figures: the draft's own (what the caller can see and chose) plus the
    /// stored links the caller cannot see — those still narrow the dashboard and its widgets, as a save keeps them.
    /// </summary>
    private async Task<(List<Guid> Dashboard, List<IReadOnlyCollection<Guid>> Widgets)> LinksAsync(
        string callerId, Guid? storedId, List<Guid>? draftLinks, List<DraftWidget> widgets, CancellationToken ct)
    {
        var storedLinks = storedId is { } id
            ? await _db.DashboardWorkspaces.AsNoTracking().Where(x => x.DashboardId == id).Select(x => x.WorkspaceId).ToListAsync(ct)
            : new List<Guid>();
        var widgetIds = widgets.Where(w => w.StoredId.HasValue).Select(w => w.StoredId!.Value).ToList();
        var storedWidgetLinks = widgetIds.Count == 0
            ? new List<(Guid WidgetId, Guid WorkspaceId)>()
            : (await _db.DashboardWidgetWorkspaces.AsNoTracking()
                    .Where(x => widgetIds.Contains(x.DashboardWidgetId))
                    .Select(x => new { x.DashboardWidgetId, x.WorkspaceId }).ToListAsync(ct))
                .Select(x => (WidgetId: x.DashboardWidgetId, WorkspaceId: x.WorkspaceId)).ToList();

        var own = await _access.GetVisibleWorkspaceIdsAsync(callerId);
        var visible = await DashboardWorkspaceAccess.VisibleAsync(
            _db, own, callerId, storedLinks.Concat(storedWidgetLinks.Select(l => l.WorkspaceId)), ct);

        var dashboard = (draftLinks ?? new List<Guid>()).Concat(storedLinks.Where(l => !visible.Contains(l))).Distinct().ToList();
        var perWidget = widgets.Select(w => (IReadOnlyCollection<Guid>)w.Links
            .Concat(storedWidgetLinks.Where(l => l.WidgetId == w.StoredId && !visible.Contains(l.WorkspaceId)).Select(l => l.WorkspaceId))
            .Distinct().ToList()).ToList();
        return (dashboard, perWidget);
    }

    private async Task<IReadOnlySet<string>> GrantedAsync(string userId) =>
        (await _permissions.GetEffectivePermissionsAsync(userId))
            .Where(p => p.IsAllowed)
            .Select(p => $"{p.AreaName}.{p.ActionName}")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
}
