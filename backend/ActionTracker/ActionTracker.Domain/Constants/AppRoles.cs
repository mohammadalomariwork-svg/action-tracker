namespace ActionTracker.Domain.Constants;

/// <summary>
/// Single source of truth for all application role names.
/// Use these constants everywhere roles are referenced to avoid magic strings.
/// </summary>
public static class AppRoles
{
    // ── System-level roles ───────────────────────────────────────────────────
    /// <summary>Full system access, admin panel, all management capabilities.</summary>
    public const string Admin = "Admin";

    /// <summary>Workspace-scoped admin: creates workspaces and manages user access within their org unit.</summary>
    public const string WorkspaceAdmin = "Workspace Admin";

    // ── PMO roles ────────────────────────────────────────────────────────────
    /// <summary>Cross-portfolio visibility, approve charters, set standards, strategic reporting.</summary>
    public const string PmoHead = "PMO Head";

    /// <summary>Portfolio reporting, data entry support, no approval authority.</summary>
    public const string PmoAnalyst = "PMO Analyst";

    // ── Project roles ────────────────────────────────────────────────────────
    /// <summary>Approves charter and closure, monitors project health, high-level view.</summary>
    public const string ProjectSponsor = "Project Sponsor";

    /// <summary>Full project management: create/edit all project artifacts, manage team, submit reports.</summary>
    public const string ProjectManager = "Project Manager";

    /// <summary>Supports PM: data entry, scheduling support, document management, no approval.</summary>
    public const string ProjectCoordinator = "Project Coordinator";

    /// <summary>Assigned action items, log progress, raise issues, view project data.</summary>
    public const string TeamMember = "Team Member";

    // ── Strategy roles ───────────────────────────────────────────────────────
    /// <summary>
    /// Edits strategic objectives and KPIs for the user's assigned org unit
    /// (level ≥ 2) and all of its descendants. Cannot see, edit, or delete
    /// items outside that scope. Assigning this role to a user whose org-unit
    /// level is &lt; 2 is rejected.
    /// </summary>
    public const string StrategyEditor = "Strategy Editor";

    // ── Executive roles ──────────────────────────────────────────────────────
    /// <summary>
    /// A vice president (WO-2026-12 F-5, AM-4). Read-only defaults for the executive dashboards
    /// plus ActionItems.Create. The role decides whose created items are office actions (AM-2)
    /// and, from W-6, who gets the executive dashboards (AM-5). It grants no data access by
    /// itself: a VP sees what their workspace memberships and project roles allow.
    /// </summary>
    public const string VP = "VP";

    // ── Legacy roles (kept for backward compatibility) ───────────────────────
    /// <summary>Legacy generic manager role — preserved as originally configured in the database.</summary>
    public const string Manager = "Manager";

    /// <summary>Legacy generic user role — preserved as originally configured in the database.</summary>
    public const string User = "User";

    /// <summary>Legacy read-only role — preserved as originally configured in the database.</summary>
    public const string Viewer = "Viewer";
}
