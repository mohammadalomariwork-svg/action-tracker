using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Workspaces;

/// <summary>
/// WO-2026-15 ST-1 — the rules of a workspace's strategic plans, in one place (pure). Read by
/// <c>WorkspaceStrategyLinks</c>, which the workspace and project services call.
/// <list type="bullet">
/// <item>Q14: a plan is archived when its status is Archived; every other status is active.</item>
/// <item>Q13 (owner, 2026-12-10): a new link is refused only for an Archived, deleted or unknown plan
/// (a Draft plan may be linked); an existing link stays when its plan is archived later.</item>
/// <item>A link cannot be removed while a live project of the workspace uses an objective of its plan.</item>
/// <item>A strategic project's objective, when set or changed, must belong to a linked plan that is not
/// archived; an unchanged objective is kept whatever its plan's status.</item>
/// </list>
/// </summary>
public static class WorkspaceStrategyRules
{
    public const string ArchivedObjectiveMessage = "This objective belongs to an archived strategy.";

    public const string ObjectiveNotLinkedMessage =
        "This objective does not belong to a strategy linked to this workspace.";

    public const string ConcurrentChangeMessage =
        "The workspace's strategies were changed at the same time. Reload and try again.";

    /// <summary>Q14: Archived = archived; Draft, Pending Approval and Approved = active.</summary>
    public static bool IsArchived(StrategicPlanStatus status) => status == StrategicPlanStatus.Archived;

    /// <summary>The 404 text for a plan that is unknown, deleted or a hidden working copy.</summary>
    public static string UnknownPlanMessage(Guid planId) => $"Strategic plan '{planId}' not found.";

    /// <summary>Why a <b>new</b> link to a plan with this status is refused (409), or null.</summary>
    public static string? NewLinkRefusal(string planName, StrategicPlanStatus status) =>
        IsArchived(status)
            ? $"\"{planName}\" is an archived strategy and cannot be newly linked to a workspace."
            : null;

    /// <summary>Why removing a link is refused (409, naming how many projects), or null.</summary>
    public static string? RemovalRefusal(string planName, int projectsUsingIt) =>
        projectsUsingIt > 0
            ? $"\"{planName}\" cannot be removed from this workspace: {projectsUsingIt} "
              + (projectsUsingIt == 1 ? "project uses" : "projects use") + " its objectives."
            : null;

    /// <summary>
    /// The objective is checked only when a strategic project gets one it did not have
    /// ("unchanged is not checked").
    /// </summary>
    public static bool ObjectiveNeedsCheck(ProjectType type, Guid? requested, Guid? stored) =>
        type == ProjectType.Strategic && requested.HasValue && requested != stored;

    /// <summary>
    /// Why a set or changed objective is refused (400), or null. <paramref name="planStatus"/> is the
    /// status of the objective's plan as the plan filter shows it (null = none, deleted or unknown);
    /// <paramref name="linked"/> = the plan is linked to the project's workspace.
    /// </summary>
    public static string? ObjectiveRefusal(StrategicPlanStatus? planStatus, bool linked) =>
        planStatus is null ? ObjectiveNotLinkedMessage
        : IsArchived(planStatus.Value) ? ArchivedObjectiveMessage
        : !linked ? ObjectiveNotLinkedMessage
        : null;

    /// <summary>The order of a workspace's links: earliest linked first, then name, then id.</summary>
    public static IOrderedEnumerable<T> InLinkOrder<T>(IEnumerable<T> links,
        Func<T, DateTime> linkedAt, Func<T, string> name, Func<T, Guid> id) =>
        links.OrderBy(linkedAt).ThenBy(name, StringComparer.OrdinalIgnoreCase).ThenBy(id);

    /// <summary>
    /// The deprecated single <c>strategicPlanId</c>: the first link (in link order) whose plan is
    /// not archived, or null.
    /// </summary>
    public static T? FirstActive<T>(IEnumerable<T> linksInOrder, Func<T, bool> isArchived) where T : class =>
        linksInOrder.FirstOrDefault(l => !isArchived(l));
}

/// <summary>A workspace-strategy rule refused the change — 409 with the reason (WO-2026-15 ST-1).</summary>
public sealed class WorkspaceStrategyConflictException : ProjectRuleConflictException
{
    public WorkspaceStrategyConflictException(string message) : base(message) { }
}
