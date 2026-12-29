namespace ActionTracker.Application.Features.Workspaces.DTOs;

/// <summary>
/// WO-2026-16 SW-2: a person who reaches a sub-workspace through its division
/// (<c>GET /api/workspaces/{id}/inherited-people</c>). Read-only: they are changed on the division.
/// </summary>
public class InheritedPersonDto
{
    public string UserId { get; set; } = string.Empty;
    public string UserName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string? OrgUnitName { get; set; }

    /// <summary><c>admin</c> (the rights of an admin of this workspace) or <c>member</c> (reads only).</summary>
    public string Role { get; set; } = string.Empty;
}

/// <summary>WO-2026-16 SW-2: how the caller got into a workspace (<see cref="IWorkspaceHierarchyFields.AccessVia"/>).</summary>
public static class WorkspaceAccessVia
{
    public const string Direct = "direct";
    public const string Parent = "parent";
}
