using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Application.Helpers;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>
/// Widget data for dashboards defined in D-1 (WO-2026-11 D-2). The dashboard, the widget and
/// its scope are resolved by <see cref="IDashboardViewerService"/> for the request user — 404
/// for what is not shown to them, 403 when the audience matches but the widget's permission is
/// missing — and nothing the client sends reaches the scope.
/// </summary>
public interface IWidgetDataService
{
    /// <summary>One widget's data, narrowed to <paramref name="workspaceId"/> when given (it can only narrow).</summary>
    Task<WidgetDataDto> GetWidgetDataAsync(
        Guid dashboardId, Guid widgetId, int? year, Guid? workspaceId = null, CancellationToken ct = default);

    /// <summary>
    /// Every widget shown to the caller in one response; each source is computed once per scope.
    /// <paramref name="workspaceId"/> (WO-2026-11 D-3) narrows the figures to one workspace — it can
    /// only narrow. A widget whose data cannot be loaded is marked
    /// <see cref="WidgetDataDto.Failed"/> and does not take the others down.
    /// </summary>
    Task<DashboardDataDto> GetDashboardDataAsync(
        Guid dashboardId, int? year, Guid? workspaceId = null, CancellationToken ct = default);

    /// <summary>
    /// The action items behind a widget's figure: the list query of <c>GET /api/action-items</c>
    /// (<paramref name="mine"/> = <c>/my-actions</c>) with the client's filters, under the
    /// widget's server-side scope. A client filter (workspace, tags …) can only narrow; the
    /// filter's workspace narrows the scope itself, as it does the figures (WO-2026-11 D-3), so a
    /// list still equals the figure it was opened from.
    /// </summary>
    Task<PagedResult<ActionItemResponseDto>> GetDrilldownItemsAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, CancellationToken ct = default);

    /// <summary>
    /// WO-2026-11 D-4 (the builder's preview): the data of widgets whose scope the server already worked out for
    /// the <b>request user</b> (<see cref="IDashboardViewerService.GetCallerScopesAsync"/>) — in their order, each
    /// source computed once per scope, a widget that fails marked <see cref="WidgetDataDto.Failed"/>. Never pass a
    /// scope built for anyone else or taken from a client.
    /// </summary>
    Task<List<WidgetDataDto>> GetDataAsync(IReadOnlyList<ShownWidget> widgets, int? year, CancellationToken ct = default);
}

public sealed class WidgetDataService : IWidgetDataService
{
    /// <summary>Shown for a widget without a data provider (the three WO-2026-11 D-5 staff widgets).</summary>
    public const string NoDataYet = "This widget has no data yet.";

    private readonly IDashboardViewerService _viewer;
    private readonly IReadOnlyDictionary<string, IWidgetDataProvider> _providers;
    private readonly IWidgetSourceFactory _sources;
    private readonly IActionItemService _actions;
    private readonly IWorkspaceAccessResolver _access;
    private readonly IAppDbContext _db;
    private readonly ILogger<WidgetDataService> _logger;

    public WidgetDataService(
        IDashboardViewerService viewer, IEnumerable<IWidgetDataProvider> providers, IWidgetSourceFactory sources,
        IActionItemService actions, IWorkspaceAccessResolver access, IAppDbContext db, ILogger<WidgetDataService> logger)
    {
        _viewer    = viewer;
        _providers = providers.ToDictionary(p => p.Key, StringComparer.Ordinal);
        _sources   = sources;
        _actions   = actions;
        _access    = access;
        _db        = db;
        _logger    = logger;
    }

    /// <summary>The narrowing of a scope: null without a workspace link (today's figures exactly).</summary>
    public static DashboardNarrowing? NarrowingOf(DashboardDataScope scope) =>
        scope.IsLinked ? new DashboardNarrowing(scope.WorkspaceIds ?? Array.Empty<Guid>(), scope.ProjectIds) : null;

    public async Task<WidgetDataDto> GetWidgetDataAsync(
        Guid dashboardId, Guid widgetId, int? year, Guid? workspaceId = null, CancellationToken ct = default)
    {
        var widget = (await _viewer.GetShownWidgetsAsync(dashboardId, widgetId, workspaceId, ct)).Single();
        return await DataOfAsync(widget, year, new Dictionary<string, IWidgetSources>(), ct);
    }

    public async Task<DashboardDataDto> GetDashboardDataAsync(
        Guid dashboardId, int? year, Guid? workspaceId = null, CancellationToken ct = default)
    {
        var widgets = await _viewer.GetShownWidgetsAsync(dashboardId, null, workspaceId, ct);
        var pool = new Dictionary<string, IWidgetSources>();   // one set of sources per distinct scope
        var result = new DashboardDataDto
        {
            DashboardId = dashboardId, Year = year ?? DateTime.UtcNow.Year,
            Workspaces = await _viewer.GetWorkspaceOptionsAsync(widgets, ct),
        };
        result.Widgets = await DataOfAllAsync(widgets, year, pool, dashboardId, ct);
        return result;
    }

    public Task<List<WidgetDataDto>> GetDataAsync(IReadOnlyList<ShownWidget> widgets, int? year, CancellationToken ct = default) =>
        DataOfAllAsync(widgets, year, new Dictionary<string, IWidgetSources>(), null, ct);

    /// <summary>Every widget's data in order; one that fails is marked and logged, the others are unaffected.</summary>
    private async Task<List<WidgetDataDto>> DataOfAllAsync(
        IReadOnlyCollection<ShownWidget> widgets, int? year, Dictionary<string, IWidgetSources> pool, Guid? dashboardId, CancellationToken ct)
    {
        var result = new List<WidgetDataDto>();
        foreach (var widget in widgets)
        {
            try
            {
                result.Add(await DataOfAsync(widget, year, pool, ct));
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "Dashboard {DashboardId}: the data of widget {WidgetId} ({WidgetKey}) could not be loaded.",
                    dashboardId?.ToString() ?? "(preview)", widget.Id, widget.WidgetKey);
                result.Add(new WidgetDataDto
                {
                    WidgetId = widget.Id, WidgetKey = widget.WidgetKey,
                    Settings = WidgetSettings.ToElement(widget.ConfigJson), Failed = true,
                });
            }
        }
        return result;
    }

    private async Task<WidgetDataDto> DataOfAsync(
        ShownWidget widget, int? year, Dictionary<string, IWidgetSources> pool, CancellationToken ct)
    {
        var definition = WidgetCatalog.Find(widget.WidgetKey)!;   // shown widgets are always in the catalogue
        var dto = new WidgetDataDto
        {
            WidgetId = widget.Id, WidgetKey = widget.WidgetKey, Settings = WidgetSettings.ToElement(widget.ConfigJson),
        };
        if (!_providers.TryGetValue(widget.WidgetKey, out var provider))
        {
            dto.Note = NoDataYet;
            return dto;
        }

        var narrowing = NarrowingOf(widget.Scope);
        var poolKey = narrowing?.Key ?? string.Empty;
        if (!pool.TryGetValue(poolKey, out var sources))
            pool[poolKey] = sources = _sources.Create(narrowing, year);

        dto.Data = await provider.GetDataAsync(
            new WidgetDataContext { Sources = sources, Settings = new WidgetSettingValues(definition, widget.ConfigJson) }, ct);
        return dto;
    }

    public async Task<PagedResult<ActionItemResponseDto>> GetDrilldownItemsAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, CancellationToken ct = default)
    {
        var widget = (await _viewer.GetShownWidgetsAsync(dashboardId, widgetId, filter.WorkspaceId, ct)).Single();
        await WidgetScopeFilters.ApplyListScopeAsync(filter, _db.CurrentUserId, mine, NarrowingOf(widget.Scope), _access);
        return await _actions.GetAllAsync(filter, ct);
    }
}
