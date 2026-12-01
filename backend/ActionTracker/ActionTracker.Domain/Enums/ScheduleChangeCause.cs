namespace ActionTracker.Domain.Enums;

/// <summary>Why a planned date changed after the project's baseline (WO-2026-11 P-4b).</summary>
public enum ScheduleChangeCause
{
    /// <summary>A manager changed the date on the record's edit form.</summary>
    Direct = 1,

    /// <summary>A date-change request was approved (D2) — "changed by" is the reviewer.</summary>
    ApprovedRequest = 2,

    /// <summary>The General milestone followed a change of the project's dates (D7).</summary>
    FollowsProject = 3,

    /// <summary>The General milestone widened to hold an item a manager added or moved (rule 5).</summary>
    WidenedForItem = 4,

    /// <summary>
    /// WO-2026-11 P-3 (item 7): an action item moved with its milestone — the milestone moved
    /// by a number of working days and its items followed by the same number. Stored as an
    /// int like the others (no migration).
    /// </summary>
    FollowsMilestone = 5,
}
