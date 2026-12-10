using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Features.Workspaces.DTOs;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Workspaces.Services;

/// <summary>
/// WO-2026-15 ST-1 — a workspace's strategic plans (<see cref="WorkspaceStrategicPlan"/>): the only
/// code that reads or writes the link table. Created from the db context like
/// <c>ProjectAccessService</c>; the rules are <see cref="WorkspaceStrategyRules"/>.
/// <para><b>Call it only for a workspace the caller already loaded through its own filter</b> (the
/// link table has no query filter): the routes' <c>[WorkspaceLevelAccess]</c> /
/// <c>[WorkspaceSettingsAccess]</c>, or a project the caller sees.</para>
/// <para>A link is shown only while its plan passes the plan filter (not deleted, not a revision
/// working copy). A link to a soft-deleted plan stays in the table untouched: not listed, its
/// objectives not offered, never the first active link, kept by a replace.</para>
/// </summary>
public sealed class WorkspaceStrategyLinks
{
    private readonly IAppDbContext _db;

    public WorkspaceStrategyLinks(IAppDbContext db) => _db = db;

    private sealed record LinkedPlan(
        Guid Id, string Name, Guid OrgUnitId, int StartYear, int DurationYears,
        StrategicPlanStatus Status, DateTime LinkedAt);

    /// <summary>The workspace's shown links in link order (earliest, then name, then id).</summary>
    private async Task<List<LinkedPlan>> LinkedPlansAsync(Guid workspaceId, CancellationToken ct)
    {
        var rows = await (
                from l in _db.WorkspaceStrategicPlans.AsNoTracking()
                where l.WorkspaceId == workspaceId
                join p in _db.StrategicPlans.AsNoTracking() on l.StrategicPlanId equals p.Id
                select new LinkedPlan(p.Id, p.Name, p.OrgUnitId, p.StartYear, p.DurationYears, p.Status, l.LinkedAt))
            .ToListAsync(ct);
        return WorkspaceStrategyRules.InLinkOrder(rows, r => r.LinkedAt, r => r.Name, r => r.Id).ToList();
    }

    /// <summary>
    /// Live projects of the workspace (any status) whose strategic objective belongs to each plan —
    /// the in-use rule and the <c>projectCount</c> of each link. The objective counts even when it was
    /// soft-deleted: the project still holds it.
    /// <para>Two queries on purpose: <c>IgnoreQueryFilters()</c> switches off every filter of the
    /// query it is in, so the projects (live, the private-workspace rule) are read in their own.</para>
    /// </summary>
    private async Task<Dictionary<Guid, int>> ProjectsUsingAsync(
        Guid workspaceId, IReadOnlyCollection<Guid> planIds, CancellationToken ct)
    {
        if (planIds.Count == 0) return new();
        var ids = planIds.ToList();
        var objectivePlans = await _db.StrategicObjectives.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.StrategicPlanId != null && ids.Contains(o.StrategicPlanId.Value))
            .Select(o => new { o.Id, PlanId = o.StrategicPlanId!.Value })
            .ToDictionaryAsync(o => o.Id, o => o.PlanId, ct);
        if (objectivePlans.Count == 0) return new();

        var objectiveIds = objectivePlans.Keys.ToList();
        var used = await _db.Projects.AsNoTracking()
            .Where(pr => pr.WorkspaceId == workspaceId
                      && pr.StrategicObjectiveId != null && objectiveIds.Contains(pr.StrategicObjectiveId.Value))
            .Select(pr => pr.StrategicObjectiveId!.Value)
            .ToListAsync(ct);
        return used.GroupBy(objectiveId => objectivePlans[objectiveId])
            .ToDictionary(g => g.Key, g => g.Count());
    }

    /// <summary>
    /// WO-2026-15 DB-2: the plans linked to any of <paramref name="workspaceIds"/> — the strategies a dashboard limited to
    /// those workspaces shows (before the viewer's strategic scope is applied). Only the workspaces the caller sees
    /// <b>as a workspace</b> count: each is loaded here through its own query filter (soft delete, private workspaces) and
    /// the workspace-level rule (a project role alone does not show a workspace's links — <c>GET …/strategies</c> answers
    /// those people 404 too), so a hidden or unknown id adds nothing. A link counts while its plan passes the plan filter
    /// (not deleted, not a revision copy), whatever the plan's status.
    /// </summary>
    public async Task<HashSet<Guid>> PlanIdsLinkedToAsync(IReadOnlyCollection<Guid> workspaceIds, CancellationToken ct = default)
    {
        if (workspaceIds.Count == 0) return new HashSet<Guid>();
        var ids = workspaceIds.Distinct().ToList();
        var seen = await _db.Workspaces.AsNoTracking()
            .Where(w => ids.Contains(w.Id))
            .WhereWorkspaceLevelVisibleTo(_db.CurrentUserId)
            .Select(w => w.Id)
            .ToListAsync(ct);
        if (seen.Count == 0) return new HashSet<Guid>();

        var planIds = await (
                from l in _db.WorkspaceStrategicPlans.AsNoTracking()
                where seen.Contains(l.WorkspaceId)
                join p in _db.StrategicPlans.AsNoTracking() on l.StrategicPlanId equals p.Id
                select p.Id)
            .Distinct()
            .ToListAsync(ct);
        return planIds.ToHashSet();
    }

    /// <summary><c>GET /api/workspaces/{id}/strategies</c> and <see cref="WorkspaceResponseDto.StrategicPlans"/>.</summary>
    public async Task<List<WorkspaceStrategicPlanDto>> GetAsync(Guid workspaceId, CancellationToken ct = default)
    {
        var plans = await LinkedPlansAsync(workspaceId, ct);
        if (plans.Count == 0) return new();

        var orgUnitIds = plans.Select(p => p.OrgUnitId).Distinct().ToList();
        var orgUnitNames = await _db.OrgUnits.AsNoTracking()
            .Where(o => orgUnitIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Name })
            .ToDictionaryAsync(o => o.Id, o => o.Name, ct);
        var inUse = await ProjectsUsingAsync(workspaceId, plans.Select(p => p.Id).ToList(), ct);

        return plans.Select(p => new WorkspaceStrategicPlanDto
        {
            StrategicPlanId = p.Id,
            Name            = p.Name,
            OrgUnitId       = p.OrgUnitId,
            OrgUnitName     = orgUnitNames.GetValueOrDefault(p.OrgUnitId) ?? string.Empty,
            StartYear       = p.StartYear,
            EndYear         = p.StartYear + p.DurationYears - 1,
            Status          = p.Status.ToString(),
            IsArchived      = WorkspaceStrategyRules.IsArchived(p.Status),
            LinkedAt        = p.LinkedAt,
            ProjectCount    = inUse.GetValueOrDefault(p.Id),
        }).ToList();
    }

    /// <summary>
    /// Fills <see cref="WorkspaceResponseDto.StrategicPlans"/> and the deprecated single
    /// <c>strategicPlanId</c> / <c>strategicPlanName</c> (the first active link).
    /// </summary>
    public async Task FillAsync(WorkspaceResponseDto dto, CancellationToken ct = default)
    {
        dto.StrategicPlans = await GetAsync(dto.Id, ct);
        var first = WorkspaceStrategyRules.FirstActive(dto.StrategicPlans, l => l.IsArchived);
        dto.StrategicPlanId   = first?.StrategicPlanId;
        dto.StrategicPlanName = first?.Name;
    }

    /// <summary>
    /// A new link to this plan is allowed: the plan exists for the plan filter (else 404) and is not
    /// archived (else 409). Used by workspace creation and by <see cref="ReplaceAsync"/>.
    /// </summary>
    public async Task EnsureCanLinkNewAsync(Guid planId, CancellationToken ct = default)
    {
        var plan = await _db.StrategicPlans.AsNoTracking()
            .Where(p => p.Id == planId)
            .Select(p => new { p.Name, p.Status })
            .FirstOrDefaultAsync(ct)
            ?? throw new KeyNotFoundException(WorkspaceStrategyRules.UnknownPlanMessage(planId));
        if (WorkspaceStrategyRules.NewLinkRefusal(plan.Name, plan.Status) is { } refusal)
            throw new WorkspaceStrategyConflictException(refusal);
    }

    /// <summary>Adds the link of a new workspace (saved by the caller with the workspace).</summary>
    public void AddNew(Guid workspaceId, Guid planId, string? userId) =>
        _db.WorkspaceStrategicPlans.Add(new WorkspaceStrategicPlan
        {
            WorkspaceId    = workspaceId,
            StrategicPlanId = planId,
            LinkedAt       = DateTime.UtcNow,
            LinkedByUserId = userId,
        });

    /// <summary>
    /// <c>PUT …/strategies</c> (and the old <c>PUT …/strategy</c> with one plan or none): the shown
    /// links become exactly <paramref name="planIds"/>. Every check runs before anything changes,
    /// then one save: a new plan must be linkable (404 / 409), a removed one unused (409 naming how
    /// many projects). Links to hidden (soft-deleted) plans are kept as they are; an id already
    /// linked needs no check.
    /// </summary>
    public async Task ReplaceAsync(Guid workspaceId, IEnumerable<Guid> planIds, string? userId, CancellationToken ct = default)
    {
        var requested = planIds.Distinct().ToList();
        var current = await _db.WorkspaceStrategicPlans
            .Where(l => l.WorkspaceId == workspaceId)
            .ToListAsync(ct);
        var currentIds = current.Select(l => l.StrategicPlanId).ToHashSet();

        var toAdd = requested.Where(id => !currentIds.Contains(id)).ToList();
        foreach (var planId in toAdd)
            await EnsureCanLinkNewAsync(planId, ct);

        // Only the shown links can be removed; one to a hidden plan is not the client's to see.
        var shown = await LinkedPlansAsync(workspaceId, ct);
        var toRemove = shown.Where(p => !requested.Contains(p.Id)).ToList();
        if (toRemove.Count > 0)
        {
            var inUse = await ProjectsUsingAsync(workspaceId, toRemove.Select(p => p.Id).ToList(), ct);
            foreach (var plan in toRemove)
                if (WorkspaceStrategyRules.RemovalRefusal(plan.Name, inUse.GetValueOrDefault(plan.Id)) is { } refusal)
                    throw new WorkspaceStrategyConflictException(refusal);
            var removeIds = toRemove.Select(p => p.Id).ToHashSet();
            _db.WorkspaceStrategicPlans.RemoveRange(current.Where(l => removeIds.Contains(l.StrategicPlanId)));
        }

        foreach (var planId in toAdd)
            AddNew(workspaceId, planId, userId);

        if (toAdd.Count == 0 && toRemove.Count == 0) return;
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Two saves at once: the pair key refuses the second insert (or its delete found nothing).
            throw new WorkspaceStrategyConflictException(WorkspaceStrategyRules.ConcurrentChangeMessage);
        }
    }

    /// <summary>
    /// The objectives a strategic project of this workspace may take: those of every linked plan that
    /// is not archived, grouped by plan in link order, by objective code inside a plan.
    /// </summary>
    public async Task<List<StrategicObjectiveOptionDto>> ObjectiveOptionsAsync(Guid workspaceId, CancellationToken ct = default)
    {
        var plans = (await LinkedPlansAsync(workspaceId, ct))
            .Where(p => !WorkspaceStrategyRules.IsArchived(p.Status))
            .ToList();
        if (plans.Count == 0) return new();

        var planIds = plans.Select(p => p.Id).ToList();
        var objectives = await _db.StrategicObjectives.AsNoTracking()
            .Where(o => o.StrategicPlanId != null && planIds.Contains(o.StrategicPlanId.Value))
            .OrderBy(o => o.ObjectiveCode)
            .Select(o => new { o.Id, o.ObjectiveCode, o.Statement, PlanId = o.StrategicPlanId!.Value })
            .ToListAsync(ct);

        return plans.SelectMany(p => objectives
                .Where(o => o.PlanId == p.Id)
                .Select(o => new StrategicObjectiveOptionDto
                {
                    Id                = o.Id,
                    ObjectiveCode     = o.ObjectiveCode,
                    Statement         = o.Statement,
                    StrategicPlanId   = p.Id,
                    StrategicPlanName = p.Name,
                }))
            .ToList();
    }

    /// <summary>
    /// A strategic project's objective that is set or changed must belong to a plan linked to the
    /// project's workspace and not archived (400 <see cref="ProjectRuleViolationException"/>). The
    /// caller decides when to check (<see cref="WorkspaceStrategyRules.ObjectiveNeedsCheck"/>).
    /// </summary>
    public async Task EnsureObjectiveAllowedAsync(Guid workspaceId, Guid objectiveId, CancellationToken ct = default)
    {
        var planId = await _db.StrategicObjectives.AsNoTracking()
            .Where(o => o.Id == objectiveId)
            .Select(o => o.StrategicPlanId)
            .FirstOrDefaultAsync(ct);

        StrategicPlanStatus? status = null;
        var linked = false;
        if (planId is Guid id)
        {
            status = await _db.StrategicPlans.AsNoTracking()
                .Where(p => p.Id == id)
                .Select(p => (StrategicPlanStatus?)p.Status)
                .FirstOrDefaultAsync(ct);
            linked = await _db.WorkspaceStrategicPlans.AsNoTracking()
                .AnyAsync(l => l.WorkspaceId == workspaceId && l.StrategicPlanId == id, ct);
        }

        if (WorkspaceStrategyRules.ObjectiveRefusal(status, linked) is { } refusal)
            throw new ProjectRuleViolationException(refusal);
    }
}
