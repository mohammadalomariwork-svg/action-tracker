namespace ActionTracker.Domain.Entities;

/// <summary>
/// A named list of users, managed by an administrator (WO-2026-11 D-1, Q1) — used as
/// a target of dashboard assignments and widget audiences. No Azure AD sync. Soft
/// delete: assignments and audiences that name a deleted group stay and match nobody,
/// and match again when it is restored. Names are unique among live groups without
/// regard to case.
/// </summary>
public class UserGroup
{
    public Guid Id { get; set; }

    /// <summary>Display name (≤ 100) — trimmed, inner white space collapsed.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Upper-case <see cref="Name"/>; unique among live groups.</summary>
    public string NormalizedName { get; set; } = string.Empty;

    /// <summary>Optional text (≤ 500).</summary>
    public string? Description { get; set; }

    public bool IsDeleted { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedByUserId { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedByUserId { get; set; }

    // Navigation
    public ICollection<UserGroupMember> Members { get; set; } = new List<UserGroupMember>();
}

/// <summary>
/// A user in a <see cref="UserGroup"/>. Removing a member deletes the row (like
/// <see cref="WorkspaceMember"/>), so what the group shows them ends on the next
/// request. An inactive member stays a member but sees nothing.
/// </summary>
public class UserGroupMember
{
    public Guid UserGroupId { get; set; }

    public string UserId { get; set; } = string.Empty;

    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
    public string? AddedByUserId { get; set; }

    // Navigation
    public UserGroup Group { get; set; } = null!;
}
