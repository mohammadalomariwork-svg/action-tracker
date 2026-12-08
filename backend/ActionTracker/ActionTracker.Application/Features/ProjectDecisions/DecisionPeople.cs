using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.ProjectDecisions;

/// <summary>
/// Who may own a decision (Q7) and who is told about decisions (WO-2026-12 F-3) — one place for
/// the picker, the server's check and the notifications. Active users only; recipients must still
/// see the project; never the person who acted. No <c>IgnoreQueryFilters()</c>: the callers already see the project, or run in the system
/// context of a background notification.
/// </summary>
public static class DecisionPeople
{
    public const string LeadProjectManager = "Lead project manager";
    public const string ProjectManager     = "Project manager";
    public const string Sponsor            = "Sponsor";
    public const string Viewer             = "Viewer";
    public const string TeamMember         = "Team member";
    public const string WorkspaceAdmin     = "Workspace admin";
    public const string WorkspaceMember    = "Workspace member";

    /// <summary>
    /// The people who may be chosen as decision owner (Q7) — each active user who already sees the
    /// project, with how: its lead PM, additional PMs, sponsors, viewers and team members, and the
    /// admins and members of its workspace. With <paramref name="workspaceLevel"/> false (the caller
    /// reaches the project only through a project role — P-2, D4) the project's own people only:
    /// the workspace's lists are never shown to them, and the check accepts nobody else, so it
    /// cannot be used to probe who belongs to the workspace.
    /// </summary>
    public static async Task<Dictionary<string, List<string>>> OwnerCandidatesAsync(
        IAppDbContext db, Guid projectId, Guid workspaceId, bool workspaceLevel, CancellationToken ct = default)
    {
        var links = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        void Add(string? userId, string link)
        {
            if (string.IsNullOrWhiteSpace(userId)) return;
            if (!links.TryGetValue(userId, out var list)) links[userId] = list = new List<string>();
            if (!list.Contains(link)) list.Add(link);
        }

        var lead = await db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId).Select(p => p.ProjectManagerUserId).FirstOrDefaultAsync(ct);
        Add(lead, LeadProjectManager);

        var members = await db.ProjectMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId).Select(m => new { m.UserId, m.Role }).ToListAsync(ct);
        foreach (var m in members.Where(m => m.Role == ProjectMemberRole.ProjectManager)) Add(m.UserId, ProjectManager);

        var sponsors = await db.ProjectSponsors.AsNoTracking()
            .Where(s => s.ProjectId == projectId).Select(s => s.UserId).ToListAsync(ct);
        foreach (var s in sponsors) Add(s, Sponsor);

        foreach (var m in members.Where(m => m.Role == ProjectMemberRole.Viewer)) Add(m.UserId, Viewer);
        foreach (var m in members.Where(m => m.Role == ProjectMemberRole.TeamMember)) Add(m.UserId, TeamMember);

        if (workspaceLevel)
        {
            var admins = await db.WorkspaceAdmins.AsNoTracking()
                .Where(a => a.WorkspaceId == workspaceId).Select(a => a.AdminUserId).ToListAsync(ct);
            foreach (var a in admins) Add(a, WorkspaceAdmin);
            var wsMembers = await db.WorkspaceMembers.AsNoTracking()
                .Where(m => m.WorkspaceId == workspaceId).Select(m => m.UserId).ToListAsync(ct);
            foreach (var m in wsMembers) Add(m, WorkspaceMember);
        }

        if (links.Count == 0) return links;
        var ids = links.Keys.ToList();
        var active = (await db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id) && u.IsActive).Select(u => u.Id).ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        return links.Where(kv => active.Contains(kv.Key))
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Raised (or given a new owner): the decision owner, active and still seeing the project, unless they acted.</summary>
    public static async Task<List<string>> ForRaisedAsync(
        IAppDbContext db, Guid decisionId, string actorUserId, CancellationToken ct = default)
    {
        var d = await db.ProjectDecisions.AsNoTracking()
            .Where(x => x.Id == decisionId && x.Status == ProjectDecisionStatus.Pending)
            .Select(x => new { x.ProjectId, x.Project.WorkspaceId, x.DecisionOwnerUserId })
            .FirstOrDefaultAsync(ct);
        return d is null
            ? new List<string>()
            : await EntitledAsync(db, d.ProjectId, d.WorkspaceId, new[] { d.DecisionOwnerUserId }, actorUserId, ct);
    }

    /// <summary>
    /// Decided: the person who raised it, the lead PM and the additional PMs — active, still seeing
    /// the project, never the decider.
    /// </summary>
    public static async Task<List<string>> ForDecidedAsync(IAppDbContext db, Guid decisionId, CancellationToken ct = default)
    {
        var d = await db.ProjectDecisions.AsNoTracking()
            .Where(x => x.Id == decisionId && x.Status == ProjectDecisionStatus.Decided)
            .Select(x => new { x.ProjectId, x.Project.WorkspaceId, x.RaisedByUserId, x.DecidedByUserId, x.Project.ProjectManagerUserId })
            .FirstOrDefaultAsync(ct);
        if (d is null) return new List<string>();
        var managers = await db.ProjectMembers.AsNoTracking()
            .Where(m => m.ProjectId == d.ProjectId && m.Role == ProjectMemberRole.ProjectManager)
            .Select(m => m.UserId).ToListAsync(ct);
        return await EntitledAsync(db, d.ProjectId, d.WorkspaceId,
            new[] { d.RaisedByUserId, d.ProjectManagerUserId }.Concat(managers), d.DecidedByUserId ?? string.Empty, ct);
    }

    /// <summary>
    /// Withdrawn (owner's F-3 go-ahead, change 3): the decision owner, active and still seeing the
    /// project, unless they withdrew it.
    /// </summary>
    public static async Task<List<string>> ForWithdrawnAsync(IAppDbContext db, Guid decisionId, CancellationToken ct = default)
    {
        var d = await db.ProjectDecisions.AsNoTracking()
            .Where(x => x.Id == decisionId && x.Status == ProjectDecisionStatus.Withdrawn)
            .Select(x => new { x.ProjectId, x.Project.WorkspaceId, x.DecisionOwnerUserId, x.WithdrawnByUserId })
            .FirstOrDefaultAsync(ct);
        return d is null
            ? new List<string>()
            : await EntitledAsync(db, d.ProjectId, d.WorkspaceId, new[] { d.DecisionOwnerUserId }, d.WithdrawnByUserId ?? string.Empty, ct);
    }

    /// <summary>
    /// Of <paramref name="userIds"/>: active, not the actor, and seeing the project today — in a private
    /// workspace an admin or member of it or a person of the project (the F-2 rule,
    /// <see cref="ProjectStatusUpdates.StatusUpdateRecipients.StillSeeProjectAsync"/>). A notification
    /// never names a private project to someone who has lost access since.
    /// </summary>
    private static async Task<List<string>> EntitledAsync(
        IAppDbContext db, Guid projectId, Guid workspaceId, IEnumerable<string?> userIds, string actorUserId, CancellationToken ct)
    {
        var active = await ActiveExceptAsync(db, userIds, actorUserId, ct);
        return await ProjectStatusUpdates.StatusUpdateRecipients.StillSeeProjectAsync(db, projectId, workspaceId, active, ct);
    }

    private static async Task<List<string>> ActiveExceptAsync(
        IAppDbContext db, IEnumerable<string?> userIds, string actorUserId, CancellationToken ct)
    {
        var ids = userIds
            .Where(id => !string.IsNullOrWhiteSpace(id) && !string.Equals(id, actorUserId, StringComparison.OrdinalIgnoreCase))
            .Select(id => id!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (ids.Count == 0) return ids;
        var active = await db.Users.AsNoTracking()
            .Where(u => ids.Contains(u.Id) && u.IsActive)
            .Select(u => u.Id)
            .ToListAsync(ct);
        return ids.Where(id => active.Contains(id, StringComparer.OrdinalIgnoreCase)).ToList();
    }
}
