namespace ActionTracker.Infrastructure.Authorization;

/// <summary>
/// Named policy constants for every protected area/action combination.
/// Each constant's value is the string used in <c>[Authorize(Policy = ...)]</c>.
/// Format: "Area.Action".
/// </summary>
public static class PermissionPolicies
{
    // ── Dashboard ─────────────────────────────────────────────────────────────
    public const string DashboardView = "Dashboard.View";

    // ── Workspaces ────────────────────────────────────────────────────────────
    public const string WorkspacesView   = "Workspaces.View";
    public const string WorkspacesCreate = "Workspaces.Create";
    public const string WorkspacesEdit   = "Workspaces.Edit";
    public const string WorkspacesDelete = "Workspaces.Delete";

    // ── Projects ──────────────────────────────────────────────────────────────
    public const string ProjectsView    = "Projects.View";
    public const string ProjectsCreate  = "Projects.Create";
    public const string ProjectsEdit    = "Projects.Edit";
    public const string ProjectsDelete  = "Projects.Delete";
    public const string ProjectsApprove = "Projects.Approve";
    public const string ProjectsExport  = "Projects.Export";

    // ── Milestones ────────────────────────────────────────────────────────────
    public const string MilestonesView   = "Milestones.View";
    public const string MilestonesCreate = "Milestones.Create";
    public const string MilestonesEdit   = "Milestones.Edit";
    public const string MilestonesDelete = "Milestones.Delete";
    public const string MilestonesAssign = "Milestones.Assign";

    // ── Action Items ──────────────────────────────────────────────────────────
    public const string ActionItemsView   = "ActionItems.View";
    public const string ActionItemsCreate = "ActionItems.Create";
    public const string ActionItemsEdit   = "ActionItems.Edit";
    public const string ActionItemsDelete = "ActionItems.Delete";
    public const string ActionItemsAssign  = "ActionItems.Assign";
    public const string ActionItemsApprove = "ActionItems.Approve";

    // ── Strategic Objectives ──────────────────────────────────────────────────
    public const string StrategicObjectivesView   = "StrategicObjectives.View";
    public const string StrategicObjectivesCreate = "StrategicObjectives.Create";
    public const string StrategicObjectivesEdit   = "StrategicObjectives.Edit";
    public const string StrategicObjectivesDelete = "StrategicObjectives.Delete";

    // ── Strategic Plans ───────────────────────────────────────────────────────
    public const string StrategicPlansView    = "StrategicPlans.View";
    public const string StrategicPlansCreate  = "StrategicPlans.Create";
    public const string StrategicPlansEdit    = "StrategicPlans.Edit";
    public const string StrategicPlansDelete  = "StrategicPlans.Delete";
    public const string StrategicPlansApprove = "StrategicPlans.Approve";

    // ── KPIs ──────────────────────────────────────────────────────────────────
    public const string KPIsView   = "KPIs.View";
    public const string KPIsCreate = "KPIs.Create";
    public const string KPIsEdit   = "KPIs.Edit";
    public const string KPIsDelete = "KPIs.Delete";

    // ── KPI Actuals (CR-001-F) ────────────────────────────────────────────────
    public const string KpiActualsView    = "KpiActuals.View";
    public const string KpiActualsCreate  = "KpiActuals.Create";
    public const string KpiActualsEdit    = "KpiActuals.Edit";
    public const string KpiActualsApprove = "KpiActuals.Approve";

    // ── Reports ───────────────────────────────────────────────────────────────
    public const string ReportsView   = "Reports.View";
    public const string ReportsExport = "Reports.Export";
    public const string ReportsCreate = "Reports.Create";
    public const string ReportsEdit   = "Reports.Edit";
    public const string ReportsDelete = "Reports.Delete";

    // ── OrgChart ──────────────────────────────────────────────────────────────
    public const string OrgChartView   = "OrgChart.View";
    public const string OrgChartCreate = "OrgChart.Create";
    public const string OrgChartEdit   = "OrgChart.Edit";
    public const string OrgChartDelete = "OrgChart.Delete";
    public const string OrgChartAssignHead = "OrgChart.AssignHead";

    // ── User Management ───────────────────────────────────────────────────────
    public const string UserManagementView   = "UserManagement.View";
    public const string UserManagementCreate = "UserManagement.Create";
    public const string UserManagementEdit   = "UserManagement.Edit";
    public const string UserManagementDelete = "UserManagement.Delete";

    // ── Permissions Management ────────────────────────────────────────────────
    public const string PermissionsManagementView    = "PermissionsManagement.View";
    public const string PermissionsManagementCreate  = "PermissionsManagement.Create";
    public const string PermissionsManagementEdit    = "PermissionsManagement.Edit";
    public const string PermissionsManagementDelete  = "PermissionsManagement.Delete";
    public const string PermissionsManagementApprove = "PermissionsManagement.Approve";

    // ── Roles ─────────────────────────────────────────────────────────────────
    public const string RolesView   = "Roles.View";
    public const string RolesCreate = "Roles.Create";
    public const string RolesEdit   = "Roles.Edit";
    public const string RolesDelete = "Roles.Delete";
    public const string RolesAssign = "Roles.Assign";

    // ── Risks ─────────────────────────────────────────────────────────────────
    public const string RisksView   = "Risks.View";
    public const string RisksCreate = "Risks.Create";
    public const string RisksEdit   = "Risks.Edit";
    public const string RisksDelete = "Risks.Delete";
    public const string RisksExport = "Risks.Export";

    // ── Email Templates ───────────────────────────────────────────────────────
    public const string EmailTemplatesView = "EmailTemplates.View";
    public const string EmailTemplatesEdit = "EmailTemplates.Edit";

    // ── Mail Server Configuration ─────────────────────────────────────────────
    public const string MailServerConfigView = "MailServerConfig.View";
    public const string MailServerConfigEdit = "MailServerConfig.Edit";

    // ── Data Sync (Admin Panel) ───────────────────────────────────────────────
    public const string DataSyncView = "DataSync.View";
    public const string DataSyncEdit = "DataSync.Edit";

    // ── Work Calendars (Admin Panel) ──────────────────────────────────────────
    public const string CalendarsView   = "Calendars.View";
    public const string CalendarsCreate = "Calendars.Create";
    public const string CalendarsEdit   = "Calendars.Edit";
    public const string CalendarsDelete = "Calendars.Delete";

    // ── Notifications ─────────────────────────────────────────────────────────
    public const string NotificationsView   = "Notifications.View";
    public const string NotificationsDelete = "Notifications.Delete";

    // ── Management Dashboard (Team Actions page) ──────────────────────────────
    public const string ManagementDashboardView = "ManagementDashboard.View";

    // ── Dashboards Management (WO-2026-11 D-1; Admin only by default) ─────────
    // Definitions, widgets, workspace links and user groups; Assign = dashboard
    // assignments and widget audiences (who sees what).
    public const string DashboardManagementView   = "DashboardManagement.View";
    public const string DashboardManagementCreate = "DashboardManagement.Create";
    public const string DashboardManagementEdit   = "DashboardManagement.Edit";
    public const string DashboardManagementDelete = "DashboardManagement.Delete";
    public const string DashboardManagementAssign = "DashboardManagement.Assign";

    // ── Outlook add-in (WO-2026-13 O-1, Q2) ───────────────────────────────────
    // Opens the add-in's routes (/api/outlook-addin). What a person can do inside it is still
    // decided by the existing permissions and the ownership rule.
    public const string OutlookAddinUse = "OutlookAddin.Use";

    // ── AI document parsing (WO-2026-14 MM-1, Q4; Admin only by default) ──────
    // The ConverterAPI connection settings, the stored key and the connection test.
    public const string DocumentAiView = "DocumentAi.View";
    public const string DocumentAiEdit = "DocumentAi.Edit";
}
