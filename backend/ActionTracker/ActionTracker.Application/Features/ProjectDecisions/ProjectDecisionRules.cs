using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ProjectDecisions;

/// <summary>
/// Write rules of project decisions (WO-2026-12 F-3). Who may act is
/// <see cref="IProjectAccessService"/>'s job; these are the rules of the decision's and the
/// project's state, the same for every caller.
/// </summary>
public static class ProjectDecisionRules
{
    // ── Open project (owner's F-3 go-ahead, change 2) ────────────────────────

    /// <summary>
    /// Raise, edit, delete and restore need an open project — the milestones' rule
    /// (<see cref="ProjectContentRules.IsOpen"/>: Draft, Active, On Hold). Decide and withdraw
    /// are allowed in every project status.
    /// </summary>
    public static bool IsOpenForChanges(ProjectStatus status) => ProjectContentRules.IsOpen(status);

    public const string PendingApprovalLocked =
        "This project is waiting for approval: decisions cannot be raised, changed, deleted or restored " +
        "until the request is approved or rejected. A pending decision can still be decided or withdrawn.";

    public const string CompletedLocked =
        "This project is completed: decisions cannot be raised, changed, deleted or restored. " +
        "A pending decision can still be decided or withdrawn.";

    public const string CancelledLocked =
        "This project is cancelled: decisions cannot be raised, changed, deleted or restored. " +
        "A pending decision can still be decided or withdrawn.";

    /// <summary>The reason a closed project refuses a decision change; null when it is open.</summary>
    public static string? ClosedReason(ProjectStatus status) =>
        IsOpenForChanges(status) ? null : status switch
        {
            ProjectStatus.PendingApproval => PendingApprovalLocked,
            ProjectStatus.Completed       => CompletedLocked,
            _                             => CancelledLocked,
        };

    /// <summary>409 (<see cref="ProjectClosedForChangesException"/>) when the project is closed.</summary>
    public static void EnsureOpen(ProjectStatus status)
    {
        if (ClosedReason(status) is { } reason)
            throw new ProjectClosedForChangesException(reason);
    }

    // ── Decision state ───────────────────────────────────────────────────────

    /// <summary>409 (<see cref="ProjectDecisionLockedException"/>) unless the decision is pending — every role, Admin included.</summary>
    public static void EnsurePending(ProjectDecisionStatus status)
    {
        if (status != ProjectDecisionStatus.Pending)
            throw new ProjectDecisionLockedException(status);
    }

    // ── Rights (the response flags; each equals the outcome of its write) ────

    /// <summary>
    /// The caller's rights on one decision from their access to its project and whether they
    /// are one of its deciders (<see cref="IProjectAccessService.GetDecisionRightsAsync"/> works
    /// out <paramref name="decides"/>).
    /// </summary>
    public static DecisionRights RightsOf(ProjectAccess access, bool decides, ProjectDecisionStatus status, bool isDeleted)
    {
        var pending = status == ProjectDecisionStatus.Pending;
        var open = IsOpenForChanges(access.Status);
        return new DecisionRights(
            CanManage:   !isDeleted && pending && access.CanManage && open,
            CanWithdraw: !isDeleted && pending && access.CanManage,
            CanDecide:   !isDeleted && pending && decides,
            CanRestore:  isDeleted && access.CanManage && open);
    }

    /// <summary>The caller may raise decisions on the project now: manages it and it is open.</summary>
    public static bool CanRaise(ProjectAccess access) => access.CanManage && IsOpenForChanges(access.Status);

    // ── Decision owner (Q7) ──────────────────────────────────────────────────

    public const string OwnerMustSeeProject =
        "The decision owner must be someone who already sees this project: one of its project managers, " +
        "sponsors, viewers or team members, or an admin or member of its workspace.";

    /// <summary>For a caller who reaches the project only through a project role (P-2, D4): the project's own people.</summary>
    public const string OwnerMustBeProjectPerson =
        "The decision owner must be one of this project's project managers, sponsors, viewers or team members.";

    public const string MilestoneOfThisProject = "The milestone must be a milestone of this project.";
}

/// <summary>
/// Field rules of a project decision (WO-2026-12 F-3), after trimming: a title of at most 255
/// characters, a description and a decision text of at most 4,000, the impact if late at most
/// 500; a decision text to decide. Client copy: <c>shared/utils/project-decision-rules.util.ts</c>
/// — change both together.
/// </summary>
public static class ProjectDecisionFieldRules
{
    public const int TitleMaxLength = 255;
    public const int TextMaxLength = 4000;
    public const int ImpactMaxLength = 500;

    public const string TitleRequired = "Title is required.";
    public const string OwnerRequired = "Choose the decision owner.";
    public const string DecisionTextRequired = "Write the decision.";

    public static bool HasText(string? value) => !string.IsNullOrWhiteSpace(value);

    public static bool FitsTrimmed(string? value, int max) => value == null || value.Trim().Length <= max;

    public static string TooLongMessage(string field, int max) => $"{field} must not exceed {max:N0} characters.";

    /// <summary>The fields of a raise or edit (400 <see cref="ProjectRuleViolationException"/>).</summary>
    public static void EnsureValid(string? title, string? description, string? impactIfLate, string? ownerUserId)
    {
        if (!HasText(title)) throw new ProjectRuleViolationException(TitleRequired);
        Max(title, TitleMaxLength, "Title");
        Max(description, TextMaxLength, "Description");
        Max(impactIfLate, ImpactMaxLength, "Impact if late");
        if (!HasText(ownerUserId)) throw new ProjectRuleViolationException(OwnerRequired);
    }

    /// <summary>The decision text of a decide (400).</summary>
    public static void EnsureDecisionText(string? text)
    {
        if (!HasText(text)) throw new ProjectRuleViolationException(DecisionTextRequired);
        Max(text, TextMaxLength, "Decision");
    }

    private static void Max(string? value, int max, string field)
    {
        if (!FitsTrimmed(value, max)) throw new ProjectRuleViolationException(TooLongMessage(field, max));
    }
}

/// <summary>
/// A change to a decided or withdrawn decision (WO-2026-12 F-3) — 409 for every role, Admin
/// included. Its own type so unrelated <see cref="InvalidOperationException"/>s are not 409s.
/// </summary>
public sealed class ProjectDecisionLockedException : ProjectRuleConflictException
{
    public const string DecidedMessage =
        "This decision has been decided. A decided decision cannot be changed, decided again, withdrawn or deleted.";

    public const string WithdrawnMessage =
        "This decision was withdrawn. A withdrawn decision cannot be changed, decided, withdrawn again or deleted.";

    public ProjectDecisionLockedException(ProjectDecisionStatus status)
        : base(status == ProjectDecisionStatus.Withdrawn ? WithdrawnMessage : DecidedMessage) { }
}
