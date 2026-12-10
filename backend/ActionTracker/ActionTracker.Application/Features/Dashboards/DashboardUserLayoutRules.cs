using System.Text.Json;

namespace ActionTracker.Application.Features.Dashboards;

/// <summary>
/// WO-2026-15 DB-3 (Q8) — each user's own order of the widgets of a dashboard. Pure; the viewer applies it <b>after</b>
/// every visibility rule (assignment, audience, permission) and it changes nothing but the order: not which widgets are
/// shown, their width, settings or data scope. The client keeps no copy of these rules (it draws the order the server
/// answers and sends the order it wants).
/// </summary>
public static class DashboardUserLayoutRules
{
    /// <summary>At most this many ids in a request body (a dashboard holds at most 50 widgets).</summary>
    public const int MaxRequestIds = 100;

    /// <summary>
    /// The widgets in the user's order: the <paramref name="saved"/> ids first, in their order, then every other widget
    /// (one shown since the order was saved) in the standard order. A saved id that is not among <paramref name="standard"/>
    /// — no longer shown, removed, of another dashboard — is skipped. No saved order = <paramref name="standard"/> as it is.
    /// </summary>
    public static List<T> Order<T>(IReadOnlyList<T> standard, Func<T, Guid> idOf, IReadOnlyList<Guid>? saved)
    {
        if (saved is null || saved.Count == 0) return standard.ToList();
        var byId = new Dictionary<Guid, T>();
        foreach (var item in standard) byId.TryAdd(idOf(item), item);

        var result = new List<T>(standard.Count);
        var placed = new HashSet<Guid>();
        foreach (var id in saved)
            if (byId.TryGetValue(id, out var item) && placed.Add(id)) result.Add(item);
        result.AddRange(standard.Where(item => !placed.Contains(idOf(item))));
        return result;
    }

    /// <summary>
    /// What is stored for a request: the requested ids that are among the widgets <paramref name="shown"/> to the user
    /// (any other id is dropped without a word — a hidden widget and a made-up id are answered alike), each once, followed
    /// by the shown widgets the request left out, in the standard order — so the stored order is complete and a widget
    /// added later goes to the end. Null when that order is the standard one: nothing is stored, the user follows the
    /// dashboard's own order.
    /// </summary>
    /// <param name="shown">The ids of the widgets shown to the user on this dashboard, in the standard order.</param>
    public static IReadOnlyList<Guid>? ToStore(IReadOnlyList<Guid> shown, IEnumerable<Guid> requested)
    {
        var order = Order(shown, id => id, requested.ToList());
        return order.SequenceEqual(shown) ? null : order;
    }

    public static string Serialize(IReadOnlyList<Guid> ids) => JsonSerializer.Serialize(ids);

    /// <summary>The stored ids; an unreadable value reads as none (the standard order), never an error.</summary>
    public static IReadOnlyList<Guid> Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<Guid>();
        try
        {
            return JsonSerializer.Deserialize<List<Guid>>(json) ?? (IReadOnlyList<Guid>)Array.Empty<Guid>();
        }
        catch (JsonException)
        {
            return Array.Empty<Guid>();
        }
    }
}
