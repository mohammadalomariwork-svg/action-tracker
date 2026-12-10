using ActionTracker.Application.Features.CreateTargets.DTOs;

namespace ActionTracker.Application.Features.CreateTargets.Interfaces;

/// <summary>
/// WO-2026-13 O-1 (shared with WO-2026-15 CM-1): the places where the caller may create — the
/// workspaces where a standalone action item or a project would be accepted, the projects an
/// action item can be added to, a target project's milestones, and a target's assignee pool.
/// <para>
/// Built only from <c>IProjectAccessService</c>'s batch methods (the create rule B2,
/// <c>ProjectAccess.CanManageItems</c>) and the existing assignee pools — never a second copy of a
/// rule. For every target listed the matching create succeeds; a place that is not listed is
/// refused by it. Inactive (deleted) workspaces and their projects are never offered, as in the
/// web forms. A place that is not a target — unknown, hidden or simply not allowed — is answered
/// alike (404 with the same text), so nothing is learnt about places the caller cannot see.
/// </para>
/// <para>
/// WO-2026-15 CM-1: <c>assignee</c> <see cref="CreateTargetAssignee.Caller"/> keeps only
/// the places whose assignee pool holds the caller (Q3: the caller assigns the action to themself);
/// a place left out is answered like any other place that is not a target. The default,
/// <see cref="CreateTargetAssignee.Anyone"/>, is O-1's answer unchanged.
/// </para>
/// </summary>
public interface ICreateTargetsService
{
    /// <summary>
    /// The active workspaces where the create of <paramref name="kind"/> would be accepted, by title.
    /// <see cref="CreateTargetAssignee.Caller"/> only with <see cref="CreateTargetKind.ActionItem"/> (400 otherwise).
    /// </summary>
    Task<List<WorkspaceTargetDto>> GetWorkspaceTargetsAsync(
        CreateTargetKind kind, CreatePermissions permissions, CancellationToken ct,
        CreateTargetAssignee assignee = CreateTargetAssignee.Anyone);

    /// <summary>
    /// The projects the caller may add an action item to today, filtered by
    /// <paramref name="search"/> (code or name), one page of at most <paramref name="pageSize"/>.
    /// </summary>
    Task<ProjectTargetPageDto> GetProjectTargetsAsync(
        string? search, int page, int pageSize, CreatePermissions permissions, CancellationToken ct,
        CreateTargetAssignee assignee = CreateTargetAssignee.Anyone);

    /// <summary>The live milestones of a project target. 404 when the project is not a target.</summary>
    Task<ProjectTargetMilestonesDto> GetMilestonesAsync(
        Guid projectId, CreatePermissions permissions, CancellationToken ct,
        CreateTargetAssignee assignee = CreateTargetAssignee.Anyone);

    /// <summary>
    /// The assignee pool of exactly one target — a workspace target for a standalone action item,
    /// or a project target — and which of <paramref name="emails"/> (at most 50) are in it.
    /// 400 for neither / both / too many addresses; 404 when the place is not a target.
    /// </summary>
    Task<AssigneeTargetsDto> GetAssigneesAsync(
        Guid? workspaceId, Guid? projectId, IReadOnlyCollection<string> emails, CreatePermissions permissions, CancellationToken ct,
        CreateTargetAssignee assignee = CreateTargetAssignee.Anyone);
}
