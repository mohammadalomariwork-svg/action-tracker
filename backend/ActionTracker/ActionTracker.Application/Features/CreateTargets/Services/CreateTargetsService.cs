using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.CreateTargets.DTOs;
using ActionTracker.Application.Features.CreateTargets.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.Projects.Interfaces;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.CreateTargets.Services;

/// <inheritdoc />
public class CreateTargetsService : ICreateTargetsService
{
    public const int MaxAddresses    = 50;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize     = 50;
    public const int MaxSearchLength = 100;

    public static string NotAWorkspaceTarget(Guid workspaceId) =>
        $"Workspace {workspaceId} is not a workspace where you can create an action item.";

    public static string NotAProjectTarget(Guid projectId) =>
        $"Project {projectId} is not a project you can add an action item to.";

    public const string OneTargetOnly = "Give either a workspace or a project, not both.";
    public const string CallerAssigneeActionItemsOnly = "Places where you can be assigned are listed for action items only.";
    public static string TooManyAddresses => $"At most {MaxAddresses} addresses can be checked at once.";
    public static string SearchTooLong => $"The search is at most {MaxSearchLength} characters.";

    private readonly IAppDbContext _db;
    private readonly IProjectAccessService _access;
    private readonly IWorkspaceService _workspaces;
    private readonly IProjectPeopleService _people;
    private readonly IProjectService _projects;

    public CreateTargetsService(
        IAppDbContext db, IProjectAccessService access, IWorkspaceService workspaces,
        IProjectPeopleService people, IProjectService projects)
    {
        _db = db;
        _access = access;
        _workspaces = workspaces;
        _people = people;
        _projects = projects;
    }

    // ── Workspaces ───────────────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<List<WorkspaceTargetDto>> GetWorkspaceTargetsAsync(
        CreateTargetKind kind, CreatePermissions permissions, CancellationToken ct,
        CreateTargetAssignee assignee = CreateTargetAssignee.Anyone)
    {
        var project = kind == CreateTargetKind.Project;
        if (project && assignee == CreateTargetAssignee.Caller)
            throw new ArgumentException(CallerAssigneeActionItemsOnly);
        if (!(project ? permissions.ProjectsCreate : permissions.ActionItemsCreate))
            return new List<WorkspaceTargetDto>();

        // Active workspaces through the query filter; the create rule (B2, incl. the
        // workspace-level part) is IProjectAccessService's batch decision.
        var candidates = await _db.Workspaces.AsNoTracking()
            .Where(w => w.IsActive)
            .Select(w => new { w.Id, w.Title, w.IsPrivate })
            .ToListAsync(ct);
        var creatable = await _access.GetCreatableWorkspaceIdsAsync(candidates.Select(c => c.Id).ToList(), project);
        var allowed = candidates.Where(c => creatable.Contains(c.Id))
            .OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (!project)
        {
            if (assignee == CreateTargetAssignee.Caller)
            {
                // CM-1 (Q3): only where the workspace's pool holds the caller.
                var kept = new HashSet<Guid>();
                foreach (var c in allowed)
                    if (IsCaller(await _workspaces.GetAssignableUsersAsync(c.Id))) kept.Add(c.Id);
                allowed = allowed.Where(c => kept.Contains(c.Id)).ToList();
            }
            return allowed.Select(c => new WorkspaceTargetDto { WorkspaceId = c.Id, Title = c.Title, IsPrivate = c.IsPrivate }).ToList();
        }

        // A project needs a lead PM from the workspace's Project Managers list (ProjectService),
        // so a workspace whose list is empty accepts no project.
        var ids = allowed.Select(c => c.Id).ToList();
        var managers = await _db.WorkspaceProjectManagers.AsNoTracking()
            .Where(p => ids.Contains(p.WorkspaceId))
            .Select(p => new { p.WorkspaceId, p.UserId })
            .ToListAsync(ct);
        var userId = _db.CurrentUserId;

        var result = new List<WorkspaceTargetDto>();
        foreach (var c in allowed)
        {
            var list = managers.Where(m => m.WorkspaceId == c.Id).ToList();
            if (list.Count == 0) continue;
            result.Add(new WorkspaceTargetDto
            {
                WorkspaceId = c.Id,
                Title = c.Title,
                IsPrivate = c.IsPrivate,
                IsOnProjectManagersList = list.Any(m => Same(m.UserId, userId)),
                // The objectives the project form offers (the workspace's linked plan).
                CanCreateStrategicProject = (await _projects.GetStrategicObjectivesForWorkspaceAsync(c.Id, ct)).Count > 0,
            });
        }
        return result;
    }

    // ── Projects ─────────────────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<ProjectTargetPageDto> GetProjectTargetsAsync(
        string? search, int page, int pageSize, CreatePermissions permissions, CancellationToken ct,
        CreateTargetAssignee assignee = CreateTargetAssignee.Anyone)
    {
        page = Math.Max(1, page);
        pageSize = pageSize < 1 ? DefaultPageSize : Math.Min(pageSize, MaxPageSize);
        var term = search?.Trim();
        if (term is { Length: > MaxSearchLength })
            throw new ArgumentException(SearchTooLong);

        var empty = new ProjectTargetPageDto { Page = page, PageSize = pageSize };
        if (!permissions.ActionItemsCreate) return empty;

        var query = _db.Projects.AsNoTracking().Where(p => p.Workspace.IsActive);
        if (!string.IsNullOrEmpty(term))
        {
            var lower = term.ToLower();
            query = query.Where(p => p.ProjectCode.ToLower().Contains(lower) || p.Name.ToLower().Contains(lower));
        }
        var candidates = await query
            .Select(p => new ProjectRow(
                p.Id, p.ProjectCode, p.Name, p.WorkspaceId, p.Workspace.Title, p.ProjectManagerUserId, p.Status,
                p.PlannedStartDate, p.PlannedEndDate))
            .ToListAsync(ct);

        var targets = await TargetsOfAsync(candidates);
        if (assignee == CreateTargetAssignee.Caller)
        {
            // CM-1 (Q3): only projects whose pool holds the caller — before paging, so the total is right.
            var kept = new List<(ProjectRow Row, ProjectAccess Access)>();
            foreach (var t in targets)
                if (await CallerInProjectPoolAsync(t.Row.Id)) kept.Add(t);
            targets = kept;
        }
        var ordered = targets
            .OrderBy(t => t.Row.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.Row.Code, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ProjectTargetPageDto
        {
            Page = page,
            PageSize = pageSize,
            TotalCount = ordered.Count,
            Items = ordered.Skip((page - 1) * pageSize).Take(pageSize).Select(t => new ProjectTargetDto
            {
                ProjectId = t.Row.Id,
                ProjectCode = t.Row.Code,
                Name = t.Row.Name,
                WorkspaceId = t.Row.WorkspaceId,
                WorkspaceTitle = t.Row.WorkspaceTitle,
                Status = t.Row.Status,
                CanOpenWorkspace = t.Access.WorkspaceLevel,
                PlannedStartDate = t.Row.PlannedStart,
                PlannedEndDate = t.Row.PlannedEnd,
            }).ToList(),
        };
    }

    /// <inheritdoc />
    public async Task<ProjectTargetMilestonesDto> GetMilestonesAsync(
        Guid projectId, CreatePermissions permissions, CancellationToken ct,
        CreateTargetAssignee assignee = CreateTargetAssignee.Anyone)
    {
        var target = await RequireProjectTargetAsync(projectId, permissions, ct);
        if (assignee == CreateTargetAssignee.Caller && !await CallerInProjectPoolAsync(projectId))
            throw new KeyNotFoundException(NotAProjectTarget(projectId));

        // Live milestones through the query filter (it follows the project).
        var milestones = await _db.Milestones.AsNoTracking()
            .Where(m => m.ProjectId == projectId)
            .Select(m => new MilestoneTargetDto
            {
                MilestoneId = m.Id,
                MilestoneCode = m.MilestoneCode,
                Name = m.Name,
                PlannedStartDate = m.PlannedStartDate,
                PlannedDueDate = m.PlannedDueDate,
                IsGeneral = m.IsGeneral,
                Status = m.Status,
            })
            .ToListAsync(ct);

        return new ProjectTargetMilestonesDto
        {
            ProjectId = projectId,
            PlannedStartDate = target.PlannedStart,
            PlannedEndDate = target.PlannedEnd,
            HasGeneralMilestone = milestones.Any(m => m.IsGeneral),
            Milestones = milestones
                .OrderByDescending(m => m.IsGeneral)
                .ThenBy(m => m.PlannedStartDate)
                .ThenBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
                .ToList(),
        };
    }

    // ── Assignees ────────────────────────────────────────────────────────────

    /// <inheritdoc />
    public async Task<AssigneeTargetsDto> GetAssigneesAsync(
        Guid? workspaceId, Guid? projectId, IReadOnlyCollection<string> emails, CreatePermissions permissions, CancellationToken ct,
        CreateTargetAssignee assignee = CreateTargetAssignee.Anyone)
    {
        var ws = workspaceId is { } w && w != Guid.Empty ? w : (Guid?)null;
        var pid = projectId is { } p && p != Guid.Empty ? p : (Guid?)null;
        if ((ws == null) == (pid == null))
            throw new ArgumentException(OneTargetOnly);

        var addresses = CleanAddresses(emails);
        if (addresses.Count > MaxAddresses)
            throw new ArgumentException(TooManyAddresses);

        // The pool the web forms use: the workspace's for a standalone item, the project's for a
        // project item (the workspace pool plus its team, or only its own people when the caller
        // reaches it through a project role — decision D4 of P-2).
        List<AssignableUserDto> pool;
        if (ws is { } workspace)
        {
            await RequireWorkspaceTargetAsync(workspace, permissions, ct);
            pool = (await _workspaces.GetAssignableUsersAsync(workspace)).ToList();
        }
        else
        {
            await RequireProjectTargetAsync(pid!.Value, permissions, ct);
            pool = await _people.GetAssignableUsersAsync(pid.Value);
        }
        // CM-1 (Q3): a place whose pool does not hold the caller is answered like any non-target.
        if (assignee == CreateTargetAssignee.Caller && !IsCaller(pool))
            throw new KeyNotFoundException(ws is { } notMine ? NotAWorkspaceTarget(notMine) : NotAProjectTarget(pid!.Value));

        var byEmail = new Dictionary<string, AssignableUserDto>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in pool.Where(u => !string.IsNullOrWhiteSpace(u.Email)))
            byEmail.TryAdd(u.Email.Trim(), u);

        return new AssigneeTargetsDto
        {
            Pool = pool,
            Addresses = addresses.Select(a => byEmail.TryGetValue(a, out var u)
                ? new AddressMatchDto { Email = a, Assignable = true, UserId = u.UserId, UserName = u.UserName }
                : new AddressMatchDto { Email = a, Assignable = false }).ToList(),
        };
    }

    /// <summary>Addresses as given (comma or semicolon lists split), trimmed, without blanks or repeats (any case), in order.</summary>
    public static List<string> CleanAddresses(IReadOnlyCollection<string>? emails)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        foreach (var raw in emails ?? Array.Empty<string>())
        foreach (var part in (raw ?? string.Empty).Split(new[] { ',', ';' }, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            if (seen.Add(part)) result.Add(part);
        return result;
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private sealed record ProjectRow(
        Guid Id, string Code, string Name, Guid WorkspaceId, string WorkspaceTitle, string LeadPm,
        Domain.Enums.ProjectStatus Status, DateTime PlannedStart, DateTime PlannedEnd);

    /// <summary>
    /// Of the given (visible, active-workspace) projects, those the caller may add an item to now:
    /// <see cref="ProjectAccess.CanManageItems"/> from the batch decision — the manage right and a
    /// status that accepts items (Draft, Active, On Hold), as <c>ActionItemService.CreateAsync</c> checks.
    /// </summary>
    private async Task<List<(ProjectRow Row, ProjectAccess Access)>> TargetsOfAsync(IReadOnlyCollection<ProjectRow> rows)
    {
        if (rows.Count == 0) return new List<(ProjectRow, ProjectAccess)>();
        var access = await _access.GetManyAsync(rows
            .Select(r => new ProjectFacts(r.Id, r.WorkspaceId, r.LeadPm, r.Status)).ToList());
        return rows.Where(r => access[r.Id].CanManageItems).Select(r => (r, access[r.Id])).ToList();
    }

    private async Task<ProjectRow> RequireProjectTargetAsync(Guid projectId, CreatePermissions permissions, CancellationToken ct)
    {
        if (permissions.ActionItemsCreate)
        {
            var row = await _db.Projects.AsNoTracking()
                .Where(p => p.Id == projectId && p.Workspace.IsActive)
                .Select(p => new ProjectRow(
                    p.Id, p.ProjectCode, p.Name, p.WorkspaceId, p.Workspace.Title, p.ProjectManagerUserId, p.Status,
                    p.PlannedStartDate, p.PlannedEndDate))
                .FirstOrDefaultAsync(ct);
            if (row != null && (await TargetsOfAsync(new[] { row })).Count == 1)
                return row;
        }
        throw new KeyNotFoundException(NotAProjectTarget(projectId));
    }

    private async Task RequireWorkspaceTargetAsync(Guid workspaceId, CreatePermissions permissions, CancellationToken ct)
    {
        if (permissions.ActionItemsCreate
            && await _db.Workspaces.AsNoTracking().AnyAsync(w => w.Id == workspaceId && w.IsActive, ct)
            && (await _access.GetCreatableWorkspaceIdsAsync(new[] { workspaceId }, project: false)).Contains(workspaceId))
            return;
        throw new KeyNotFoundException(NotAWorkspaceTarget(workspaceId));
    }

    /// <summary>CM-1 (Q3): the pool the web forms use for this project holds the caller.</summary>
    private async Task<bool> CallerInProjectPoolAsync(Guid projectId)
        => IsCaller(await _people.GetAssignableUsersAsync(projectId));

    private bool IsCaller(IEnumerable<AssignableUserDto> pool)
        => pool.Any(u => Same(u.UserId, _db.CurrentUserId));

    private static bool Same(string? a, string? b)
        => a != null && b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
