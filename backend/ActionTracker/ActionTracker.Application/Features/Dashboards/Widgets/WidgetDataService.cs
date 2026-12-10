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
    /// <summary>
    /// One widget's data, narrowed to <paramref name="workspaceId"/> when given (it can only narrow).
    /// <paramref name="context"/> (WO-2026-12 F-8): the dashboard context — it narrows portfolio widgets only; when the
    /// dashboard requires a parameter the request lacks (or one not available to the caller), the widget is not computed.
    /// </summary>
    Task<WidgetDataDto> GetWidgetDataAsync(
        Guid dashboardId, Guid widgetId, int? year, Guid? workspaceId = null, DashboardContextQuery? context = null,
        CancellationToken ct = default);

    /// <summary>
    /// Every widget shown to the caller in one response; each source is computed once per scope.
    /// <paramref name="workspaceId"/> (WO-2026-11 D-3) narrows the figures to one workspace — it can
    /// only narrow. A widget whose data cannot be loaded is marked
    /// <see cref="WidgetDataDto.Failed"/> and does not take the others down.
    /// <para>
    /// WO-2026-12 F-8: <paramref name="context"/> narrows the portfolio widgets (the others ignore it). A dashboard that
    /// shows a filter-bar control or requires a parameter answers with <see cref="DashboardDataDto.Context"/>; when its
    /// required parameter is missing or not available, no widget is computed (each carries the "choose" note).
    /// </para>
    /// </summary>
    Task<DashboardDataDto> GetDashboardDataAsync(
        Guid dashboardId, int? year, Guid? workspaceId = null, DashboardContextQuery? context = null,
        CancellationToken ct = default);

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
    /// <param name="context">
    /// WO-2026-12 F-8, portfolio widgets only: the list is the items of the projects the context leaves (and, when it
    /// names no project, type or RAG, the standalone items of the office's workspaces of the department) — the rows the
    /// figure counted; the filter's <c>workspaceId</c> is the office there, not an item filter, and its <c>projectId</c>
    /// is the context's project. Other widgets ignore it.
    /// </param>
    Task<PagedResult<ActionItemResponseDto>> GetDrilldownItemsAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, string? measure = null,
        DashboardContextQuery? context = null, CancellationToken ct = default);

    /// <summary>
    /// WO-2026-11 D-5: the rows of <see cref="GetDrilldownItemsAsync"/> for the same request counted per
    /// status, in status order — the group headers of a "by status" list. Paging and sorting do not apply.
    /// </summary>
    Task<List<ActionItemStatusCountDto>> GetDrilldownStatusCountsAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, string? measure = null,
        DashboardContextQuery? context = null, CancellationToken ct = default);

    /// <summary>
    /// WO-2026-11 D-4 (the builder's preview): the data of widgets whose scope the server already worked out for
    /// the <b>request user</b> (<see cref="IDashboardViewerService.GetCallerScopesAsync"/>) — in their order, each
    /// source computed once per scope, a widget that fails marked <see cref="WidgetDataDto.Failed"/>. Never pass a
    /// scope built for anyone else or taken from a client. <paramref name="office"/> (WO-2026-12 F-6) is the office choice of the
    /// portfolio widgets among them — the draft's pinned workspace, else the chosen one, else the only one offered; null = none.
    /// </summary>
    Task<List<WidgetDataDto>> GetDataAsync(
        IReadOnlyList<ShownWidget> widgets, int? year, PortfolioOfficeChoice? office = null, CancellationToken ct = default);

    /// <summary>
    /// WO-2026-12 W-7: a roadmap scenario on <c>roadmap.gantt</c> <paramref name="widgetId"/> — 404 / 403 as the widget's data
    /// route, 400 for another widget or a request that is not one (<see cref="RoadmapScenarioRequestException"/>). Every roadmap
    /// widget shown on the dashboard, computed as <c>/data</c> computes it (the same scope, office, context and required
    /// parameter) on a copy of the row set with the moves applied. <b>Writes nothing and keeps nothing</b>: no table, snapshot,
    /// cache or saved layout ever sees the scenario's figures.
    /// </summary>
    Task<RoadmapScenarioDto> GetScenarioDataAsync(
        Guid dashboardId, Guid widgetId, IReadOnlyList<(Guid? ProjectId, Guid? MilestoneId, DateOnly? NewDate)>? moves,
        Guid? workspaceId = null, DashboardContextQuery? context = null, CancellationToken ct = default);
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
    private readonly IPortfolioSource? _portfolio;
    private readonly TimeProvider _clock;

    public WidgetDataService(
        IDashboardViewerService viewer, IEnumerable<IWidgetDataProvider> providers, IWidgetSourceFactory sources,
        IActionItemService actions, IWorkspaceAccessResolver access, IAppDbContext db, ILogger<WidgetDataService> logger,
        IOptions<StaffPerformanceOptions> staff, IPortfolioSource? portfolio = null, TimeProvider? clock = null)
    {
        _portfolio = portfolio;
        _clock     = clock ?? TimeProvider.System;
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
        Guid dashboardId, Guid widgetId, int? year, Guid? workspaceId = null, DashboardContextQuery? context = null,
        CancellationToken ct = default)
    {
        var widget = (await _viewer.GetShownWidgetsAsync(dashboardId, widgetId, workspaceId, ct)).Single();
        var request = Parse(context);
        var office = OfficeChoice(dashboardId, workspaceId);

        // F-8: a required parameter the request lacks (or the caller cannot have) leaves the widget uncomputed.
        if (await _viewer.GetContextSetupAsync(dashboardId, ct) is { Settings.Requires: not DashboardParameter.None } setup)
        {
            var data = await ContextDataAsync(request, setup, office, ct);
            if (MissingOf(setup, data) is { } missing) return NotComputed(widget, missing);
        }
        return await DataOfAsync(widget, year, new Dictionary<string, IWidgetSources>(), office, request, ct);
    }

    public async Task<DashboardDataDto> GetDashboardDataAsync(
        Guid dashboardId, int? year, Guid? workspaceId = null, DashboardContextQuery? context = null,
        CancellationToken ct = default)
    {
        var widgets = await _viewer.GetShownWidgetsAsync(dashboardId, null, workspaceId, ct);
        var request = Parse(context);
        var pool = new Dictionary<string, IWidgetSources>();   // one set of sources per distinct scope
        var result = new DashboardDataDto
        {
            DashboardId = dashboardId, Year = year ?? DateTime.UtcNow.Year,
            Workspaces = await _viewer.GetWorkspaceOptionsAsync(widgets, ct),
        };
        var offered = result.Workspaces.Select(o => o.Id).ToList();
        var office = new PortfolioOfficeChoice(c => PinnedOfficeAsync(dashboardId, c), workspaceId,
            _ => Task.FromResult<IReadOnlyList<Guid>>(offered));

        // F-8: the context block, only for a dashboard that uses it (null setup = answered exactly as before). Its
        // computation is the request's memo entry, so portfolio widgets of the dashboard's own scope reuse it.
        if (await _viewer.GetContextSetupAsync(dashboardId, ct) is { } setup)
        {
            var data = await ContextDataAsync(request, setup, office, ct);
            var missing = MissingOf(setup, data);
            result.Context = ContextOf(setup.Settings, context, data, missing);
            if (missing is not null)
            {
                result.Widgets = widgets.Select(w => NotComputed(w, missing.Value)).ToList();
                return result;
            }
        }

        result.Widgets = await DataOfAllAsync(widgets, year, pool, dashboardId, office, request, ct);
        return result;
    }

    public Task<List<WidgetDataDto>> GetDataAsync(
        IReadOnlyList<ShownWidget> widgets, int? year, PortfolioOfficeChoice? office = null, CancellationToken ct = default) =>
        DataOfAllAsync(widgets, year, new Dictionary<string, IWidgetSources>(), null, office, null, ct);

    // ── WO-2026-12 W-7: roadmap scenario mode ─────────────────────────────────

    public async Task<RoadmapScenarioDto> GetScenarioDataAsync(
        Guid dashboardId, Guid widgetId, IReadOnlyList<(Guid? ProjectId, Guid? MilestoneId, DateOnly? NewDate)>? moves,
        Guid? workspaceId = null, DashboardContextQuery? context = null, CancellationToken ct = default)
    {
        var gantt = (await _viewer.GetShownWidgetsAsync(dashboardId, widgetId, workspaceId, ct)).Single();   // 404 / 403 as /data
        if (gantt.WidgetKey != RoadmapScenarioRules.GanttKey)
            throw new RoadmapScenarioRequestException(RoadmapScenarioRules.NotTheRoadmapMessage);
        var checkedMoves = RoadmapScenarioRules.Validate(moves);
        var request = Parse(context);

        var settings = new WidgetSettingValues(WidgetCatalog.Find(gantt.WidgetKey)!, gantt.ConfigJson);
        var scenario = new RoadmapScenario(checkedMoves,
            settings.Int(WidgetCatalog.RoadmapMonthsBack.Name), settings.Int(WidgetCatalog.RoadmapMonthsAhead.Name));

        // As GET /data: the office among the workspaces the dashboard offers, the context, the required parameter.
        var shown = await _viewer.GetShownWidgetsAsync(dashboardId, null, workspaceId, ct);
        var widgets = shown.Where(w => w.WidgetKey.StartsWith(RoadmapScenarioRules.KeyPrefix, StringComparison.Ordinal)).ToList();
        var offered = (await _viewer.GetWorkspaceOptionsAsync(shown, ct)).Select(o => o.Id).ToList();
        var office = new PortfolioOfficeChoice(c => PinnedOfficeAsync(dashboardId, c), workspaceId,
            _ => Task.FromResult<IReadOnlyList<Guid>>(offered));
        var result = new RoadmapScenarioDto
        {
            DashboardId = dashboardId, WidgetId = widgetId, ComputedAt = _clock.GetUtcNow().UtcDateTime,
        };
        if (await _viewer.GetContextSetupAsync(dashboardId, ct) is { } setup
            && MissingOf(setup, await ContextDataAsync(request, setup, office, ct)) is { } missing)
        {
            result.Widgets = widgets.Select(w => NotComputed(w, missing)).ToList();
            return result;
        }

        result.Widgets = await DataOfAllAsync(widgets, null, new Dictionary<string, IWidgetSources>(), dashboardId, office, request, ct,
            scenario);
        return result;
    }

    // ── WO-2026-12 F-8: the dashboard context ────────────────────────────────

    /// <summary>
    /// The request's context (400 — <see cref="DashboardContextRequestException"/> — for a value that is not one). No period
    /// sent = none named: the portfolio's own default (this quarter), exactly as F-6 computed it.
    /// </summary>
    private PortfolioRequest Parse(DashboardContextQuery? context, Guid? projectId = null)
    {
        var query = context ?? DashboardContextQuery.None;
        var filter = new PortfolioFilter(
            DashboardContextRules.Department(query.DepartmentId),
            projectId ?? query.ProjectId,
            DashboardContextRules.ProjectTypeOf(query.ProjectType),
            DashboardContextRules.RagOf(query.Rag));
        var period = string.IsNullOrWhiteSpace(query.Period)
            ? null
            : DashboardContextRules.Period(query.Period, _clock.GetUtcNow().UtcDateTime.Date);
        return new PortfolioRequest(filter, period);
    }

    /// <summary>The office choice of a single-widget request: the offered workspaces are the dashboard's (every widget shown), read only when asked.</summary>
    private PortfolioOfficeChoice OfficeChoice(Guid dashboardId, Guid? chosen) =>
        new(c => PinnedOfficeAsync(dashboardId, c), chosen, async c =>
            (await _viewer.GetWorkspaceOptionsAsync(await _viewer.GetShownWidgetsAsync(dashboardId, null, null, c), c))
                .Select(o => o.Id).ToList());

    /// <summary>The portfolio over the dashboard's own scope with the request's context — the tabs, availability and picker.</summary>
    private Task<PortfolioData> ContextDataAsync(
        PortfolioRequest request, DashboardContextSetup setup, PortfolioOfficeChoice office, CancellationToken ct) =>
        request.ComputeOnceAsync(
            _portfolio ?? throw new InvalidOperationException("The dashboard context needs the portfolio source."),
            NarrowingOf(setup.Covered), office, null, ct);

    private static DashboardParameter? MissingOf(DashboardContextSetup setup, PortfolioData data) =>
        DashboardContextRules.MissingParameter(
            setup.Settings.Requires, data.Filter.Department, data.DepartmentAvailable, data.Filter.ProjectId, data.ProjectAvailable);

    private static WidgetDataDto NotComputed(ShownWidget widget, DashboardParameter missing) => new()
    {
        WidgetId = widget.Id, WidgetKey = widget.WidgetKey, Settings = WidgetSettings.ToElement(widget.ConfigJson),
        Note = DashboardContextRules.ChooseMessage(missing),
    };

    /// <summary>
    /// The context block. A department or project that is not available is answered alike whatever the reason (unknown,
    /// hidden, outside the other values): the flag, no id, no name.
    /// </summary>
    private static DashboardDataContextDto ContextOf(
        DashboardContextSettingsDto settings, DashboardContextQuery? query, PortfolioData data, DashboardParameter? missing)
    {
        var filter = data.Filter;
        var department = data.DepartmentAvailable == true
            ? data.DepartmentTabs.First(t => t.Id == filter.Department!.UnitId)
            : null;
        var project = data.ProjectAvailable == true
            ? data.ProjectOptions.First(p => p.Id == filter.ProjectId)
            : null;
        return new DashboardDataContextDto
        {
            ComputedAt = data.ComputedAt,
            Period = DashboardContextRules.PeriodValue(query?.Period),
            PeriodFrom = data.PeriodFrom, PeriodTo = data.PeriodTo,
            OfficeState = data.State, OfficeMessage = data.Message, Office = data.Office,
            Departments = data.DepartmentTabs
                .Select(t => new DashboardDepartmentTabDto { Key = t.Key, Name = t.Name, IsOther = t.IsOther })
                .ToList(),
            DepartmentId = department?.Key, DepartmentName = department?.Name,
            DepartmentUnavailable = data.DepartmentAvailable == false ? true : null,
            ProjectId = project?.Id, ProjectCode = project?.Code, ProjectName = project?.Name,
            ProjectUnavailable = data.ProjectAvailable == false ? true : null,
            ProjectType = filter.ProjectType?.ToString(),
            Rag = filter.Rag,
            Missing = missing,
            Projects = settings.Requires == DashboardParameter.Project ? data.ProjectOptions : null,
        };
    }

    /// <summary>The dashboard's pinned office workspace (WO-2026-12 F-6); null = none. Read only when a portfolio widget asks.</summary>
    private Task<Guid?> PinnedOfficeAsync(Guid dashboardId, CancellationToken ct) =>
        _db.Dashboards.AsNoTracking()
            .Where(d => d.Id == dashboardId)
            .Select(d => d.OfficeWorkspaceId)
            .FirstOrDefaultAsync(ct);

    /// <summary>Every widget's data in order; one that fails is marked and logged, the others are unaffected.</summary>
    private async Task<List<WidgetDataDto>> DataOfAllAsync(
        IReadOnlyCollection<ShownWidget> widgets, int? year, Dictionary<string, IWidgetSources> pool, Guid? dashboardId,
        PortfolioOfficeChoice? office, PortfolioRequest? request, CancellationToken ct, RoadmapScenario? scenario = null)
    {
        var result = new List<WidgetDataDto>();
        foreach (var widget in widgets)
        {
            try
            {
                result.Add(await DataOfAsync(widget, year, pool, office, request, ct, scenario));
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
        ShownWidget widget, int? year, Dictionary<string, IWidgetSources> pool, PortfolioOfficeChoice? office,
        PortfolioRequest? request, CancellationToken ct, RoadmapScenario? scenario = null)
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
            portfolio = new PortfolioInput(covered, office ?? PortfolioOfficeChoice.Fixed(null, null, Array.Empty<Guid>()), request);
            poolKey += "#portfolio:" + (covered?.Key ?? string.Empty);
        }
        if (!pool.TryGetValue(poolKey, out var sources))
            pool[poolKey] = sources = _sources.Create(narrowing, year, portfolio);

        dto.Data = await provider.GetDataAsync(
            new WidgetDataContext
            {
                Sources = sources, Settings = new WidgetSettingValues(definition, widget.ConfigJson), Scenario = scenario,
            }, ct);
        return dto;
    }

    public async Task<PagedResult<ActionItemResponseDto>> GetDrilldownItemsAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, string? measure = null,
        DashboardContextQuery? context = null, CancellationToken ct = default)
    {
        var also = await ListScopeAsync(dashboardId, widgetId, filter, mine, measure, context, ct);
        return also is null ? await _actions.GetAllAsync(filter, ct) : await _actions.GetAllAsync(filter, also, ct);
    }

    public async Task<List<ActionItemStatusCountDto>> GetDrilldownStatusCountsAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, string? measure = null,
        DashboardContextQuery? context = null, CancellationToken ct = default)
    {
        var also = await ListScopeAsync(dashboardId, widgetId, filter, mine, measure, context, ct);
        var counts = await _actions.CountByStatusAsync(filter, also, ct);
        return counts
            .Where(c => c.Value > 0)
            .OrderBy(c => c.Key)
            .Select(c => new ActionItemStatusCountDto { Status = c.Key, Label = c.Key.GetDescription(), Count = c.Value })
            .ToList();
    }

    /// <summary>
    /// Puts the widget's server-side scope on <paramref name="filter"/> and returns the extra condition (null = none).
    /// Every widget but a portfolio one: exactly as before — the filter's workspace narrows like a link, plus the staff
    /// measure. A portfolio widget (F-8): the filter's workspace is the office (taken off the filter), the list covers
    /// what the widget covers, and the condition is the context's item scope (<see cref="DashboardContextRules.ItemPredicate"/>)
    /// — the rows its figure counted.
    /// </summary>
    private async Task<Expression<Func<ActionItem, bool>>?> ListScopeAsync(
        Guid dashboardId, Guid widgetId, ActionItemFilterDto filter, bool mine, string? measure,
        DashboardContextQuery? context, CancellationToken ct)
    {
        var widget = (await _viewer.GetShownWidgetsAsync(dashboardId, widgetId, filter.WorkspaceId, ct)).Single();
        var also = MeasureOf(widget, measure);
        var request = Parse(context, filter.ProjectId);   // a value that is not one is refused on every widget, as on the data routes
        if (!(_providers.TryGetValue(widget.WidgetKey, out var provider) && provider is IPortfolioWidgetProvider))
        {
            await WidgetScopeFilters.ApplyListScopeAsync(filter, _db.CurrentUserId, mine, NarrowingOf(widget.Scope), _access);
            return also;
        }

        var covered = NarrowingOf(widget.Covered);
        var data = await request.ComputeOnceAsync(
            _portfolio ?? throw new InvalidOperationException("A portfolio widget needs the portfolio source."),
            covered, OfficeChoice(dashboardId, filter.WorkspaceId), null, ct);
        // The office, not an item filter: the scope holds its workspaces (shared with IWidgetSources.PortfolioItemsAsync, W-2).
        var scope = await WidgetScopeFilters.PortfolioItemScopeAsync(filter, _db.CurrentUserId, covered, _access, data, mine);
        return also is null ? scope : WidgetScopeFilters.And(also, scope);
    }

    /// <summary>
    /// The condition of a staff measure over the widget's stored period (WO-2026-11 D-5); null without a
    /// measure. The same rule the figure was counted by (<see cref="StaffPerformanceRules"/>).
    /// </summary>
    private Expression<Func<ActionItem, bool>>? MeasureOf(ShownWidget widget, string? measure)
    {
        if (string.IsNullOrWhiteSpace(measure)) return null;

        var definition = WidgetCatalog.Find(widget.WidgetKey)!;
        var today = DateTime.UtcNow.Date;
        // WO-2026-12 W-4: the office tracker's period and measures (OfficeTrackerMeasures) — every other widget as before.
        var from = OfficeTrackerMeasures.PeriodStart(definition, widget.ConfigJson, today)
                   ?? throw new DashboardDrillRequestException($"Widget \"{widget.WidgetKey}\" has no period, so it lists no measure.");
        if (OfficeTrackerMeasures.Predicate(definition, measure, from, _staff.ActualDatesReliableFrom) is { } officeMeasure)
            return officeMeasure;
        if (!StaffPerformanceRules.Measures.Contains(measure, StringComparer.Ordinal))
            throw new DashboardDrillRequestException(
                $"\"{measure}\" is not a measure. Measures: {string.Join(", ", OfficeTrackerMeasures.MeasuresOf(definition))}.");

        return StaffPerformanceRules.MeasurePredicate(measure, from, today, _staff.ActualDatesReliableFrom);
    }
}
