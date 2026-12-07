namespace ActionTracker.Application.Features.Milestones;

/// <summary>
/// WO-2026-12 F-1 — the gate and key-milestone flags of a milestone.
/// <list type="bullet">
/// <item>Set on create (missing = false) and on update (missing = keep the stored flag, so an
/// edit screen or an older client that does not know the flags never clears them).</item>
/// <item>The General milestone (<c>IsGeneral</c>) is never a gate or a key milestone.</item>
/// <item>Who may set them and when is the milestone update's own rule: whoever manages the
/// project (<c>IProjectAccessService.EnsureCanManageAsync</c>) on a Draft, Active or On Hold
/// project (<c>ProjectContentRules.EnsureOpen</c>). They are outside the baseline
/// (<c>ProjectBaseline</c>) and the schedule-change history (<c>ScheduleChangeLog</c>).</item>
/// </list>
/// The client repeats the General rule in the milestone form (<c>GENERAL_MILESTONE_FLAGS_MESSAGE</c>
/// in <c>milestone.models.ts</c>) — change both together.
/// </summary>
public static class MilestoneFlagRules
{
    public const string GeneralCannotBeFlagged = "The General milestone cannot be a gate or a key milestone.";

    /// <summary>The flags after a save: a value sent wins, a missing one keeps what is stored.</summary>
    public static (bool IsGate, bool IsKeyMilestone) Resolve(bool storedIsGate, bool storedIsKeyMilestone, bool? isGate, bool? isKeyMilestone) =>
        (isGate ?? storedIsGate, isKeyMilestone ?? storedIsKeyMilestone);

    /// <summary>Why these flags cannot be saved on this milestone, or null.</summary>
    public static string? Problem(bool isGeneral, bool isGate, bool isKeyMilestone) =>
        isGeneral && (isGate || isKeyMilestone) ? GeneralCannotBeFlagged : null;
}
