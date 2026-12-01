namespace ActionTracker.Application.Features.Projects.DTOs;

/// <summary>
/// WO-2026-11 P-4, rule 6: <c>GET /api/projects/{id}/date-conflicts</c> — the project's
/// existing records that break rule 5 (planned dates nest: item in its milestone,
/// milestone in its project), read-only, so project managers can fix legacy data.
/// Live records the caller can see; nothing is changed.
/// </summary>
public class ProjectDateConflictsDto
{
    public Guid ProjectId { get; set; }
    public DateTime ProjectPlannedStartDate { get; set; }
    public DateTime ProjectPlannedEndDate { get; set; }

    /// <summary>
    /// Per caller (WO-2026-11 P-4b): this caller cannot change the planned dates of the project
    /// and its milestones now — true unless they manage it and it is Draft, Active or On Hold.
    /// </summary>
    public bool PlannedDatesFrozen { get; set; }

    public List<MilestoneDateConflictDto> MilestonesOutsideProject { get; set; } = new();
    public List<ItemDateConflictDto> ItemsOutsideMilestone { get; set; } = new();

    /// <summary>
    /// Information, not a conflict: project items with no live milestone of this project
    /// (left untouched by P-4 — new project items always go into a milestone).
    /// </summary>
    public List<ItemWithoutMilestoneDto> ItemsWithoutMilestone { get; set; } = new();

    /// <summary>Milestones outside the project plus items outside their milestone.</summary>
    public int ConflictCount => MilestonesOutsideProject.Count + ItemsOutsideMilestone.Count;
}

public class MilestoneDateConflictDto
{
    public Guid MilestoneId { get; set; }
    public string MilestoneCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedDueDate { get; set; }
    public bool StartsBeforeProject { get; set; }
    public bool EndsAfterProject { get; set; }
}

public class ItemDateConflictDto
{
    public Guid ActionItemId { get; set; }
    public string ActionId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTime? PlannedStartDate { get; set; }
    public DateTime PlannedEndDate { get; set; }
    public Guid MilestoneId { get; set; }
    public string MilestoneCode { get; set; } = string.Empty;
    public string MilestoneName { get; set; } = string.Empty;
    public DateTime MilestonePlannedStartDate { get; set; }
    public DateTime MilestonePlannedDueDate { get; set; }
    public bool StartBeforeMilestone { get; set; }
    public bool StartAfterMilestone { get; set; }
    public bool EndBeforeMilestone { get; set; }
    public bool EndAfterMilestone { get; set; }
}

public class ItemWithoutMilestoneDto
{
    public Guid ActionItemId { get; set; }
    public string ActionId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public DateTime? PlannedStartDate { get; set; }
    public DateTime PlannedEndDate { get; set; }
}
