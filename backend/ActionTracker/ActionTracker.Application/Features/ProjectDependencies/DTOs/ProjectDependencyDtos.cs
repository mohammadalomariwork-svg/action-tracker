using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectDependencies.DTOs;

/// <summary>
/// The dependencies of one project as the caller sees them (<c>GET /api/projects/{id}/dependencies</c>).
/// Only dependencies whose both ends the caller sees are here — a hidden end leaves no trace, not even
/// a count.
/// </summary>
public class ProjectDependencyListDto
{
    public Guid ProjectId { get; set; }

    /// <summary>What this project (or one of its milestones) needs from another project.</summary>
    public List<ProjectDependencyDto> Needs { get; set; } = new();

    /// <summary>Other projects that need this project (or one of its milestones).</summary>
    public List<ProjectDependencyDto> NeededBy { get; set; } = new();

    /// <summary>Between two milestones of this project (the project Gantt draws them as arrows).</summary>
    public List<ProjectDependencyDto> Inside { get; set; } = new();

    /// <summary>The caller may add a dependency to this project now (manages it, and it is open).</summary>
    public bool CanAdd { get; set; }

    /// <summary>Why a manager cannot add or remove dependencies now (the project is closed); null otherwise.</summary>
    public string? ClosedReason { get; set; }
}

/// <summary>One dependency: the successor needs the predecessor to finish first. Display only.</summary>
public class ProjectDependencyDto
{
    public Guid Id { get; set; }
    public DependencyEndDto Predecessor { get; set; } = new();
    public DependencyEndDto Successor { get; set; } = new();
    public string? Note { get; set; }

    /// <summary>
    /// Working days (the successor's workspace calendar) between the predecessor finishing and the
    /// successor starting; negative = a conflict (<c>DependencyRules.SlackWorkingDays</c>).
    /// </summary>
    public int SlackWorkingDays { get; set; }

    /// <summary>The successor is planned to start before the predecessor finishes.</summary>
    public bool IsConflict { get; set; }

    public string CreatedByUserId { get; set; } = string.Empty;
    public string CreatedByName { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }

    /// <summary>The caller may delete it now: manages the successor's project, and that project is open.</summary>
    public bool CanDelete { get; set; }
}

/// <summary>One end of a dependency: a project, or one of its milestones, with the planned day that counts.</summary>
public class DependencyEndDto
{
    public Guid ProjectId { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public ProjectStatus ProjectStatus { get; set; }

    public Guid? MilestoneId { get; set; }
    public string? MilestoneCode { get; set; }
    public string? MilestoneName { get; set; }
    public bool? MilestoneIsGate { get; set; }
    public bool? MilestoneIsKey { get; set; }

    /// <summary>
    /// The planned day the dependency measures from or to: a predecessor's milestone due day or project
    /// end; a successor's milestone start or project start (midnight UTC).
    /// </summary>
    public DateTime Date { get; set; }
}

/// <summary>Body of <c>POST /api/projects/{id}/dependencies</c> — the route's project is the successor.</summary>
public class CreateProjectDependencyDto
{
    /// <summary>The project this one needs (any project the caller sees, in any status).</summary>
    public Guid PredecessorProjectId { get; set; }

    /// <summary>Optional milestone of the predecessor project (not its General milestone); null = the project's end.</summary>
    public Guid? PredecessorMilestoneId { get; set; }

    /// <summary>Optional milestone of this project (not its General milestone); null = this project's start.</summary>
    public Guid? SuccessorMilestoneId { get; set; }

    /// <summary>Optional, ≤ 500 characters.</summary>
    public string? Note { get; set; }
}

/// <summary>Projects the Add form offers (<c>GET /api/projects/{id}/dependencies/candidates</c>).</summary>
public class DependencyCandidateListDto
{
    public List<DependencyCandidateDto> Items { get; set; } = new();

    /// <summary>More projects match than were returned — the user should type more of the code or name.</summary>
    public bool HasMore { get; set; }
}

/// <summary>A project that can be chosen as an end, with its milestones (the General milestone is never offered).</summary>
public class DependencyCandidateDto
{
    public Guid ProjectId { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public ProjectStatus Status { get; set; }
    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedEndDate { get; set; }

    /// <summary>This is the project the form is for: only its milestones can be linked to each other.</summary>
    public bool IsThisProject { get; set; }

    public List<DependencyCandidateMilestoneDto> Milestones { get; set; } = new();
}

public class DependencyCandidateMilestoneDto
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedDueDate { get; set; }
    public bool IsGate { get; set; }
    public bool IsKeyMilestone { get; set; }
}
