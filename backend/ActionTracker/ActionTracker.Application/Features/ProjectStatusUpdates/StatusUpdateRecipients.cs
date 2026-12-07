using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.ProjectStatusUpdates;

/// <summary>
/// Who is told about status updates (WO-2026-12 F-2) — one place for the request's
/// "nobody to ask" check and for the notifications. Active users only; never the person
/// who acted.
/// <list type="bullet">
/// <item><b>Request</b> (in-app + e-mail): the lead PM and the additional PMs.</item>
/// <item><b>Submit</b> (in-app only, owner's F-2 go-ahead): the sponsors, and everyone who
/// requested an update after the previous submitted one (before this one) and still sees the
/// project — a public workspace, an admin or member of its private workspace, or a person of
/// the project.</item>
/// </list>
/// No <c>IgnoreQueryFilters()</c>: it runs in the system context of a background notification
/// (unrestricted) or for a caller who already sees the project.
/// </summary>
public static class StatusUpdateRecipients
{
    /// <summary>Lead + additional PMs of the project, active, without <paramref name="requesterUserId"/>.</summary>
    public static async Task<List<string>> ForRequestAsync(
        IAppDbContext db, Guid projectId, string requesterUserId, CancellationToken ct = default)
    {
        var lead = await db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId && !p.IsDeleted)
            .Select(p => p.ProjectManagerUserId)
            .FirstOrDefaultAsync(ct);
        if (lead is null) return new List<string>();

        var additional = await db.ProjectMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && m.Role == ProjectMemberRole.ProjectManager)
            .Select(m => m.UserId)
            .ToListAsync(ct);

        return await ActiveExceptAsync(db, additional.Prepend(lead), requesterUserId, ct);
    }

    /// <summary>
    /// The sponsors and the still-entitled requesters since the previous submitted update, active,
    /// without the author. Empty for an unknown, unsubmitted or deleted update.
    /// </summary>
    public static async Task<List<string>> ForSubmitAsync(IAppDbContext db, Guid updateId, CancellationToken ct = default)
    {
        var update = await db.ProjectStatusUpdates.AsNoTracking()
            .Where(u => u.Id == updateId && !u.IsDeleted && u.Status == ProjectStatusUpdateStatus.Submitted
                && u.SubmittedAt != null && !u.Project.IsDeleted)
            .Select(u => new { u.ProjectId, u.AuthorUserId, SubmittedAt = u.SubmittedAt!.Value, u.Project.WorkspaceId })
            .FirstOrDefaultAsync(ct);
        if (update is null) return new List<string>();

        // The previous submitted update of the project (any author), before this one.
        var previous = await db.ProjectStatusUpdates.AsNoTracking()
            .Where(u => u.ProjectId == update.ProjectId && u.Id != updateId && !u.IsDeleted
                && u.Status == ProjectStatusUpdateStatus.Submitted && u.SubmittedAt != null
                && u.SubmittedAt <= update.SubmittedAt)
            .MaxAsync(u => u.SubmittedAt, ct);

        var requesters = await db.ProjectStatusUpdateRequests.AsNoTracking()
            .Where(r => r.ProjectId == update.ProjectId
                && r.RequestedAt <= update.SubmittedAt
                && (previous == null || r.RequestedAt > previous))
            .Select(r => r.RequestedByUserId)
            .Distinct()
            .ToListAsync(ct);
        requesters = await StillSeeProjectAsync(db, update.ProjectId, update.WorkspaceId, requesters, ct);

        var sponsors = await db.ProjectSponsors.AsNoTracking()
            .Where(s => s.ProjectId == update.ProjectId)
            .Select(s => s.UserId)
            .ToListAsync(ct);

        return await ActiveExceptAsync(db, sponsors.Concat(requesters), update.AuthorUserId, ct);
    }

    /// <summary>
    /// Of <paramref name="userIds"/>, those who see the project today (the project query filter's rule
    /// for each of them): a public workspace, an admin or member of the private one, its lead PM, a
    /// sponsor or a project member.
    /// </summary>
    private static async Task<List<string>> StillSeeProjectAsync(
        IAppDbContext db, Guid projectId, Guid workspaceId, List<string> userIds, CancellationToken ct)
    {
        if (userIds.Count == 0) return userIds;

        var workspace = await db.Workspaces.AsNoTracking()
            .Where(w => w.Id == workspaceId)
            .Select(w => new
            {
                w.IsPrivate,
                Admins  = w.Admins.Where(a => userIds.Contains(a.AdminUserId)).Select(a => a.AdminUserId).ToList(),
                Members = w.Members.Where(m => userIds.Contains(m.UserId)).Select(m => m.UserId).ToList(),
            })
            .FirstOrDefaultAsync(ct);
        if (workspace is null) return new List<string>();
        if (!workspace.IsPrivate) return userIds;

        var lead = await db.Projects.AsNoTracking()
            .Where(p => p.Id == projectId).Select(p => p.ProjectManagerUserId).FirstOrDefaultAsync(ct);
        var sponsors = await db.ProjectSponsors.AsNoTracking()
            .Where(s => s.ProjectId == projectId && userIds.Contains(s.UserId)).Select(s => s.UserId).ToListAsync(ct);
        var people = await db.ProjectMembers.AsNoTracking()
            .Where(m => m.ProjectId == projectId && userIds.Contains(m.UserId)).Select(m => m.UserId).ToListAsync(ct);

        var entitled = new HashSet<string>(workspace.Admins.Concat(workspace.Members).Concat(sponsors).Concat(people),
            StringComparer.OrdinalIgnoreCase);
        if (lead is not null) entitled.Add(lead);
        return userIds.Where(entitled.Contains).ToList();
    }

    private static async Task<List<string>> ActiveExceptAsync(
        IAppDbContext db, IEnumerable<string> userIds, string actorUserId, CancellationToken ct)
    {
        var ids = userIds
            .Where(id => !string.IsNullOrWhiteSpace(id) && !string.Equals(id, actorUserId, StringComparison.OrdinalIgnoreCase))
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
