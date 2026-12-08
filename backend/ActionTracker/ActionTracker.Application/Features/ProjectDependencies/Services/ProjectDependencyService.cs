using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.ProjectDecisions.Services;
using ActionTracker.Application.Features.ProjectDependencies.DTOs;
using ActionTracker.Application.Features.ProjectDependencies.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Application.Features.ProjectDependencies.Services;

/// <inheritdoc />
/// <remarks>
/// Visibility is the query filter on <see cref="ProjectDependency"/> (both ends visible), on
/// <see cref="Project"/> and on <see cref="Milestone"/>: every read here goes through them, so a
/// dependency with a hidden end is never found, named or counted. Rights come from
/// <see cref="IProjectAccessService"/>; the rules of the ends and the graph from
/// <see cref="ProjectDependencyRules"/>; slack from <see cref="DependencyRules"/>.
/// The order of the answers on a create: 404 (hidden project) → 403 (no right) → 409 (closed) →
/// 400 (the values) → 409 (duplicate, loop).
/// </remarks>
public class ProjectDependencyService : IProjectDependencyService
{
    private readonly IAppDbContext _db;
    private readonly IWorkCalendarService _calendars;
    private readonly IWorkspaceAccessResolver _workspaces;
    private readonly IProjectDependencyWriteLock _lock;
    private readonly ILogger<ProjectDependencyService> _logger;
    private readonly IProjectAccessService _access;

    public ProjectDependencyService(
        IAppDbContext db,
        IWorkCalendarService calendars,
        IWorkspaceAccessResolver workspaces,
        IProjectDependencyWriteLock writeLock,
        ILogger<ProjectDependencyService> logger)
    {
        _db         = db;
        _calendars  = calendars;
        _workspaces = workspaces;
        _lock       = writeLock;
        _logger     = logger;
        _access     = new ProjectAccessService(db);
    }

    // ── Read ─────────────────────────────────────────────────────────────────

    public async Task<ProjectDependencyListDto> GetListAsync(Guid projectId, CancellationToken ct = default)
    {
        var access = await VisibleAsync(projectId);
        var items = await ToDtosAsync(
            _db.ProjectDependencies.Where(d => d.PredecessorProjectId == projectId || d.SuccessorProjectId == projectId), ct);

        static bool Inside(ProjectDependencyDto d) => d.Predecessor.ProjectId == d.Successor.ProjectId;
        return new ProjectDependencyListDto
        {
            ProjectId    = projectId,
            Needs        = Order(items.Where(d => d.Successor.ProjectId == projectId && !Inside(d)), d => d.Predecessor),
            NeededBy     = Order(items.Where(d => d.Predecessor.ProjectId == projectId && !Inside(d)), d => d.Successor),
            Inside       = Order(items.Where(Inside), d => d.Predecessor),
            CanAdd       = ProjectDependencyRules.CanChange(access),
            ClosedReason = access.CanManage ? ProjectDependencyRules.ClosedReason(access.Status) : null,
        };
    }

    public async Task<DependencyCandidateListDto> GetCandidatesAsync(
        Guid projectId, string? search, string userId, CancellationToken ct = default)
    {
        await _access.EnsureCanManageAsync(projectId);

        // The caller's project list (ProjectsController.GetAll): workspace membership plus project
        // roles; privileged roles get null (every project). Through the query filter as well.
        var visibleWorkspaces = string.IsNullOrEmpty(userId) ? new List<Guid>() : await _workspaces.GetVisibleWorkspaceIdsAsync(userId);
        var roleProjects = string.IsNullOrEmpty(userId) ? new List<Guid>() : await _workspaces.GetProjectRoleProjectIdsAsync(userId);

        var query = _db.Projects.AsNoTracking().Where(p => p.Id != projectId);
        if (visibleWorkspaces is not null)
            query = query.Where(p => visibleWorkspaces.Contains(p.WorkspaceId) || roleProjects.Contains(p.Id));
        var term = search?.Trim();
        if (!string.IsNullOrEmpty(term))
        {
            var lower = term.ToLower();
            query = query.Where(p => p.ProjectCode.ToLower().Contains(lower) || p.Name.ToLower().Contains(lower));
        }

        var max = IProjectDependencyService.MaxCandidates;
        var others = await query
            .OrderBy(p => p.ProjectCode)
            .Take(max + 1)
            .Select(p => new { p.Id, p.ProjectCode, p.Name, p.Status, p.PlannedStartDate, p.PlannedEndDate })
            .ToListAsync(ct);
        var self = await _db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId)
            .Select(p => new { p.Id, p.ProjectCode, p.Name, p.Status, p.PlannedStartDate, p.PlannedEndDate })
            .FirstAsync(ct);

        var projects = new[] { self }.Concat(others.Take(max)).ToList();
        var ids = projects.Select(p => p.Id).ToList();
        var milestones = (await _db.Milestones.AsNoTracking()
                .Where(m => ids.Contains(m.ProjectId) && !m.IsGeneral)
                .Select(m => new { m.ProjectId, m.Id, m.MilestoneCode, m.Name, m.PlannedStartDate, m.PlannedDueDate, m.IsGate, m.IsKeyMilestone })
                .ToListAsync(ct))
            .GroupBy(m => m.ProjectId)
            .ToDictionary(g => g.Key, g => g
                .OrderBy(m => m.PlannedStartDate).ThenBy(m => m.MilestoneCode, StringComparer.Ordinal)
                .Select(m => new DependencyCandidateMilestoneDto
                {
                    Id               = m.Id,
                    Code             = m.MilestoneCode,
                    Name             = m.Name,
                    PlannedStartDate = m.PlannedStartDate,
                    PlannedDueDate   = m.PlannedDueDate,
                    IsGate           = m.IsGate,
                    IsKeyMilestone   = m.IsKeyMilestone,
                })
                .ToList());

        return new DependencyCandidateListDto
        {
            HasMore = others.Count > max,
            Items = projects.Select(p => new DependencyCandidateDto
            {
                ProjectId        = p.Id,
                ProjectCode      = p.ProjectCode,
                ProjectName      = p.Name,
                Status           = p.Status,
                PlannedStartDate = p.PlannedStartDate,
                PlannedEndDate   = p.PlannedEndDate,
                IsThisProject    = p.Id == projectId,
                Milestones       = milestones.TryGetValue(p.Id, out var ms) ? ms : new List<DependencyCandidateMilestoneDto>(),
            }).ToList(),
        };
    }

    // ── Write ────────────────────────────────────────────────────────────────

    public async Task<ProjectDependencyDto> CreateAsync(
        Guid projectId, CreateProjectDependencyDto dto, string userId, CancellationToken ct = default)
    {
        await _access.EnsureCanManageDependencyAsync(projectId);   // 404 / 403 / 409 closed

        ProjectDependencyRules.EnsureNote(dto.Note);
        if (dto.PredecessorProjectId == Guid.Empty)
            throw new ProjectRuleViolationException(ProjectDependencyRules.PredecessorRequired);
        var predecessor = new DependencyEnd(dto.PredecessorProjectId, dto.PredecessorMilestoneId);
        var successor   = new DependencyEnd(projectId, dto.SuccessorMilestoneId);
        ProjectDependencyRules.EnsureNotSelfLink(predecessor, successor);

        // The predecessor through the query filter: a project the caller cannot see is answered exactly
        // like one that does not exist.
        if (!await _db.Projects.AsNoTracking().AnyAsync(p => p.Id == predecessor.ProjectId, ct))
            throw new ProjectRuleViolationException(ProjectDependencyRules.PredecessorNotFound);
        if (predecessor.MilestoneId is { } pm)
            await EnsureMilestoneEndAsync(predecessor.ProjectId, pm, ProjectDependencyRules.PredecessorMilestoneNotFound, ct);
        if (successor.MilestoneId is { } sm)
            await EnsureMilestoneEndAsync(projectId, sm, ProjectDependencyRules.SuccessorMilestoneNotFound, ct);

        var dependency = new ProjectDependency
        {
            Id                     = Guid.NewGuid(),
            PredecessorProjectId   = predecessor.ProjectId,
            PredecessorMilestoneId = predecessor.MilestoneId,
            SuccessorProjectId     = successor.ProjectId,
            SuccessorMilestoneId   = successor.MilestoneId,
            Note                   = string.IsNullOrWhiteSpace(dto.Note) ? null : dto.Note.Trim(),
            CreatedByUserId        = userId,
            CreatedAt              = DateTime.UtcNow,
        };

        // The loop check and the insert see the same graph: creations are serialised.
        await using (var claim = await _lock.AcquireAsync(ct))
        {
            var graph = await _db.ProjectDependencies.AsNoTracking()   // what the caller sees (both ends)
                .Select(d => new { d.Id, d.PredecessorProjectId, d.PredecessorMilestoneId, d.SuccessorProjectId, d.SuccessorMilestoneId })
                .ToListAsync(ct);
            var links = graph.Select(d => new DependencyLink(d.Id,
                new DependencyEnd(d.PredecessorProjectId, d.PredecessorMilestoneId),
                new DependencyEnd(d.SuccessorProjectId, d.SuccessorMilestoneId))).ToList();

            if (links.Any(l => l.Predecessor == predecessor && l.Successor == successor))
                throw new ProjectDependencyConflictException(ProjectDependencyRules.Duplicate);

            var added = new DependencyLink(dependency.Id, predecessor, successor);
            if (ProjectDependencyRules.FindCycle(links, added) is { } cycle)
            {
                var labels = await LabelsAsync(cycle, ct);
                throw new ProjectDependencyConflictException(
                    ProjectDependencyRules.CycleMessage(ProjectDependencyRules.DescribeCycle(cycle, labels)));
            }

            _db.ProjectDependencies.Add(dependency);
            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // The unique index (one live row per pair of ends) is the backstop of the check above.
                if (await _db.ProjectDependencies.IgnoreQueryFilters().AsNoTracking().AnyAsync(d => !d.IsDeleted
                        && d.Id != dependency.Id
                        && d.PredecessorProjectId == predecessor.ProjectId && d.PredecessorMilestoneId == predecessor.MilestoneId
                        && d.SuccessorProjectId == successor.ProjectId && d.SuccessorMilestoneId == successor.MilestoneId, ct))
                    throw new ProjectDependencyConflictException(ProjectDependencyRules.Duplicate);
                throw;
            }
            await claim.CommitAsync(ct);
        }

        _logger.LogInformation("Dependency {DependencyId}: Project {Successor} needs Project {Predecessor}, created by {UserId}",
            dependency.Id, projectId, predecessor.ProjectId, userId);
        return (await ToDtosAsync(_db.ProjectDependencies.Where(d => d.Id == dependency.Id), ct)).Single();
    }

    public async Task DeleteAsync(Guid projectId, Guid dependencyId, string userId, CancellationToken ct = default)
    {
        await VisibleAsync(projectId);
        var dependency = await _db.ProjectDependencies
            .FirstOrDefaultAsync(d => d.Id == dependencyId
                && (d.PredecessorProjectId == projectId || d.SuccessorProjectId == projectId), ct)
            ?? throw NotFound(dependencyId);
        await _access.EnsureCanManageDependencyAsync(dependency.SuccessorProjectId);   // the right is on the successor

        dependency.IsDeleted = true;
        dependency.DeletedByUserId = userId;
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // Deleted by someone else since it was read (IsDeleted is a concurrency token).
            throw NotFound(dependencyId);
        }

        _logger.LogInformation("Dependency {DependencyId} of Project {ProjectId} deleted by {UserId}", dependencyId, projectId, userId);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private async Task<ProjectAccess> VisibleAsync(Guid projectId) =>
        await _access.GetAsync(projectId) ?? throw new KeyNotFoundException($"Project {projectId} not found.");

    private static KeyNotFoundException NotFound(Guid dependencyId) => new($"Dependency {dependencyId} not found.");

    /// <summary>A live milestone of the project (through the query filter), not its General milestone; 400 otherwise.</summary>
    private async Task EnsureMilestoneEndAsync(Guid projectId, Guid milestoneId, string notFound, CancellationToken ct)
    {
        var milestone = await _db.Milestones.AsNoTracking()
            .Where(m => m.Id == milestoneId && m.ProjectId == projectId)
            .Select(m => new { m.IsGeneral })
            .FirstOrDefaultAsync(ct)
            ?? throw new ProjectRuleViolationException(notFound);
        if (milestone.IsGeneral)
            throw new ProjectRuleViolationException(ProjectDependencyRules.GeneralMilestoneEnd);
    }

    /// <summary>"PRJ-2026-001" or "PRJ-2026-001 MS-2026-014" for each end of the loop (every one of them visible).</summary>
    private async Task<Func<DependencyEnd, string>> LabelsAsync(IReadOnlyList<DependencyLink> cycle, CancellationToken ct)
    {
        var ends = cycle.SelectMany(l => new[] { l.Predecessor, l.Successor }).ToList();
        var projectIds = ends.Select(e => e.ProjectId).Distinct().ToList();
        var milestoneIds = ends.Where(e => e.MilestoneId != null).Select(e => e.MilestoneId!.Value).Distinct().ToList();
        var projects = await _db.Projects.AsNoTracking()
            .Where(p => projectIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.ProjectCode, ct);
        var milestones = await _db.Milestones.AsNoTracking()
            .Where(m => milestoneIds.Contains(m.Id)).ToDictionaryAsync(m => m.Id, m => m.MilestoneCode, ct);
        return e =>
        {
            var project = projects.TryGetValue(e.ProjectId, out var code) ? code : "a project";
            return e.MilestoneId is { } mid && milestones.TryGetValue(mid, out var ms) ? $"{project} {ms}" : project;
        };
    }

    /// <summary>Other end's code, then the milestone's code; this project's own milestones by code.</summary>
    private static List<ProjectDependencyDto> Order(IEnumerable<ProjectDependencyDto> items, Func<ProjectDependencyDto, DependencyEndDto> by) =>
        items.OrderBy(d => by(d).ProjectCode, StringComparer.Ordinal)
            .ThenBy(d => by(d).MilestoneCode ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(d => d.Successor.MilestoneCode ?? string.Empty, StringComparer.Ordinal)
            .ThenBy(d => d.CreatedAt)
            .ToList();

    /// <summary>
    /// The dependencies of <paramref name="query"/> (already through the query filter: both ends visible)
    /// as responses — projects and milestones in one query each, slack by the successor's workspace
    /// calendar, the delete flag from the batch rights on the successor's project.
    /// </summary>
    private async Task<List<ProjectDependencyDto>> ToDtosAsync(IQueryable<ProjectDependency> query, CancellationToken ct)
    {
        var rows = await query.AsNoTracking().ToListAsync(ct);
        if (rows.Count == 0) return new List<ProjectDependencyDto>();

        var projectIds = rows.SelectMany(r => new[] { r.PredecessorProjectId, r.SuccessorProjectId }).Distinct().ToList();
        var projects = (await _db.Projects.AsNoTracking()
                .Where(p => projectIds.Contains(p.Id))
                .Select(p => new { p.Id, p.ProjectCode, p.Name, p.Status, p.WorkspaceId, p.ProjectManagerUserId, p.PlannedStartDate, p.PlannedEndDate })
                .ToListAsync(ct))
            .ToDictionary(p => p.Id);
        var milestoneIds = rows.SelectMany(r => new[] { r.PredecessorMilestoneId, r.SuccessorMilestoneId })
            .Where(id => id != null).Select(id => id!.Value).Distinct().ToList();
        var milestones = milestoneIds.Count == 0
            ? new Dictionary<Guid, MilestoneFacts>()
            : (await _db.Milestones.AsNoTracking()
                    .Where(m => milestoneIds.Contains(m.Id))
                    .Select(m => new MilestoneFacts(m.Id, m.MilestoneCode, m.Name, m.PlannedStartDate, m.PlannedDueDate, m.IsGate, m.IsKeyMilestone))
                    .ToListAsync(ct))
                .ToDictionary(m => m.Id);

        // The filter already needs both ends; this keeps a row out should an end vanish between the queries.
        rows = rows.Where(r => projects.ContainsKey(r.PredecessorProjectId) && projects.ContainsKey(r.SuccessorProjectId)
            && (r.PredecessorMilestoneId is null || milestones.ContainsKey(r.PredecessorMilestoneId.Value))
            && (r.SuccessorMilestoneId is null || milestones.ContainsKey(r.SuccessorMilestoneId.Value))).ToList();
        if (rows.Count == 0) return new List<ProjectDependencyDto>();

        var successorFacts = rows.Select(r => r.SuccessorProjectId).Distinct()
            .Select(id => projects[id])
            .Select(p => new ProjectFacts(p.Id, p.WorkspaceId, p.ProjectManagerUserId, p.Status))
            .ToList();
        var rights = await _access.GetManyAsync(successorFacts);

        var calendars = new Dictionary<Guid, ResolvedWorkCalendar>();
        foreach (var workspaceId in successorFacts.Select(f => f.WorkspaceId).Distinct())
            calendars[workspaceId] = await _calendars.GetForWorkspaceAsync(workspaceId, ct);

        var names = await NamesAsync(rows.Select(r => r.CreatedByUserId), ct);

        DependencyEndDto End(Guid projectId, Guid? milestoneId, bool predecessor)
        {
            var p = projects[projectId];
            MilestoneFacts? m = milestoneId is { } mid ? milestones[mid] : null;
            var date = predecessor
                ? DependencyRules.PredecessorDate(p.PlannedEndDate, m?.PlannedDueDate)
                : DependencyRules.SuccessorDate(p.PlannedStartDate, m?.PlannedStartDate);
            return new DependencyEndDto
            {
                ProjectId       = p.Id,
                ProjectCode     = p.ProjectCode,
                ProjectName     = p.Name,
                ProjectStatus   = p.Status,
                MilestoneId     = m?.Id,
                MilestoneCode   = m?.Code,
                MilestoneName   = m?.Name,
                MilestoneIsGate = m?.IsGate,
                MilestoneIsKey  = m?.IsKey,
                Date            = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Utc),
            };
        }

        return rows.Select(r =>
        {
            var predecessor = End(r.PredecessorProjectId, r.PredecessorMilestoneId, predecessor: true);
            var successor = End(r.SuccessorProjectId, r.SuccessorMilestoneId, predecessor: false);
            var calendar = calendars[projects[r.SuccessorProjectId].WorkspaceId];
            var slack = DependencyRules.SlackWorkingDays(calendar.IsWorkingDay,
                DateOnly.FromDateTime(predecessor.Date), DateOnly.FromDateTime(successor.Date));
            return new ProjectDependencyDto
            {
                Id               = r.Id,
                Predecessor      = predecessor,
                Successor        = successor,
                Note             = r.Note,
                SlackWorkingDays = slack,
                IsConflict       = DependencyRules.IsConflict(slack),
                CreatedByUserId  = r.CreatedByUserId,
                CreatedByName    = names.TryGetValue(r.CreatedByUserId, out var n) ? n : string.Empty,
                CreatedAt        = r.CreatedAt,
                CanDelete        = ProjectDependencyRules.CanChange(rights[r.SuccessorProjectId]),
            };
        }).ToList();
    }

    private sealed record MilestoneFacts(Guid Id, string Code, string Name, DateTime PlannedStartDate, DateTime PlannedDueDate, bool IsGate, bool IsKey);

    private async Task<Dictionary<string, string>> NamesAsync(IEnumerable<string?> userIds, CancellationToken ct)
    {
        var ids = userIds.Where(id => !string.IsNullOrWhiteSpace(id)).Select(id => id!)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (ids.Count == 0) return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var users = await _db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.DisplayName, u.FirstName, u.LastName, u.Email })
            .ToListAsync(ct);
        return users.ToDictionary(u => u.Id,
            u => ProjectDecisionService.PersonName(u.DisplayName, u.FirstName, u.LastName, u.Email),
            StringComparer.OrdinalIgnoreCase);
    }
}
