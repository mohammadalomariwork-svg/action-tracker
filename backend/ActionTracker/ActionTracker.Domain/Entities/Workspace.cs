using System.ComponentModel.DataAnnotations;

namespace ActionTracker.Domain.Entities;

public class Workspace
{
    public Guid Id { get; set; }

    [Required]
    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [Required]
    [MaxLength(200)]
    public string OrganizationUnit { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Private workspaces are visible only to their own admins and members.
    /// Everyone else — including system Admins / PMO roles — cannot see the
    /// workspace, and its projects / milestones / action items are excluded
    /// from every query and aggregate (enforced by EF global query filters).
    /// </summary>
    public bool IsPrivate { get; set; }

    /// <summary>Foreign key to the OrgUnit this workspace belongs to (for access scoping).</summary>
    public Guid? OrgUnitId { get; set; }

    /// <summary>
    /// WO-2026-16 SW-1: the division workspace this one belongs to; null = top-level. Two levels only, never with
    /// a private workspace (<c>WorkspaceHierarchyRules</c>). <b>Id only, on purpose no navigation:</b> a query filter
    /// must never walk Workspace → Workspace → Project. It gives nobody access.
    /// </summary>
    public Guid? ParentWorkspaceId { get; set; }

    /// <summary>
    /// The single linked plan before WO-2026-15 ST-1. <b>No longer read or written</b>: the links
    /// are in <see cref="WorkspaceStrategicPlan"/> (migration <c>Add_WorkspaceStrategicPlans</c>
    /// copied every value). Kept mapped so the column and its data are not dropped.
    /// </summary>
    public Guid? StrategicPlanId { get; set; }

    /// <summary>
    /// Working calendar used for this workspace's date calculations.
    /// Null means "use the default calendar".
    /// </summary>
    public Guid? WorkCalendarId { get; set; }

    public WorkCalendar? WorkCalendar { get; set; }

    /// <summary>
    /// WO-2026-12 F-6 (AM-3): a project of this workspace is amber from this many working days
    /// behind its baseline. Set together with <see cref="HealthRedAboveWorkingDays"/> or not at all;
    /// null = the system default (<c>Portfolio:AmberFromWorkingDays</c>).
    /// </summary>
    public int? HealthAmberFromWorkingDays { get; set; }

    /// <summary>
    /// WO-2026-12 F-6 (AM-3): a project of this workspace is red above this many working days
    /// behind its baseline. Null = the system default (<c>Portfolio:RedAboveWorkingDays</c>).
    /// </summary>
    public int? HealthRedAboveWorkingDays { get; set; }

    public ICollection<WorkspaceAdmin> Admins { get; set; } = new List<WorkspaceAdmin>();

    public ICollection<WorkspaceMember> Members { get; set; } = new List<WorkspaceMember>();

    /// <summary>Users eligible to be picked as Project Manager in this workspace.</summary>
    public ICollection<WorkspaceProjectManager> ProjectManagers { get; set; }
        = new List<WorkspaceProjectManager>();

    /// <summary>
    /// Sequential chain of approvers for strategic projects in this workspace.
    /// Operational projects bypass approval; only strategic projects consult
    /// this chain.
    /// </summary>
    public ICollection<WorkspaceStrategicProjectApprover> StrategicProjectApprovers { get; set; }
        = new List<WorkspaceStrategicProjectApprover>();

    /// <summary>WO-2026-12 F-6: people whose created items count as this office's office actions, like a VP's.</summary>
    public ICollection<WorkspaceOfficeStaff> OfficeStaff { get; set; } = new List<WorkspaceOfficeStaff>();
}
