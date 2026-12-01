using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Projects;

/// <summary>
/// WO-2026-11 P-4 (AM-3, rule 3): when a project's milestones and action items
/// may be added, changed and removed. Open = Draft, Active, On Hold; closed =
/// Pending Approval, Completed, Cancelled (decision D1). Who may do it is
/// <c>IProjectAccessService</c>'s job; this is a rule of the project's state and
/// applies to every caller, system context included.
///
/// Two carve-outs on a closed project (D1): (a) a save that changes only an item's
/// actual dates (A-1 — recorded facts, outside every planned-date rule); (b) on a
/// Cancelled project an open item may still be closed (Done, Cancelled or
/// Deferred), else it would stay open in My Actions and the overdue counts.
///
/// Planned dates (WO-2026-11 P-4b, AM-6) are a separate rule: <see cref="PlannedDatesEditable"/>.
/// </summary>
public static class ProjectContentRules
{
    public const string PendingApprovalLocked =
        "This project is waiting for approval: its milestones and action items cannot be added, changed or removed " +
        "until the request is approved or rejected.";

    public const string CompletedLocked =
        "This project is completed: its milestones and action items cannot be added, changed or removed.";

    public const string CancelledLocked =
        "This project is cancelled: its milestones and action items cannot be added, changed or removed. " +
        "An open action item can still be closed — set its status to Done, Cancelled or Deferred and change nothing else.";

    /// <summary>Draft, Active and On Hold accept changes to milestones and action items.</summary>
    public static bool IsOpen(ProjectStatus status) =>
        status is ProjectStatus.Draft or ProjectStatus.Active or ProjectStatus.OnHold;

    /// <summary>The reason a closed project refuses changes; null when it is open.</summary>
    public static string? ClosedReason(ProjectStatus status) => status switch
    {
        ProjectStatus.PendingApproval => PendingApprovalLocked,
        ProjectStatus.Completed       => CompletedLocked,
        ProjectStatus.Cancelled       => CancelledLocked,
        _                             => null,
    };

    /// <summary>409 when the project is closed.</summary>
    public static void EnsureOpen(ProjectStatus status)
    {
        if (ClosedReason(status) is { } reason)
            throw new ProjectClosedForChangesException(reason);
    }

    /// <summary>The statuses that close an action item (carve-out b).</summary>
    public static bool IsClosingStatus(ActionStatus status) =>
        status is ActionStatus.Done or ActionStatus.Cancelled or ActionStatus.Deferred;

    /// <summary>
    /// Carve-out (b): on a Cancelled project an open item (<see cref="ActionItemRules.IsOpen"/>)
    /// may move to Done, Cancelled or Deferred.
    /// </summary>
    public static bool AllowsClosing(ProjectStatus projectStatus, ActionStatus current, ActionStatus target) =>
        projectStatus == ProjectStatus.Cancelled && ActionItemRules.IsOpen(current) && IsClosingStatus(target);

    /// <summary>
    /// May an item of a project in <paramref name="projectStatus"/> be edited at all
    /// (the item <c>canEdit</c> flag): an open project, or carve-out (b) on a
    /// Cancelled one, where the server accepts only the closing change.
    /// </summary>
    public static bool AllowsItemEdit(ProjectStatus projectStatus, ActionStatus itemStatus) =>
        IsOpen(projectStatus) || (projectStatus == ProjectStatus.Cancelled && ActionItemRules.IsOpen(itemStatus));

    /// <summary>
    /// WO-2026-11 P-4b (AM-6, rules 2 and 4) — replaces the freeze of every planned date
    /// once a project left Draft. A planned date of the project, of one of its milestones
    /// or of one of its action items may be changed directly:
    /// in Draft by whoever may edit the record (unchanged); on an Active or On Hold project
    /// only by someone who manages the project (<paramref name="managesProject"/>) — anyone
    /// else who works on an item raises a date-change request; on a Pending Approval,
    /// Completed or Cancelled project by nobody. Who may edit the record at all is
    /// <c>IProjectAccessService</c>'s job.
    /// </summary>
    public static bool PlannedDatesEditable(ProjectStatus status, bool managesProject) =>
        status == ProjectStatus.Draft
        || (managesProject && status is ProjectStatus.Active or ProjectStatus.OnHold);

    public const string PendingApprovalDatesLocked =
        "This project is waiting for approval: its planned dates cannot be changed until the request is approved or rejected.";

    public const string CompletedDatesLocked =
        "This project is completed: its planned dates cannot be changed.";

    public const string CancelledDatesLocked =
        "This project is cancelled: its planned dates cannot be changed.";

    /// <summary>P-4b: the reason a closed project refuses a change of the project's own planned dates; null when open.</summary>
    public static string? PlannedDatesClosedReason(ProjectStatus status) => status switch
    {
        ProjectStatus.PendingApproval => PendingApprovalDatesLocked,
        ProjectStatus.Completed       => CompletedDatesLocked,
        ProjectStatus.Cancelled       => CancelledDatesLocked,
        _                             => null,
    };
}
