using ActionTracker.Application.Features.Projects;

namespace ActionTracker.Application.Features.Workspaces;

/// <summary>What the rules need to know about one workspace (<see cref="WorkspaceHierarchyRules"/>).</summary>
/// <param name="SubWorkspaceCount">Every sub-workspace, also inactive ones.</param>
/// <param name="ActiveSubWorkspaceCount">The active ones.</param>
public sealed record WorkspaceNode(
    Guid Id, string Title, Guid? OrgUnitId, bool IsPrivate, bool IsActive, Guid? ParentWorkspaceId,
    int SubWorkspaceCount, int ActiveSubWorkspaceCount);

/// <summary>
/// WO-2026-16 SW-1 — the rules of the parent link between two workspaces (a division and its department
/// sub-workspaces), in one place and pure. Read by <c>WorkspaceHierarchyLinks</c> and
/// <c>ProjectAccessService</c>.
/// <list type="bullet">
/// <item>Two levels: a sub-workspace is never a parent, and a workspace with sub-workspaces (also inactive
/// ones) never gets a parent.</item>
/// <item>A private workspace is neither; a linked workspace cannot be made private.</item>
/// <item>The sub-workspace's org unit is the parent's or lies under it; both have a live one. Checked when a
/// link is made and when a workspace's own org unit is changed. A later change of the org chart keeps the link
/// (<see cref="OrgUnitOutsideParent"/> says so).</item>
/// <item>A parent with active sub-workspaces is not deactivated; a sub-workspace is not reactivated under an
/// inactive parent.</item>
/// </list>
/// Status: 400 (<see cref="WorkspaceHierarchyViolationException"/>) when the request's own values break a
/// rule, 409 (<see cref="WorkspaceHierarchyConflictException"/>) when the workspaces as they stand do, 404
/// (<see cref="ParentWorkspaceNotFoundException"/>) for a parent the caller does not see — the same answer as
/// for an id that does not exist.
/// <para>Not the executive dashboards' "sub-workspaces": those are worked out from the org-unit tree alone
/// (<c>IOfficeScopeService</c>) and do not read this link.</para>
/// </summary>
public static class WorkspaceHierarchyRules
{
    public const string ParentNotFoundMessage = "The parent workspace was not found. Choose another workspace.";
    public const string ParentRequiredMessage = "Choose the parent workspace.";
    public const string OwnParentMessage = "A workspace cannot be its own parent. Choose another workspace.";

    public const string PrivateSubWorkspaceMessage =
        "A private workspace cannot be a sub-workspace. Turn Private off, or create it without a parent.";
    public const string SubWorkspaceUnitRequiredMessage = "Choose the sub-workspace's org unit.";
    public const string UnitOutsideParentMessage =
        "The org unit must be the parent workspace's org unit or a unit under it. Choose another org unit.";
    public const string UnitOutsideSubWorkspacesMessage =
        "This workspace has sub-workspaces, and at least one of them has an org unit that is not under the chosen one. Choose another org unit.";
    public const string LinkedUnitRequiredMessage =
        "A workspace with a parent or with sub-workspaces must have an org unit.";

    public const string LinkedCannotBePrivateMessage =
        "A sub-workspace cannot be made private. Ask an Admin to make it a top-level workspace first.";

    /// <summary>The unit is <paramref name="root"/> or lies under it. <paramref name="liveUnits"/>: id → parent of every live unit.</summary>
    public static bool LiesUnder(Guid? unit, Guid? root, IReadOnlyDictionary<Guid, Guid?> liveUnits)
    {
        if (unit is null || root is null || !liveUnits.ContainsKey(root.Value)) return false;
        var seen = new HashSet<Guid>();
        for (var current = unit; current is { } id && liveUnits.TryGetValue(id, out var parent) && seen.Add(id); current = parent)
            if (id == root) return true;
        return false;
    }

    /// <summary>The workspace has an org unit that exists (a deleted unit counts as none).</summary>
    public static bool HasLiveUnit(WorkspaceNode workspace, IReadOnlyDictionary<Guid, Guid?> liveUnits) =>
        workspace.OrgUnitId is { } id && liveUnits.ContainsKey(id);

    /// <summary>A link the org chart left behind: the sub-workspace's unit no longer lies under the parent's.</summary>
    public static bool OrgUnitOutsideParent(Guid? subWorkspaceUnit, Guid? parentUnit, IReadOnlyDictionary<Guid, Guid?> liveUnits) =>
        !LiesUnder(subWorkspaceUnit, parentUnit, liveUnits);

    /// <summary>Why no sub-workspace can be put under this workspace now (409), or null.</summary>
    public static string? ParentRefusal(WorkspaceNode parent, IReadOnlyDictionary<Guid, Guid?> liveUnits) =>
        parent.IsPrivate ? $"\"{parent.Title}\" is private and cannot have sub-workspaces."
        : parent.ParentWorkspaceId is not null ? $"\"{parent.Title}\" is itself a sub-workspace and cannot have sub-workspaces. Choose a top-level workspace."
        : !parent.IsActive ? $"\"{parent.Title}\" is inactive. Reactivate it before giving it sub-workspaces."
        : !HasLiveUnit(parent, liveUnits) ? $"\"{parent.Title}\" has no org unit. Choose one for it before giving it sub-workspaces."
        : null;

    /// <summary>Why this existing workspace cannot be put under any parent now (409), or null.</summary>
    public static string? PlacingRefusal(WorkspaceNode workspace, IReadOnlyDictionary<Guid, Guid?> liveUnits) =>
        workspace.SubWorkspaceCount > 0
            ? $"\"{workspace.Title}\" has {Count(workspace.SubWorkspaceCount)} and cannot be given a parent. Move them first."
        : workspace.IsPrivate ? $"\"{workspace.Title}\" is private and cannot be a sub-workspace."
        : !HasLiveUnit(workspace, liveUnits) ? $"\"{workspace.Title}\" has no org unit. Choose one for it before giving it a parent."
        : null;

    /// <summary>A new workspace under <paramref name="parent"/>: the request's own values (400), after the parent's state (409).</summary>
    public static void EnsureNewSubWorkspace(
        bool isPrivate, Guid? orgUnitId, WorkspaceNode parent, IReadOnlyDictionary<Guid, Guid?> liveUnits)
    {
        Conflict(ParentRefusal(parent, liveUnits));
        Violation(isPrivate ? PrivateSubWorkspaceMessage
            : orgUnitId is null ? SubWorkspaceUnitRequiredMessage
            : !LiesUnder(orgUnitId, parent.OrgUnitId, liveUnits) ? UnitOutsideParentMessage
            : null);
    }

    /// <summary>The id of a parent sent for an existing workspace (400): given, and not the workspace itself.</summary>
    public static Guid EnsureParentId(Guid workspaceId, Guid? parentWorkspaceId)
    {
        Violation(parentWorkspaceId is null || parentWorkspaceId == Guid.Empty ? ParentRequiredMessage
            : parentWorkspaceId == workspaceId ? OwnParentMessage
            : null);
        return parentWorkspaceId!.Value;
    }

    /// <summary>An existing workspace under <paramref name="parent"/> (409): both as they stand.</summary>
    public static void EnsureCanPlace(WorkspaceNode workspace, WorkspaceNode parent, IReadOnlyDictionary<Guid, Guid?> liveUnits)
    {
        Conflict(PlacingRefusal(workspace, liveUnits));
        Conflict(ParentRefusal(parent, liveUnits));
        Conflict(LiesUnder(workspace.OrgUnitId, parent.OrgUnitId, liveUnits) ? null
            : $"The org unit of \"{workspace.Title}\" is not the org unit of \"{parent.Title}\" or a unit under it. Change the workspace's org unit first, or choose another parent.");
    }

    /// <summary>A workspace made private (409).</summary>
    public static void EnsureCanBePrivate(WorkspaceNode workspace)
    {
        Conflict(workspace.ParentWorkspaceId is not null ? LinkedCannotBePrivateMessage
            : workspace.SubWorkspaceCount > 0
                ? $"This workspace has {Count(workspace.SubWorkspaceCount)} and cannot be made private. Ask an Admin to move them first."
                : null);
    }

    /// <summary>A workspace deleted or deactivated (409, naming how many active sub-workspaces it has).</summary>
    public static void EnsureCanDeactivate(WorkspaceNode workspace) =>
        Conflict(workspace.ActiveSubWorkspaceCount == 0 ? null
            : $"This workspace has {workspace.ActiveSubWorkspaceCount} active "
              + (workspace.ActiveSubWorkspaceCount == 1 ? "sub-workspace" : "sub-workspaces")
              + ". Deactivate or move " + (workspace.ActiveSubWorkspaceCount == 1 ? "it" : "them") + " first.");

    /// <summary>A sub-workspace reactivated (409 while its parent is inactive). The parent is not named: the caller may not see it.</summary>
    public const string ReactivateParentFirstMessage = "The parent workspace is inactive. Reactivate the parent first.";

    public static void EnsureCanReactivate(bool? parentIsActive) =>
        Conflict(parentIsActive == false ? ReactivateParentFirstMessage : null);

    /// <summary>
    /// The org unit of an existing workspace changed (400) — a workspace without a link may have any or none.
    /// A sub-workspace's new unit must lie under its parent's; a parent's new unit must keep every sub-workspace
    /// that lay under the old one (one the org chart had already moved out does not block the change).
    /// </summary>
    public static void EnsureCanChangeUnit(
        WorkspaceNode workspace, Guid? newUnit, Guid? parentUnit, IEnumerable<Guid?> subWorkspaceUnits,
        IReadOnlyDictionary<Guid, Guid?> liveUnits)
    {
        if (workspace.ParentWorkspaceId is null && workspace.SubWorkspaceCount == 0) return;
        Violation(newUnit is null ? LinkedUnitRequiredMessage
            : workspace.ParentWorkspaceId is not null && !LiesUnder(newUnit, parentUnit, liveUnits) ? UnitOutsideParentMessage
            : subWorkspaceUnits.Any(u => LiesUnder(u, workspace.OrgUnitId, liveUnits) && !LiesUnder(u, newUnit, liveUnits))
                ? UnitOutsideSubWorkspacesMessage
            : null);
    }

    private static string Count(int n) => n == 1 ? "1 sub-workspace" : $"{n} sub-workspaces";

    private static void Conflict(string? reason)
    {
        if (reason is not null) throw new WorkspaceHierarchyConflictException(reason);
    }

    private static void Violation(string? reason)
    {
        if (reason is not null) throw new WorkspaceHierarchyViolationException(reason);
    }
}

/// <summary>The workspaces as they stand refuse the link or the change — 409 with the reason (SW-1).</summary>
public sealed class WorkspaceHierarchyConflictException : ProjectRuleConflictException
{
    public WorkspaceHierarchyConflictException(string message) : base(message) { }
}

/// <summary>The request's own values break a rule of the parent link — 400 with the reason (SW-1).</summary>
public sealed class WorkspaceHierarchyViolationException : ProjectRuleViolationException
{
    public WorkspaceHierarchyViolationException(string message) : base(message) { }
}

/// <summary>A parent the caller does not see, or that does not exist — 404, one text for both (SW-1).</summary>
public sealed class ParentWorkspaceNotFoundException : KeyNotFoundException, IUserFacingException
{
    public ParentWorkspaceNotFoundException() : base(WorkspaceHierarchyRules.ParentNotFoundMessage) { }
}
