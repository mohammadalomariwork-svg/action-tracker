using System;
using System.Collections.Generic;

namespace ActionTracker.Application.Features.Workspaces.DTOs;

/// <summary>
/// Lightweight workspace representation used in list views.
/// </summary>
public class WorkspaceListDto : IWorkspaceHierarchyFields
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string OrganizationUnit { get; set; } = string.Empty;
    public Guid? OrgUnitId { get; set; }
    public string AdminUserNames { get; set; } = string.Empty;
    public bool IsActive { get; set; }
    public bool IsPrivate { get; set; }
    public DateTime CreatedAt { get; set; }
    public int ProjectCount { get; set; }
    public int MilestoneCount { get; set; }
    public int ActionItemCount { get; set; }
    public int OpenActionItemCount { get; set; }

    /// <summary>
    /// WO-2026-11 P-2b: the caller may change this workspace's settings (the workspace,
    /// admins, members, Project Managers list, approvers, classifications, calendar,
    /// strategy link): an admin of it or the Admin role. The Workspaces.Edit /
    /// Workspaces.Delete permission is needed on top.
    /// </summary>
    public bool CanManageSettings { get; set; }

    /// <summary>Structured admin details for avatar rendering in the list.</summary>
    public List<WorkspaceListAdminDto> Admins { get; set; } = new();

    // WO-2026-16 SW-1 — documented on IWorkspaceHierarchyFields.
    /// <inheritdoc />
    public Guid? ParentWorkspaceId { get; set; }
    /// <inheritdoc />
    public string? ParentWorkspaceTitle { get; set; }
    /// <inheritdoc />
    public int SubWorkspaceCount { get; set; }
    /// <inheritdoc />
    public bool OrgUnitOutsideParent { get; set; }
    /// <inheritdoc />
    public bool CanAddSubWorkspace { get; set; }
    /// <inheritdoc />
    public bool CanChangeParent { get; set; }
    /// <inheritdoc />
    public string? AccessVia { get; set; }
}

/// <summary>
/// Minimal admin info for workspace list view — name + department for avatars.
/// </summary>
public class WorkspaceListAdminDto
{
    public string Name { get; set; } = string.Empty;
    public string Department { get; set; } = string.Empty;
}
