namespace ActionTracker.Domain.Entities;

/// <summary>
/// WO-2026-12 F-6 (owner decision of 2026-12-08, replaces the AM-6 line "items created by office
/// staff do not count"): a person of an office workspace whose created action items count as the
/// office's office actions, alongside the holders of the VP role. Counted only while the person is
/// still an admin or member of the workspace — read at each request, like the VP role.
/// No soft delete: removing a person deletes the row.
/// </summary>
public class WorkspaceOfficeStaff
{
    public int Id { get; set; }

    public Guid WorkspaceId { get; set; }

    public string UserId { get; set; } = string.Empty;

    public DateTime AddedAt { get; set; }

    public string? AddedByUserId { get; set; }

    public Workspace Workspace { get; set; } = null!;
}
