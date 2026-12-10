using ActionTracker.Application.Permissions;
using ActionTracker.Domain.Constants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Infrastructure.Data;

/// <summary>
/// Seeds the default role permissions for all eight system roles.
/// Idempotent — only inserts records that do not already exist
/// (checked by RoleName + AreaId + ActionId combination).
/// Must run AFTER PermissionCatalogSeeder.
/// </summary>
public static class DefaultRolePermissionsSeeder
{
    public static async Task SeedAsync(AppDbContext db, ILogger logger)
    {
        // ── Collect all desired (roleName, areaId, areaName, actionId, actionName) ─
        var desired = BuildDesiredPermissions().ToList();

        // ── Load existing (roleName, areaId, actionId) keys ──────────────────
        var existingKeys = await db.RolePermissions
            .IgnoreQueryFilters()
            .Select(r => new RolePermissionKey(r.RoleName, r.AreaId, r.ActionId))
            .ToListAsync();

        var existingSet = existingKeys.ToHashSet();

        // ── Build missing rows ────────────────────────────────────────────────
        var now      = DateTime.UtcNow;
        var toInsert = new List<RolePermission>();

        foreach (var (roleName, areaId, areaName, actionId, actionName) in desired)
        {
            var key = new RolePermissionKey(roleName, areaId, actionId);
            if (existingSet.Contains(key)) continue;

            toInsert.Add(new RolePermission
            {
                Id         = Guid.NewGuid(),
                RoleName   = roleName,
                AreaId     = areaId,
                AreaName   = areaName,
                ActionId   = actionId,
                ActionName = actionName,
                IsActive   = true,
                IsDeleted  = false,
                CreatedAt  = now,
                CreatedBy  = "system",
            });
        }

        if (toInsert.Count == 0)
        {
            logger.LogInformation("DefaultRolePermissionsSeeder: all permissions already seeded, nothing to insert.");
            return;
        }

        await db.RolePermissions.AddRangeAsync(toInsert);
        await db.SaveChangesAsync();

        logger.LogInformation(
            "DefaultRolePermissionsSeeder: inserted {Count} role permission(s).",
            toInsert.Count);
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Permission matrix
    // ─────────────────────────────────────────────────────────────────────────

    private static IEnumerable<(string Role, Guid AreaId, string AreaName, Guid ActionId, string ActionName)>
        BuildDesiredPermissions()
    {
        // ── Convenience aliases ───────────────────────────────────────────────
        // Areas
        var dash    = (PermissionCatalogSeeder.AreaDashboard,             "Dashboard");
        var ws      = (PermissionCatalogSeeder.AreaWorkspaces,            "Workspaces");
        var proj    = (PermissionCatalogSeeder.AreaProjects,              "Projects");
        var mile    = (PermissionCatalogSeeder.AreaMilestones,            "Milestones");
        var ai      = (PermissionCatalogSeeder.AreaActionItems,           "ActionItems");
        var so      = (PermissionCatalogSeeder.AreaStrategicObjectives,   "StrategicObjectives");
        var kpi     = (PermissionCatalogSeeder.AreaKPIs,                  "KPIs");
        var rep     = (PermissionCatalogSeeder.AreaReports,               "Reports");
        var org     = (PermissionCatalogSeeder.AreaOrgChart,              "OrgChart");
        var um      = (PermissionCatalogSeeder.AreaUserManagement,        "UserManagement");
        var pm      = (PermissionCatalogSeeder.AreaPermissionsManagement, "PermissionsManagement");
        var roles   = (PermissionCatalogSeeder.AreaRoles,                 "Roles");
        var risks   = (PermissionCatalogSeeder.AreaRisks,                 "Risks");
        var emailT  = (PermissionCatalogSeeder.AreaEmailTemplates,        "EmailTemplates");
        var notif   = (PermissionCatalogSeeder.AreaNotifications,         "Notifications");
        var sp      = (PermissionCatalogSeeder.AreaStrategicPlans,        "StrategicPlans");
        var ka      = (PermissionCatalogSeeder.AreaKpiActuals,            "KpiActuals");
        var mailCfg = (PermissionCatalogSeeder.AreaMailServerConfig,      "MailServerConfig");
        var dataSync= (PermissionCatalogSeeder.AreaDataSync,              "DataSync");
        var calendars = (PermissionCatalogSeeder.AreaCalendars,           "Calendars");

        // Actions
        var view       = (PermissionCatalogSeeder.ActionView,       "View");
        var create     = (PermissionCatalogSeeder.ActionCreate,     "Create");
        var edit       = (PermissionCatalogSeeder.ActionEdit,       "Edit");
        var delete     = (PermissionCatalogSeeder.ActionDelete,     "Delete");
        var approve    = (PermissionCatalogSeeder.ActionApprove,    "Approve");
        var export     = (PermissionCatalogSeeder.ActionExport,     "Export");
        var assign     = (PermissionCatalogSeeder.ActionAssign,     "Assign");
        var assignHead = (PermissionCatalogSeeder.ActionAssignHead, "AssignHead");

        var allActions = new[] { view, create, edit, delete, approve, export, assign };

        // Local helper
        static (string, Guid, string, Guid, string) P(
            string role,
            (Guid Id, string Name) area,
            (Guid Id, string Name) action)
            => (role, area.Id, area.Name, action.Id, action.Name);

        // ── Admin — every area × every action ─────────────────────────────────
        var allAreas = new[] { dash, ws, proj, mile, ai, so, kpi, rep, org, um, pm, roles, risks, emailT, notif, sp, ka, mailCfg, dataSync, calendars };
        foreach (var area   in allAreas)
        foreach (var action in allActions)
            yield return P(AppRoles.Admin, area, action);

        // ── PMO Head — full on 10 areas, View on PermissionsManagement + Roles ─
        var pmoFullAreas = new[] { dash, proj, mile, ai, so, kpi, rep, ws, org, um };
        foreach (var area   in pmoFullAreas)
        foreach (var action in allActions)
            yield return P(AppRoles.PmoHead, area, action);
        yield return P(AppRoles.PmoHead, pm,    view);
        yield return P(AppRoles.PmoHead, roles, view);

        // ── PMO Analyst — View+Create+Edit on 6 areas, View-only on 3 ─────────
        var analyRich = new[] { proj, mile, ai, so, kpi, rep };
        var vce       = new[] { view, create, edit };
        foreach (var area   in analyRich)
        foreach (var action in vce)
            yield return P(AppRoles.PmoAnalyst, area, action);
        foreach (var area in new[] { dash, ws, org })
            yield return P(AppRoles.PmoAnalyst, area, view);

        // ── Project Sponsor — View+Approve on 5 areas, View-only on 2 ─────────
        var sponsorRich = new[] { proj, mile, ai, rep, kpi };
        foreach (var area in sponsorRich)
        {
            yield return P(AppRoles.ProjectSponsor, area, view);
            yield return P(AppRoles.ProjectSponsor, area, approve);
        }
        foreach (var area in new[] { dash, so })
            yield return P(AppRoles.ProjectSponsor, area, view);

        // ── Project Manager ───────────────────────────────────────────────────
        var pmRich   = new[] { proj, mile, rep };
        var vcdeExp  = new[] { view, create, edit, delete, export };
        foreach (var area   in pmRich)
        foreach (var action in vcdeExp)
            yield return P(AppRoles.ProjectManager, area, action);

        // ActionItems: View+Create+Edit+Delete+Approve+Export+Assign
        foreach (var action in new[] { view, create, edit, delete, approve, export, assign })
            yield return P(AppRoles.ProjectManager, ai, action);

        foreach (var area in new[] { dash, kpi, so })
            yield return P(AppRoles.ProjectManager, area, view);

        // ── Project Coordinator ───────────────────────────────────────────────
        foreach (var area   in new[] { ai, mile })
        foreach (var action in vce)
            yield return P(AppRoles.ProjectCoordinator, area, action);
        foreach (var area in new[] { proj, dash, rep })
            yield return P(AppRoles.ProjectCoordinator, area, view);

        // ── Team Member — View+Create+Edit on ActionItems, View-only on 3 ────
        // Create (WO-2026-11 A-1b): POST /api/action-items now requires
        // ActionItems.Create; production already granted it to Team Member.
        yield return P(AppRoles.TeamMember, ai, view);
        yield return P(AppRoles.TeamMember, ai, create);
        yield return P(AppRoles.TeamMember, ai, edit);
        foreach (var area in new[] { proj, mile, dash })
            yield return P(AppRoles.TeamMember, area, view);

        // ── Workspace Admin — full on 3 areas, View-only on 4 ────────────────
        foreach (var area   in new[] { ws, org, um })
        foreach (var action in allActions)
            yield return P(AppRoles.WorkspaceAdmin, area, action);
        foreach (var area in new[] { dash, proj, ai, rep })
            yield return P(AppRoles.WorkspaceAdmin, area, view);
        yield return P(AppRoles.WorkspaceAdmin, roles, view);

        // ══════════════════════════════════════════════════════════════════════
        // New areas: Risks, EmailTemplates, Notifications
        // ══════════════════════════════════════════════════════════════════════

        // Manager (PMO Head, PMO Analyst, Project Manager, Project Coordinator)
        // → Risks: View, Create, Edit, Export
        foreach (var role in new[] { AppRoles.PmoHead, AppRoles.PmoAnalyst, AppRoles.ProjectManager })
        foreach (var action in new[] { view, create, edit, export })
            yield return P(role, risks, action);

        // → Notifications: View, Delete (for Manager-tier roles)
        foreach (var role in new[] { AppRoles.PmoHead, AppRoles.PmoAnalyst, AppRoles.ProjectManager, AppRoles.ProjectCoordinator })
        foreach (var action in new[] { view, delete })
            yield return P(role, notif, action);

        // Project Sponsor — Risks: View
        yield return P(AppRoles.ProjectSponsor, risks, view);
        yield return P(AppRoles.ProjectSponsor, notif, view);
        yield return P(AppRoles.ProjectSponsor, notif, delete);

        // Project Coordinator — Risks: View
        yield return P(AppRoles.ProjectCoordinator, risks, view);

        // Team Member — Risks: View; Notifications: View, Delete
        yield return P(AppRoles.TeamMember, risks, view);
        yield return P(AppRoles.TeamMember, notif, view);
        yield return P(AppRoles.TeamMember, notif, delete);

        // Workspace Admin — Notifications: View, Delete
        yield return P(AppRoles.WorkspaceAdmin, notif, view);
        yield return P(AppRoles.WorkspaceAdmin, notif, delete);

        // Viewer — Risks: View; Notifications: View
        yield return P("Viewer", risks, view);
        yield return P("Viewer", notif, view);

        // ══════════════════════════════════════════════════════════════════════
        // Strategy Editor — scoped to user's OrgUnit (level ≥ 2) + descendants.
        // The role grants the permissions; scope filtering is enforced in
        // StrategicObjectiveService / KpiService at request time.
        // ══════════════════════════════════════════════════════════════════════
        var strategyVcde = new[] { view, create, edit, delete };
        foreach (var area   in new[] { so, kpi })
        foreach (var action in strategyVcde)
            yield return P(AppRoles.StrategyEditor, area, action);

        // Navigation / supporting reads
        yield return P(AppRoles.StrategyEditor, dash,  view);
        yield return P(AppRoles.StrategyEditor, org,   view);
        yield return P(AppRoles.StrategyEditor, notif, view);

        // ══════════════════════════════════════════════════════════════════════
        // Strategic Plans (CR-001-A baseline).
        // CR-001-C tightens Create to Admin/PMO Head only and removes any
        // Strategy Editor Create permission via the cleanup step in SeedAsync.
        // ══════════════════════════════════════════════════════════════════════
        // Admin already gets all strategic-plan actions via the allAreas loop above.

        // PMO Head: View only here. (Create is granted in CR-001-C cleanup section
        //  via explicit yield to keep this seeder one-pass.)
        yield return P(AppRoles.PmoHead, sp, view);
        yield return P(AppRoles.PmoHead, sp, create);

        // PMO Analyst: View
        yield return P(AppRoles.PmoAnalyst, sp, view);

        // Project Manager: View
        yield return P(AppRoles.ProjectManager, sp, view);

        // Workspace Admin: View
        yield return P(AppRoles.WorkspaceAdmin, sp, view);

        // Strategy Editor: View + Edit (no Create / Delete / Approve)
        yield return P(AppRoles.StrategyEditor, sp, view);
        yield return P(AppRoles.StrategyEditor, sp, edit);

        // ══════════════════════════════════════════════════════════════════════
        // CR-001-H — Org-unit head assignment.
        // Admin already gets OrgChart.AssignHead via the allAreas × allActions
        // loop above. PMO Head needs the dedicated AssignHead action explicitly
        // because allActions does not include it.
        // ══════════════════════════════════════════════════════════════════════
        yield return P(AppRoles.Admin,   org, assignHead);
        yield return P(AppRoles.PmoHead, org, assignHead);

        // ══════════════════════════════════════════════════════════════════════
        // CR-001-F — KPI Actuals.
        // Admin already gets all KpiActual actions via the allAreas loop. Approve
        // is a safety net — actual reviewer authority is the AssignedReviewerUserId
        // check inside the workflow service.
        // ══════════════════════════════════════════════════════════════════════
        // PMO Head: View
        yield return P(AppRoles.PmoHead, ka, view);
        // PMO Analyst: View
        yield return P(AppRoles.PmoAnalyst, ka, view);
        // Project Manager: View (read-only)
        yield return P(AppRoles.ProjectManager, ka, view);
        // Workspace Admin: View (read-only)
        yield return P(AppRoles.WorkspaceAdmin, ka, view);
        // Strategy Editor: View + Create + Edit (no Approve)
        yield return P(AppRoles.StrategyEditor, ka, view);
        yield return P(AppRoles.StrategyEditor, ka, create);
        yield return P(AppRoles.StrategyEditor, ka, edit);

        // ══════════════════════════════════════════════════════════════════════
        // Work calendars (WO-2026-11 C-1).
        // Admin already gets every Calendars action via the allAreas loop.
        // Workspace Admin: View only (needed to pick a calendar for a workspace).
        // ══════════════════════════════════════════════════════════════════════
        yield return P(AppRoles.WorkspaceAdmin, calendars, view);

        // ══════════════════════════════════════════════════════════════════════
        // Dashboards Management (WO-2026-11 D-1) — Admin only, and only the five
        // actions the catalogue maps (so not through the allAreas × allActions loop).
        // ══════════════════════════════════════════════════════════════════════
        var dashMgmt = (PermissionCatalogSeeder.AreaDashboardManagement, "DashboardManagement");
        foreach (var action in new[] { view, create, edit, delete, assign })
            yield return P(AppRoles.Admin, dashMgmt, action);

        // ══════════════════════════════════════════════════════════════════════
        // VP (WO-2026-12 F-5, AM-4; KpiActuals.View added by the owner) — read-only,
        // enough for the executive dashboards to draw, plus ActionItems.Create (a VP
        // assigns actions). Nothing that edits projects, no ManagementDashboard.View,
        // no administration. Ten rows.
        // ══════════════════════════════════════════════════════════════════════
        foreach (var area in new[] { dash, proj, mile, ai, ws, so, kpi, sp, ka })
            yield return P(AppRoles.VP, area, view);
        yield return P(AppRoles.VP, ai, create);

        // ══════════════════════════════════════════════════════════════════════
        // Outlook add-in (WO-2026-13 O-1, Q2) — Use, for every role that holds
        // ActionItems.Create above (OutlookAddinPermissionSeedTests keeps the two
        // lists equal). What a person can do inside the add-in is still decided by
        // ActionItems.Create / Projects.Create and the ownership rule. As for every
        // grant, a row an administrator removed is never added again.
        // ══════════════════════════════════════════════════════════════════════
        var outlook = (PermissionCatalogSeeder.AreaOutlookAddin, "OutlookAddin");
        var use     = (PermissionCatalogSeeder.ActionUse,        "Use");
        foreach (var role in OutlookAddinRoles)
            yield return P(role, outlook, use);

        // ══════════════════════════════════════════════════════════════════════
        // AI document parsing (WO-2026-14 MM-1, Q4) — View and Edit, Admin only.
        // Importing minutes needs no new permission (Projects.Edit / ActionItems.Create).
        // ══════════════════════════════════════════════════════════════════════
        var documentAi = (PermissionCatalogSeeder.AreaDocumentAi, "DocumentAi");
        yield return P(AppRoles.Admin, documentAi, view);
        yield return P(AppRoles.Admin, documentAi, edit);
    }

    /// <summary>The roles granted <c>OutlookAddin.Use</c> by default: those holding <c>ActionItems.Create</c> in this seeder.</summary>
    private static readonly string[] OutlookAddinRoles =
    {
        AppRoles.Admin, AppRoles.PmoHead, AppRoles.PmoAnalyst, AppRoles.ProjectManager,
        AppRoles.ProjectCoordinator, AppRoles.TeamMember, AppRoles.VP,
    };

    // ─────────────────────────────────────────────────────────────────────────
    // Helper — value-equality key for duplicate detection
    // ─────────────────────────────────────────────────────────────────────────

    private readonly record struct RolePermissionKey(
        string RoleName,
        Guid   AreaId,
        Guid   ActionId);
}
