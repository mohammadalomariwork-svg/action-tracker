using ActionTracker.Domain.Entities;

namespace ActionTracker.Application.Features.Workflow.Interfaces;

public interface IWorkflowNotificationHelper
{
    Task NotifyDateChangeRequestedAsync(ActionItem actionItem, ActionItemWorkflowRequest request);
    Task NotifyDateChangeReviewedAsync(ActionItem actionItem, ActionItemWorkflowRequest request);
    Task NotifyStatusChangeRequestedAsync(ActionItem actionItem, ActionItemWorkflowRequest request);
    Task NotifyStatusChangeReviewedAsync(ActionItem actionItem, ActionItemWorkflowRequest request);
    Task NotifyEscalationAsync(ActionItem actionItem, string escalatedByUserId, string reason);
    Task NotifyDirectionGivenAsync(ActionItem actionItem, string directorUserId, string directionText);

    // ── Sub-items (WO-2026-11 A-2) ───────────────────────────────────────────
    // Both load what they need by id, so they can run after the request ended.
    // The actor is never notified; inactive users are skipped.

    /// <summary>
    /// In-app (+ SignalR) and e-mail (<c>ActionItem.SubItemAssigned</c>) to each
    /// user in <paramref name="newAssigneeIds"/> except <paramref name="actorUserId"/>.
    /// </summary>
    Task NotifySubItemAssignedAsync(Guid subItemId, IReadOnlyCollection<string> newAssigneeIds, string actorUserId);

    /// <summary>
    /// In-app (+ SignalR) and e-mail (<c>ActionItem.SubItemCompleted</c>) to the
    /// parent's creator, the parent's assignees and the sub-item's other
    /// assignees, except <paramref name="actorUserId"/>.
    /// </summary>
    Task NotifySubItemCompletedAsync(Guid subItemId, string actorUserId);

    // ── Action updates (WO-2026-11 A-3) ─────────────────────────────────────

    /// <summary>
    /// Sent when an action update is submitted — never for a draft. In-app
    /// (+ SignalR) and e-mail (<c>ActionItem.UpdateSubmitted</c>) to the action
    /// item's creator and assignees, and for a sub-item update also the
    /// sub-item's assignees, except <paramref name="actorUserId"/>; inactive
    /// users are skipped. Loads the update by id, so it can run after the
    /// request ended; a draft, deleted update or deleted parent sends nothing.
    /// </summary>
    Task NotifyActionUpdateSubmittedAsync(Guid updateId, string actorUserId);

    // ── Project people (WO-2026-11 P-2) ──────────────────────────────────────

    /// <summary>
    /// In-app + e-mail (<c>Project.PersonAdded</c>) to each person added to the
    /// project, with the role they were given (wire names from
    /// <c>ProjectAccessRoles</c>), except <paramref name="actorUserId"/>; inactive
    /// users are skipped. Loads the project by id, so it can run after the request
    /// ended; a deleted project sends nothing. Every e-mail value is HTML-encoded.
    /// </summary>
    Task NotifyProjectPeopleAddedAsync(Guid projectId, IReadOnlyCollection<(string UserId, string Role)> added, string? actorUserId);

    // ── Schedule (WO-2026-11 P-4b) ───────────────────────────────────────────

    /// <summary>
    /// AM-6 rule 8 (D4): a project's planned end changed after its baseline. In-app and
    /// e-mail (<c>Project.PlannedEndChanged</c>) to the lead PM, the additional PMs and the
    /// sponsors, except <paramref name="actorUserId"/>; inactive users are skipped. Loads the
    /// project by id (runs after the request); a deleted project sends nothing. Every e-mail
    /// value is HTML-encoded.
    /// </summary>
    Task NotifyProjectPlannedEndChangedAsync(
        Guid projectId, DateTime oldEnd, DateTime newEnd, string? reason, string? actorUserId);

    // ── Project status updates (WO-2026-12 F-2) ──────────────────────────────

    /// <summary>
    /// Q8: someone asked for a status update. In-app and e-mail (<c>Project.StatusUpdateRequested</c>)
    /// to the lead PM and the additional PMs (<c>StatusUpdateRecipients.ForRequestAsync</c>) — never the
    /// requester; inactive users are skipped. Loads the request by id (runs after the request); a
    /// deleted project sends nothing. Every e-mail value is HTML-encoded.
    /// </summary>
    Task NotifyStatusUpdateRequestedAsync(Guid requestId);

    /// <summary>
    /// A status update was submitted (owner, F-2 go-ahead): in-app only, no e-mail, to the sponsors and
    /// to everyone who requested an update since the previous submitted one and still sees the project
    /// (<c>StatusUpdateRecipients.ForSubmitAsync</c>) — never the author; inactive users are skipped.
    /// </summary>
    Task NotifyStatusUpdateSubmittedAsync(Guid updateId);

    // ── Project decisions (WO-2026-12 F-3) ───────────────────────────────────

    /// <summary>
    /// A decision was raised, or given a new owner: in-app and e-mail (<c>Project.DecisionRaised</c>) to
    /// the decision owner (<c>DecisionPeople.ForRaisedAsync</c>) — never <paramref name="actorUserId"/>;
    /// an inactive owner is skipped. Loads the decision by id (runs after the request); a decision that
    /// is no longer pending, or of a deleted project, sends nothing. Every e-mail value is HTML-encoded.
    /// </summary>
    Task NotifyDecisionRaisedAsync(Guid decisionId, string actorUserId);

    /// <summary>
    /// A decision was decided: in-app and e-mail (<c>Project.DecisionDecided</c>) to the person who
    /// raised it, the lead PM and the additional PMs (<c>DecisionPeople.ForDecidedAsync</c>) — never
    /// the decider; inactive users are skipped. Every e-mail value is HTML-encoded.
    /// </summary>
    Task NotifyDecisionDecidedAsync(Guid decisionId);

    /// <summary>
    /// A decision was withdrawn (owner, F-3 go-ahead, change 3): in-app only, no e-mail, to the decision
    /// owner (<c>DecisionPeople.ForWithdrawnAsync</c>) — unless they withdrew it; an inactive owner is skipped.
    /// </summary>
    Task NotifyDecisionWithdrawnAsync(Guid decisionId);
}
