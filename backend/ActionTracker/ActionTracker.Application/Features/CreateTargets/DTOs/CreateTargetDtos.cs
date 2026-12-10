using ActionTracker.Application.Common.Extensions;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.CreateTargets.DTOs;

/// <summary>
/// The create permissions of the caller, evaluated by the API layer with the same policies the
/// web routes check (<c>ActionItems.Create</c> on <c>POST /api/action-items</c>,
/// <c>Projects.Create</c> on <c>POST /api/projects</c>). Without one, the matching create is
/// refused (403), so no place is a target for it.
/// </summary>
public sealed record CreatePermissions(bool ActionItemsCreate, bool ProjectsCreate);

/// <summary>What is to be created in a workspace target (<c>for=</c>).</summary>
public enum CreateTargetKind
{
    /// <summary>A standalone action item (no project).</summary>
    ActionItem = 1,

    /// <summary>A project (created as Draft).</summary>
    Project = 2,
}

/// <summary>
/// WO-2026-15 CM-1 (Q3): which targets to list. The default is O-1's — every place where the
/// create is accepted; the Outlook add-in always asks for it, so its answers do not change.
/// </summary>
public enum CreateTargetAssignee
{
    /// <summary>Every place where the create would be accepted (WO-2026-13 O-1).</summary>
    Anyone = 0,

    /// <summary>
    /// Only places whose assignee pool — the list the web forms offer — holds the caller: the
    /// committee inbox, where the caller assigns the action to themself. Action items only.
    /// </summary>
    Caller = 1,
}

/// <summary>
/// A workspace where the create would be accepted for the caller (WO-2026-13 O-1). For a
/// project target also whether the caller is on the workspace's Project Managers list (the lead
/// PM must be on it) and whether a strategic project is possible (a linked plan with objectives).
/// </summary>
public class WorkspaceTargetDto
{
    public Guid WorkspaceId { get; set; }
    public string Title { get; set; } = string.Empty;
    public bool IsPrivate { get; set; }

    /// <summary>Project targets only: the caller is on the workspace's Project Managers list.</summary>
    public bool? IsOnProjectManagersList { get; set; }

    /// <summary>Project targets only: the workspace has a linked strategic plan with objectives to pick from.</summary>
    public bool? CanCreateStrategicProject { get; set; }
}

/// <summary>
/// A project the caller may add an action item to today: they manage it and its status accepts
/// items (Draft, Active, On Hold). <see cref="CanOpenWorkspace"/> false = they reach it only
/// through a project role: never call a <c>/workspaces/{id}/…</c> route on their behalf — use the
/// project's own routes (calendar, assignable users).
/// </summary>
public class ProjectTargetDto
{
    public Guid ProjectId { get; set; }
    public string ProjectCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public Guid WorkspaceId { get; set; }
    public string WorkspaceTitle { get; set; } = string.Empty;
    public ProjectStatus Status { get; set; }
    public string StatusLabel => Status.GetDescription();
    public bool CanOpenWorkspace { get; set; }
    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedEndDate { get; set; }
}

/// <summary>One page of project targets, ordered by name then code.</summary>
public class ProjectTargetPageDto
{
    public List<ProjectTargetDto> Items { get; set; } = new();
    public int TotalCount { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

/// <summary>
/// The live milestones of a project target with their planned windows (an item's planned dates
/// must lie inside its milestone's). <see cref="HasGeneralMilestone"/> false = an item saved
/// without a milestone creates the General milestone, which follows the project's planned dates.
/// </summary>
public class ProjectTargetMilestonesDto
{
    public Guid ProjectId { get; set; }
    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedEndDate { get; set; }
    public bool HasGeneralMilestone { get; set; }
    public List<MilestoneTargetDto> Milestones { get; set; } = new();
}

public class MilestoneTargetDto
{
    public Guid MilestoneId { get; set; }
    public string MilestoneCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateTime PlannedStartDate { get; set; }
    public DateTime PlannedDueDate { get; set; }
    public bool IsGeneral { get; set; }
    public MilestoneStatus Status { get; set; }
    public string StatusLabel => Status.GetDescription();
}

/// <summary>
/// The assignee pool of a target — the same list the web forms use — and, for each address asked
/// about, whether it belongs to someone in that pool. An address outside the pool is answered only
/// with <c>assignable: false</c>: nothing about whether such a person exists.
/// </summary>
public class AssigneeTargetsDto
{
    public List<AssignableUserDto> Pool { get; set; } = new();
    public List<AddressMatchDto> Addresses { get; set; } = new();
}

public class AddressMatchDto
{
    /// <summary>The address as asked (trimmed).</summary>
    public string Email { get; set; } = string.Empty;
    public bool Assignable { get; set; }

    /// <summary>Only when assignable.</summary>
    public string? UserId { get; set; }

    /// <summary>Only when assignable.</summary>
    public string? UserName { get; set; }
}
