using ActionTracker.Application.Features.Workspaces;
using ActionTracker.Application.Permissions;
using ActionTracker.Application.Permissions.Domain;
using ActionTracker.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;


namespace ActionTracker.Application.Common.Interfaces;

/// <summary>
/// Abstraction over AppDbContext used by Application services to avoid
/// a circular dependency with ActionTracker.Infrastructure.
/// </summary>
public interface IAppDbContext
{
    // ── Legacy / shared domain sets ───────────────────────────────────────────
    DbSet<ActionItem>           ActionItems          { get; }
    DbSet<ActionItemAssignee>   ActionItemAssignees  { get; }
    DbSet<ActionItemEscalation> ActionItemEscalations { get; }
    DbSet<ActionItemUpdate>     ActionItemUpdates     { get; }   // table ActionItemComments (WO-2026-11 A-3)
    DbSet<ActionItemSubItem>         ActionItemSubItems         { get; }
    DbSet<ActionItemSubItemAssignee> ActionItemSubItemAssignees { get; }
    DbSet<Tag>                       Tags                       { get; }   // WO-2026-11 A-5
    DbSet<ActionItemTag>             ActionItemTags             { get; }   // WO-2026-11 A-5
    DbSet<Comment>              Comments              { get; }
    DbSet<Document>             Documents             { get; }
    DbSet<RefreshToken>        RefreshTokens       { get; }
    DbSet<ApplicationUser>     Users               { get; }
    DbSet<KuEmployeeInfo>      KuEmployeeInfo { get; }
    /// <summary>
    /// WO-2026-15 CM-1: the committees system's <c>CMT_ActionsInbox</c>, read-only and untracked —
    /// its only writes go through <c>ICommitteeInboxWriter</c>.
    /// </summary>
    IQueryable<CommitteeInboxRow> CommitteeInbox { get; }
    DbSet<OrgUnit>             OrgUnits       { get; }
    DbSet<Workspace>           Workspaces     { get; }
    DbSet<WorkspaceAdmin>      WorkspaceAdmins { get; }
    DbSet<WorkspaceMember>     WorkspaceMembers { get; }
    DbSet<WorkspaceProjectManager>           WorkspaceProjectManagers           { get; }
    DbSet<WorkspaceStrategicProjectApprover> WorkspaceStrategicProjectApprovers { get; }
    DbSet<WorkspaceProjectClassification>    WorkspaceProjectClassifications    { get; }   // WO-2026-11 P-1
    DbSet<WorkspaceOfficeStaff>              WorkspaceOfficeStaff               { get; }   // WO-2026-12 F-6
    DbSet<WorkspaceStrategicPlan>            WorkspaceStrategicPlans            { get; }   // WO-2026-15 ST-1

    // ── Projects feature sets ─────────────────────────────────────────────────
    DbSet<Project>          Projects        { get; }
    DbSet<ProjectSponsor>   ProjectSponsors { get; }
    DbSet<ProjectMember>    ProjectMembers  { get; }   // WO-2026-11 P-2
    DbSet<Milestone>        Milestones      { get; }
    DbSet<ProjectRisk>      ProjectRisks    { get; }
    DbSet<ProjectScheduleChange> ProjectScheduleChanges { get; }   // WO-2026-11 P-4b
    DbSet<ProjectStatusUpdate>        ProjectStatusUpdates        { get; }   // WO-2026-12 F-2
    DbSet<ProjectStatusUpdateRequest> ProjectStatusUpdateRequests { get; }   // WO-2026-12 F-2
    DbSet<ProjectDecision>            ProjectDecisions            { get; }   // WO-2026-12 F-3
    DbSet<ProjectDependency>          ProjectDependencies         { get; }   // WO-2026-12 F-4
    DbSet<ProjectSnapshot>            ProjectSnapshots            { get; }   // WO-2026-12 F-7
    /// <summary>WO-2026-14 MM-2: meetings read from uploaded minutes; follow their project (query filter).</summary>
    DbSet<ProjectMeeting>             ProjectMeetings             { get; }
    /// <summary>WO-2026-14 MM-2: the actions proposed from a meeting's minutes; follow their meeting.</summary>
    DbSet<ProjectMeetingAction>       ProjectMeetingActions       { get; }
    /// <summary>
    /// WO-2026-13 O-1: records created from an e-mail. No query filter — read a row only after
    /// loading its record through the record's own filters (<c>OutlookAddinService.GetLinksAsync</c>).
    /// </summary>
    DbSet<EmailLink>                  EmailLinks                  { get; }   // WO-2026-13 O-1

    DbSet<StrategicObjective> StrategicObjectives { get; }
    DbSet<StrategicPlan>      StrategicPlans      { get; }
    DbSet<Kpi>                Kpis                { get; }
    DbSet<KpiTarget>          KpiTargets          { get; }
    DbSet<KpiActual>          KpiActuals          { get; }

    // ── Permissions feature sets ──────────────────────────────────────────────
    DbSet<RolePermission>         RolePermissions         { get; }
    DbSet<UserPermissionOverride> UserPermissionOverrides { get; }
    DbSet<AppPermissionArea>      PermissionAreas         { get; }
    DbSet<AppPermissionAction>    PermissionActions       { get; }
    DbSet<AreaPermissionMapping>  AreaPermissionMappings  { get; }

    // ── Email feature sets ───────────────────────────────────────────────────
    DbSet<EmailTemplate>     EmailTemplates       { get; }
    DbSet<EmailLog>          EmailLogs            { get; }
    DbSet<MailServerConfig>  MailServerConfigs    { get; }
    /// <summary>WO-2026-14 MM-1: the AI document parsing settings (one row).</summary>
    DbSet<DocumentAiConfig>  DocumentAiConfigs    { get; }

    // ── Data sync feature sets ───────────────────────────────────────────────
    DbSet<DataSyncJob>       DataSyncJobs         { get; }
    DbSet<DataSyncJobRun>    DataSyncJobRuns      { get; }

    // ── Work calendars ────────────────────────────────────────────────────────
    DbSet<WorkCalendar>          WorkCalendars          { get; }
    DbSet<WorkCalendarDay>       WorkCalendarDays       { get; }
    DbSet<WorkCalendarException> WorkCalendarExceptions { get; }
    DbSet<PlanningPeriod>        PlanningPeriods        { get; }   // WO-2026-12 F-4

    // ── Notification feature sets ────────────────────────────────────────────
    DbSet<AppNotification>   AppNotifications     { get; }

    // ── Dashboards (WO-2026-11 D-1) ──────────────────────────────────────────
    DbSet<Dashboard>                Dashboards                { get; }
    DbSet<DashboardWidget>          DashboardWidgets          { get; }
    DbSet<DashboardAssignment>      DashboardAssignments      { get; }
    DbSet<DashboardWidgetAudience>  DashboardWidgetAudiences  { get; }
    DbSet<DashboardWorkspace>       DashboardWorkspaces       { get; }
    DbSet<DashboardWidgetWorkspace> DashboardWidgetWorkspaces { get; }
    /// <summary>WO-2026-15 DB-3: each user's own widget order; read and written only by the dashboard viewer, for the request user.</summary>
    DbSet<DashboardUserLayout>      DashboardUserLayouts      { get; }
    DbSet<UserGroup>                UserGroups                { get; }
    DbSet<UserGroupMember>          UserGroupMembers          { get; }

    /// <summary>
    /// ASP.NET Identity roles and user-role links (WO-2026-11 D-1): dashboard and
    /// widget targets name a role by <c>AspNetRoles.Id</c>, so the resolution reads
    /// a user's role ids, and the admin checks and names role targets. Read only.
    /// </summary>
    DbSet<IdentityRole>             Roles                     { get; }
    DbSet<IdentityUserRole<string>> UserRoles                 { get; }

    // ── Workflow feature sets ────────────────────────────────────────────────
    DbSet<ActionItemWorkflowRequest> ActionItemWorkflowRequests { get; }
    DbSet<ProjectApprovalRequest> ProjectApprovalRequests { get; }
    DbSet<StrategicPlanApprovalRequest> StrategicPlanApprovalRequests { get; }
    DbSet<StrategicPlanApprover>        StrategicPlanApprovers        { get; }

    /// <summary>
    /// Authenticated user of the current request (<c>null</c> in system context).
    /// Drives the private-workspace query filters; also needed to re-apply that
    /// restriction after <c>IgnoreQueryFilters()</c>.
    /// </summary>
    string? CurrentUserId { get; }

    /// <summary>
    /// WO-2026-11 P-2: live projects where <see cref="CurrentUserId"/> is lead PM,
    /// sponsor or a project member (empty in system context). The query filters
    /// let these projects — and everything under them — through, also in a
    /// private workspace; re-apply it after <c>IgnoreQueryFilters()</c> with the
    /// <c>WhereWorkspaceVisibleTo(db)</c> overloads.
    /// </summary>
    IReadOnlyCollection<Guid> ProjectRoleProjectIds { get; }

    /// <summary>
    /// WO-2026-11 P-2: the workspaces of <see cref="ProjectRoleProjectIds"/>. The
    /// Workspace filter lets these rows through only so joins keep the project's
    /// rows; workspace-level reads must use <c>WhereWorkspaceLevelVisibleTo</c>.
    /// </summary>
    IReadOnlyCollection<Guid> ProjectRoleWorkspaceIds { get; }

    /// <summary>Forget the role ids so the next query works them out again (after a change to project people).</summary>
    void ResetProjectRoles();

    /// <summary>
    /// WO-2026-11 P-2b: the system roles (AspNetRoles names) of <see cref="CurrentUserId"/>,
    /// read once per context and user from the database — the same source as the
    /// permission policies. Empty in system context. Used by the ownership rule
    /// (<c>IProjectAccessService</c>) for the Admin and PMO Head rights.
    /// </summary>
    IReadOnlyCollection<string> CurrentUserRoles { get; }

    /// <summary>
    /// WO-2026-16 SW-2: the sub-workspaces <paramref name="userId"/> reaches through their division
    /// (<see cref="InheritedWorkspaceAccess"/> — the only copy of the rule). Read once per context for the request
    /// user and again after a save that touches workspaces, their admins or members; read fresh for anyone else.
    /// Nothing for <c>null</c> (system context).
    /// </summary>
    InheritedWorkspaces InheritedWorkspacesOf(string? userId);

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
