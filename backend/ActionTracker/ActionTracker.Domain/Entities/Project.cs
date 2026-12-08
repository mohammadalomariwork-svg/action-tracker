using ActionTracker.Domain.Enums;

namespace ActionTracker.Domain.Entities;

public class Project
{
    public Guid Id { get; set; }

    /// <summary>Auto-generated code in format PRJ-2025-001.</summary>
    public string ProjectCode { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }

    public Guid WorkspaceId { get; set; }

    /// <summary>Global classification (shown as "Classification (global)"); drives the approval chain.</summary>
    public ProjectType ProjectType { get; set; }

    /// <summary>
    /// Optional internal classification of the project's own workspace
    /// (WO-2026-11 P-1). A label only — outside the approval workflows and the
    /// date freeze.
    /// </summary>
    public Guid? InternalClassificationId { get; set; }

    public ProjectStatus Status { get; set; } = ProjectStatus.Draft;

    /// <summary>Required when ProjectType is Strategic.</summary>
    public Guid? StrategicObjectiveId { get; set; }

    public ActionPriority Priority { get; set; }

    /// <summary>Project manager — single user (internal or external).</summary>
    public string ProjectManagerUserId { get; set; } = string.Empty;

    /// <summary>Owner department / org unit from existing org chart.</summary>
    public Guid? OwnerOrgUnitId { get; set; }

    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedEndDate { get; set; }

    /// <summary>Set when project goes Active.</summary>
    public DateTime? ActualStartDate { get; set; }

    /// <summary>
    /// 2026-12-08: the day the project actually ended. Set to today when it moves to Completed
    /// (unless the same save supplies it), editable while Completed; null on every other status
    /// and on projects completed before the column existed. See <c>ProjectActualDates</c>.
    /// </summary>
    public DateTime? ActualEndDate { get; set; }

    /// <summary>Decimal, nullable at creation. Currency is always AED.</summary>
    public decimal? ApprovedBudget { get; set; }

    /// <summary>Always AED.</summary>
    public string Currency { get; set; } = "AED";

    /// <summary>
    /// True once the project has a baseline: set on approval / operational submit
    /// together with the baseline dates (WO-2026-11 P-4b).
    /// </summary>
    public bool IsBaselined { get; set; } = false;

    /// <summary>
    /// The planned start at the moment the project was approved (operational: submitted)
    /// — WO-2026-11 P-4b (AM-6). Never changed by a later edit; null before the baseline.
    /// </summary>
    public DateTime? BaselinePlannedStartDate { get; set; }

    /// <summary>The planned end at the baseline (P-4b). Non-null = the project has a baseline.</summary>
    public DateTime? BaselinePlannedEndDate { get; set; }

    public bool IsDeleted { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
    public string? CreatedBy { get; set; }

    // Navigation
    public Workspace Workspace { get; set; } = null!;
    public StrategicObjective? StrategicObjective { get; set; }
    public WorkspaceProjectClassification? InternalClassification { get; set; }
    public ApplicationUser ProjectManager { get; set; } = null!;
    public OrgUnit? OwnerOrgUnit { get; set; }
    public ICollection<ProjectSponsor> Sponsors { get; set; } = new List<ProjectSponsor>();
    /// <summary>Additional project managers, viewers and team members (WO-2026-11 P-2).</summary>
    public ICollection<ProjectMember> People { get; set; } = new List<ProjectMember>();
    public ICollection<ProjectRisk> Risks { get; set; } = new List<ProjectRisk>();
    public ICollection<ProjectApprovalRequest> ApprovalRequests { get; set; } = new List<ProjectApprovalRequest>();
}
