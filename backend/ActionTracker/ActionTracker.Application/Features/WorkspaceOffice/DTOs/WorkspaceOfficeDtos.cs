namespace ActionTracker.Application.Features.WorkspaceOffice.DTOs;

/// <summary>
/// <c>GET / PUT /api/workspaces/{id}/health-thresholds</c> (WO-2026-12 F-6, AM-3): the workspace's own RAG
/// thresholds (null = the system defaults), the system defaults and the pair that applies to its projects.
/// </summary>
public class WorkspaceHealthThresholdsDto
{
    public Guid WorkspaceId { get; set; }

    /// <summary>The workspace's own amber threshold; null = it uses the system defaults.</summary>
    public int? AmberFromWorkingDays { get; set; }

    /// <summary>The workspace's own red threshold; null = it uses the system defaults.</summary>
    public int? RedAboveWorkingDays { get; set; }

    /// <summary>True when the workspace has no pair of its own.</summary>
    public bool UsesSystemDefaults { get; set; }

    public int SystemAmberFromWorkingDays { get; set; }
    public int SystemRedAboveWorkingDays { get; set; }

    /// <summary>The pair its projects are coloured by.</summary>
    public int EffectiveAmberFromWorkingDays { get; set; }
    public int EffectiveRedAboveWorkingDays { get; set; }

    /// <summary>The lowest and highest value a threshold may take (0 and 365).</summary>
    public int MinWorkingDays { get; set; }
    public int MaxWorkingDays { get; set; }
}

/// <summary>
/// <c>PUT /api/workspaces/{id}/health-thresholds</c>: both values, or neither ("use the system defaults").
/// Each 0–365 working days, amber below red.
/// </summary>
public class SetWorkspaceHealthThresholdsDto
{
    public int? AmberFromWorkingDays { get; set; }
    public int? RedAboveWorkingDays { get; set; }
}

/// <summary>
/// One person on a workspace's office staff list (WO-2026-12 F-6, owner decision of 2026-12-08): their
/// created action items count as the office's office actions, like a VP's — while <see cref="Counts"/>.
/// </summary>
public class WorkspaceOfficeStaffDto
{
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public bool IsActive { get; set; }

    /// <summary>Still an admin or member of the workspace.</summary>
    public bool IsAdminOrMember { get; set; }

    /// <summary>
    /// Their created items count as office actions now: they are an admin or member of the workspace (the
    /// office scope's rule, read at each request like the VP role). <see cref="IsActive"/> is shown apart.
    /// </summary>
    public bool Counts { get; set; }

    public DateTime AddedAt { get; set; }
    public string? AddedByName { get; set; }
}

/// <summary><c>POST /api/workspaces/{id}/office-staff</c>: an active admin or member of the workspace.</summary>
public class AddWorkspaceOfficeStaffDto
{
    public string UserId { get; set; } = string.Empty;
}
