namespace ActionTracker.Application.Features.ProjectPeople;

/// <summary>
/// WO-2026-11 P-2 / P-2b: the caller can see the record but their link to it does
/// not allow this change — 403 with the message. Derives from
/// <see cref="UnauthorizedAccessException"/> so controllers that already turn that
/// into 403 do the same here; <c>ExceptionMiddleware</c> maps this type to 403
/// before its 401 case and puts the message on <c>message</c>.
/// </summary>
public sealed class ProjectAccessDeniedException : UnauthorizedAccessException
{
    public ProjectAccessDeniedException(string message) : base(message) { }

    public const string ReadOnly =
        "Your link to this project is read-only.";

    /// <summary>P-2b: who may manage a project (also shown to project-only team members).</summary>
    public const string ManagersOnly =
        "Only the project's project managers, the workspace's admins, an Admin or the PMO Head can change this.";

    public const string OwnItemsOnly =
        "As a team member of this project you can only work on the action items and sub-items assigned to you.";

    /// <summary>P-2b: a project item, caller sees the workspace but has no link to the item.</summary>
    public const string ItemWorkersOnly =
        "Only the action item's creator and assignees, or the people who manage its project, can change it.";

    /// <summary>P-2b: a standalone item, caller has no link to it.</summary>
    public const string StandaloneWorkersOnly =
        "Only the action item's creator and assignees, the workspace's admins or an Admin can change it.";

    /// <summary>P-2b (B3): delete / restore of a standalone item.</summary>
    public const string StandaloneDeleteOnly =
        "Only the action item's creator, the workspace's admins or an Admin can delete or restore it.";

    /// <summary>P-2b (B4).</summary>
    public const string DirectionOnly =
        "Only the action item's creator, a line manager of one of its assignees or the people who manage its project can give direction.";

    /// <summary>P-2b (B4), standalone item.</summary>
    public const string StandaloneDirectionOnly =
        "Only the action item's creator, a line manager of one of its assignees, the workspace's admins or an Admin can give direction.";

    /// <summary>P-2b: workspace settings.</summary>
    public const string WorkspaceAdminsOnly =
        "Only this workspace's admins or an Admin can change its settings.";

    /// <summary>WO-2026-16 SW-1: set, change or clear the parent of an existing workspace.</summary>
    public const string WorkspaceParentAdminOnly =
        "Only an Admin can change which workspace this one belongs to.";

    /// <summary>WO-2026-16 SW-1: create a workspace under a division.</summary>
    public const string SubWorkspaceAdminsOnly =
        "Only the parent workspace's admins or an Admin can create a sub-workspace in it.";

    /// <summary>WO-2026-16 SW-2b: create a workspace without a parent.</summary>
    public const string TopLevelWorkspaceRolesOnly =
        "Only the Admin and PMO Head roles can create a top-level workspace. " +
        "You can create a sub-workspace under a division you manage.";

    /// <summary>WO-2026-16 SW-2b: the PM picker of a project reached only through a project role (D4).</summary>
    public const string ProjectManagersListHidden =
        "Through your project role you cannot change the project's managers.";

    /// <summary>WO-2026-16 SW-2b: an item's calendar or assignees where only its project gives access.</summary>
    public const string ProjectsViewNeeded =
        "You need the Projects.View permission for this.";

    /// <summary>P-2b (B2): a standalone action item.</summary>
    public const string CreateItemMembersOnly =
        "Only the workspace's admins and members can add action items to it.";

    /// <summary>P-2b (B2): a project.</summary>
    public const string CreateProjectMembersOnly =
        "Only the workspace's admins and members, or people on its Project Managers list, can create projects in it.";

    /// <summary>P-2b: files on a project, milestone or risk.</summary>
    public const string FileDeleteOnly =
        "Only the person who uploaded this file or the people who manage the project can delete it.";

    /// <summary>
    /// WO-2026-11 P-4b (AM-6, rule 3): a direct change of a project item's planned dates on
    /// an Active or On Hold project by someone who does not manage the project.
    /// </summary>
    public const string PlannedDatesManagersOnly =
        "On an active or on-hold project only the project's managers can change planned dates directly. " +
        "Raise a date-change request instead.";

    /// <summary>WO-2026-11 P-4b (D1): the requester of a date / status request on a project item.</summary>
    public const string OwnRequest =
        "You cannot review your own request. One of the project's other managers reviews it.";

    /// <summary>WO-2026-11 P-4b (D1): reviewing a request on a project item.</summary>
    public const string ProjectRequestReviewersOnly =
        "Only the people who manage this action item's project can review its requests.";

    /// <summary>WO-2026-12 F-2 (Q8): "Request status update".</summary>
    public const string StatusUpdateRequestOnly =
        "Only the project's sponsors, viewers and managers, an Admin or the PMO Head can ask for a status update.";

    /// <summary>WO-2026-12 F-3: deciding a project decision.</summary>
    public const string DecidersOnly =
        "Only the decision owner, the project's sponsors or an Admin can decide this.";

    public const string NoMove =
        "Through your project role you cannot move an action item to another workspace or project.";

    public const string TagsReadOnly =
        "Tags of this project's action items can only be changed by the workspace's admins and members.";
}
