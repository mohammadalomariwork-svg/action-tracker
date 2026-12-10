namespace ActionTracker.Domain.Enums;

/// <summary>
/// State of one action proposed from a meeting's minutes (WO-2026-14 MM-2). Only a person creates
/// an action item from it (MM-3); the extraction job only ever writes <see cref="Proposed"/>.
/// </summary>
public enum ProjectMeetingActionState
{
    /// <summary>Found in the minutes; waiting for the reviewer.</summary>
    Proposed = 0,

    /// <summary>The reviewer chose not to create it.</summary>
    Skipped = 1,

    /// <summary>An action item was created from it by a reviewer (read-only from then on).</summary>
    Created = 2,
}
