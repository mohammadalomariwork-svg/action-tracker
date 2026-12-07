namespace ActionTracker.Domain.Enums;

/// <summary>
/// Life cycle of a project status update (WO-2026-12 F-2). One-way, like an
/// action update: a draft can be submitted, a submitted update never goes back.
/// </summary>
public enum ProjectStatusUpdateStatus
{
    /// <summary>Visible to and editable by its author only; can be deleted.</summary>
    Draft = 0,

    /// <summary>Visible to everyone who can see the project; read-only for every role.</summary>
    Submitted = 1,
}
