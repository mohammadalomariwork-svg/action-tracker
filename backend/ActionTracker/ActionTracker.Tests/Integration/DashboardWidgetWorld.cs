using ActionTracker.Application.Permissions;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DashboardEntity = ActionTracker.Domain.Entities.Dashboard;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-2 integration world: three workspaces, projects, milestones, action items,
/// tags, risks, a classification and two strategic plans, and one person per kind of user —
/// Admin, a workspace admin, a plain member, a lead PM of a project in a workspace they do not
/// belong to, a project-only person in a private workspace, and Strategy Editors inside and
/// outside a plan's subtree. Every name carries a per-world suffix so worlds never collide.
/// <para>WO-2026-15 DB-2: the workspaces' strategic plans (ST-1 links) — A → Plan X, B → Plan Y, the private P → Plan Z
/// (an org unit of its own, so only a viewer whose strategic scope holds it could ever see it).</para>
/// </summary>
public abstract class DashboardWidgetTestBase : DashboardsIntegrationTestBase
{
    protected DashboardWidgetTestBase(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    protected sealed class World
    {
        public string Suffix = "";
        public Guid A, B, P;                         // A public (members), B public (nobody), P private
        public Guid ProjA, ProjA2, ProjB, ProjP;
        public Guid TagA, PlanX, PlanY, PlanZ, OrgX1, OrgY;
        public string PlanZName = "";                 // the plan linked to the private workspace P only (DB-2)
        public Guid KpiX, KpiY, KpiZ;
        public Session Admin = null!, WsAdmin = null!, Member = null!, LeadPm = null!, ProjectOnly = null!;
        public Session SeIn = null!, SeOut = null!, RefA = null!, PMember = null!;
        public string SiblingTitle = "";              // an item of the private workspace P
    }

    /// <summary>
    /// Every key with a data provider that existed before WO-2026-12 W-1 — the widgets that slice today's endpoints. With
    /// <see cref="PortfolioKeys"/> they are the whole catalogue.
    /// </summary>
    protected static readonly string[] ProviderKeys =
    [
        "actions.stats", "actions.summary", "actions.status", "actions.created-vs-completed", "actions.by-priority",
        "actions.by-due", "actions.by-age", "actions.by-workspace", "actions.my-actions", "actions.recent", "actions.by-tag",
        "staff.team-activity", "staff.workload", "staff.on-time-ranking", "staff.overdue-by-person", "staff.scorecard",
        "projects.stats", "projects.health", "projects.status", "projects.type-split", "projects.progress-bands",
        "projects.health-by-workspace", "projects.attention", "projects.milestones", "projects.by-classification",
        "projects.portfolio", "projects.behind-baseline",
        "strategy.stats", "strategy.kpi-health", "strategy.objectives-ranked", "strategy.kpis-weakest", "strategy.projects", "strategy.plans",
        "risks.by-rating", "risks.top-open",
    ];

    /// <summary>
    /// WO-2026-12 W-1: the portfolio widgets (IPortfolioWidgetProvider) — the F-6 row set of one office. They have no
    /// endpoint of before to compare with, the F-8 context values narrow them, and they read gates and risk kinds.
    /// </summary>
    protected static readonly string[] PortfolioKeys =
        [.. PortfolioFigureChecks.Keys, .. DepartmentViewFigureChecks.Keys, .. ProjectFigureChecks.Keys,   // W-1, W-2, W-3: the same row set
         .. OfficeTrackerFigureChecks.Keys,   // WO-2026-12 W-4: the office actions of the same office
         .. RoadmapFigureChecks.Keys];   // WO-2026-12 W-5: the roadmap of the same row set

    protected async Task<World> BuildWorldAsync()
    {
        var n = Unique();
        var w = new World { Suffix = n };
        w.Admin       = await SignInAsync($"d2.admin.{n}", AppRoles.Admin);
        w.WsAdmin     = await SignInAsync($"d2.wsadmin.{n}", AppRoles.WorkspaceAdmin);
        w.Member      = await SignInAsync($"d2.member.{n}", AppRoles.TeamMember);
        w.LeadPm      = await SignInAsync($"d2.leadpm.{n}", AppRoles.ProjectManager);
        w.ProjectOnly = await SignInAsync($"d2.ponly.{n}", AppRoles.TeamMember);
        w.SeIn        = await SignInAsync($"d2.sein.{n}", AppRoles.StrategyEditor);
        w.SeOut       = await SignInAsync($"d2.seout.{n}", AppRoles.StrategyEditor);
        w.RefA        = await SignInAsync($"d2.refa.{n}", AppRoles.WorkspaceAdmin);   // member of A only — the "only A" reference
        w.PMember     = await SignInAsync($"d2.pmember.{n}", AppRoles.TeamMember);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var today = DateTime.UtcNow.Date;
        var year = today.Year;

        // ── Org units and strategy ─────────────────────────────────────────
        var root = new OrgUnit { Id = Guid.NewGuid(), Name = $"Root {n}", Level = 1, CreatedAt = DateTime.UtcNow };
        var x    = new OrgUnit { Id = Guid.NewGuid(), Name = $"X {n}", Level = 2, ParentId = root.Id, CreatedAt = DateTime.UtcNow };
        var x1   = new OrgUnit { Id = Guid.NewGuid(), Name = $"X1 {n}", Level = 3, ParentId = x.Id, CreatedAt = DateTime.UtcNow };
        var y    = new OrgUnit { Id = Guid.NewGuid(), Name = $"Y {n}", Level = 2, ParentId = root.Id, CreatedAt = DateTime.UtcNow };
        // A unit of its own, outside the world's tree (the tree's shape is what other tests build on).
        var z    = new OrgUnit { Id = Guid.NewGuid(), Name = $"Z {n}", Level = 1, CreatedAt = DateTime.UtcNow };
        db.OrgUnits.AddRange(root, x, x1, y, z);
        w.OrgX1 = x1.Id; w.OrgY = y.Id;

        var planX = new StrategicPlan { Id = Guid.NewGuid(), Name = $"Plan X {n}", OrgUnitId = x.Id, Status = StrategicPlanStatus.Approved, StartYear = year, DurationYears = 3 };
        var planY = new StrategicPlan { Id = Guid.NewGuid(), Name = $"Plan Y {n}", OrgUnitId = y.Id, Status = StrategicPlanStatus.Approved, StartYear = year, DurationYears = 3 };
        var planZ = new StrategicPlan { Id = Guid.NewGuid(), Name = $"Plan Zeta {n}", OrgUnitId = z.Id, Status = StrategicPlanStatus.Approved, StartYear = year, DurationYears = 3 };
        db.StrategicPlans.AddRange(planX, planY, planZ);
        w.PlanX = planX.Id; w.PlanY = planY.Id; w.PlanZ = planZ.Id; w.PlanZName = planZ.Name;
        var objX = new StrategicObjective { Id = Guid.NewGuid(), ObjectiveCode = $"SO-X-{n}", Statement = $"Grow {n}", OrgUnitId = x1.Id, StrategicPlanId = planX.Id };
        var objY = new StrategicObjective { Id = Guid.NewGuid(), ObjectiveCode = $"SO-Y-{n}", Statement = $"Keep {n}", OrgUnitId = y.Id, StrategicPlanId = planY.Id };
        var objZ = new StrategicObjective { Id = Guid.NewGuid(), ObjectiveCode = $"SO-Z-{n}", Statement = $"Hide {n}", OrgUnitId = z.Id, StrategicPlanId = planZ.Id };
        db.StrategicObjectives.AddRange(objX, objY, objZ);
        var kpiX = new Kpi { Id = Guid.NewGuid(), KpiNumber = 1, Name = $"KPI X {n}", StrategicObjectiveId = objX.Id, Period = MeasurementPeriod.Quarterly };
        var kpiY = new Kpi { Id = Guid.NewGuid(), KpiNumber = 1, Name = $"KPI Y {n}", StrategicObjectiveId = objY.Id, Period = MeasurementPeriod.Yearly };
        var kpiZ = new Kpi { Id = Guid.NewGuid(), KpiNumber = 1, Name = $"KPI Z {n}", StrategicObjectiveId = objZ.Id, Period = MeasurementPeriod.Yearly };
        db.Kpis.AddRange(kpiX, kpiY, kpiZ);
        w.KpiX = kpiX.Id; w.KpiY = kpiY.Id; w.KpiZ = kpiZ.Id;
        var targetX = new KpiTarget { Id = Guid.NewGuid(), KpiId = kpiX.Id, Year = year, Month = 3, Target = 100, Direction = KpiDirection.HigherIsBetter };
        db.KpiTargets.Add(targetX);
        db.KpiActuals.Add(new KpiActual { Id = Guid.NewGuid(), KpiTargetId = targetX.Id, Year = year, ActualValue = 80, Status = KpiActualStatus.Approved });

        foreach (var (session, unit) in new[] { (w.SeIn, x1.Id), (w.SeOut, y.Id) })
            (await db.Users.SingleAsync(u => u.Id == session.UserId)).OrgUnitId = unit;

        // ── Workspaces ─────────────────────────────────────────────────────
        Workspace Ws(string title, bool isPrivate, string[] admins, string[] members)
        {
            var ws = new Workspace { Id = Guid.NewGuid(), Title = $"{title} {n}", OrganizationUnit = "D2", IsPrivate = isPrivate, CreatedAt = DateTime.UtcNow };
            foreach (var a in admins) ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = ws.Id, AdminUserId = a, AdminUserName = a });
            foreach (var m in members) ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = m, UserName = m });
            db.Workspaces.Add(ws);
            return ws;
        }
        w.A = Ws("Alpha", false, [w.WsAdmin.UserId], [w.Member.UserId, w.RefA.UserId]).Id;
        w.B = Ws("Beta", false, [], []).Id;
        w.P = Ws("Vault", true, [], [w.PMember.UserId]).Id;

        // WO-2026-15 ST-1 links, read by DB-2 only through WorkspaceStrategyLinks.
        foreach (var (ws, plan) in new[] { (w.A, planX.Id), (w.B, planY.Id), (w.P, planZ.Id) })
            db.WorkspaceStrategicPlans.Add(new WorkspaceStrategicPlan { WorkspaceId = ws, StrategicPlanId = plan, LinkedAt = DateTime.UtcNow });

        var capital = new WorkspaceProjectClassification
        {
            Id = Guid.NewGuid(), WorkspaceId = w.A, Name = $"Capital {n}", NormalizedName = $"CAPITAL {n}".ToUpperInvariant(), SortOrder = 1,
        };
        db.WorkspaceProjectClassifications.Add(capital);

        // ── Projects and milestones ────────────────────────────────────────
        Project Proj(Guid ws, string name, string lead, ProjectType type, ProjectStatus status, DateTime end, DateTime? baselineEnd = null)
        {
            var p = new Project
            {
                Id = Guid.NewGuid(), ProjectCode = $"PRJ-D2-{n}-{name}", Name = $"{name} {n}", WorkspaceId = ws, ProjectType = type,
                Status = status, Priority = ActionPriority.Medium, ProjectManagerUserId = lead, PlannedStartDate = today.AddDays(-60),
                PlannedEndDate = end, BaselinePlannedEndDate = baselineEnd, IsBaselined = baselineEnd != null, CreatedAt = DateTime.UtcNow,
            };
            p.Sponsors.Add(new ProjectSponsor { ProjectId = p.Id, UserId = lead });
            db.Projects.Add(p);
            return p;
        }
        var projA = Proj(w.A, "A1", w.WsAdmin.UserId, ProjectType.Strategic, ProjectStatus.Active, today.AddDays(40), today.AddDays(20));
        projA.StrategicObjectiveId = objX.Id;
        projA.InternalClassificationId = capital.Id;
        var projA2 = Proj(w.A, "A2", w.WsAdmin.UserId, ProjectType.Operational, ProjectStatus.Completed, today.AddDays(-5), today.AddDays(-10));
        var projB = Proj(w.B, "B1", w.LeadPm.UserId, ProjectType.Operational, ProjectStatus.Active, today.AddDays(-3));
        var projP = Proj(w.P, "P1", w.PMember.UserId, ProjectType.Operational, ProjectStatus.Active, today.AddDays(30));
        projP.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = projP.Id, UserId = w.ProjectOnly.UserId, Role = ProjectMemberRole.Viewer });
        w.ProjA = projA.Id; w.ProjA2 = projA2.Id; w.ProjB = projB.Id; w.ProjP = projP.Id;

        Milestone Ms(Guid project, string name, MilestoneStatus status, DateTime due, DateTime? baselineDue = null) => new()
        {
            Id = Guid.NewGuid(), MilestoneCode = $"MS-D2-{n}-{name}", Name = $"{name} {n}", ProjectId = project, Status = status,
            PlannedStartDate = today.AddDays(-30), PlannedDueDate = due, BaselinePlannedDueDate = baselineDue,
        };
        db.Milestones.AddRange(
            Ms(projA.Id, "late", MilestoneStatus.InProgress, today.AddDays(-2), today.AddDays(-9)),
            Ms(projA.Id, "soon", MilestoneStatus.NotStarted, today.AddDays(12)),
            Ms(projA.Id, "done", MilestoneStatus.Completed, today.AddDays(-20), today.AddDays(-25)),
            Ms(projA.Id, "even", MilestoneStatus.InProgress, today.AddDays(6), today.AddDays(6)),
            Ms(projB.Id, "b-late", MilestoneStatus.Delayed, today.AddDays(-1)),
            Ms(projP.Id, "p-soon", MilestoneStatus.InProgress, today.AddDays(5)));

        // ── Tags, risks ────────────────────────────────────────────────────
        var tagA = new Tag { Id = Guid.NewGuid(), WorkspaceId = w.A, Name = $"urgent-{n}", NormalizedName = $"URGENT-{n}".ToUpperInvariant() };
        var tagP = new Tag { Id = Guid.NewGuid(), WorkspaceId = w.P, Name = $"secret-{n}", NormalizedName = $"SECRET-{n}".ToUpperInvariant() };
        var stray = new Tag { Id = Guid.NewGuid(), WorkspaceId = w.B, Name = $"stray-{n}", NormalizedName = $"STRAY-{n}".ToUpperInvariant() };
        db.Tags.AddRange(tagA, tagP, stray);   // stray: a tag of B on an item of A (never shown — tags never cross workspaces)
        w.TagA = tagA.Id;
        db.ProjectRisks.AddRange(
            new ProjectRisk { Id = Guid.NewGuid(), RiskCode = "RISK-001", Title = $"Supplier {n}", ProjectId = projA.Id, Status = RiskStatus.Open, RiskRating = RiskRating.High, RiskScore = 12, DueDate = today.AddDays(-1) },
            new ProjectRisk { Id = Guid.NewGuid(), RiskCode = "RISK-002", Title = $"Closed {n}", ProjectId = projA.Id, Status = RiskStatus.Closed, RiskRating = RiskRating.Critical, RiskScore = 25 },
            new ProjectRisk { Id = Guid.NewGuid(), RiskCode = "RISK-001", Title = $"Budget {n}", ProjectId = projB.Id, Status = RiskStatus.Mitigating, RiskRating = RiskRating.Medium, RiskScore = 6 });

        // ── Action items ───────────────────────────────────────────────────
        var minute = 0;
        void Item(Guid ws, Project? project, string title, ActionStatus status, ActionPriority priority, int dueInDays, int createdDaysAgo,
            string[] assignees, bool escalated = false, Tag? tag = null, int? doneDaysAgo = null, bool deleted = false)
        {
            var created = today.AddDays(-createdDaysAgo).AddMinutes(++minute);
            var a = new ActionItem
            {
                Id = Guid.NewGuid(), ActionId = $"ACT-D2-{n}-{minute}", Title = $"{title} {n}", Description = "",
                WorkspaceId = ws, ProjectId = project?.Id, IsStandalone = project is null, Status = status, Priority = priority,
                DueDate = today.AddDays(dueInDays), CreatedAt = created,
                UpdatedAt = doneDaysAgo is { } d ? today.AddDays(-d) : created, IsEscalated = escalated,
                Progress = status == ActionStatus.Done ? 100 : 0, IsDeleted = deleted,
            };
            foreach (var u in assignees) a.Assignees.Add(new ActionItemAssignee { ActionItemId = a.Id, UserId = u });
            if (tag is not null) db.ActionItemTags.Add(new ActionItemTag { ActionItemId = a.Id, TagId = tag.Id });
            db.ActionItems.Add(a);
        }
        Item(w.A, null, "A overdue",    ActionStatus.ToDo,       ActionPriority.High,     -2,  10, [w.Member.UserId], tag: tagA);
        Item(w.A, null, "A escalated",  ActionStatus.InProgress, ActionPriority.Medium,    3,   5, [w.Member.UserId, w.Admin.UserId], escalated: true, tag: tagA);
        Item(w.A, null, "A done",       ActionStatus.Done,       ActionPriority.Low,     -10,  20, [w.RefA.UserId], doneDaysAgo: 12);
        Item(w.A, null, "A old",        ActionStatus.ToDo,       ActionPriority.Critical, 40, 100, [w.WsAdmin.UserId], tag: stray);
        Item(w.A, null, "A deleted",    ActionStatus.ToDo,       ActionPriority.High,     -3,   4, [w.Member.UserId], deleted: true);
        Item(w.A, projA, "A1 review",   ActionStatus.InReview,   ActionPriority.Medium,   10,   2, [w.Member.UserId]);
        Item(w.A, projA, "A1 flagged",  ActionStatus.Overdue,    ActionPriority.High,     -1,  40, [w.Admin.UserId]);
        Item(w.A, projA2, "A2 done",    ActionStatus.Done,       ActionPriority.Medium,   -8,  30, [w.WsAdmin.UserId], doneDaysAgo: 9);
        Item(w.B, projB, "B late",      ActionStatus.ToDo,       ActionPriority.High,     -5,  15, [w.LeadPm.UserId]);
        Item(w.B, projB, "B going",     ActionStatus.InProgress, ActionPriority.Low,       5,   1, [w.LeadPm.UserId, w.Admin.UserId]);
        Item(w.B, null, "B for member", ActionStatus.ToDo,       ActionPriority.Medium,   -4,  6, [w.Member.UserId]);   // outside the member's workspaces
        Item(w.P, projP, "P viewer",    ActionStatus.ToDo,       ActionPriority.Medium,    2,   3, [w.ProjectOnly.UserId], tag: tagP);
        Item(w.P, projP, "P done",      ActionStatus.Done,       ActionPriority.Medium,   -3,   8, [w.PMember.UserId], doneDaysAgo: 4);
        w.SiblingTitle = $"P done {n}";

        await db.SaveChangesAsync();
        return w;
    }

    // ── Dashboards ───────────────────────────────────────────────────────────

    /// <summary>A dashboard assigned to <paramref name="userId"/> with the given widgets (one per key) and links.</summary>
    protected async Task<(Guid Dashboard, Dictionary<string, Guid> Widgets)> DashboardForAsync(
        string userId, IEnumerable<string> keys, Guid[]? links = null, Dictionary<string, string>? configs = null,
        Dictionary<string, Guid[]>? widgetLinks = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var d = new DashboardEntity
        {
            Id = Guid.NewGuid(), Name = "D2 " + Unique(), CreatedAt = DateTime.UtcNow,
        };
        d.NormalizedName = d.Name.ToUpperInvariant();
        db.Dashboards.Add(d);
        db.DashboardAssignments.Add(new DashboardAssignment { Id = Guid.NewGuid(), DashboardId = d.Id, TargetType = DashboardTargetType.User, TargetId = userId });
        foreach (var ws in links ?? []) db.DashboardWorkspaces.Add(new DashboardWorkspace { DashboardId = d.Id, WorkspaceId = ws });
        var widgets = new Dictionary<string, Guid>();
        var order = 1;
        foreach (var key in keys)
        {
            var widget = new DashboardWidget
            {
                Id = Guid.NewGuid(), DashboardId = d.Id, WidgetKey = key, SortOrder = order++, ColSpan = 1,
                ConfigJson = configs is not null && configs.TryGetValue(key, out var json) ? json : "{}",
            };
            db.DashboardWidgets.Add(widget);
            foreach (var ws in widgetLinks is not null && widgetLinks.TryGetValue(key, out var wl) ? wl : [])
                db.DashboardWidgetWorkspaces.Add(new DashboardWidgetWorkspace { DashboardWidgetId = widget.Id, WorkspaceId = ws });
            widgets[key] = widget.Id;
        }
        await db.SaveChangesAsync();
        return (d.Id, widgets);
    }

    /// <summary>A user override that takes <c>Area.View</c> away from <paramref name="user"/>.</summary>
    protected Task RevokeViewAsync(Session user, Guid areaId, string area) => OverrideViewAsync(user, areaId, area, false);

    /// <summary>A user override that gives <paramref name="user"/> <c>Area.View</c>.</summary>
    protected Task GrantViewAsync(Session user, Guid areaId, string area) => OverrideViewAsync(user, areaId, area, true);

    private async Task OverrideViewAsync(Session user, Guid areaId, string area, bool granted)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.UserPermissionOverrides.Add(new UserPermissionOverride
        {
            Id = Guid.NewGuid(), UserId = user.UserId, AreaId = areaId, AreaName = area,
            ActionId = PermissionCatalogSeeder.ActionView, ActionName = "View", IsGranted = granted, IsActive = true,
        });
        await db.SaveChangesAsync();
    }
}
