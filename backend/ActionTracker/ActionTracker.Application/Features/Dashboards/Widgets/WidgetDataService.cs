using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Application.Common.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Linq.Expressions;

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
    /// <param name="measure">
    /// WO-2026-11 D-5: one of <see cref="StaffPerformanceRules.Measures"/> — the items behind a staff
    /// figure, over the period stored on the widget (never one from the request). Only for a widget with
    /// a period (<c>periodDays</c>); anything else is 400 (<see cref="DashboardDrillRequestException"/>).
    /// </param>
    Task<PagedResult<ActionItemResponseDto>> GetDrilldownItemsAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, string? measure = null, CancellationToken ct = default);

    /// <summary>
    /// WO-2026-11 D-5: the rows of <see cref="GetDrilldownItemsAsync"/> for the same request counted per
    /// status, in status order — the group headers of a "by status" list. Paging and sorting do not apply.
    /// </summary>
    Task<List<ActionItemStatusCountDto>> GetDrilldownStatusCountsAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, string? measure = null, CancellationToken ct = default);

    /// <summary>
    /// WO-2026-11 D-4 (the builder's preview): the data of widgets whose scope the server already worked out for
    /// the <b>request user</b> (<see cref="IDashboardViewerService.GetCallerScopesAsync"/>) — in their order, each
    /// source computed once per scope, a widget that fails marked <see cref="WidgetDataDto.Failed"/>. Never pass a
    /// scope built for anyone else or taken from a client. <paramref name="office"/> (WO-2026-12 F-6) is the office choice of the
    /// portfolio widgets among them — the draft's pinned workspace, else the chosen one, else the only one offered; null = none.
    /// </summary>
    Task<List<WidgetDataDto>> GetDataAsync(
        IReadOnlyList<ShownWidget> widgets, int? year, PortfolioOfficeChoice? office = null, CancellationToken ct = default);
}

public sealed class WidgetDataService : IWidgetDataService
{
    /// <summary>Shown for a widget without a data provider (none since WO-2026-11 D-5).</summary>
    public const string NoDataYet = "This widget has no data yet.";

    private readonly IDashboardViewerService _viewer;
    private readonly IReadOnlyDictionary<string, IWidgetDataProvider> _providers;
    private readonly IWidgetSourceFactory _sources;
    private readonly IActionItemService _actions;
    private readonly IWorkspaceAccessResolver _access;
    private readonly IAppDbContext _db;
    private readonly ILogger<WidgetDataService> _logger;
    private readonly StaffPerformanceOptions _staff;

    public WidgetDataService(
        IDashboardViewerService viewer, IEnumerable<IWidgetDataProvider> providers, IWidgetSourceFactory sources,
        IActionItemService actions, IWorkspaceAccessResolver access, IAppDbContext db, ILogger<WidgetDataService> logger,
        IOptions<StaffPerformanceOptions> staff)
    {
        _staff     = staff.Value;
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
        // The offered workspaces are the dashboard's (every widget shown), as GET …/data lists them — read only when asked.
        var office = new PortfolioOfficeChoice(c => PinnedOfficeAsync(dashboardId, c), workspaceId, async c =>
            (await _viewer.GetWorkspaceOptionsAsync(await _viewer.GetShownWidgetsAsync(dashboardId, null, null, c), c))
                .Select(o => o.Id).ToList());
        return await DataOfAsync(widget, year, new Dictionary<string, IWidgetSources>(), office, ct);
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
        var offered = result.Workspaces.Select(o => o.Id).ToList();
        var office = new PortfolioOfficeChoice(c => PinnedOfficeAsync(dashboardId, c), workspaceId,
            _ => Task.FromResult<IReadOnlyList<Guid>>(offered));
        result.Widgets = await DataOfAllAsync(widgets, year, pool, dashboardId, office, ct);
        return result;
    }

    public Task<List<WidgetDataDto>> GetDataAsync(
        IReadOnlyList<ShownWidget> widgets, int? year, PortfolioOfficeChoice? office = null, CancellationToken ct = default) =>
        DataOfAllAsync(widgets, year, new Dictionary<string, IWidgetSources>(), null, office, ct);

    /// <summary>The dashboard's pinned office workspace (WO-2026-12 F-6); null = none. Read only when a portfolio widget asks.</summary>
    private Task<Guid?> PinnedOfficeAsync(Guid dashboardId, CancellationToken ct) =>
        _db.Dashboards.AsNoTracking()
            .Where(d => d.Id == dashboardId)
            .Select(d => d.OfficeWorkspaceId)
            .FirstOrDefaultAsync(ct);

    /// <summary>Every widget's data in order; one that fails is marked and logged, the others are unaffected.</summary>
    private async Task<List<WidgetDataDto>> DataOfAllAsync(
        IReadOnlyCollection<ShownWidget> widgets, int? year, Dictionary<string, IWidgetSources> pool, Guid? dashboardId,
        PortfolioOfficeChoice? office, CancellationToken ct)
    {
        var result = new List<WidgetDataDto>();
        foreach (var widget in widgets)
        {
            try
            {
                result.Add(await DataOfAsync(widget, year, pool, office, ct));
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
        ShownWidget widget, int? year, Dictionary<string, IWidgetSources> pool, PortfolioOfficeChoice? office, CancellationToken ct)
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
        PortfolioInput? portfolio = null;
        if (provider is IPortfolioWidgetProvider)
        {
            // WO-2026-12 F-6: the chosen workspace is the office, not a narrowing — the portfolio works on what the widget
            // covers without it. Its own pool entry, so the sources of the other widgets are exactly what they were.
            var covered = NarrowingOf(widget.Covered);
            portfolio = new PortfolioInput(covered, office ?? PortfolioOfficeChoice.Fixed(null, null, Array.Empty<Guid>()));
            poolKey += "#portfolio:" + (covered?.Key ?? string.Empty);
        }
        if (!pool.TryGetValue(poolKey, out var sources))
            pool[poolKey] = sources = _sources.Create(narrowing, year, portfolio);

        dto.Data = await provider.GetDataAsync(
            new WidgetDataContext { Sources = sources, Settings = new WidgetSettingValues(definition, widget.ConfigJson) }, ct);
        return dto;
    }

    public async Task<PagedResult<ActionItemResponseDto>> GetDrilldownItemsAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, string? measure = null, CancellationToken ct = default)
    {
        var widget = (await _viewer.GetShownWidgetsAsync(dashboardId, widgetId, filter.WorkspaceId, ct)).Single();
        var also = MeasureOf(widget, measure);
        await WidgetScopeFilters.ApplyListScopeAsync(filter, _db.CurrentUserId, mine, NarrowingOf(widget.Scope), _access);
        return also is null ? await _actions.GetAllAsync(filter, ct) : await _actions.GetAllAsync(filter, also, ct);
    }

    public async Task<List<ActionItemStatusCountDto>> GetDrilldownStatusCountsAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, string? measure = null, CancellationToken ct = default)
    {
        var widget = (await _viewer.GetShownWidgetsAsync(dashboardId, widgetId, filter.WorkspaceId, ct)).Single();
        var also = MeasureOf(widget, measure);
        await WidgetScopeFilters.ApplyListScopeAsync(filter, _db.CurrentUserId, mine, NarrowingOf(widget.Scope), _access);
        var counts = await _actions.CountByStatusAsync(filter, also, ct);
        return counts
            .Where(c => c.Value > 0)
            .OrderBy(c => c.Key)
            .Select(c => new ActionItemStatusCountDto { Status = c.Key, Label = c.Key.GetDescription(), Count = c.Value })
            .ToList();
    }

    /// <summary>
    /// The condition of a staff measure over the widget's stored period (WO-2026-11 D-5); null without a
    /// measure. The same rule the figure was counted by (<see cref="StaffPerformanceRules"/>).
    /// </summary>
    private Expression<Func<ActionItem, bool>>? MeasureOf(ShownWidget widget, string? measure)
    {
        if (string.IsNullOrWhiteSpace(measure)) return null;

        var definition = WidgetCatalog.Find(widget.WidgetKey)!;
        if (definition.Settings.All(s => s.Name != WidgetCatalog.PeriodDays.Name))
            throw new DashboardDrillRequestException($"Widget \"{widget.WidgetKey}\" has no period, so it lists no measure.");
        if (!StaffPerformanceRules.Measures.Contains(measure, StringComparer.Ordinal))
            throw new DashboardDrillRequestException(
                $"\"{measure}\" is not a measure. Measures: {string.Join(", ", StaffPerformanceRules.Measures)}.");

        var days  = new WidgetSettingValues(definition, widget.ConfigJson).Int(WidgetCatalog.PeriodDays.Name);
        var today = DateTime.UtcNow.Date;
        return StaffPerformanceRules.MeasurePredicate(
            measure, StaffPerformanceRules.PeriodStart(days, today), today, _staff.ActualDatesReliableFrom);
    }
}
