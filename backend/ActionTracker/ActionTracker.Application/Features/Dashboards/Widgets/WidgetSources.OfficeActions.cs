using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

// WO-2026-12 W-4 — what the office action tracker widgets read besides the F-6 row set. Which items are office actions is
// the row set's (IOfficeScopeService, AM-2 / AM-9); this only adds the facts the row lacks — source, priority, owners,
// a pending extension request, the last submitted update — for exactly those items, through the query filters. Portfolio
// widgets only (like PortfolioDataAsync); computed once per request, so the five widgets of one dashboard share it.

public partial interface IWidgetSources
{
    /// <summary>The facts of each office action of the request's row set (<c>PortfolioData.OfficeActions</c>), by item id.</summary>
    Task<IReadOnlyDictionary<Guid, OfficeActionFacts>> OfficeActionFactsAsync(CancellationToken ct);
}

/// <summary>One owner (assignee) of an office action, named as the action-item list names assignees.</summary>
public sealed record OfficeActionOwner(string UserId, string Name);

/// <summary>What the office action widgets read about one office action besides its row (WO-2026-12 W-4).</summary>
public sealed class OfficeActionFacts
{
    public Guid Id { get; init; }
    public ActionSource Source { get; init; }
    public ActionPriority Priority { get; init; }

    /// <summary>The assignees by name (then id) — a shared item counts for each.</summary>
    public IReadOnlyList<OfficeActionOwner> Owners { get; init; } = [];

    /// <summary>A pending extension request (<see cref="ActionItemRules.HasExtensionRequestPredicate"/>) — the list measure <c>extensionRequest</c>.</summary>
    public bool HasExtensionRequest { get; init; }

    /// <summary>When the last action update on the item (or one of its sub-items) was submitted; drafts never count.</summary>
    public DateTime? LastUpdateAt { get; init; }
}

internal sealed partial class WidgetSources
{
    public async Task<IReadOnlyDictionary<Guid, OfficeActionFacts>> OfficeActionFactsAsync(CancellationToken ct)
    {
        EnsurePortfolioWidget("The office actions' facts");
        return await Once<IReadOnlyDictionary<Guid, OfficeActionFacts>>("office-action-facts", async () =>
        {
            var data = await PortfolioDataAsync(null, ct);
            return await OfficeFactsAsync(data.OfficeActions.Select(a => a.Id).ToList(), ct);
        });
    }

    private async Task<IReadOnlyDictionary<Guid, OfficeActionFacts>> OfficeFactsAsync(List<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return new Dictionary<Guid, OfficeActionFacts>();

        var items = await _db.ActionItems.AsNoTracking()   // query filters: live, private workspaces, project roles
            .Where(a => ids.Contains(a.Id))
            .Select(a => new { a.Id, a.Source, a.Priority })
            .ToListAsync(ct);

        var owners = (await _db.ActionItems.AsNoTracking()
                .Where(a => ids.Contains(a.Id))
                .SelectMany(a => a.Assignees.Select(x => new { a.Id, x.UserId, x.User.FirstName, x.User.LastName }))
                .ToListAsync(ct))
            .ToLookup(x => x.Id, x => new OfficeActionOwner(x.UserId, $"{x.FirstName} {x.LastName}".Trim()));

        // The list measure's own predicate, so the tile equals its list.
        var extended = (await _db.ActionItems.AsNoTracking()
                .Where(a => ids.Contains(a.Id))
                .Where(ActionItemRules.HasExtensionRequestPredicate())
                .Select(a => a.Id)
                .ToListAsync(ct))
            .ToHashSet();

        var updates = await _db.ActionItemUpdates.AsNoTracking()   // query filter: drafts are the author's; Submitted only here
            .Where(u => ids.Contains(u.ActionItemId) && u.Status == ActionItemUpdateStatus.Submitted && u.SubmittedAt != null)
            .GroupBy(u => u.ActionItemId)
            .Select(g => new { Id = g.Key, Last = g.Max(u => u.SubmittedAt) })
            .ToDictionaryAsync(x => x.Id, x => x.Last, ct);

        return items.ToDictionary(a => a.Id, a => new OfficeActionFacts
        {
            Id = a.Id, Source = a.Source, Priority = a.Priority,
            Owners = owners[a.Id]
                .GroupBy(o => o.UserId).Select(g => g.First())
                .OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.UserId, StringComparer.Ordinal)
                .ToList(),
            HasExtensionRequest = extended.Contains(a.Id),
            LastUpdateAt = updates.GetValueOrDefault(a.Id),
        });
    }
}
