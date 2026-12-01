using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.ActionItems;

/// <summary>
/// When an action item takes a date-change request (unchanged rule, shared since
/// WO-2026-11 P-4b so the <c>canRequestDateChange</c> flag and the request guard in
/// <c>ActionItemWorkflowService</c> read the same list): not once it is Done, Deferred
/// or Cancelled.
/// </summary>
public static class DateChangeRequestRules
{
    public static bool ItemStatusAccepts(ActionStatus status) =>
        status is not (ActionStatus.Done or ActionStatus.Deferred or ActionStatus.Cancelled);
}
