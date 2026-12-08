namespace ActionTracker.Domain.Enums;

/// <summary>
/// Life cycle of a project decision (WO-2026-12 F-3). A pending decision is decided or
/// withdrawn; both end states are read-only for every role.
/// </summary>
public enum ProjectDecisionStatus
{
    /// <summary>Waiting for the decision owner (or a sponsor, or Admin) to decide.</summary>
    Pending = 0,

    /// <summary>Decided, with the decision text. Read-only.</summary>
    Decided = 1,

    /// <summary>Withdrawn by whoever manages the project — no longer needed. Read-only.</summary>
    Withdrawn = 2,
}
