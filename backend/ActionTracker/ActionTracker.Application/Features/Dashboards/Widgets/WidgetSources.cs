using System.Linq.Expressions;
using System.Runtime.ExceptionServices;
using ActionTracker.Application.Common.Extensions;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.DTOs;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Snapshots;
using ActionTracker.Application.Features.Workspaces.DTOs;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>
/// The data the widget providers slice (WO-2026-11 D-2). One instance per (narrowing, year)
/// in a request: each source is computed once however many widgets read it, so a dashboard
/// of thirteen action widgets costs one action-items query, as the Action Items page does.
/// <para>
/// Every source starts from what the caller sees today — the existing analytics, workspace
/// summary and action-item list, or the same scope rule (<see cref="DashboardScopeQueries"/>)
/// for the new widgets — and applies <see cref="Narrowing"/> on top, so a figure can only
/// shrink. Null narrowing = today's figures exactly.
/// </para>
/// </summary>
public partial interface IWidgetSources
{
    DashboardNarrowing? Narrowing { get; }

    /// <summary>The year the strategy widgets measure; null = the current year.</summary>
    int? Year { get; }

    /// <summary>
    /// WO-2026-12 W-1: <see cref="StaffPerformanceOptions.ActualDatesReliableFrom"/> — the first actual end judged on time or
    /// late (D-5), for a widget that applies the staff measures to its own rows.
    /// </summary>
    DateTime? ActualDatesReliableFrom { get; }

    Task<ActionItemsDashboardDto> ActionItemsAsync(int trendWeeks, CancellationToken ct);
    Task<MyActionsDashboardDto> MyActionsAsync(CancellationToken ct);
    Task<ProjectsDashboardDto> ProjectsAsync(CancellationToken ct);
    Task<StrategyDashboardDto> StrategyAsync(CancellationToken ct);
    Task<WorkspaceSummaryDto> PortfolioAsync(CancellationToken ct);
    Task<PagedResult<ActionItemResponseDto>> RecentAsync(int count, CancellationToken ct);
    Task<List<DashboardRiskRowDto>> ActiveRisksAsync(CancellationToken ct);
    Task<List<TagActionsDto>> ActionsByTagAsync(CancellationToken ct);
    Task<List<ClassificationProjectsDto>> ProjectsByClassificationAsync(CancellationToken ct);
    Task<BehindBaselineData> BehindBaselineAsync(CancellationToken ct);

    /// <summary>
    /// WO-2026-11 D-5: per-person staff measures over the last <paramref name="periodDays"/> days
    /// (<see cref="StaffPerformanceRules"/>), judged from <see cref="StaffPerformanceOptions.ActualDatesReliableFrom"/>.
    /// </summary>
    Task<StaffPerformanceDto> StaffPerformanceAsync(int periodDays, CancellationToken ct);

    /// <summary>
    /// WO-2026-12 F-6: the portfolio row set of the request's office (<see cref="IPortfolioSource"/>) over the widget's covered
    /// scope, "in the period" = <paramref name="period"/> (null = the current calendar quarter). Only the sources of a
    /// portfolio widget (<see cref="IPortfolioWidgetProvider"/>) have it; any other call is a programming error.
    /// </summary>
    Task<PortfolioData> PortfolioDataAsync(PortfolioPeriod? period, CancellationToken ct);

    /// <summary>
    /// WO-2026-12 W-1: the previous week's snapshot (F-7) of each given project the viewer sees — read through
    /// <see cref="IProjectSnapshotReader"/> over the widget's covered scope; a project without one is absent (no trend).
    /// Portfolio widgets only, like <see cref="PortfolioDataAsync"/>.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ProjectSnapshotDto>> PreviousWeekAsync(IReadOnlyCollection<Guid> projectIds, CancellationToken ct);

    /// <summary>
    /// WO-2026-12 W-2: the action-item list under the portfolio widget's list scope — exactly what its <c>/items</c>
    /// drill-down lists (<see cref="WidgetScopeFilters.PortfolioItemScopeAsync"/>) for <paramref name="filter"/>, with
    /// <paramref name="also"/> (server-built) on top. Portfolio widgets only, like <see cref="PortfolioDataAsync"/>.
    /// </summary>
    Task<PagedResult<ActionItemResponseDto>> PortfolioItemsAsync(
        ActionItemFilterDto filter, Expression<Func<ActionItem, bool>>? also, CancellationToken ct);
}

/// <summary>Creates the <see cref="IWidgetSources"/> of one (narrowing, year) — and, for portfolio widgets, one portfolio input.</summary>
public interface IWidgetSourceFactory
{
    IWidgetSources Create(DashboardNarrowing? narrowing, int? year, PortfolioInput? portfolio = null);
}

public sealed class WidgetSourceFactory : IWidgetSourceFactory
{
    private readonly IAppDbContext _db;
    private readonly IDashboardAnalyticsService _analytics;
    private readonly IWorkspaceAccessResolver _access;
    private readonly IWorkspaceService _workspaces;
    private readonly IActionItemService _actions;
    private readonly ITagSchemaState _tagSchema;
    private readonly StaffPerformanceOptions _staff;
    private readonly IPortfolioSource? _portfolio;
    private readonly IProjectSnapshotReader? _snapshots;

    public WidgetSourceFactory(
        IAppDbContext db, IDashboardAnalyticsService analytics, IWorkspaceAccessResolver access,
        IWorkspaceService workspaces, IActionItemService actions, ITagSchemaState tagSchema,
        IOptions<StaffPerformanceOptions> staff, IPortfolioSource? portfolio = null, IProjectSnapshotReader? snapshots = null)
    {
        _db = db; _analytics = analytics; _access = access; _workspaces = workspaces; _actions = actions; _tagSchema = tagSchema;
        _staff = staff.Value;
        _portfolio = portfolio;
        _snapshots = snapshots;
    }

    public IWidgetSources Create(DashboardNarrowing? narrowing, int? year, PortfolioInput? portfolio = null) =>
        new WidgetSources(_db, _analytics, _access, _workspaces, _actions, _tagSchema, narrowing, year, _staff,
            _portfolio, portfolio, _snapshots);
}

internal sealed partial class WidgetSources : IWidgetSources
{
    private readonly IAppDbContext _db;
    private readonly IDashboardAnalyticsService _analytics;
    private readonly IWorkspaceAccessResolver _access;
    private readonly IWorkspaceService _workspaces;
    private readonly IActionItemService _actions;
    private readonly ITagSchemaState _tagSchema;
    private readonly StaffPerformanceOptions _staff;
    private readonly IPortfolioSource? _portfolioSource;
    private readonly PortfolioInput? _portfolio;
    private readonly IProjectSnapshotReader? _snapshots;

    /// <summary>Computed sources by key — sequential use only (one DbContext).</summary>
    private readonly Dictionary<string, object> _cache = new();

    public WidgetSources(
        IAppDbContext db, IDashboardAnalyticsService analytics, IWorkspaceAccessResolver access,
        IWorkspaceService workspaces, IActionItemService actions, ITagSchemaState tagSchema,
        DashboardNarrowing? narrowing, int? year, StaffPerformanceOptions staff,
        IPortfolioSource? portfolioSource = null, PortfolioInput? portfolio = null, IProjectSnapshotReader? snapshots = null)
    {
        _db = db; _analytics = analytics; _access = access; _workspaces = workspaces; _actions = actions; _tagSchema = tagSchema;
        _staff = staff;
        _portfolioSource = portfolioSource;
        _portfolio = portfolio;
        _snapshots = snapshots;
        Narrowing = narrowing;
        Year = year;
    }

    public DashboardNarrowing? Narrowing { get; }
    public int? Year { get; }
    public DateTime? ActualDatesReliableFrom => _staff.ActualDatesReliableFrom;

    /// <summary>
    /// Computes a source once. A failure is remembered too (WO-2026-11 D-3): the other widgets that read
    /// the source fail at once instead of each waiting for, say, the same timeout again.
    /// </summary>
    private async Task<T> Once<T>(string key, Func<Task<T>> compute) where T : class
    {
        if (_cache.TryGetValue(key, out var hit))
        {
            if (hit is ExceptionDispatchInfo failure) failure.Throw();
            return (T)hit;
        }
        try
        {
            var value = await compute();
            _cache[key] = value;
            return value;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _cache[key] = ExceptionDispatchInfo.Capture(ex);
            throw;
        }
    }

    private static DateTime Today => DateTime.UtcNow.Date;

    // ── The existing figures (today's code path; narrowed when linked) ────────

    public Task<ActionItemsDashboardDto> ActionItemsAsync(int trendWeeks, CancellationToken ct) =>
        Once($"actions:{trendWeeks}", () => _analytics.GetActionItemsAsync(Narrowing, trendWeeks, ct));

    public Task<MyActionsDashboardDto> MyActionsAsync(CancellationToken ct) =>
        Once("mine", () => _analytics.GetMyActionsAsync(Narrowing, ct));

    public Task<ProjectsDashboardDto> ProjectsAsync(CancellationToken ct) =>
        Once("projects", () => _analytics.GetProjectsAsync(Narrowing, ct));

    public Task<StrategyDashboardDto> StrategyAsync(CancellationToken ct) =>
        Once("strategy", () => _analytics.GetStrategyAsync(Year, Narrowing, ct));

    public Task<StaffPerformanceDto> StaffPerformanceAsync(int periodDays, CancellationToken ct) =>
        Once($"staff:{periodDays}", () =>
            _analytics.GetStaffPerformanceAsync(Narrowing, periodDays, _staff.ActualDatesReliableFrom, ct));

    public Task<PortfolioData> PortfolioDataAsync(PortfolioPeriod? period, CancellationToken ct)
    {
        if (_portfolioSource is null || _portfolio is null)
            throw new InvalidOperationException(
                "The portfolio source is read only by portfolio widgets (IPortfolioWidgetProvider).");
        // F-8: no period of the provider's own = the request's (the filter bar's); the request's filter narrows, and its
        // memo shares the computation with the context and the other portfolio widgets of the same covered scope.
        var request = _portfolio.Request ?? PortfolioRequest.None();
        var within = period ?? request.Period;
        return Once($"portfolio-set:{within?.Key ?? "current-quarter"}",
            () => request.ComputeOnceAsync(_portfolioSource, _portfolio.Covered, _portfolio.Office, within, ct));
    }

    public Task<IReadOnlyDictionary<Guid, ProjectSnapshotDto>> PreviousWeekAsync(
        IReadOnlyCollection<Guid> projectIds, CancellationToken ct)
    {
        if (_snapshots is null || _portfolio is null)
            throw new InvalidOperationException(
                "The previous week's snapshots are read only by portfolio widgets (IPortfolioWidgetProvider).");
        var ids = projectIds.Distinct().OrderBy(id => id).ToList();
        return Once($"previous-week:{string.Join(",", ids)}", () => _snapshots.GetPreviousWeekAsync(ids, _portfolio.Covered, ct));
    }

    public async Task<PagedResult<ActionItemResponseDto>> PortfolioItemsAsync(
        ActionItemFilterDto filter, Expression<Func<ActionItem, bool>>? also, CancellationToken ct)
    {
        if (_portfolioSource is null || _portfolio is null)
            throw new InvalidOperationException(
                "The portfolio's action-item list is read only by portfolio widgets (IPortfolioWidgetProvider).");
        var data = await PortfolioDataAsync(null, ct);
        var scope = await WidgetScopeFilters.PortfolioItemScopeAsync(filter, _db.CurrentUserId, _portfolio.Covered, _access, data);
        return await _actions.GetAllAsync(filter, also is null ? scope : WidgetScopeFilters.And(also, scope), ct);
    }

    /// <summary>
    /// <c>GET /api/workspaces/summary</c> without its <c>workspaceId</c> parameter: the caller's
    /// workspaces (resolver; null = every workspace, the summary applies the workspace-level
    /// rule) — intersected with the linked workspaces when there are any.
    /// </summary>
    public Task<WorkspaceSummaryDto> PortfolioAsync(CancellationToken ct) => Once("portfolio", async () =>
    {
        var userId = _db.CurrentUserId;
        var visible = string.IsNullOrEmpty(userId) ? new List<Guid>() : await _access.GetVisibleWorkspaceIdsAsync(userId);
        var ids = Narrowing is null
            ? visible
            : visible is null ? Narrowing.WorkspaceIds.ToList() : visible.Intersect(Narrowing.WorkspaceIds).ToList();
        return await _workspaces.GetSummaryAsync(ids);
    });

    /// <summary>
    /// <c>GET /api/action-items?pageNumber=1&amp;pageSize={count}&amp;sortBy=createdAt&amp;sortDescending=true</c>
    /// as the Overview's Recent Items asks it, with the same server-set scope — narrowed when linked.
    /// </summary>
    public Task<PagedResult<ActionItemResponseDto>> RecentAsync(int count, CancellationToken ct) =>
        Once($"recent:{count}", async () =>
        {
            var filter = new ActionItemFilterDto
            {
                PageNumber = 1, PageSize = count, SortBy = "createdAt", SortDescending = true,
            };
            await WidgetScopeFilters.ApplyListScopeAsync(filter, _db.CurrentUserId, mine: false, Narrowing, _access);
            return await _actions.GetAllAsync(filter, ct);
        });

    // ── The new widgets (same scope rule as the project and action figures) ──

    private (List<Guid>? Workspaces, List<Guid> RoleProjects)? _ownScope;

    /// <summary>Today's dashboard scope of the caller: resolver workspaces (null = all) + project-role projects.</summary>
    private async Task<(List<Guid>? Workspaces, List<Guid> RoleProjects)> OwnScopeAsync()
    {
        if (_ownScope is { } cached) return cached;
        var userId = _db.CurrentUserId;
        var scope = string.IsNullOrEmpty(userId)
            ? (new List<Guid>(), new List<Guid>())
            : (await _access.GetVisibleWorkspaceIdsAsync(userId), await _access.GetProjectRoleProjectIdsAsync(userId));
        _ownScope = scope;
        return scope;
    }

    /// <summary>The projects in scope (today's rule, then the narrowing), as the projects dashboard counts them.</summary>
    private async Task<List<(Guid Id, string Code, string Name, Guid WorkspaceId, string WorkspaceTitle, ProjectStatus Status,
        DateTime PlannedEndDate, DateTime? BaselineEnd)>> ScopedProjectsAsync(CancellationToken ct)
    {
        var (workspaces, roleProjects) = await OwnScopeAsync();
        if (workspaces is { Count: 0 } && roleProjects.Count == 0) return new();

        var rows = await _db.Projects.AsNoTracking()   // query filters: live, private workspaces, project roles
            .InDashboardScope(workspaces, roleProjects)
            .NarrowedTo(Narrowing)
            .Select(p => new
            {
                p.Id, p.ProjectCode, p.Name, p.WorkspaceId, WorkspaceTitle = p.Workspace.Title,
                p.Status, p.PlannedEndDate, p.BaselinePlannedEndDate,
            })
            .ToListAsync(ct);
        return rows.Select(p => (Id: p.Id, Code: p.ProjectCode, Name: p.Name, WorkspaceId: p.WorkspaceId,
            WorkspaceTitle: p.WorkspaceTitle, Status: p.Status, PlannedEndDate: p.PlannedEndDate,
            BaselineEnd: p.BaselinePlannedEndDate)).ToList();
    }

    /// <summary>Active risks (<see cref="RiskRules.IsActive"/>) of the projects in scope, highest score first.</summary>
    public Task<List<DashboardRiskRowDto>> ActiveRisksAsync(CancellationToken ct) => Once("risks", async () =>
    {
        var projects = (await ScopedProjectsAsync(ct)).ToDictionary(p => p.Id, p => new RiskProject(p.Code, p.Name, p.WorkspaceTitle));
        return (await RankedActiveRisksAsync(projects, onlyProject: null, ct)).Select(r => r.Row).ToList();
    });

    private sealed record RiskProject(string Code, string Name, string WorkspaceTitle);

    private sealed record RankedRisk(DashboardRiskRowDto Row, RiskKind Kind, string? Mitigation);

    /// <summary>
    /// The <c>risks.top-open</c> source: the active risks of <paramref name="projects"/>, highest score first, then due
    /// day, code and id. WO-2026-12 W-3's <c>project.risks-issues</c> reads it for one project (<paramref name="onlyProject"/>)
    /// with the kind and mitigation — one ranking for both.
    /// </summary>
    private async Task<List<RankedRisk>> RankedActiveRisksAsync(
        IReadOnlyDictionary<Guid, RiskProject> projects, Guid? onlyProject, CancellationToken ct)
    {
        if (projects.Count == 0) return new List<RankedRisk>();

        var query = _db.ProjectRisks.AsNoTracking()   // query filter: live, the project's visibility
            .Where(RiskRules.ActivePredicate());
        if (onlyProject is { } id) query = query.Where(r => r.ProjectId == id);

        // Filtered to the projects in memory rather than with a long IN list (as the analytics do).
        var risks = (await query
                .Select(r => new
                {
                    r.Id, r.RiskCode, r.Title, r.ProjectId, r.RiskRating, r.RiskScore, r.Status, r.DueDate,
                    r.RiskOwnerDisplayName, r.Kind, r.MitigationPlan,
                })
                .ToListAsync(ct))
            .Where(r => projects.ContainsKey(r.ProjectId))
            .ToList();

        var today = Today;
        return risks
            .Select(r =>
            {
                var p = projects[r.ProjectId];
                return new RankedRisk(new DashboardRiskRowDto
                {
                    Id = r.Id, Code = r.RiskCode, Title = r.Title, ProjectId = r.ProjectId,
                    ProjectCode = p.Code, ProjectName = p.Name, WorkspaceTitle = p.WorkspaceTitle,
                    Rating = (int)r.RiskRating, RatingLabel = r.RiskRating.GetDescription(), Score = r.RiskScore,
                    Status = (int)r.Status, StatusLabel = r.Status.GetDescription(), DueDate = r.DueDate,
                    IsOverdue = RiskRules.IsOverdue(r.Status, r.DueDate, today), OwnerName = r.RiskOwnerDisplayName,
                }, r.Kind, r.MitigationPlan);
            })
            .OrderByDescending(r => r.Row.Score)
            .ThenBy(r => r.Row.DueDate ?? DateTime.MaxValue)
            .ThenBy(r => r.Row.Code, StringComparer.Ordinal)
            .ThenBy(r => r.Row.Id)
            .ToList();
    }

    /// <summary>
    /// Action items in scope by tag — every item, with open / completed / overdue counts
    /// (<see cref="ActionItemRules"/>). Tags are read through the Tag query filter, which is
    /// workspace-level: a tag of a workspace the caller does not see as a workspace (a
    /// private one they reach only through a project role) never appears. Grouped by tag id:
    /// tags belong to one workspace.
    /// </summary>
    public Task<List<TagActionsDto>> ActionsByTagAsync(CancellationToken ct) => Once("tags", async () =>
    {
        if (!await _tagSchema.IsAvailableAsync(ct)) return new List<TagActionsDto>();
        var (workspaces, roleProjects) = await OwnScopeAsync();
        if (workspaces is { Count: 0 } && roleProjects.Count == 0) return new List<TagActionsDto>();

        var items = (await _db.ActionItems.AsNoTracking()
                .InDashboardScope(workspaces, roleProjects)
                .NarrowedTo(Narrowing)
                .Select(a => new { a.Id, a.WorkspaceId, a.Status, a.DueDate })
                .ToListAsync(ct))
            .ToDictionary(a => a.Id);
        if (items.Count == 0) return new List<TagActionsDto>();

        var links = (await _db.ActionItemTags.AsNoTracking()
                .Join(_db.Tags, l => l.TagId, t => t.Id, (l, t) => new { l.ActionItemId, t.Id, t.Name, t.WorkspaceId })
                .ToListAsync(ct))
            .Where(l => items.TryGetValue(l.ActionItemId, out var item) && item.WorkspaceId == l.WorkspaceId)
            .ToList();
        if (links.Count == 0) return new List<TagActionsDto>();

        var workspaceIds = links.Select(l => l.WorkspaceId).Distinct().ToList();
        var titles = await _db.Workspaces.AsNoTracking()
            .Where(w => workspaceIds.Contains(w.Id))
            .Select(w => new { w.Id, w.Title })
            .ToDictionaryAsync(w => w.Id, w => w.Title, ct);

        var today = Today;
        return links
            .GroupBy(l => l.Id)
            .Select(g =>
            {
                var tagged = g.Select(l => items[l.ActionItemId]).DistinctBy(i => i.Id).ToList();
                var first = g.First();
                return new TagActionsDto
                {
                    TagId = g.Key, Name = first.Name, WorkspaceId = first.WorkspaceId,
                    WorkspaceTitle = titles.GetValueOrDefault(first.WorkspaceId, string.Empty),
                    Total = tagged.Count,
                    Open = tagged.Count(i => ActionItemRules.IsOpen(i.Status)),
                    Completed = tagged.Count(i => i.Status == ActionStatus.Done),
                    Overdue = tagged.Count(i => ActionItemRules.IsOverdue(i.Status, i.DueDate, today)),
                };
            })
            .OrderByDescending(t => t.Total)
            .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.WorkspaceTitle, StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.TagId)
            .ToList();
    });

    /// <summary>
    /// The projects of the projects dashboard grouped by internal classification (WO-2026-11
    /// P-1) — only a live classification of the project's own workspace, read through its query
    /// filter; the rest are "Not classified" (listed last). Health counts come from the rows.
    /// </summary>
    public Task<List<ClassificationProjectsDto>> ProjectsByClassificationAsync(CancellationToken ct) =>
        Once("classifications", async () =>
        {
            var rows = (await ProjectsAsync(ct)).Projects;
            if (rows.Count == 0) return new List<ClassificationProjectsDto>();
            var rowIds = rows.Select(r => r.Id).ToHashSet();

            var links = (await _db.Projects.AsNoTracking()
                    .Where(p => p.InternalClassificationId != null)
                    .Select(p => new { p.Id, p.WorkspaceId, ClassificationId = p.InternalClassificationId!.Value })
                    .ToListAsync(ct))
                .Where(p => rowIds.Contains(p.Id))
                .ToDictionary(p => p.Id);
            var classIds = links.Values.Select(l => l.ClassificationId).Distinct().ToList();
            var classes = classIds.Count == 0
                ? new Dictionary<Guid, (string Name, bool IsActive, Guid WorkspaceId)>()
                : (await _db.WorkspaceProjectClassifications.AsNoTracking()   // query filter: live, private workspaces
                        .Where(c => classIds.Contains(c.Id))
                        .Select(c => new { c.Id, c.Name, c.IsActive, c.WorkspaceId })
                        .ToListAsync(ct))
                    .ToDictionary(c => c.Id, c => (c.Name, c.IsActive, c.WorkspaceId));

            Guid? ClassOf(ProjectRowDto row) =>
                links.TryGetValue(row.Id, out var link)
                && classes.TryGetValue(link.ClassificationId, out var c) && c.WorkspaceId == row.WorkspaceId
                    ? link.ClassificationId
                    : null;

            return rows
                .GroupBy(ClassOf)
                .Select(g =>
                {
                    var list = g.ToList();
                    var completed = list.Count(p => p.Health == ProjectRules.HealthCompleted);
                    var onTrack   = list.Count(p => p.Health == ProjectRules.HealthOnTrack);
                    var atRisk    = list.Count(p => p.Health == ProjectRules.HealthAtRisk);
                    var delayed   = list.Count(p => p.Health == ProjectRules.HealthDelayed);
                    var known     = g.Key is { } id ? classes[id] : default;
                    return new ClassificationProjectsDto
                    {
                        ClassificationId = g.Key,
                        Name = g.Key is null ? "Not classified" : known.Name,
                        IsActive = g.Key is null || known.IsActive,
                        WorkspaceId = g.Key is null ? null : known.WorkspaceId,
                        WorkspaceTitle = g.Key is null ? null : list[0].WorkspaceTitle,
                        Total = list.Count, Completed = completed, OnTrack = onTrack, AtRisk = atRisk, Delayed = delayed,
                        NotUnderWay = list.Count - completed - onTrack - atRisk - delayed,
                        ProjectIds = list.Select(p => p.Id).ToList(),
                    };
                })
                .OrderBy(g => g.ClassificationId is null ? 1 : 0)
                .ThenByDescending(g => g.Total)
                .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(g => g.WorkspaceTitle, StringComparer.OrdinalIgnoreCase)
                .ToList();
        });

    /// <summary>
    /// Active and On Hold projects in scope whose planned end is later than their baseline end,
    /// and the open milestones of those projects whose planned due date is later than theirs
    /// (<see cref="BaselineRules"/>), most days behind first.
    /// </summary>
    public Task<BehindBaselineData> BehindBaselineAsync(CancellationToken ct) => Once("baseline", async () =>
    {
        var underWay = (await ScopedProjectsAsync(ct)).Where(p => BaselineRules.IsUnderWay(p.Status)).ToList();
        if (underWay.Count == 0) return new BehindBaselineData();
        var byId = underWay.ToDictionary(p => p.Id);

        var projects = underWay
            .Where(p => BaselineRules.IsBehind(p.PlannedEndDate, p.BaselineEnd))
            .Select(p => new BaselineSlipProjectDto
            {
                Id = p.Id, Code = p.Code, Name = p.Name, WorkspaceId = p.WorkspaceId, WorkspaceTitle = p.WorkspaceTitle,
                Status = (int)p.Status, StatusLabel = p.Status.GetDescription(),
                BaselineEndDate = p.BaselineEnd!.Value, PlannedEndDate = p.PlannedEndDate,
                SlipDays = BaselineRules.SlipDays(p.PlannedEndDate, p.BaselineEnd)!.Value,
            })
            .OrderByDescending(p => p.SlipDays).ThenBy(p => p.PlannedEndDate).ThenBy(p => p.Code, StringComparer.Ordinal)
            .ToList();

        var milestones = (await _db.Milestones.AsNoTracking()   // query filter: the project's visibility
                .Where(m => m.BaselinePlannedDueDate != null)
                .Select(m => new { m.Id, m.MilestoneCode, m.Name, m.ProjectId, m.Status, m.PlannedDueDate, m.BaselinePlannedDueDate })
                .ToListAsync(ct))
            .Where(m => byId.ContainsKey(m.ProjectId)
                && BaselineRules.IsOpenMilestone(m.Status)
                && BaselineRules.IsBehind(m.PlannedDueDate, m.BaselinePlannedDueDate))
            .Select(m => new BaselineSlipMilestoneDto
            {
                Id = m.Id, Code = m.MilestoneCode, Name = m.Name, ProjectId = m.ProjectId,
                ProjectCode = byId[m.ProjectId].Code, ProjectName = byId[m.ProjectId].Name,
                Status = (int)m.Status, StatusLabel = m.Status.GetDescription(),
                BaselineDueDate = m.BaselinePlannedDueDate!.Value, PlannedDueDate = m.PlannedDueDate,
                SlipDays = BaselineRules.SlipDays(m.PlannedDueDate, m.BaselinePlannedDueDate)!.Value,
            })
            .OrderByDescending(m => m.SlipDays).ThenBy(m => m.PlannedDueDate).ThenBy(m => m.Code, StringComparer.Ordinal)
            .ToList();

        return new BehindBaselineData { Projects = projects, Milestones = milestones };
    });
}

/// <summary>
/// The server-set scope of an action-item list (WO-2026-11 D-2) — the same fields
/// <c>ActionItemsController</c> sets, plus a dashboard link on top. Shared by the Recent
/// widget and the scoped drill-down route, so a drill-down lists exactly what its figure counted.
/// </summary>
public static class WidgetScopeFilters
{
    /// <param name="mine">
    /// False: like <c>GET /api/action-items</c> — the resolver's workspaces plus the project-role
    /// projects. True: like <c>/my-actions</c> — the caller's assignments in any workspace.
    /// </param>
    public static async Task ApplyListScopeAsync(
        ActionItemFilterDto filter, string? userId, bool mine, DashboardNarrowing? narrowing, IWorkspaceAccessResolver access)
    {
        filter.IncludeDeleted    = false;
        filter.VisibleOrgUnitIds = null;

        var roleProjects = string.IsNullOrEmpty(userId) ? new List<Guid>() : await access.GetProjectRoleProjectIdsAsync(userId);
        if (mine)
        {
            filter.AssigneeId          = userId ?? string.Empty;
            filter.VisibleWorkspaceIds = null;
            filter.RoleProjectIds      = roleProjects;
        }
        else
        {
            filter.VisibleWorkspaceIds = string.IsNullOrEmpty(userId)
                ? new List<Guid>()
                : await access.GetVisibleWorkspaceIdsAsync(userId);
            filter.RoleProjectIds = roleProjects;
        }

        // A link only narrows: the linked workspaces within the ones already allowed, the
        // project-role projects within the link.
        if (narrowing is not null)
        {
            filter.VisibleWorkspaceIds = filter.VisibleWorkspaceIds is null
                ? narrowing.WorkspaceIds.ToList()
                : filter.VisibleWorkspaceIds.Intersect(narrowing.WorkspaceIds).ToList();
            filter.RoleProjectIds = roleProjects.Intersect(narrowing.ProjectIds).ToList();
        }
    }

    /// <summary>
    /// WO-2026-12 F-8, shared since W-2: a portfolio widget's list scope over <paramref name="data"/> (its portfolio, already
    /// narrowed by the context) — the filter's workspace is the office, not an item filter (taken off); the list covers
    /// what the widget covers; the condition returned keeps the items of <paramref name="data"/>'s projects and the
    /// standalone items of its kept workspaces (<see cref="DashboardContextRules.ItemPredicate"/>). Used by the
    /// <c>/items</c> drill-down and by <see cref="IWidgetSources.PortfolioItemsAsync"/>, so a list equals its figure.
    /// </summary>
    public static async Task<Expression<Func<ActionItem, bool>>> PortfolioItemScopeAsync(
        ActionItemFilterDto filter, string? userId, DashboardNarrowing? covered, IWorkspaceAccessResolver access, PortfolioData data,
        bool mine = false)
    {
        filter.WorkspaceId = null;
        await ApplyListScopeAsync(filter, userId, mine, covered, access);
        return DashboardContextRules.ItemPredicate(data.Projects.Select(p => p.Id).ToList(), data.StandaloneWorkspaceIds);
    }

    /// <summary>Both conditions (WO-2026-12 F-8: a staff measure and a portfolio widget's item scope), one parameter.</summary>
    public static Expression<Func<ActionItem, bool>> And(
        Expression<Func<ActionItem, bool>> left, Expression<Func<ActionItem, bool>> right)
    {
        var item = left.Parameters[0];
        var body = new ParameterSwap(right.Parameters[0], item).Visit(right.Body)!;
        return Expression.Lambda<Func<ActionItem, bool>>(Expression.AndAlso(left.Body, body), item);
    }

    private sealed class ParameterSwap(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }
}
