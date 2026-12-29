using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Workspaces;
using ActionTracker.Application.Permissions;
using ActionTracker.Application.Permissions.Domain;
using ActionTracker.Domain.Common;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

// Alias the Projects models namespace to disambiguate from identically-named
// domain entities (ActionItem, StrategicObjective) that pre-exist in the schema.

namespace ActionTracker.Infrastructure.Data;

public class AppDbContext : IdentityDbContext<ApplicationUser>, IAppDbContext
{
    private readonly ICurrentUserService? _currentUser;

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUserService currentUser)
        : base(options)
    {
        _currentUser = currentUser;
    }

    /// <summary>
    /// Authenticated user of the current request, read by the private-workspace
    /// query filters. <c>null</c> = system context (background jobs, seeders,
    /// design-time) and disables the private-workspace restriction.
    /// </summary>
    public string? CurrentUserId => _currentUser?.UserId;

    // ── Project people (WO-2026-11 P-2) ──────────────────────────────────────
    // The private-workspace filters also let a user see the projects where they
    // are lead PM, sponsor or a ProjectMember, and those projects' workspaces
    // (needed so joins to Workspace keep the row). The ids are worked out once per
    // context and user (a request), read as filter parameters, and reset after a
    // save that touches projects, sponsors or project people. They cannot be
    // expressed as navigations inside the filters: Workspace → Project →
    // Workspace is a cycle that EF Core does not detect (stack overflow).
    private bool _projectRolesLoaded;
    private string? _projectRolesUserId;
    private List<Guid> _projectRoleProjectIds = new();
    private List<Guid> _projectRoleWorkspaceIds = new();

    /// <summary>Live projects where the current user is lead PM, sponsor or a project member. Read by the query filters.</summary>
    public List<Guid> ProjectRoleProjectIds
    {
        get { EnsureProjectRolesLoaded(); return _projectRoleProjectIds; }
    }

    /// <summary>Workspaces of <see cref="ProjectRoleProjectIds"/>. Only lets the Workspace row join; workspace-level reads use the old rule.</summary>
    public List<Guid> ProjectRoleWorkspaceIds
    {
        get { EnsureProjectRolesLoaded(); return _projectRoleWorkspaceIds; }
    }

    IReadOnlyCollection<Guid> IAppDbContext.ProjectRoleProjectIds => ProjectRoleProjectIds;
    IReadOnlyCollection<Guid> IAppDbContext.ProjectRoleWorkspaceIds => ProjectRoleWorkspaceIds;

    /// <inheritdoc />
    public void ResetProjectRoles() => _projectRolesLoaded = false;

    private void EnsureProjectRolesLoaded()
    {
        var userId = CurrentUserId;
        if (_projectRolesLoaded && _projectRolesUserId == userId) return;

        _projectRolesLoaded = true;
        _projectRolesUserId = userId;
        if (userId == null)
        {
            _projectRoleProjectIds = new List<Guid>();
            _projectRoleWorkspaceIds = new List<Guid>();
            return;
        }

        // No query filters here (none apply to Project after IgnoreQueryFilters,
        // and ProjectSponsor / ProjectMember have none), so this never re-enters.
        // Deleted projects grant nothing.
        var rows = Set<Project>().IgnoreQueryFilters().AsNoTracking()
            .Where(p => !p.IsDeleted
                && (p.ProjectManagerUserId == userId
                    || p.Sponsors.Any(s => s.UserId == userId)
                    || p.People.Any(m => m.UserId == userId)))
            .Select(p => new { p.Id, p.WorkspaceId })
            .ToList();

        _projectRoleProjectIds = rows.Select(r => r.Id).ToList();
        _projectRoleWorkspaceIds = rows.Select(r => r.WorkspaceId).Distinct().ToList();
    }

    // ── System roles of the request user (WO-2026-11 P-2b) ───────────────────
    private string? _rolesUserId;
    private bool _rolesLoaded;
    private IReadOnlyCollection<string> _currentUserRoles = Array.Empty<string>();

    /// <inheritdoc />
    public IReadOnlyCollection<string> CurrentUserRoles
    {
        get
        {
            var userId = CurrentUserId;
            if (_rolesLoaded && _rolesUserId == userId) return _currentUserRoles;
            _rolesLoaded = true;
            _rolesUserId = userId;
            // Same rows UserManager.GetRolesAsync reads (AspNetUserRoles → AspNetRoles).
            _currentUserRoles = userId == null
                ? Array.Empty<string>()
                : UserRoles.AsNoTracking()
                    .Where(ur => ur.UserId == userId)
                    .Join(Roles.AsNoTracking(), ur => ur.RoleId, r => r.Id, (ur, r) => r.Name!)
                    .Where(n => n != null)
                    .ToList()
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
            return _currentUserRoles;
        }
    }

    // ── Access from a division to its sub-workspaces (WO-2026-16 SW-2) ───────
    private string? _inheritedUserId;
    private InheritedWorkspaces? _inherited;

    /// <inheritdoc />
    public InheritedWorkspaces InheritedWorkspacesOf(string? userId)
    {
        if (string.IsNullOrEmpty(userId)) return InheritedWorkspaces.None;
        if (userId != CurrentUserId) return InheritedWorkspaceAccess.Load(Workspaces, userId);
        if (_inherited is null || _inheritedUserId != userId)
            (_inherited, _inheritedUserId) = (InheritedWorkspaceAccess.Load(Workspaces, userId), userId);
        return _inherited;
    }

    // ── Legacy / shared domain sets ───────────────────────────────────────────
    public DbSet<ActionItem>           ActionItems           => Set<ActionItem>();
    public DbSet<ActionItemAssignee>   ActionItemAssignees   => Set<ActionItemAssignee>();
    public DbSet<ActionItemEscalation> ActionItemEscalations => Set<ActionItemEscalation>();
    /// <summary>Action updates (WO-2026-11 A-3); the table is still called ActionItemComments.</summary>
    public DbSet<ActionItemUpdate>     ActionItemUpdates     => Set<ActionItemUpdate>();
    public DbSet<ActionItemSubItem>         ActionItemSubItems         => Set<ActionItemSubItem>();
    public DbSet<ActionItemSubItemAssignee> ActionItemSubItemAssignees => Set<ActionItemSubItemAssignee>();
    public DbSet<Tag>                       Tags                       => Set<Tag>();             // WO-2026-11 A-5
    public DbSet<ActionItemTag>             ActionItemTags             => Set<ActionItemTag>();   // WO-2026-11 A-5
    public DbSet<Comment>              Comments              => Set<Comment>();
    public DbSet<Document>             Documents             => Set<Document>();
    public DbSet<RefreshToken>        RefreshTokens        => Set<RefreshToken>();
    public DbSet<KuEmployeeInfo>      KuEmployeeInfo       => Set<KuEmployeeInfo>();
    /// <summary>WO-2026-15 CM-1: another system's table, read untracked (writes: <c>CommitteeInboxWriter</c> only).</summary>
    public IQueryable<CommitteeInboxRow> CommitteeInbox    => Set<CommitteeInboxRow>().AsNoTracking();
    public DbSet<OrgUnit>             OrgUnits             => Set<OrgUnit>();
    public DbSet<StrategicObjective>  StrategicObjectives  => Set<StrategicObjective>();
    public DbSet<StrategicPlan>       StrategicPlans       => Set<StrategicPlan>();
    public DbSet<Kpi>                 Kpis                 => Set<Kpi>();
    public DbSet<KpiTarget>           KpiTargets           => Set<KpiTarget>();
    public DbSet<KpiActual>           KpiActuals           => Set<KpiActual>();
    public DbSet<Workspace>           Workspaces           => Set<Workspace>();
    public DbSet<WorkspaceAdmin>      WorkspaceAdmins      => Set<WorkspaceAdmin>();
    public DbSet<WorkspaceMember>     WorkspaceMembers     => Set<WorkspaceMember>();
    public DbSet<WorkspaceProjectManager>           WorkspaceProjectManagers           => Set<WorkspaceProjectManager>();
    public DbSet<WorkspaceStrategicProjectApprover> WorkspaceStrategicProjectApprovers => Set<WorkspaceStrategicProjectApprover>();
    public DbSet<WorkspaceProjectClassification>    WorkspaceProjectClassifications    => Set<WorkspaceProjectClassification>();   // WO-2026-11 P-1
    public DbSet<WorkspaceOfficeStaff>              WorkspaceOfficeStaff               => Set<WorkspaceOfficeStaff>();             // WO-2026-12 F-6
    public DbSet<WorkspaceStrategicPlan>            WorkspaceStrategicPlans            => Set<WorkspaceStrategicPlan>();           // WO-2026-15 ST-1

    // ── Permissions feature sets ──────────────────────────────────────────────
    public DbSet<RolePermission>         RolePermissions         => Set<RolePermission>();
    public DbSet<UserPermissionOverride> UserPermissionOverrides => Set<UserPermissionOverride>();
    public DbSet<AppPermissionArea>      PermissionAreas         => Set<AppPermissionArea>();
    public DbSet<AppPermissionAction>    PermissionActions       => Set<AppPermissionAction>();
    public DbSet<AreaPermissionMapping>  AreaPermissionMappings  => Set<AreaPermissionMapping>();

    // ── Projects feature sets ─────────────────────────────────────────────────
    // NOTE: PM.StrategicObjective (workspace-scoped, int PK) is a different
    //       entity from the domain StrategicObjective (admin panel, Guid PK).
    //       It maps to "WorkspaceStrategicObjectives" to avoid a table clash.
    public DbSet<Project>           Projects             => Set<Project>();
    public DbSet<ProjectSponsor>    ProjectSponsors      => Set<ProjectSponsor>();
    public DbSet<ProjectMember>     ProjectMembers       => Set<ProjectMember>();   // WO-2026-11 P-2
    public DbSet<Milestone>         Milestones           => Set<Milestone>();
    public DbSet<ProjectRisk>       ProjectRisks         => Set<ProjectRisk>();
    public DbSet<ProjectScheduleChange> ProjectScheduleChanges => Set<ProjectScheduleChange>();   // WO-2026-11 P-4b
    public DbSet<ProjectStatusUpdate>        ProjectStatusUpdates        => Set<ProjectStatusUpdate>();          // WO-2026-12 F-2
    public DbSet<ProjectStatusUpdateRequest> ProjectStatusUpdateRequests => Set<ProjectStatusUpdateRequest>();   // WO-2026-12 F-2
    public DbSet<ProjectDecision>            ProjectDecisions            => Set<ProjectDecision>();              // WO-2026-12 F-3
    public DbSet<ProjectDependency>          ProjectDependencies         => Set<ProjectDependency>();            // WO-2026-12 F-4
    public DbSet<ProjectSnapshot>            ProjectSnapshots            => Set<ProjectSnapshot>();              // WO-2026-12 F-7
    public DbSet<ProjectMeeting>             ProjectMeetings             => Set<ProjectMeeting>();               // WO-2026-14 MM-2
    public DbSet<ProjectMeetingAction>       ProjectMeetingActions       => Set<ProjectMeetingAction>();         // WO-2026-14 MM-2
    public DbSet<EmailLink>                  EmailLinks                  => Set<EmailLink>();                    // WO-2026-13 O-1 (no query filter)

    // ── Email feature sets ───────────────────────────────────────────────────
    public DbSet<EmailTemplate>     EmailTemplates       => Set<EmailTemplate>();
    public DbSet<EmailLog>          EmailLogs            => Set<EmailLog>();
    public DbSet<MailServerConfig>  MailServerConfigs    => Set<MailServerConfig>();
    public DbSet<DocumentAiConfig>  DocumentAiConfigs    => Set<DocumentAiConfig>();   // WO-2026-14 MM-1

    // ── Data sync ─────────────────────────────────────────────────────────────
    public DbSet<DataSyncJob>       DataSyncJobs         => Set<DataSyncJob>();
    public DbSet<DataSyncJobRun>    DataSyncJobRuns      => Set<DataSyncJobRun>();

    // ── Work calendars ────────────────────────────────────────────────────────
    public DbSet<WorkCalendar>          WorkCalendars          => Set<WorkCalendar>();
    public DbSet<WorkCalendarDay>       WorkCalendarDays       => Set<WorkCalendarDay>();
    public DbSet<WorkCalendarException> WorkCalendarExceptions => Set<WorkCalendarException>();
    public DbSet<PlanningPeriod>        PlanningPeriods        => Set<PlanningPeriod>();   // WO-2026-12 F-4

    // ── Dashboards (WO-2026-11 D-1) ──────────────────────────────────────────
    public DbSet<Dashboard>                Dashboards                => Set<Dashboard>();
    public DbSet<DashboardWidget>          DashboardWidgets          => Set<DashboardWidget>();
    public DbSet<DashboardAssignment>      DashboardAssignments      => Set<DashboardAssignment>();
    public DbSet<DashboardWidgetAudience>  DashboardWidgetAudiences  => Set<DashboardWidgetAudience>();
    public DbSet<DashboardWorkspace>       DashboardWorkspaces       => Set<DashboardWorkspace>();
    public DbSet<DashboardWidgetWorkspace> DashboardWidgetWorkspaces => Set<DashboardWidgetWorkspace>();
    public DbSet<DashboardUserLayout>      DashboardUserLayouts      => Set<DashboardUserLayout>();   // WO-2026-15 DB-3
    public DbSet<UserGroup>                UserGroups                => Set<UserGroup>();
    public DbSet<UserGroupMember>          UserGroupMembers          => Set<UserGroupMember>();

    // ── Notification feature sets ────────────────────────────────────────────
    public DbSet<AppNotification>   AppNotifications     => Set<AppNotification>();

    // ── Workflow feature sets ────────────────────────────────────────────────
    public DbSet<ActionItemWorkflowRequest> ActionItemWorkflowRequests => Set<ActionItemWorkflowRequest>();
    public DbSet<ProjectApprovalRequest> ProjectApprovalRequests => Set<ProjectApprovalRequest>();
    public DbSet<StrategicPlanApprovalRequest> StrategicPlanApprovalRequests => Set<StrategicPlanApprovalRequest>();
    public DbSet<StrategicPlanApprover> StrategicPlanApprovers => Set<StrategicPlanApprover>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // ── Ensure all DateTime values are treated as UTC ────────────────────
        var dateTimeConverter = new ValueConverter<DateTime, DateTime>(
            v => v.Kind == DateTimeKind.Utc ? v : DateTime.SpecifyKind(v, DateTimeKind.Utc),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        var nullableDateTimeConverter = new ValueConverter<DateTime?, DateTime?>(
            v => v.HasValue && v.Value.Kind != DateTimeKind.Utc
                ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v,
            v => v.HasValue ? DateTime.SpecifyKind(v.Value, DateTimeKind.Utc) : v);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTime))
                    property.SetValueConverter(dateTimeConverter);
                else if (property.ClrType == typeof(DateTime?))
                    property.SetValueConverter(nullableDateTimeConverter);
            }
        }

        // Private workspaces: only their admins + members can see the workspace
        // or anything under it. These filters make every query and aggregate
        // (dashboards, reports, stats, strategy roll-ups) skip private data for
        // everyone else. CurrentUserId == null (system context) is unrestricted.
        //
        // Project people (WO-2026-11 P-2): the lead PM, sponsors and project
        // members of a project also see that project and everything under it
        // (ProjectRoleProjectIds), also in a private workspace. The Workspace row
        // itself is let through for them (ProjectRoleWorkspaceIds) only so that
        // joins to it keep their project's rows; every workspace-level read (the
        // workspace's lists, members, settings, tags) applies the old rule
        // through WhereWorkspaceLevelVisibleTo / IWorkspaceAccessResolver instead.
        // An action item is reached through its project only when it sits in the
        // project's own workspace.
        modelBuilder.Entity<Workspace>().HasQueryFilter(w =>
            CurrentUserId == null || !w.IsPrivate
            || w.Admins.Any(a => a.AdminUserId == CurrentUserId)
            || w.Members.Any(m => m.UserId == CurrentUserId)
            || ProjectRoleWorkspaceIds.Contains(w.Id));

        modelBuilder.Entity<ActionItem>().HasQueryFilter(e => !e.IsDeleted
            && (CurrentUserId == null || !e.Workspace.IsPrivate
                || e.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || e.Workspace.Members.Any(m => m.UserId == CurrentUserId)
                || (e.ProjectId != null && ProjectRoleProjectIds.Contains(e.ProjectId.Value)
                    && e.Project!.WorkspaceId == e.WorkspaceId)));

        // Sub-items and their assignees (WO-2026-11 A-2) follow their parent
        // action item: hidden when the sub-item or the parent is deleted, and
        // for non-members of a private workspace — the same rule as ActionItem
        // above, spelled out rather than left to navigation filter expansion.
        modelBuilder.Entity<ActionItemSubItem>().HasQueryFilter(s => !s.IsDeleted
            && !s.ActionItem.IsDeleted
            && (CurrentUserId == null || !s.ActionItem.Workspace.IsPrivate
                || s.ActionItem.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || s.ActionItem.Workspace.Members.Any(m => m.UserId == CurrentUserId)
                || (s.ActionItem.ProjectId != null && ProjectRoleProjectIds.Contains(s.ActionItem.ProjectId.Value)
                    && s.ActionItem.Project!.WorkspaceId == s.ActionItem.WorkspaceId)));
        modelBuilder.Entity<ActionItemSubItemAssignee>().HasQueryFilter(x => !x.SubItem.IsDeleted
            && !x.SubItem.ActionItem.IsDeleted
            && (CurrentUserId == null || !x.SubItem.ActionItem.Workspace.IsPrivate
                || x.SubItem.ActionItem.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || x.SubItem.ActionItem.Workspace.Members.Any(m => m.UserId == CurrentUserId)
                || (x.SubItem.ActionItem.ProjectId != null && ProjectRoleProjectIds.Contains(x.SubItem.ActionItem.ProjectId.Value)
                    && x.SubItem.ActionItem.Project!.WorkspaceId == x.SubItem.ActionItem.WorkspaceId)));

        // Action updates (WO-2026-11 A-3) follow their action item and sub-item
        // like the sub-item filter above (deleted parent / sub-item, private
        // workspace), and a draft is visible to its author only — no query,
        // Admin's included, returns someone else's draft. CurrentUserId == null
        // (system context) is unrestricted, as for every filter here.
        modelBuilder.Entity<ActionItemUpdate>().HasQueryFilter(u => !u.IsDeleted
            && !u.ActionItem.IsDeleted
            && (u.SubItemId == null || !u.SubItem!.IsDeleted)
            && (CurrentUserId == null || u.Status == ActionItemUpdateStatus.Submitted || u.AuthorUserId == CurrentUserId)
            && (CurrentUserId == null || !u.ActionItem.Workspace.IsPrivate
                || u.ActionItem.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || u.ActionItem.Workspace.Members.Any(m => m.UserId == CurrentUserId)
                || (u.ActionItem.ProjectId != null && ProjectRoleProjectIds.Contains(u.ActionItem.ProjectId.Value)
                    && u.ActionItem.Project!.WorkspaceId == u.ActionItem.WorkspaceId)));

        // Tags (WO-2026-11 A-5): a private workspace's tags are visible to its
        // admins and members only — the Workspace rule above. An item's tag
        // links follow the item (deleted item, private workspace), like the
        // sub-item assignees.
        modelBuilder.Entity<Tag>().HasQueryFilter(t =>
            CurrentUserId == null || !t.Workspace.IsPrivate
            || t.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
            || t.Workspace.Members.Any(m => m.UserId == CurrentUserId));
        // P-2: Tag itself stays workspace-level (suggestions never reach project
        // people); the links follow the item, and an item's own tag names are read
        // through ActionItemTagService.FillTagsAsync.
        modelBuilder.Entity<ActionItemTag>().HasQueryFilter(x => !x.ActionItem.IsDeleted
            && (CurrentUserId == null || !x.ActionItem.Workspace.IsPrivate
                || x.ActionItem.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || x.ActionItem.Workspace.Members.Any(m => m.UserId == CurrentUserId)
                || (x.ActionItem.ProjectId != null && ProjectRoleProjectIds.Contains(x.ActionItem.ProjectId.Value)
                    && x.ActionItem.Project!.WorkspaceId == x.ActionItem.WorkspaceId)));

        // Internal project classifications (WO-2026-11 P-1): deleted rows are
        // hidden, and a private workspace's classifications are visible to its
        // admins and members only — the Workspace rule above. A project's
        // classification name therefore never reaches anyone who cannot see
        // that workspace.
        // P-2: project people also see the one classification their own project
        // carries (so the project shows it) — never the workspace's list, which
        // its endpoints keep behind the workspace-level rule.
        modelBuilder.Entity<WorkspaceProjectClassification>().HasQueryFilter(c => !c.IsDeleted
            && (CurrentUserId == null || !c.Workspace.IsPrivate
                || c.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || c.Workspace.Members.Any(m => m.UserId == CurrentUserId)
                || Projects.Any(p => p.InternalClassificationId == c.Id
                    && p.WorkspaceId == c.WorkspaceId
                    && ProjectRoleProjectIds.Contains(p.Id))));

        modelBuilder.Entity<OrgUnit>().HasQueryFilter(o => !o.IsDeleted);
        // Drafts (IsDraft = true) are hidden from every "live" query — the
        // draft service uses IgnoreQueryFilters() to reach them. CR-001-G.
        modelBuilder.Entity<StrategicObjective>().HasQueryFilter(o => !o.IsDeleted && !o.IsDraft);
        modelBuilder.Entity<StrategicPlan>().HasQueryFilter(p => !p.IsDeleted && !p.IsDraft);
        modelBuilder.Entity<Kpi>().HasQueryFilter(o => !o.IsDeleted && !o.IsDraft);
        modelBuilder.Entity<KpiTarget>().HasQueryFilter(t => !t.IsDraft);
        modelBuilder.Entity<Project>().HasQueryFilter(p => !p.IsDeleted
            && (CurrentUserId == null || !p.Workspace.IsPrivate
                || p.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || p.Workspace.Members.Any(m => m.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(p.Id)));
        modelBuilder.Entity<Milestone>().HasQueryFilter(m => !m.IsDeleted
            && (CurrentUserId == null || !m.Project.Workspace.IsPrivate
                || m.Project.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || m.Project.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(m.ProjectId)));
        modelBuilder.Entity<EmailTemplate>().HasQueryFilter(e => !e.IsDeleted);

        // Dashboards and user groups (WO-2026-11 D-1): soft delete only. They hang
        // off no workspace; their workspace links have no filter at all (see
        // DashboardConfiguration) so a private link is never lost from a read.
        modelBuilder.Entity<Dashboard>().HasQueryFilter(d => !d.IsDeleted);
        modelBuilder.Entity<UserGroup>().HasQueryFilter(g => !g.IsDeleted);
        modelBuilder.Entity<ProjectRisk>().HasQueryFilter(r => !r.IsDeleted
            && (CurrentUserId == null || !r.Project.Workspace.IsPrivate
                || r.Project.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || r.Project.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(r.ProjectId)));
        // Schedule changes (WO-2026-11 P-4b) follow their project: hidden with a
        // deleted project and for anyone who cannot see it (the ProjectRisk rule).
        modelBuilder.Entity<ProjectScheduleChange>().HasQueryFilter(c => !c.Project.IsDeleted
            && (CurrentUserId == null || !c.Project.Workspace.IsPrivate
                || c.Project.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || c.Project.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(c.ProjectId)));
        // Project status updates (WO-2026-12 F-2) are written like the action-update
        // filter: a draft is visible to its author only — no query, Admin's included,
        // returns someone else's draft — and every row follows its project (hidden with
        // a deleted project and for anyone who cannot see it). Project → Workspace only.
        modelBuilder.Entity<ProjectStatusUpdate>().HasQueryFilter(u => !u.IsDeleted
            && !u.Project.IsDeleted
            && (CurrentUserId == null || u.Status == ProjectStatusUpdateStatus.Submitted || u.AuthorUserId == CurrentUserId)
            && (CurrentUserId == null || !u.Project.Workspace.IsPrivate
                || u.Project.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || u.Project.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(u.ProjectId)));
        // Status-update requests (F-2) follow their project, like the schedule changes.
        modelBuilder.Entity<ProjectStatusUpdateRequest>().HasQueryFilter(r => !r.Project.IsDeleted
            && (CurrentUserId == null || !r.Project.Workspace.IsPrivate
                || r.Project.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || r.Project.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(r.ProjectId)));
        // Project decisions (WO-2026-12 F-3) follow their project like the risks: hidden when
        // deleted, with a deleted project and for anyone who cannot see the project. Project →
        // Workspace only.
        modelBuilder.Entity<ProjectDecision>().HasQueryFilter(d => !d.IsDeleted
            && !d.Project.IsDeleted
            && (CurrentUserId == null || !d.Project.Workspace.IsPrivate
                || d.Project.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || d.Project.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(d.ProjectId)));
        // Project dependencies (WO-2026-12 F-4) are read only by someone who sees BOTH ends: each
        // project is spelled out with the ProjectRisk rule (Project → Workspace only), and a milestone
        // end must be live. A dependency with a hidden or deleted end is not found by any query — no
        // placeholder, no count. CurrentUserId == null (system context) sees every live one.
        modelBuilder.Entity<ProjectDependency>().HasQueryFilter(d => !d.IsDeleted
            && !d.PredecessorProject.IsDeleted
            && !d.SuccessorProject.IsDeleted
            && (d.PredecessorMilestoneId == null || !d.PredecessorMilestone!.IsDeleted)
            && (d.SuccessorMilestoneId == null || !d.SuccessorMilestone!.IsDeleted)
            && (CurrentUserId == null || !d.PredecessorProject.Workspace.IsPrivate
                || d.PredecessorProject.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || d.PredecessorProject.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(d.PredecessorProjectId))
            && (CurrentUserId == null || !d.SuccessorProject.Workspace.IsPrivate
                || d.SuccessorProject.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || d.SuccessorProject.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(d.SuccessorProjectId)));
        // Weekly project snapshots (WO-2026-12 F-7) follow their project like the schedule changes:
        // hidden with a deleted project and for anyone who cannot see it. Project → Workspace only.
        // CurrentUserId == null (the snapshot job) sees every live project's rows.
        modelBuilder.Entity<ProjectSnapshot>().HasQueryFilter(s => !s.Project.IsDeleted
            && (CurrentUserId == null || !s.Project.Workspace.IsPrivate
                || s.Project.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || s.Project.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(s.ProjectId)));
        // Project meetings (WO-2026-14 MM-2) follow their project like the decisions: hidden when
        // removed, with a deleted project and for anyone who cannot see the project. Their proposed
        // actions follow the meeting. Project → Workspace only. CurrentUserId == null (the
        // extraction job) sees every live meeting.
        modelBuilder.Entity<ProjectMeeting>().HasQueryFilter(m => !m.IsDeleted
            && !m.Project.IsDeleted
            && (CurrentUserId == null || !m.Project.Workspace.IsPrivate
                || m.Project.Workspace.Admins.Any(a => a.AdminUserId == CurrentUserId)
                || m.Project.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(m.ProjectId)));
        modelBuilder.Entity<ProjectMeetingAction>().HasQueryFilter(a => !a.Meeting.IsDeleted
            && !a.Meeting.Project.IsDeleted
            && (CurrentUserId == null || !a.Meeting.Project.Workspace.IsPrivate
                || a.Meeting.Project.Workspace.Admins.Any(x => x.AdminUserId == CurrentUserId)
                || a.Meeting.Project.Workspace.Members.Any(wm => wm.UserId == CurrentUserId)
                || ProjectRoleProjectIds.Contains(a.Meeting.ProjectId)));
        // Planning periods (F-4) hang off no workspace: soft delete only.
        modelBuilder.Entity<PlanningPeriod>().HasQueryFilter(p => !p.IsDeleted);
        modelBuilder.Entity<ProjectApprovalRequest>().HasQueryFilter(r => !r.IsDeleted);
        modelBuilder.Entity<StrategicPlanApprovalRequest>().HasQueryFilter(r => !r.IsDeleted);
        modelBuilder.Entity<KpiActual>().HasQueryFilter(a => !a.IsDeleted);

        // ── Draft self-FKs + uniqueness invariants (CR-001-G) ────────────────
        modelBuilder.Entity<StrategicPlan>(e =>
        {
            e.HasOne(p => p.OriginalPlan)
             .WithMany()
             .HasForeignKey(p => p.OriginalPlanId)
             .OnDelete(DeleteBehavior.Restrict);
            // Filtered unique index: at most one open draft per published plan.
            e.HasIndex(p => p.OriginalPlanId)
             .IsUnique()
             .HasFilter("[OriginalPlanId] IS NOT NULL");
        });

        modelBuilder.Entity<StrategicObjective>(e =>
        {
            e.HasOne(o => o.OriginalObjective)
             .WithMany()
             .HasForeignKey(o => o.OriginalObjectiveId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(o => o.OriginalObjectiveId);
        });

        modelBuilder.Entity<Kpi>(e =>
        {
            e.HasOne(k => k.OriginalKpi)
             .WithMany()
             .HasForeignKey(k => k.OriginalKpiId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(k => k.OriginalKpiId);
        });

        modelBuilder.Entity<KpiTarget>(e =>
        {
            e.HasOne(t => t.OriginalKpiTarget)
             .WithMany()
             .HasForeignKey(t => t.OriginalKpiTargetId)
             .OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(t => t.OriginalKpiTargetId);
        });

        modelBuilder.Entity<Workspace>(entity =>
        {
            entity.ToTable("Workspaces");

            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id)
                  .HasColumnType("uniqueidentifier")
                  .HasDefaultValueSql("NEWID()")
                  .ValueGeneratedOnAdd();

            entity.Property(e => e.Title)
                  .IsRequired()
                  .HasMaxLength(200);

            entity.Property(e => e.OrganizationUnit)
                  .IsRequired()
                  .HasMaxLength(200);

            entity.Property(e => e.CreatedAt)
                  .IsRequired()
                  .HasDefaultValueSql("GETUTCDATE()");

            entity.Property(e => e.UpdatedAt)
                  .IsRequired(false);

            entity.Property(e => e.IsActive)
                  .IsRequired()
                  .HasDefaultValue(true);

            entity.Property(e => e.IsPrivate)
                  .IsRequired();

            // WO-2026-12 F-6 (AM-3): null = the system default; no database default.
            entity.Property(e => e.HealthAmberFromWorkingDays).IsRequired(false);
            entity.Property(e => e.HealthRedAboveWorkingDays).IsRequired(false);

            entity.HasIndex(e => e.OrganizationUnit);
            entity.HasIndex(e => e.StrategicPlanId);
            entity.HasIndex(e => e.WorkCalendarId);

            // WO-2026-16 SW-1: the division of a department sub-workspace. No navigation on either
            // side; Restrict: a parent row cannot be removed from under its sub-workspaces.
            entity.HasOne<Workspace>()
                  .WithMany()
                  .HasForeignKey(e => e.ParentWorkspaceId)
                  .OnDelete(DeleteBehavior.Restrict);

            // Null = the workspace uses the default calendar. Restrict: a
            // calendar a workspace points at cannot be removed from under it.
            entity.HasOne(e => e.WorkCalendar)
                  .WithMany()
                  .HasForeignKey(e => e.WorkCalendarId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasMany(e => e.Admins)
                  .WithOne(a => a.Workspace)
                  .HasForeignKey(a => a.WorkspaceId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.Members)
                  .WithOne(m => m.Workspace)
                  .HasForeignKey(m => m.WorkspaceId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.ProjectManagers)
                  .WithOne(p => p.Workspace)
                  .HasForeignKey(p => p.WorkspaceId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasMany(e => e.StrategicProjectApprovers)
                  .WithOne(a => a.Workspace)
                  .HasForeignKey(a => a.WorkspaceId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkspaceAdmin>(entity =>
        {
            entity.ToTable("WorkspaceAdmins");

            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id)
                  .UseIdentityColumn();

            entity.Property(e => e.AdminUserId)
                  .IsRequired()
                  .HasMaxLength(450);

            entity.Property(e => e.AdminUserName)
                  .IsRequired()
                  .HasMaxLength(256);

            entity.HasIndex(e => e.WorkspaceId);
            entity.HasIndex(e => e.AdminUserId);
        });

        modelBuilder.Entity<WorkspaceMember>(entity =>
        {
            entity.ToTable("WorkspaceMembers");

            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id)
                  .UseIdentityColumn();

            entity.Property(e => e.UserId)
                  .IsRequired()
                  .HasMaxLength(450);

            entity.Property(e => e.UserName)
                  .IsRequired()
                  .HasMaxLength(256);

            entity.Property(e => e.AddedAt)
                  .IsRequired()
                  .HasDefaultValueSql("GETUTCDATE()");

            entity.Property(e => e.AddedByUserId)
                  .HasMaxLength(450);

            entity.HasIndex(e => e.WorkspaceId);
            entity.HasIndex(e => e.UserId);
            entity.HasIndex(e => new { e.WorkspaceId, e.UserId }).IsUnique();
        });

        // WO-2026-12 F-6: office staff of an office workspace (no query filter, no soft delete).
        modelBuilder.Entity<WorkspaceOfficeStaff>(entity =>
        {
            entity.ToTable("WorkspaceOfficeStaff");

            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityColumn();

            entity.Property(e => e.UserId)
                  .IsRequired()
                  .HasMaxLength(450);

            entity.Property(e => e.AddedAt)
                  .IsRequired()
                  .HasDefaultValueSql("GETUTCDATE()");

            entity.Property(e => e.AddedByUserId)
                  .HasMaxLength(450);

            entity.HasOne(e => e.Workspace)
                  .WithMany(w => w.OfficeStaff)
                  .HasForeignKey(e => e.WorkspaceId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasIndex(e => e.UserId);
            entity.HasIndex(e => new { e.WorkspaceId, e.UserId }).IsUnique();
        });

        // WO-2026-15 ST-1: the strategic plans linked to a workspace. Key = the pair; no query
        // filter, no soft delete, no navigation (read only after the workspace was loaded through
        // its own filter). Plans are only soft-deleted, so Restrict never blocks a delete; the
        // revision drafts that are hard-deleted can never be linked (the plan filter hides them).
        modelBuilder.Entity<WorkspaceStrategicPlan>(entity =>
        {
            entity.ToTable("WorkspaceStrategicPlans");

            entity.HasKey(e => new { e.WorkspaceId, e.StrategicPlanId });

            entity.Property(e => e.LinkedAt)
                  .IsRequired()
                  .HasDefaultValueSql("GETUTCDATE()");

            entity.Property(e => e.LinkedByUserId)
                  .HasMaxLength(450);

            entity.HasOne<Workspace>()
                  .WithMany()
                  .HasForeignKey(e => e.WorkspaceId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<StrategicPlan>()
                  .WithMany()
                  .HasForeignKey(e => e.StrategicPlanId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(e => e.StrategicPlanId);
        });

        modelBuilder.Entity<WorkspaceProjectManager>(entity =>
        {
            entity.ToTable("WorkspaceProjectManagers");

            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityColumn();

            entity.Property(e => e.UserId)
                  .IsRequired()
                  .HasMaxLength(450);

            entity.Property(e => e.UserName)
                  .IsRequired()
                  .HasMaxLength(256);

            entity.Property(e => e.AddedAt)
                  .IsRequired()
                  .HasDefaultValueSql("GETUTCDATE()");

            entity.Property(e => e.AddedByUserId)
                  .HasMaxLength(450);

            entity.HasIndex(e => e.WorkspaceId);
            entity.HasIndex(e => e.UserId);
            entity.HasIndex(e => new { e.WorkspaceId, e.UserId }).IsUnique();
        });

        modelBuilder.Entity<WorkspaceStrategicProjectApprover>(entity =>
        {
            entity.ToTable("WorkspaceStrategicProjectApprovers");

            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).UseIdentityColumn();

            entity.Property(e => e.UserId)
                  .IsRequired()
                  .HasMaxLength(450);

            entity.Property(e => e.UserName)
                  .IsRequired()
                  .HasMaxLength(256);

            entity.Property(e => e.Order)
                  .IsRequired();

            entity.Property(e => e.AddedAt)
                  .IsRequired()
                  .HasDefaultValueSql("GETUTCDATE()");

            entity.Property(e => e.AddedByUserId)
                  .HasMaxLength(450);

            entity.HasIndex(e => e.WorkspaceId);
            entity.HasIndex(e => new { e.WorkspaceId, e.UserId }).IsUnique();
            entity.HasIndex(e => new { e.WorkspaceId, e.Order });
        });

        modelBuilder.Entity<ProjectApprovalRequest>(entity =>
        {
            entity.Property(e => e.AssignedReviewerUserId).HasMaxLength(450);
            entity.Property(e => e.AssignedReviewerDisplayName).HasMaxLength(256);
            entity.Property(e => e.Level).HasDefaultValue(1);
            entity.Property(e => e.TotalLevels).HasDefaultValue(1);
            entity.HasIndex(e => e.AssignedReviewerUserId);
        });
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var utcNow = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = utcNow;
            }
        }

        // ActionItem no longer inherits BaseEntity — handle UpdatedAt separately
        foreach (var entry in ChangeTracker.Entries<ActionItem>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = utcNow;
            }
        }

        foreach (var entry in ChangeTracker.Entries<Project>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = utcNow;
            }
        }

        foreach (var entry in ChangeTracker.Entries<Milestone>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = utcNow;
            }
        }

        foreach (var entry in ChangeTracker.Entries<ProjectRisk>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = utcNow;
            }
        }

        // WO-2026-12 F-4: a dependency deleted with its project carries the project's stamp, which is
        // how a project restore finds exactly the dependencies deleted with it.
        foreach (var entry in ChangeTracker.Entries<ProjectDependency>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = utcNow;
            }
        }

        foreach (var entry in ChangeTracker.Entries<EmailTemplate>())
        {
            if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedAt = utcNow;
            }
        }

        var touchesProjectRoles = TouchesProjectRoles();
        var touchesWorkspaceAccess = TouchesWorkspaceAccess();
        var result = await base.SaveChangesAsync(cancellationToken);
        if (touchesProjectRoles) ResetProjectRoles();
        if (touchesWorkspaceAccess) _inherited = null;
        return result;
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var touchesProjectRoles = TouchesProjectRoles();
        var touchesWorkspaceAccess = TouchesWorkspaceAccess();
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        if (touchesProjectRoles) ResetProjectRoles();
        if (touchesWorkspaceAccess) _inherited = null;
        return result;
    }

    /// <summary>
    /// A save that adds, changes or removes a project, sponsor or project member
    /// can change who sees what (WO-2026-11 P-2): the role ids are worked out
    /// again on the next query.
    /// </summary>
    private bool TouchesProjectRoles()
    {
        static bool Changed(EntityState s) => s is EntityState.Added or EntityState.Modified or EntityState.Deleted;
        return ChangeTracker.Entries<Project>().Any(e => Changed(e.State))
            || ChangeTracker.Entries<ProjectSponsor>().Any(e => Changed(e.State))
            || ChangeTracker.Entries<ProjectMember>().Any(e => Changed(e.State));
    }

    /// <summary>A save that can change who inherits what (WO-2026-16 SW-2): a workspace (its parent, private), an admin or a member.</summary>
    private bool TouchesWorkspaceAccess()
    {
        static bool Changed(EntityState s) => s is EntityState.Added or EntityState.Modified or EntityState.Deleted;
        return ChangeTracker.Entries<Workspace>().Any(e => Changed(e.State))
            || ChangeTracker.Entries<WorkspaceAdmin>().Any(e => Changed(e.State))
            || ChangeTracker.Entries<WorkspaceMember>().Any(e => Changed(e.State));
    }
}
