using System.Text.Json.Nodes;

namespace ActionTracker.Tools.DemoData;

/// <summary>One widget as the check saw it.</summary>
public sealed record DemoCheckRow(string Dashboard, string Widget, string Result, string Detail)
{
    public bool IsEmpty => Result != "OK";
}

/// <summary>
/// The widget check: every dashboard the demo VP has (and the Admin's Overview, which holds the administrators'
/// portfolio cards), read through <c>GET /api/dashboards/{id}/data</c> exactly as the page reads it, with the
/// office chosen on the executive dashboards, a department on the Department view and a project on the
/// Project view. A widget is listed as empty when its answer holds no number other than zero, no list with
/// a row and no text — or when it says why it drew nothing.
/// </summary>
public static class DemoCheck
{
    public static async Task<List<DemoCheckRow>> RunAsync(DemoApi api, DemoManifest manifest, string? dumpFolder = null)
    {
        var rows = new List<DemoCheckRow>();
        var vp = manifest.User("vp1");
        var admin = manifest.User("admin1");
        if (dumpFolder is not null) Directory.CreateDirectory(dumpFolder);
        await CheckUserAsync(api, vp, manifest, rows, label: null, dumpFolder: dumpFolder);
        await CheckUserAsync(api, admin, manifest, rows, label: "Admin", only: "overview", dumpFolder: dumpFolder);
        await CheckScreensAsync(api, vp, admin, manifest, rows);
        return rows;
    }

    private static async Task CheckUserAsync(DemoApi api, DemoUser user, DemoManifest manifest, List<DemoCheckRow> rows,
        string? label, string? only = null, string? dumpFolder = null)
    {
        var mine = await api.GetAsync(user, "api/dashboards/mine");
        var dashboards = (mine as JsonArray ?? mine?["items"] as JsonArray ?? new JsonArray()).OfType<JsonNode>().ToList();
        foreach (var dashboard in dashboards)
        {
            var key = dashboard.Str("systemKey");
            if (only is not null && key != only) continue;
            var name = dashboard.Str("name") + (label is null ? "" : $" ({label})");
            var query = key switch
            {
                "exec-overview" or "exec-actions" or "exec-roadmap" => $"?workspaceId={manifest.OfficeWorkspaceId}",
                "exec-department" => $"?workspaceId={manifest.OfficeWorkspaceId}&departmentId={manifest.CheckDepartmentId}",
                "exec-project" => $"?workspaceId={manifest.OfficeWorkspaceId}&projectId={manifest.CheckProjectId}",
                _ => "",
            };
            JsonNode? data;
            try { data = await api.GetAsync(user, $"api/dashboards/{dashboard.Id()}/data{query}"); }
            catch (DemoStepException e)
            {
                rows.Add(new(name, "(whole dashboard)", "FAILED", e.Message));
                continue;
            }
            if (dumpFolder is not null)
                await File.WriteAllTextAsync(Path.Combine(dumpFolder, $"{(label ?? "vp").ToLowerInvariant()}-{key ?? dashboard.Id().ToString()}.json"),
                    data?.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) ?? "null");
            foreach (var widget in (data?["widgets"] as JsonArray ?? []).OfType<JsonNode>())
            {
                var widgetKey = widget.Str("widgetKey");
                var note = widget.Str("note");
                if (widget["failed"]?.GetValue<bool>() == true)
                    rows.Add(new(name, widgetKey, "FAILED", note));
                else if (widget["data"] is not { } body)
                    rows.Add(new(name, widgetKey, "NO DATA", note));
                else if (Said(body) is { } said)
                    rows.Add(new(name, widgetKey, "EMPTY", said));
                else if (!HasContent(body))
                    rows.Add(new(name, widgetKey, "EMPTY", "only zeros and empty lists"));
                else
                    rows.Add(new(name, widgetKey, "OK", Summary(body)));
            }
        }
    }

    /// <summary>
    /// The screens the demonstration shows beside the dashboards, each read through its own route: the committee
    /// inbox and the e-mail line as the VP, the Meetings view as the VP, the review screen as the Admin (it is a
    /// project manager's screen), "From meeting" as the VP on an action the review created.
    /// </summary>
    private static async Task CheckScreensAsync(DemoApi api, DemoUser vp, DemoUser admin, DemoManifest manifest,
        List<DemoCheckRow> rows)
    {
        const string group = "Other screens";
        async Task Row(string name, Func<Task<(bool Ok, string Detail)>> probe)
        {
            try
            {
                var (ok, detail) = await probe();
                rows.Add(new(group, name, ok ? "OK" : "EMPTY", detail));
            }
            catch (DemoStepException e) { rows.Add(new(group, name, "FAILED", e.Message)); }
        }

        await Row("My Actions — From committees", async () =>
        {
            var count = await api.GetAsync(vp, "api/committee-inbox/count");
            var n = count?["count"]?.GetValue<int>() ?? 0;
            return (n > 0, $"{n} open rows for the VP{(count?["available"]?.GetValue<bool>() == false ? " (table not available)" : "")}");
        });

        await Row("Action page — Created from e-mail", async () =>
        {
            var list = await api.GetAsync(vp, "api/action-items?source=Email&pageSize=100");
            var linked = 0;
            foreach (var item in Array(list, "items"))
            {
                var links = await api.GetAsync(vp, $"api/email-links?entityType=ActionItem&entityId={item.Id()}");
                if (Array(links, "items").Any()) linked++;
            }
            return (linked > 0, $"{linked} actions with their e-mail");
        });

        List<JsonNode> meetings = [];
        await Row("Project page — Meetings view", async () =>
        {
            meetings = Array(await api.GetAsync(vp, $"api/projects/{manifest.MeetingProjectId}/meetings"), "items").ToList();
            var states = meetings.Select(m => m.Str("status")).ToList();
            return (states.Contains("readyForReview") && states.Contains("completed"),
                $"{meetings.Count} meetings: {string.Join(", ", states)}");
        });

        List<Guid> created = [];
        await Row("Meeting review (as the Admin)", async () =>
        {
            var ready = meetings.FirstOrDefault(m => m.Str("status") == "readyForReview");
            var done = meetings.FirstOrDefault(m => m.Str("status") == "completed");
            if (ready is null || done is null) return (false, "no meeting to review");
            var review = await api.GetAsync(admin, $"api/projects/{manifest.MeetingProjectId}/meetings/{ready.Id()}/review");
            var proposed = Array(review, "actions").Count(a => a.Str("state") == "proposed");
            var finished = await api.GetAsync(admin, $"api/projects/{manifest.MeetingProjectId}/meetings/{done.Id()}/review");
            created = Array(finished, "actions").Select(a => a["createdActionItemId"]).Where(id => id is not null)
                .Select(id => Guid.Parse(id!.GetValue<string>())).ToList();
            var canEdit = review?["canEdit"]?.GetValue<bool>() == true;
            return (canEdit && proposed > 0, $"{proposed} proposed actions{(canEdit ? "" : " (not editable)")}; {created.Count} created from the completed one");
        });

        await Row("Action page — From meeting", async () =>
        {
            if (created.Count == 0) return (false, "no action was created from a meeting");
            var origin = await api.GetAsync(vp, $"api/action-items/{created[0]}/meeting");
            return (origin is not null, origin?.Str("title") ?? "no origin");
        });
    }

    private static IEnumerable<JsonNode> Array(JsonNode? node, string name) =>
        (node as JsonArray ?? node?[name] as JsonArray ?? []).OfType<JsonNode>();

    /// <summary>A widget's own reason for drawing nothing (a state other than ready, no strategy linked …).</summary>
    private static string? Said(JsonNode body)
    {
        if (body is not JsonObject o) return null;
        if (o["state"] is JsonValue state && state.ToString() is var s && !string.IsNullOrEmpty(s)
            && !s.Equals("ready", StringComparison.OrdinalIgnoreCase))
            return $"state {s}";
        if (o["noLinkedStrategy"]?.GetValue<bool>() == true) return "no linked strategy";
        return null;
    }

    private static bool HasContent(JsonNode? node) => node switch
    {
        null => false,
        JsonArray array => array.Count > 0,
        JsonObject o => o.Any(p => p.Key is not ("state" or "note" or "workspaceFilter") && HasContent(p.Value)),
        JsonValue v when v.TryGetValue<decimal>(out var d) => d != 0,
        JsonValue v when v.TryGetValue<bool>(out _) => false,
        JsonValue v => !string.IsNullOrWhiteSpace(v.ToString()),
        _ => false,
    };

    private static string Summary(JsonNode body)
    {
        var lists = new List<string>();
        void Walk(JsonNode? node, string path, int depth)
        {
            if (depth > 2 || lists.Count >= 3) return;
            if (node is JsonArray a && a.Count > 0) lists.Add($"{path} {a.Count}");
            else if (node is JsonObject o) foreach (var p in o) Walk(p.Value, p.Key, depth + 1);
        }
        Walk(body, "", 0);
        return lists.Count == 0 ? "figures" : string.Join(", ", lists);
    }
}
