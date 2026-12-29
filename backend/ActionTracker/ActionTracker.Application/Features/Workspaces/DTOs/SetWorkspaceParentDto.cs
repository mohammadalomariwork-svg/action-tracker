namespace ActionTracker.Application.Features.Workspaces.DTOs;

/// <summary>WO-2026-16 SW-1: the parent an existing workspace is put under (<c>PUT /api/workspaces/{id}/parent</c>).</summary>
public class SetWorkspaceParentDto
{
    /// <summary>The division workspace. Required (400 without one); <c>DELETE …/parent</c> makes the workspace top-level.</summary>
    public Guid? ParentWorkspaceId { get; set; }
}

/// <summary>
/// WO-2026-16 SW-1: the parent-link fields of every workspace response, filled by <c>WorkspaceHierarchyLinks</c>.
/// </summary>
public interface IWorkspaceHierarchyFields
{
    Guid Id { get; }

    /// <summary>The division this workspace belongs to. Left out when there is none, or when the caller does not see it.</summary>
    Guid? ParentWorkspaceId { get; set; }

    /// <summary>The division's title; left out together with <see cref="ParentWorkspaceId"/>.</summary>
    string? ParentWorkspaceTitle { get; set; }

    /// <summary>How many active sub-workspaces of this workspace the caller sees; 0 for someone who does not see this workspace in their list.</summary>
    int SubWorkspaceCount { get; set; }

    /// <summary>
    /// The org chart changed after the link was made: this workspace's org unit no longer lies under its parent's.
    /// Information only — nothing is refused. False when the parent is left out.
    /// </summary>
    bool OrgUnitOutsideParent { get; set; }

    /// <summary>
    /// The caller may create a sub-workspace here now: may change this workspace's settings, and it is active,
    /// not private, top-level and has an org unit. <c>Workspaces.Create</c> is needed on top.
    /// </summary>
    bool CanAddSubWorkspace { get; set; }

    /// <summary>
    /// The caller may set, change or clear this workspace's parent now: the Admin role, and the workspace has a
    /// parent or could be given one. <c>Workspaces.Edit</c> is needed on top.
    /// </summary>
    bool CanChangeParent { get; set; }

    /// <summary>
    /// WO-2026-16 SW-2: how the caller got in — <c>direct</c> (an admin or member of this workspace, whatever else
    /// they inherit) or <c>parent</c> (only through its division). Left out for someone who is neither, e.g. the
    /// Admin role. What they may do is in the flags, not here.
    /// </summary>
    string? AccessVia { get; set; }
}
