using ActionTracker.Application.Common.Extensions;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.Dashboards.Snapshots;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace ActionTracker.Application.Features.Dashboards.Portfolio;

/// <summary>
/// The portfolio row set of the executive widgets (WO-2026-12 F-6). Read through <see cref="IWidgetSources.PortfolioDataAsync"/>,
/// which computes it once per (scope, office, period) however many widgets read it.
/// </summary>
public interface IPortfolioSource
{
    /// <param name="covered">The widget's scope without the chosen workspace (null = not narrowed: today's scope).</param>
    /// <param name="office">The request's office choice (R1).</param>
    /// <param name="period">"In the period"; null = the current calendar quarter (R7).</param>
    /// <param name="filter">
    /// WO-2026-12 F-8: the dashboard context's department, project, type and RAG (null = none) — it only narrows. The
    /// department tabs and the project picker's options are worked out before it (<see cref="DashboardContextRules"/>).
    /// </param>
    Task<PortfolioData> ComputeAsync(
        DashboardNarrowing? covered, PortfolioOfficeChoice office, PortfolioPeriod? period, PortfolioFilter? filter,
        CancellationToken ct);
}

/// <summary>
/// Computes <see cref="PortfolioData"/> in one round of queries (no N+1):
/// <list type="number">
/// <item>the office (R1) and its scope (<see cref="IOfficeScopeService"/> — unseen = unavailable);</item>
/// <item>the projects: today's dashboard scope of the viewer (<see cref="DashboardScopeQueries.InDashboardScope(IQueryable{Domain.Entities.Project}, List{Guid}?, List{Guid})"/>,
/// inside the query filters), narrowed to the widget's links, ∩ the office scope (<see cref="OfficeActionRules.ProjectPredicate"/>) —
/// so a project the viewer cannot see contributes to no number;</item>
/// <item>their workspaces (titles, org units, thresholds), live classifications, milestones, action items (and the office's
/// standalone items), active risks, pending decisions and last submitted status updates, the office's org units and their
/// heads, one calendar per workspace.</item>
/// </list>
/// Health and % complete are <see cref="ProjectRules"/> over the same rows the Projects dashboard counts; stale, old and
/// overdue decisions are <see cref="StatusUpdateRules"/> / <see cref="DecisionRules"/>; everything new is <see cref="PortfolioRules"/>.
/// </summary>
public sealed class PortfolioSource : IPortfolioSource
{
    private readonly IAppDbContext _db;
    private readonly IWorkspaceAccessResolver _access;
    private readonly IOfficeScopeService _offices;
    private readonly IWorkCalendarService _calendars;
    private readonly PortfolioOptions _options;
    private readonly TimeProvider _clock;

    public PortfolioSource(
        IAppDbContext db, IWorkspaceAccessResolver access, IOfficeScopeService offices, IWorkCalendarService calendars,
        IOptions<PortfolioOptions> options, TimeProvider? clock = null)
    {
        _db        = db;
        _access    = access;
        _offices   = offices;
        _calendars = calendars;
        _options   = options.Value;
        _clock     = clock ?? TimeProvider.System;
    }

    /// <summary>The row set without a context filter (F-6).</summary>
    public Task<PortfolioData> ComputeAsync(
        DashboardNarrowing? covered, PortfolioOfficeChoice office, PortfolioPeriod? period, CancellationToken ct) =>
        ComputeAsync(covered, office, period, null, ct);

    public async Task<PortfolioData> ComputeAsync(
        DashboardNarrowing? covered, PortfolioOfficeChoice office, PortfolioPeriod? period, PortfolioFilter? filter,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(office);
        var now    = _clock.GetUtcNow().UtcDateTime;
        var today  = now.Date;
        var within = period ?? PortfolioPeriod.QuarterOf(today);
        var system = _options.EffectiveThresholds;
        var narrow = filter ?? PortfolioFilter.None;

        // Without an office nothing is available: a department or project asked for is answered like one that does not exist.
        PortfolioData Empty(string state, string message, PortfolioOfficeDto? officeDto = null) => new()
        {
            State = state, Message = message, Office = officeDto, AsOf = today, ComputedAt = now,
            PeriodFrom = within.From, PeriodTo = within.To,
            SystemAmberFromWorkingDays = system.AmberFromWorkingDays, SystemRedAboveWorkingDays = system.RedAboveWorkingDays,
            DecisionOldAfterDays = _options.EffectiveDecisionOldAfterDays,
            Filter = narrow,
            DepartmentAvailable = narrow.Department is null ? null : false,
            ProjectAvailable    = narrow.ProjectId is null ? null : false,
        };

        // ── 1. The office ───────────────────────────────────────────────────────
        var decision = await office.DecideAsync(ct);
        switch (decision.State)
        {
            case PortfolioStates.ChooseWorkspace: return Empty(decision.State, PortfolioStates.ChooseWorkspaceMessage);
            case PortfolioStates.NoWorkspace:     return Empty(decision.State, PortfolioStates.NoWorkspaceMessage);
            case PortfolioStates.WorkspaceUnavailable:   // W-1: a chosen workspace the dashboard does not offer
                return Empty(PortfolioStates.WorkspaceUnavailable, PortfolioStates.WorkspaceUnavailableMessage);
        }
        var scope = await _offices.ResolveAsync(decision.WorkspaceId!.Value, ct);
        if (scope is null)
            return Empty(PortfolioStates.WorkspaceUnavailable, PortfolioStates.WorkspaceUnavailableMessage);

        var officeRow = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()   // seen: ResolveAsync checked it
            .Where(w => w.Id == scope.OfficeWorkspaceId)
            .Select(w => new { w.Title })
            .FirstAsync(ct);
        var subtree = scope.OrgUnitIds.ToList();
        var units = scope.RootOrgUnitId is null
            ? new List<UnitRow>()
            : await _db.OrgUnits.AsNoTracking()   // query filter: live
                .Where(o => subtree.Contains(o.Id))
                .Select(o => new UnitRow(o.Id, o.Name, o.ParentId, o.HeadUserId))
                .ToListAsync(ct);
        var root = scope.RootOrgUnitId is { } rootId ? units.FirstOrDefault(u => u.Id == rootId) : null;
        var officeDto = new PortfolioOfficeDto
        {
            WorkspaceId = scope.OfficeWorkspaceId, Title = officeRow.Title, IsPinned = decision.IsPinned,
            OrgUnitId = root?.Id, OrgUnitName = root?.Name,
        };
        var departmentOfUnit = DepartmentMap(units, root?.Id);

        // ── 2. The projects ─────────────────────────────────────────────────────
        var userId = _db.CurrentUserId;
        var (workspaces, roleProjects) = string.IsNullOrEmpty(userId)
            ? (new List<Guid>(), new List<Guid>())
            : (await _access.GetVisibleWorkspaceIdsAsync(userId), await _access.GetProjectRoleProjectIdsAsync(userId));

        var projects = workspaces is { Count: 0 } && roleProjects.Count == 0
            ? new List<ProjectRow>()
            : await _db.Projects.AsNoTracking()   // query filters: live, private workspaces, project roles
                .InDashboardScope(workspaces, roleProjects)
                .NarrowedTo(covered)
                .Where(OfficeActionRules.ProjectPredicate(scope))
                .Select(ProjectRowOf)
                .ToListAsync(ct);
        var projectIds = projects.Select(p => p.Id).ToList();
        var byProject  = projects.ToDictionary(p => p.Id);

        // ── 3. What hangs off them ──────────────────────────────────────────────
        var scopeWorkspaces = scope.WorkspaceIds.ToList();
        var items = workspaces is { Count: 0 } && roleProjects.Count == 0
            ? new List<ItemRow>()
            : await _db.ActionItems.AsNoTracking()   // query filters: live, private workspaces, project roles
                .InDashboardScope(workspaces, roleProjects)
                .NarrowedTo(covered)
                .Where(a => (a.ProjectId != null && projectIds.Contains(a.ProjectId.Value))
                    || (a.ProjectId == null && scopeWorkspaces.Contains(a.WorkspaceId)))
                .Select(ItemRowOf)
                .ToListAsync(ct);

        var milestones = await MilestonesOfAsync(projectIds, ct);
        var risks      = await ActiveRisksOfAsync(projectIds, ct);
        var decisions  = await PendingDecisionsOfAsync(projectIds, ct);

        var updates = projectIds.Count == 0
            ? new List<UpdateRow>()
            : await _db.ProjectStatusUpdates.AsNoTracking()   // query filter: drafts are the author's; submitted only here
                .Where(u => u.Status == ProjectStatusUpdateStatus.Submitted && u.SubmittedAt != null
                    && projectIds.Contains(u.ProjectId))
                .Select(u => new UpdateRow(u.Id, u.ProjectId, u.SubmittedAt!.Value, u.ReportDate, u.HeadlineIssue, u.AskOfSponsor))
                .ToListAsync(ct);
        var lastUpdate = updates
            .GroupBy(u => u.ProjectId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(u => u.SubmittedAt).ThenByDescending(u => u.Id).First());

        var workspaceIds = projects.Select(p => p.WorkspaceId).Concat(items.Select(i => i.WorkspaceId)).Distinct().ToList();
        var workspaceRows = await WorkspacesAsync(workspaceIds, ct);   // only workspaces of rows the viewer sees

        var classIds = projects.Where(p => p.InternalClassificationId is not null)
            .Select(p => p.InternalClassificationId!.Value).Distinct().ToList();
        var classes = classIds.Count == 0
            ? new Dictionary<Guid, (string Name, Guid WorkspaceId)>()
            : (await _db.WorkspaceProjectClassifications.AsNoTracking()   // query filter: live, private workspaces
                    .Where(c => classIds.Contains(c.Id))
                    .Select(c => new { c.Id, c.Name, c.WorkspaceId })
                    .ToListAsync(ct))
                .ToDictionary(c => c.Id, c => (c.Name, c.WorkspaceId));

        var headIds = units.Where(u => (u.Id == root?.Id || u.ParentId == root?.Id) && u.HeadUserId is not null)
            .Select(u => u.HeadUserId!).Distinct().ToList();
        var heads = headIds.Count == 0
            ? new Dictionary<string, string>()
            : (await _db.Users.AsNoTracking()
                    .Where(u => headIds.Contains(u.Id))
                    .Select(u => new { u.Id, u.FirstName, u.LastName, u.DisplayName })
                    .ToListAsync(ct))
                .ToDictionary(u => u.Id,
                    u => string.IsNullOrWhiteSpace(u.DisplayName) ? $"{u.FirstName} {u.LastName}".Trim() : u.DisplayName!);

        var calendars = await CalendarsAsync(projects, ct);

        // ── 4. The rows ─────────────────────────────────────────────────────────
        Guid? DepartmentOfWorkspace(Guid workspaceId) =>
            PortfolioRules.DepartmentOf(null, workspaceRows.GetValueOrDefault(workspaceId)?.OrgUnitId, departmentOfUnit);
        Guid? DepartmentOfProject(ProjectRow p) =>
            PortfolioRules.DepartmentOf(p.OwnerOrgUnitId, workspaceRows.GetValueOrDefault(p.WorkspaceId)?.OrgUnitId, departmentOfUnit);
        var departmentNames = units.ToDictionary(u => u.Id, u => u.Name);

        var officeActions = items
            .Where(i => OfficeActionRules.IsOfficeAction(i.CreatedByUserId, i.WorkspaceId, i.ProjectId,
                i.ProjectId is { } pid && byProject.TryGetValue(pid, out var p) ? p.OwnerOrgUnitId : null, scope))
            .Select(i => new PortfolioOfficeActionRow
            {
                Id = i.Id, ProjectId = i.ProjectId, WorkspaceId = i.WorkspaceId,
                DepartmentId = i.ProjectId is { } pid && byProject.TryGetValue(pid, out var p)
                    ? DepartmentOfProject(p)
                    : DepartmentOfWorkspace(i.WorkspaceId),
                CreatedByUserId = i.CreatedByUserId ?? string.Empty, Status = (int)i.Status, DueDate = i.DueDate,
                CreatedAt = i.CreatedAt, IsOpen = ActionItemRules.IsOpen(i.Status),
                IsOverdue = ActionItemRules.IsOverdue(i.Status, i.DueDate, today),
                ActualEndDate = i.ActualEndDate, HasAssignee = i.HasAssignee,   // W-1
            })
            .OrderBy(a => a.DueDate).ThenBy(a => a.Id)
            .ToList();
        var officeByProject = officeActions.Where(a => a.ProjectId is not null).ToLookup(a => a.ProjectId!.Value);
        var itemsByProject  = items.Where(i => i.ProjectId is not null).ToLookup(i => i.ProjectId!.Value);
        var risksByProject  = risks.ToLookup(r => r.ProjectId);
        var decisionsByProject = decisions.ToLookup(d => d.ProjectId);

        var milestonesByProject = milestones.ToLookup(m => m.ProjectId);

        var milestoneRows = new List<PortfolioMilestoneRow>();
        var projectRows   = new List<PortfolioProjectRow>();
        foreach (var p in projects)
        {
            var isWorkingDay = calendars[p.WorkspaceId];
            var ws = workspaceRows.GetValueOrDefault(p.WorkspaceId);
            var thresholds = PortfolioRules.ThresholdsFor(ws?.Amber, ws?.Red, system);
            var usesWorkspace = ws?.Amber is not null && ws.Red is not null
                && PortfolioRules.ThresholdProblem(ws.Amber, ws.Red) is null;
            var department = DepartmentOfProject(p);

            var projectItems = itemsByProject[p.Id].ToList();
            var core = Core(p, milestonesByProject[p.Id], projectItems, isWorkingDay, thresholds, department, today);
            milestoneRows.AddRange(core.Milestones.Select(r => r.Row));

            var live = core.Live;
            var next = live
                .Where(r => BaselineRules.IsOpenMilestone(r.Data.Status) && !r.Data.IsGeneral)
                .OrderBy(r => r.Data.PlannedDueDate).ThenBy(r => r.Data.Code, StringComparer.Ordinal).ThenBy(r => r.Data.Id)
                .Select(r => r.Row)
                .FirstOrDefault();
            var pending = decisionsByProject[p.Id].ToList();
            var projectRisks = risksByProject[p.Id].ToList();
            var projectOffice = officeByProject[p.Id].ToList();
            var last = lastUpdate.GetValueOrDefault(p.Id);
            var classification = p.InternalClassificationId is { } cid && classes.TryGetValue(cid, out var c)
                                 && c.WorkspaceId == p.WorkspaceId
                ? (Id: (Guid?)cid, Name: c.Name)
                : (Id: (Guid?)null, Name: (string?)null);

            projectRows.Add(new PortfolioProjectRow
            {
                Id = p.Id, Code = p.Code, Name = p.Name, WorkspaceId = p.WorkspaceId, WorkspaceTitle = ws?.Title ?? string.Empty,
                ProjectType = (int)p.ProjectType, TypeLabel = p.ProjectType.GetDescription(),
                InternalClassificationId = classification.Id, InternalClassificationName = classification.Name,
                DepartmentId = department,
                DepartmentName = department is { } d ? departmentNames.GetValueOrDefault(d) : null,
                OwnerOrgUnitId = p.OwnerOrgUnitId,
                ProjectManagerUserId = p.ProjectManagerUserId, ProjectManagerName = $"{p.PmFirstName} {p.PmLastName}".Trim(),
                Status = (int)p.Status, StatusLabel = p.Status.GetDescription(),
                Priority = (int)p.Priority, PriorityLabel = p.Priority.GetDescription(),
                Health = core.Health, HealthLabel = ProjectRules.HealthLabel(core.Health),
                RagHealth = core.RagHealth, Rag = core.Rag,
                AmberFromWorkingDays = thresholds.AmberFromWorkingDays, RedAboveWorkingDays = thresholds.RedAboveWorkingDays,
                UsesWorkspaceThresholds = usesWorkspace,
                PercentComplete = core.PercentComplete,
                PlannedPercent = core.PlannedPercent,
                TimeCompletion = core.TimeCompletion,   // WO-2026-15 PC-1
                PlannedStartDate = p.PlannedStartDate, PlannedEndDate = p.PlannedEndDate, HasBaseline = core.HasBaseline,
                BaselineStartDate = p.BaselineStartDate, BaselineEndDate = p.BaselineEndDate, VarianceWorkingDays = core.Variance,
                ActualStartDate = p.ActualStartDate, ActualEndDate = p.ActualEndDate,
                FinishVarianceWorkingDays = PortfolioRules.FinishVarianceWorkingDays(isWorkingDay, p.Status, p.BaselineEndDate, p.ActualEndDate),
                NextMilestone = next is null ? null : new PortfolioNextMilestone
                {
                    Id = next.Id, Code = next.Code, Name = next.Name, PlannedDueDate = next.PlannedDueDate,
                    Forecast = next.Forecast!, ForecastLabel = next.ForecastLabel!, VarianceWorkingDays = next.VarianceWorkingDays,
                    IsGate = next.IsGate, IsKeyMilestone = next.IsKeyMilestone,
                },
                MilestonesTotal          = core.MilestonesTotal,
                MilestonesDone           = core.MilestonesDone,
                MilestonesLate           = core.MilestonesLate,
                MilestonesAtRisk         = live.Count(r => r.Row.Forecast == PortfolioRules.ForecastAtRisk),
                MilestonesDueSoon        = live.Count(r => PortfolioRules.IsDueSoon(r.Data.Status, r.Data.PlannedDueDate, today)),
                MilestonesDueInPeriod    = live.Count(r => PortfolioRules.IsDueIn(r.Data.Status, r.Data.PlannedDueDate, within)),
                MilestonesOnTimeInPeriod = live.Count(r => PortfolioRules.IsOnTimeIn(r.Data.Status, r.Data.PlannedDueDate,
                    r.Data.BaselineDueDate, r.Data.ActualCompletionDate, within)),
                Gates         = live.Count(r => r.Data.IsGate),
                KeyMilestones = live.Count(r => r.Data.IsKeyMilestone),
                ActionsOpen    = core.ActionsOpen,
                ActionsOverdue = core.ActionsOverdue,
                OfficeActionsOpen    = projectOffice.Count(a => a.IsOpen),
                OfficeActionsOverdue = projectOffice.Count(a => a.IsOverdue),
                ActiveRisks    = projectRisks.Count(r => r.Kind == RiskKind.Risk),
                ActiveIssues   = projectRisks.Count(r => r.Kind == RiskKind.Issue),
                ActiveCritical = projectRisks.Count(r => r.Rating == RiskRating.Critical),
                ActiveHigh     = projectRisks.Count(r => r.Rating == RiskRating.High),
                ActiveMedium   = projectRisks.Count(r => r.Rating == RiskRating.Medium),
                ActiveLow      = projectRisks.Count(r => r.Rating == RiskRating.Low),
                DecisionsPending = pending.Count,
                DecisionsOld     = pending.Count(x => DecisionRules.IsOld(x.Status, x.RaisedAt, today, _options.EffectiveDecisionOldAfterDays)),
                DecisionsOverdue = pending.Count(x => DecisionRules.IsOverdue(x.Status, x.NeededByDate, today)),
                OldestPendingDecisionDays = pending.Count == 0 ? null : pending.Max(x => DecisionRules.DaysPending(x.RaisedAt, today)),
                LastStatusUpdateAt = last?.SubmittedAt, LastReportDate = last?.ReportDate,
                HeadlineIssue = last?.HeadlineIssue, AskOfSponsor = last?.AskOfSponsor,
                DaysSinceStatusUpdate = last is null ? null : StatusUpdateRules.DaysSince(last.SubmittedAt, today),
                IsStale = StatusUpdateRules.IsStale(p.Status, last?.SubmittedAt, p.ActualStartDate, p.CreatedAt, today,
                    _options.EffectiveStaleAfterDays),
                Trend = PortfolioRules.TrendNone,
                // W-1: the risk.top-open order (score, due day, code), and the oldest pending decision.
                TopRisk = projectRisks
                    .OrderByDescending(r => r.Score).ThenBy(r => r.DueDate ?? DateTime.MaxValue)
                    .ThenBy(r => r.Code, StringComparer.Ordinal).ThenBy(r => r.Id)
                    .Select(r => new PortfolioRiskRef
                    {
                        Id = r.Id, Code = r.Code, Title = r.Title, Kind = r.Kind.ToString(),
                        RatingLabel = r.Rating.GetDescription(), Score = r.Score,
                    })
                    .FirstOrDefault(),
                OldestPendingDecision = pending
                    .OrderBy(x => x.RaisedAt).ThenBy(x => x.Code, StringComparer.Ordinal).ThenBy(x => x.Id)
                    .Select(x => new PortfolioDecisionRef { Id = x.Id, Code = x.Code, Title = x.Title, RaisedAt = x.RaisedAt })
                    .FirstOrDefault(),
            });
        }

        // ── 5. WO-2026-12 F-8: the context ─────────────────────────────────────
        // Tabs and availability come from every row the viewer sees, before the filter; then the filter narrows.
        var tabs = root is null
            ? new List<DepartmentTab>()
            : DashboardContextRules.Tabs(
                units.Where(u => u.ParentId == root.Id && u.Id != root.Id)
                    .OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ThenBy(u => u.Id)
                    .Select(u => (u.Id, u.Name)),
                officeRow.Title, projectRows.Select(p => p.DepartmentId));
        bool? departmentAvailable = narrow.Department is null ? null : DashboardContextRules.IsAvailable(narrow.Department, tabs);
        var beforeProject = departmentAvailable == false
            ? new List<PortfolioProjectRow>()
            : projectRows.Where(p => DashboardContextRules.MatchesBeforeProject(
                p.DepartmentId, (ProjectType)p.ProjectType, p.Rag, narrow)).ToList();
        bool? projectAvailable = narrow.ProjectId is null ? null : beforeProject.Any(p => p.Id == narrow.ProjectId);
        var nothing = departmentAvailable == false || projectAvailable == false;
        var kept = nothing
            ? new List<PortfolioProjectRow>()
            : beforeProject.Where(p => DashboardContextRules.Matches(
                p.Id, p.DepartmentId, (ProjectType)p.ProjectType, p.Rag, narrow)).ToList();
        var keptIds = kept.Select(p => p.Id).ToHashSet();
        var keptOffice = nothing
            ? new List<PortfolioOfficeActionRow>()
            : officeActions.Where(a => DashboardContextRules.ItemMatches(a.ProjectId, a.DepartmentId, narrow, keptIds)).ToList();
        var keptMilestones = milestoneRows.Where(m => keptIds.Contains(m.ProjectId)).ToList();

        // The workspaces whose standalone items the context keeps (the /items scope of a portfolio widget). Server-side
        // only: the office scope may name workspaces the viewer cannot see — the list's own visibility rules still apply.
        var standalone = new List<Guid>();
        if (!nothing && !narrow.NarrowsToProjects)
        {
            if (narrow.Department is null)
            {
                standalone = scopeWorkspaces;
            }
            else
            {
                var scopeUnits = await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()   // structural, like the office scope
                    .Where(w => scopeWorkspaces.Contains(w.Id))
                    .Select(w => new { w.Id, w.OrgUnitId })
                    .ToListAsync(ct);
                standalone = scopeUnits
                    .Where(w => narrow.Department.Matches(PortfolioRules.DepartmentOf(null, w.OrgUnitId, departmentOfUnit)))
                    .Select(w => w.Id)
                    .ToList();
            }
        }

        var orderedProjects = kept
            .OrderBy(r => r.Rag is null ? PortfolioRules.RagOrder.Length : Array.IndexOf(PortfolioRules.RagOrder, r.Rag))
            .ThenBy(r => r.PlannedEndDate)
            .ThenBy(r => r.Code, StringComparer.Ordinal)
            .ThenBy(r => r.Id)
            .ToList();
        var order = orderedProjects.Select((r, i) => (r.Id, i)).ToDictionary(x => x.Id, x => x.i);
        // Nothing available: no roll-up either — a unit's row would name a department that is no tab (hidden = unknown).
        var departments = root is null || nothing
            ? new List<PortfolioDepartmentRow>()
            : Departments(units, root, heads, officeRow.Title, orderedProjects, keptMilestones, keptOffice, today);
        if (narrow.Department is { } chosenDepartment)
            departments = departments.Where(d => chosenDepartment.Matches(d.Id)).ToList();

        return new PortfolioData
        {
            State = PortfolioStates.Ready,
            Message = root is null ? PortfolioStates.NoOrgUnitMessage : null,
            Office = officeDto, AsOf = today, ComputedAt = now, PeriodFrom = within.From, PeriodTo = within.To,
            SystemAmberFromWorkingDays = system.AmberFromWorkingDays, SystemRedAboveWorkingDays = system.RedAboveWorkingDays,
            DecisionOldAfterDays = _options.EffectiveDecisionOldAfterDays,
            Projects = orderedProjects,
            Departments = departments,
            Milestones = keptMilestones
                .OrderBy(m => order[m.ProjectId]).ThenBy(m => m.PlannedDueDate).ThenBy(m => m.Code, StringComparer.Ordinal).ThenBy(m => m.Id)
                .ToList(),
            OfficeActions = keptOffice,
            Filter = narrow,
            DepartmentTabs = tabs,
            DepartmentAvailable = departmentAvailable,
            ProjectAvailable = projectAvailable,
            ProjectOptions = beforeProject
                .OrderBy(p => p.Code, StringComparer.Ordinal).ThenBy(p => p.Id)
                .Select(p => new PortfolioProjectOption
                {
                    Id = p.Id, Code = p.Code, Name = p.Name, DepartmentId = p.DepartmentId, DepartmentName = p.DepartmentName,
                    Rag = p.Rag,
                })
                .ToList(),
            StandaloneWorkspaceIds = standalone,
        };
    }

    // ── The weekly snapshot (WO-2026-12 F-7) ────────────────────────────────────

    /// <summary>Why the snapshot entry point refused to run.</summary>
    internal const string SystemContextOnlyMessage =
        "The portfolio snapshot runs only as a background job without a signed-in user.";

    /// <summary>
    /// The snapshot job's entry point (F-7): the figures of <b>every</b> live Active or On Hold project
    /// (<see cref="SnapshotRules.RecordedPredicate"/>), computed by the same per-project rule as the row set
    /// (<see cref="Core"/>) on today's UTC date. <b>Internal</b> — no controller (another assembly) can call it —
    /// and refused unless it runs as a background job without a signed-in user (<paramref name="context"/>
    /// outside an HTTP request and no current user), because the query filters are then unrestricted by design:
    /// private workspaces included. Its only caller is <see cref="Snapshots.PortfolioSnapshotJobHandler"/>.
    /// </summary>
    internal async Task<PortfolioSnapshotFigures> ComputeSnapshotFiguresAsync(IBackgroundContext context, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!context.IsBackground || !string.IsNullOrEmpty(_db.CurrentUserId))
            throw new PortfolioSnapshotContextException(SystemContextOnlyMessage);

        var now    = _clock.GetUtcNow().UtcDateTime;
        var today  = now.Date;
        var system = _options.EffectiveThresholds;

        var projects = await _db.Projects.AsNoTracking()   // query filter: live (system context: every workspace)
            .Where(SnapshotRules.RecordedPredicate())
            .Select(ProjectRowOf)
            .ToListAsync(ct);
        var projectIds = projects.Select(p => p.Id).ToList();

        var items = projectIds.Count == 0
            ? new List<ItemRow>()
            : await _db.ActionItems.AsNoTracking()   // query filter: live
                .Where(a => a.ProjectId != null && projectIds.Contains(a.ProjectId.Value))
                .Select(ItemRowOf)
                .ToListAsync(ct);
        var milestones    = await MilestonesOfAsync(projectIds, ct);
        var risks         = await ActiveRisksOfAsync(projectIds, ct);
        var decisions     = await PendingDecisionsOfAsync(projectIds, ct);
        var workspaceRows = await WorkspacesAsync(projects.Select(p => p.WorkspaceId).Distinct().ToList(), ct);
        var calendars     = await CalendarsAsync(projects, ct);

        var itemsByProject      = items.Where(i => i.ProjectId is not null).ToLookup(i => i.ProjectId!.Value);
        var milestonesByProject = milestones.ToLookup(m => m.ProjectId);
        var risksByProject      = risks.ToLookup(r => r.ProjectId);
        var decisionsByProject  = decisions.ToLookup(d => d.ProjectId);

        var figures = projects
            .Select(p =>
            {
                var ws = workspaceRows.GetValueOrDefault(p.WorkspaceId);
                var core = Core(p, milestonesByProject[p.Id], itemsByProject[p.Id].ToList(), calendars[p.WorkspaceId],
                    PortfolioRules.ThresholdsFor(ws?.Amber, ws?.Red, system), department: null, today);
                return new ProjectSnapshotFigures(
                    p.Id, core.PercentComplete, core.PlannedPercent, core.Rag, p.PlannedEndDate, core.Variance,
                    core.ActionsOpen, core.ActionsOverdue,
                    risksByProject[p.Id].Count(r => SnapshotRules.IsHighOrAbove(r.Rating)),
                    decisionsByProject[p.Id].Count(),
                    core.MilestonesTotal, core.MilestonesDone, core.MilestonesLate);
            })
            .OrderBy(f => f.ProjectId)
            .ToList();
        return new PortfolioSnapshotFigures(now, figures);
    }

    // ── Shared by the row set and the snapshot ──────────────────────────────────

    private static readonly System.Linq.Expressions.Expression<Func<Domain.Entities.Project, ProjectRow>> ProjectRowOf =
        p => new ProjectRow
        {
            Id = p.Id, Code = p.ProjectCode, Name = p.Name, WorkspaceId = p.WorkspaceId, Status = p.Status,
            ProjectType = p.ProjectType, Priority = p.Priority, InternalClassificationId = p.InternalClassificationId,
            OwnerOrgUnitId = p.OwnerOrgUnitId, ProjectManagerUserId = p.ProjectManagerUserId,
            PmFirstName = p.ProjectManager.FirstName, PmLastName = p.ProjectManager.LastName,
            PlannedStartDate = p.PlannedStartDate, PlannedEndDate = p.PlannedEndDate,
            BaselineStartDate = p.BaselinePlannedStartDate, BaselineEndDate = p.BaselinePlannedEndDate,
            ActualStartDate = p.ActualStartDate, ActualEndDate = p.ActualEndDate, CreatedAt = p.CreatedAt,
        };

    private static readonly System.Linq.Expressions.Expression<Func<Domain.Entities.ActionItem, ItemRow>> ItemRowOf =
        a => new ItemRow(a.Id, a.ProjectId, a.WorkspaceId, a.Status, a.DueDate, a.CreatedAt, a.CreatedByUserId,
            a.ActualEndDate, a.Assignees.Any());

    private async Task<List<MilestoneData>> MilestonesOfAsync(List<Guid> projectIds, CancellationToken ct) =>
        projectIds.Count == 0
            ? new List<MilestoneData>()
            : await _db.Milestones.AsNoTracking()   // query filter: live, the project's visibility
                .Where(m => projectIds.Contains(m.ProjectId))
                .Select(m => new MilestoneData
                {
                    Id = m.Id, Code = m.MilestoneCode, Name = m.Name, ProjectId = m.ProjectId, Status = m.Status,
                    Completion = m.CompletionPercentage, PlannedStartDate = m.PlannedStartDate, PlannedDueDate = m.PlannedDueDate,
                    BaselineStartDate = m.BaselinePlannedStartDate, BaselineDueDate = m.BaselinePlannedDueDate,
                    ActualCompletionDate = m.ActualCompletionDate, IsGate = m.IsGate, IsKeyMilestone = m.IsKeyMilestone,
                    IsGeneral = m.IsGeneral,
                })
                .ToListAsync(ct);

    /// <summary>Joined to live projects by the caller: a deleted project's risks never count (F-1 found they stay live).</summary>
    private async Task<List<RiskRow>> ActiveRisksOfAsync(List<Guid> projectIds, CancellationToken ct) =>
        projectIds.Count == 0
            ? new List<RiskRow>()
            : await _db.ProjectRisks.AsNoTracking()
                .Where(RiskRules.ActivePredicate())
                .Where(r => projectIds.Contains(r.ProjectId))
                .Select(r => new RiskRow(r.ProjectId, r.Kind, r.RiskRating, r.Id, r.RiskCode, r.Title, r.RiskScore, r.DueDate))
                .ToListAsync(ct);

    private async Task<List<DecisionRow>> PendingDecisionsOfAsync(List<Guid> projectIds, CancellationToken ct) =>
        projectIds.Count == 0
            ? new List<DecisionRow>()
            : await _db.ProjectDecisions.AsNoTracking()   // query filter: live, the project's visibility
                .Where(d => d.Status == ProjectDecisionStatus.Pending && projectIds.Contains(d.ProjectId))
                .Select(d => new DecisionRow(d.ProjectId, d.Status, d.RaisedAt, d.NeededByDate, d.Id, d.DecisionCode, d.Title))
                .ToListAsync(ct);

    /// <summary>Titles, org units and thresholds of the given workspaces — callers pass only workspaces of rows they may read.</summary>
    private async Task<Dictionary<Guid, WorkspaceRow>> WorkspacesAsync(List<Guid> workspaceIds, CancellationToken ct) =>
        workspaceIds.Count == 0
            ? new Dictionary<Guid, WorkspaceRow>()
            : await _db.Workspaces.IgnoreQueryFilters().AsNoTracking()
                .Where(w => workspaceIds.Contains(w.Id))
                .Select(w => new WorkspaceRow(w.Id, w.Title, w.OrgUnitId, w.HealthAmberFromWorkingDays, w.HealthRedAboveWorkingDays))
                .ToDictionaryAsync(w => w.Id, ct);

    /// <summary>One calendar per workspace of the projects (each project counts working days by its own workspace's calendar).</summary>
    private async Task<Dictionary<Guid, Func<DateOnly, bool>>> CalendarsAsync(IEnumerable<ProjectRow> projects, CancellationToken ct)
    {
        var calendars = new Dictionary<Guid, Func<DateOnly, bool>>();
        foreach (var workspaceId in projects.Select(p => p.WorkspaceId).Distinct())
            calendars[workspaceId] = (await _calendars.GetForWorkspaceAsync(workspaceId, ct)).IsWorkingDay;
        return calendars;
    }

    /// <summary>
    /// The figures of one project both the row set and the weekly snapshot carry: its milestones with their
    /// forecasts, health and RAG, variance, % complete and planned %, the milestone and action counts. One
    /// place, so a snapshot holds exactly what the live row showed that day.
    /// </summary>
    private static CoreFigures Core(
        ProjectRow p, IEnumerable<MilestoneData> milestones, IReadOnlyCollection<ItemRow> items,
        Func<DateOnly, bool> isWorkingDay, HealthThresholds thresholds, Guid? department, DateTime today)
    {
        var hasBaseline = p.BaselineEndDate is not null;
        var rows = milestones.Select(m =>
        {
            var variance = PortfolioRules.VarianceWorkingDays(isWorkingDay, m.BaselineDueDate, m.PlannedDueDate);
            var forecast = PortfolioRules.MilestoneForecastStatus(m.Status, m.PlannedDueDate, m.BaselineDueDate,
                m.ActualCompletionDate, hasBaseline, variance, thresholds, today);
            return (Data: m, Row: new PortfolioMilestoneRow
            {
                Id = m.Id, Code = m.Code, Name = m.Name, ProjectId = m.ProjectId, DepartmentId = department,
                Status = (int)m.Status, StatusLabel = m.Status.GetDescription(), Completion = m.Completion,
                PlannedStartDate = m.PlannedStartDate, PlannedDueDate = m.PlannedDueDate,
                BaselineStartDate = m.BaselineStartDate, BaselineDueDate = m.BaselineDueDate,
                ActualCompletionDate = m.ActualCompletionDate, VarianceWorkingDays = variance,
                Forecast = forecast, ForecastLabel = forecast is null ? null : PortfolioRules.ForecastLabel(forecast, variance),
                IsGate = m.IsGate, IsKeyMilestone = m.IsKeyMilestone, IsGeneral = m.IsGeneral,
            });
        }).ToList();

        var live = rows.Where(r => r.Data.Status != MilestoneStatus.Cancelled).ToList();
        var done    = items.Count(i => i.Status == ActionStatus.Done);
        var overdue = items.Count(i => ActionItemRules.IsOverdue(i.Status, i.DueDate, today));
        var late    = live.Count(r => ProjectRules.IsMilestoneLate(r.Data.Status, r.Data.PlannedDueDate, today));
        var health    = ProjectRules.Health(p.Status, p.PlannedEndDate, overdue, late, today);
        var ragHealth = PortfolioRules.RagHealth(p.Status, p.PlannedEndDate, overdue, late, today);
        var variance  = PortfolioRules.VarianceWorkingDays(isWorkingDay, p.BaselineEndDate, p.PlannedEndDate);

        return new CoreFigures
        {
            Milestones = rows, Live = live, HasBaseline = hasBaseline,
            Health = health, RagHealth = ragHealth, Variance = variance,
            Rag = PortfolioRules.Rag(p.Status, ragHealth, variance, thresholds),
            PercentComplete = ProjectRules.Progress(p.Status, items.Count, done, live.Select(r => r.Data.Completion).ToList()),
            TimeCompletion  = ProjectRules.TimeCompletion(p.Status, isWorkingDay, today, p.PlannedStartDate, p.PlannedEndDate),
            PlannedPercent = hasBaseline
                ? PortfolioRules.PlannedPercent(isWorkingDay, today,
                    live.Where(r => r.Data.BaselineDueDate is not null)
                        .Select(r => (r.Data.BaselineStartDate, r.Data.BaselineDueDate!.Value)).ToList(),
                    p.BaselineStartDate, p.BaselineEndDate)
                : null,
            MilestonesTotal = live.Count,
            MilestonesDone  = live.Count(r => r.Data.Status == MilestoneStatus.Completed),
            MilestonesLate  = live.Count(r => PortfolioRules.IsLateForecast(r.Row.Forecast)),
            ActionsOpen     = items.Count(i => ActionItemRules.IsOpen(i.Status)),
            ActionsOverdue  = overdue,
        };
    }

    private sealed class CoreFigures
    {
        public List<(MilestoneData Data, PortfolioMilestoneRow Row)> Milestones { get; init; } = new();
        public List<(MilestoneData Data, PortfolioMilestoneRow Row)> Live { get; init; } = new();
        public bool HasBaseline { get; init; }
        public string Health { get; init; } = string.Empty;
        public string? RagHealth { get; init; }
        public string? Rag { get; init; }
        public int? Variance { get; init; }
        public decimal PercentComplete { get; init; }
        public decimal TimeCompletion { get; init; }
        public decimal? PlannedPercent { get; init; }
        public int MilestonesTotal { get; init; }
        public int MilestonesDone { get; init; }
        public int MilestonesLate { get; init; }
        public int ActionsOpen { get; init; }
        public int ActionsOverdue { get; init; }
    }

    /// <summary>
    /// Every unit of the subtree → its department: the root's child on the way up (null for the root itself).
    /// A unit whose chain does not reach the root (a deleted unit in between) is left out: its projects go to "Other".
    /// </summary>
    private static Dictionary<Guid, Guid?> DepartmentMap(IReadOnlyCollection<UnitRow> units, Guid? rootId)
    {
        var map = new Dictionary<Guid, Guid?>();
        if (rootId is not { } root) return map;
        var parents = units.ToDictionary(u => u.Id, u => u.ParentId);
        foreach (var unit in units)
        {
            if (unit.Id == root) { map[unit.Id] = null; continue; }
            var current = unit.Id;
            for (var hops = 0; hops <= units.Count; hops++)
            {
                if (!parents.TryGetValue(current, out var parent) || parent is null) break;
                if (parent == root) { map[unit.Id] = current; break; }
                current = parent.Value;
            }
        }
        return map;
    }

    /// <summary>
    /// The department roll-up (AM-1): every direct child of the root by name, then "Other" (named after the office
    /// workspace) when anything falls there. Project figures count Active and On Hold projects; office actions all.
    /// </summary>
    private static List<PortfolioDepartmentRow> Departments(
        IReadOnlyCollection<UnitRow> units, UnitRow root, IReadOnlyDictionary<string, string> heads, string officeTitle,
        IReadOnlyCollection<PortfolioProjectRow> projects, IReadOnlyCollection<PortfolioMilestoneRow> milestones,
        IReadOnlyCollection<PortfolioOfficeActionRow> officeActions, DateTime today)
    {
        PortfolioDepartmentRow Row(Guid? id, string name, string? headUserId)
        {
            var all = projects.Where(p => p.DepartmentId == id).ToList();
            var underWay = all.Where(p => p.Rag is not null).ToList();
            var underWayIds = underWay.Select(p => p.Id).ToHashSet();
            var ms = milestones.Where(m => underWayIds.Contains(m.ProjectId)).ToList();
            var office = officeActions.Where(a => a.DepartmentId == id).ToList();
            var planned = underWay.Where(p => p.PlannedPercent is not null).Select(p => p.PlannedPercent!.Value).ToList();
            return new PortfolioDepartmentRow
            {
                Id = id, Name = name, HeadUserId = headUserId,
                HeadName = headUserId is not null ? heads.GetValueOrDefault(headUserId) : null,
                ProjectCount = all.Count, UnderWayCount = underWay.Count,
                StrategicCount   = underWay.Count(p => p.ProjectType == (int)ProjectType.Strategic),
                OperationalCount = underWay.Count(p => p.ProjectType == (int)ProjectType.Operational),
                RagRed   = underWay.Count(p => p.Rag == PortfolioRules.RagRed),
                RagAmber = underWay.Count(p => p.Rag == PortfolioRules.RagAmber),
                RagGreen = underWay.Count(p => p.Rag == PortfolioRules.RagGreen),
                MeanPercentComplete = underWay.Count == 0 ? null : Math.Round(underWay.Average(p => p.PercentComplete), 1),
                MeanPlannedPercent  = planned.Count == 0 ? null : Math.Round(planned.Average(), 1),
                MilestonesDueSoon = ms.Count(m => PortfolioRules.IsDueSoon((MilestoneStatus)m.Status, m.PlannedDueDate, today)),
                MilestonesOverdue = ms.Count(m => m.Forecast == PortfolioRules.ForecastOverdue),
                OfficeActionsOpen    = office.Count(a => a.IsOpen),
                OfficeActionsOverdue = office.Count(a => a.IsOverdue),
                Trend = PortfolioRules.TrendNone,
            };
        }

        var rows = units
            .Where(u => u.ParentId == root.Id && u.Id != root.Id)
            .OrderBy(u => u.Name, StringComparer.OrdinalIgnoreCase).ThenBy(u => u.Id)
            .Select(u => Row(u.Id, u.Name, u.HeadUserId))
            .ToList();
        var other = Row(null, officeTitle, root.HeadUserId);
        if (other.ProjectCount > 0 || officeActions.Any(a => a.DepartmentId is null))
            rows.Add(other);
        return rows;
    }

    private sealed record UnitRow(Guid Id, string Name, Guid? ParentId, string? HeadUserId);
    private sealed record WorkspaceRow(Guid Id, string Title, Guid? OrgUnitId, int? Amber, int? Red);
    private sealed record ItemRow(
        Guid Id, Guid? ProjectId, Guid WorkspaceId, ActionStatus Status, DateTime DueDate, DateTime CreatedAt, string? CreatedByUserId,
        DateTime? ActualEndDate, bool HasAssignee);
    private sealed record RiskRow(
        Guid ProjectId, RiskKind Kind, RiskRating Rating, Guid Id, string Code, string Title, int Score, DateTime? DueDate);
    private sealed record DecisionRow(
        Guid ProjectId, ProjectDecisionStatus Status, DateTime RaisedAt, DateTime? NeededByDate, Guid Id, string Code, string Title);
    private sealed record UpdateRow(
        Guid Id, Guid ProjectId, DateTime SubmittedAt, DateTime ReportDate, string? HeadlineIssue, string? AskOfSponsor);

    private sealed class ProjectRow
    {
        public Guid Id { get; init; }
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public Guid WorkspaceId { get; init; }
        public ProjectStatus Status { get; init; }
        public ProjectType ProjectType { get; init; }
        public ActionPriority Priority { get; init; }
        public Guid? InternalClassificationId { get; init; }
        public Guid? OwnerOrgUnitId { get; init; }
        public string ProjectManagerUserId { get; init; } = string.Empty;
        public string? PmFirstName { get; init; }
        public string? PmLastName { get; init; }
        public DateTime PlannedStartDate { get; init; }
        public DateTime PlannedEndDate { get; init; }
        public DateTime? BaselineStartDate { get; init; }
        public DateTime? BaselineEndDate { get; init; }
        public DateTime? ActualStartDate { get; init; }
        public DateTime? ActualEndDate { get; init; }
        public DateTime CreatedAt { get; init; }
    }

    private sealed class MilestoneData
    {
        public Guid Id { get; init; }
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public Guid ProjectId { get; init; }
        public MilestoneStatus Status { get; init; }
        public decimal Completion { get; init; }
        public DateTime PlannedStartDate { get; init; }
        public DateTime PlannedDueDate { get; init; }
        public DateTime? BaselineStartDate { get; init; }
        public DateTime? BaselineDueDate { get; init; }
        public DateTime? ActualCompletionDate { get; init; }
        public bool IsGate { get; init; }
        public bool IsKeyMilestone { get; init; }
        public bool IsGeneral { get; init; }
    }
}
