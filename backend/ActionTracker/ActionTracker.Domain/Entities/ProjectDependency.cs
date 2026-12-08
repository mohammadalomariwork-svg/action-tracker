namespace ActionTracker.Domain.Entities;

/// <summary>
/// A dependency between two projects, or between milestones (WO-2026-12 F-4): the successor
/// (a project, or one of its milestones) needs the predecessor (a project, or one of its
/// milestones) to finish first. <b>Display only</b> — a dependency never moves a date.
/// <para>
/// Mostly across projects; inside one project only from one milestone to another (the project
/// Gantt draws those as arrows). Created and deleted by whoever may manage the successor's project,
/// while it is open (Draft, Active, On Hold), and who sees the predecessor. No self-link, duplicate
/// or cycle. A dependency is read only by someone who sees both ends (query filter): a hidden end
/// leaves no trace. Deleting a project or milestone soft-deletes its dependencies in the same save;
/// restoring a project brings back the ones deleted with it (same <see cref="UpdatedAt"/> stamp).
/// </para>
/// </summary>
public class ProjectDependency
{
    public Guid Id { get; set; }

    public Guid PredecessorProjectId { get; set; }

    /// <summary>Optional milestone of the predecessor project; null = the project itself (its planned end).</summary>
    public Guid? PredecessorMilestoneId { get; set; }

    public Guid SuccessorProjectId { get; set; }

    /// <summary>Optional milestone of the successor project; null = the project itself (its planned start).</summary>
    public Guid? SuccessorMilestoneId { get; set; }

    public string? Note { get; set; }

    public string CreatedByUserId { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Stamped on every change by the save (the delete stamp a project restore matches).</summary>
    public DateTime? UpdatedAt { get; set; }

    public string? DeletedByUserId { get; set; }

    /// <summary>Soft delete. A concurrency token: of two deletes at the same moment one wins.</summary>
    public bool IsDeleted { get; set; }

    // Navigation
    public Project PredecessorProject { get; set; } = null!;
    public Milestone? PredecessorMilestone { get; set; }
    public Project SuccessorProject { get; set; } = null!;
    public Milestone? SuccessorMilestone { get; set; }
    public ApplicationUser CreatedBy { get; set; } = null!;
}
