using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

/// <summary>
/// A dashboard definition (WO-2026-11 D-1): a named, ordered set of widgets from
/// the widget catalogue, assigned to roles, users and groups and optionally
/// limited to workspaces. A definition decides what is <b>shown</b>, never what
/// data can be read — data access stays with the existing resolvers and query
/// filters, and a workspace link only narrows.
/// <para>
/// A system dashboard (<see cref="IsSystem"/>, seeded by WO-2026-11 D-3 and found by
/// <see cref="SystemKey"/>) cannot be changed or deleted — only cloned and assigned.
/// Soft delete; names are unique among live dashboards without regard to case.
/// </para>
/// </summary>
public class Dashboard
{
    public Guid Id { get; set; }

    /// <summary>Display name (≤ 100) — trimmed, inner white space collapsed.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Upper-case <see cref="Name"/>; unique among live dashboards.</summary>
    public string NormalizedName { get; set; } = string.Empty;

    /// <summary>Optional text (≤ 1,000).</summary>
    public string? Description { get; set; }

    /// <summary>Seeded by the system; only its assignments can change, and it can be cloned.</summary>
    public bool IsSystem { get; set; }

    /// <summary>Stable key of a system dashboard (≤ 50, unique when set) so its seeder never matches by name. Null otherwise.</summary>
    public string? SystemKey { get; set; }

    /// <summary>False = shown to nobody, whatever its assignments.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>Order among dashboards of the same assignment rank (and in the admin list).</summary>
    public int SortOrder { get; set; }

    public bool IsDeleted { get; set; }

    /// <summary>
    /// WO-2026-12 F-6 (AM-1): the office workspace the dashboard's portfolio widgets are pinned to;
    /// null = the workspace the viewer chooses. Grants nothing: the viewer's own access still decides
    /// what is counted. No navigation (as the workspace links): never read through the Workspace filter.
    /// </summary>
    public Guid? OfficeWorkspaceId { get; set; }

    // ── WO-2026-12 F-8: dashboard context. Every default is today's behaviour. ──

    /// <summary>The filter bar shows the department tabs.</summary>
    public bool FilterDepartments { get; set; }

    /// <summary>The filter bar shows the project type filter.</summary>
    public bool FilterProjectType { get; set; }

    /// <summary>The filter bar shows the RAG filter.</summary>
    public bool FilterRag { get; set; }

    /// <summary>The filter bar shows the period filter.</summary>
    public bool FilterPeriod { get; set; }

    /// <summary>What the dashboard must be opened with; without it the viewer gets a picker.</summary>
    public DashboardParameter RequiredParameter { get; set; }

    /// <summary>The paper it prints on (always landscape).</summary>
    public DashboardPaperSize PrintPaperSize { get; set; }

    /// <summary>
    /// The dashboard a department opens (with the department as its parameter); null = a department filters this
    /// dashboard. Like every drill target: no navigation, Restrict; a target the viewer does not get falls back.
    /// </summary>
    public Guid? DepartmentDashboardId { get; set; }

    /// <summary>The dashboard a project opens (with the project as its parameter); null = the project's page.</summary>
    public Guid? ProjectDashboardId { get; set; }

    /// <summary>The dashboard "Open tracker" opens; null = no such link.</summary>
    public Guid? TrackerDashboardId { get; set; }

    /// <summary>The dashboard "Open roadmap" opens; null = no such link.</summary>
    public Guid? RoadmapDashboardId { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByUserId { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedByUserId { get; set; }

    // Navigation
    public ICollection<DashboardWidget> Widgets { get; set; } = new List<DashboardWidget>();
    public ICollection<DashboardAssignment> Assignments { get; set; } = new List<DashboardAssignment>();
    public ICollection<DashboardWorkspace> Workspaces { get; set; } = new List<DashboardWorkspace>();
}
