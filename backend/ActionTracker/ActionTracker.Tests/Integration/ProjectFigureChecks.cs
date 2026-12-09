using System.Text.Json.Nodes;
using FluentAssertions;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 W-3 — every figure of the seven project drill-down widgets against the list its drill-down opens. Milestone,
/// decision and risk lists are the widget's own rows (the drawer lists exactly those, as for the W-1 project widgets); the
/// project's open and overdue actions are listed through the widget's <c>/items</c> route with <c>projectId</c> and the
/// figure's own filter. Shared by DB-1's "figure equals drill-down" table and <see cref="ProjectDrilldownWidgetsIntegrationTests"/>.
/// Each check returns how many comparisons it made.
/// </summary>
internal static class ProjectFigureChecks
{
    public static readonly string[] Keys =
    [
        "project.header", "project.stats", "project.milestones", "project.progress-history", "project.decisions",
        "project.risks-issues", "project.latest-status",
    ];

    private static int Int(JsonNode? node, string property) => node![property]!.GetValue<int>();
    private static JsonArray Arr(JsonNode? node, string property) => node![property]!.AsArray();
    private static string? Str(JsonNode? node, string property) => node![property]?.GetValue<string>();
    private static bool Bool(JsonNode? node, string property) => node![property]?.GetValue<bool>() == true;
    private static int Rows(JsonArray rows, Func<JsonNode, bool> match) => rows.Count(r => match(r!));

    private static int Equal(int actual, int expected, string what)
    {
        actual.Should().Be(expected, what);
        return 1;
    }

    public static async Task<int> CheckAsync(string key, JsonNode? data, PortfolioFigureChecks.ItemsCount items)
    {
        data.Should().NotBeNull(key);
        if (Str(data, "state") != "Ready")
        {
            Str(data, "officeWorkspaceId").Should().BeNull(key);
            return 1;
        }
        var state = Str(data, "projectState");
        if (state != "Shown")
        {
            data!["project"].Should().BeNull(key);
            // Without a project, project.decisions lists the office's: its counts are its rows.
            return key == "project.decisions" && state == "ChooseProject" ? Decisions(data!) : 1;
        }

        var projectId = data!["project"]!["id"]!.GetValue<Guid>();
        return key switch
        {
            "project.stats"            => await StatsAsync(data, projectId, items),
            "project.milestones"       => Milestones(data),
            "project.progress-history" => History(data),
            "project.decisions"        => Decisions(data),
            "project.risks-issues"     => Risks(data),
            "project.header" or "project.latest-status" => 1,   // no figure that opens a list
            _ => throw new ArgumentOutOfRangeException(nameof(key), key),
        };
    }

    private static async Task<int> StatsAsync(JsonNode d, Guid projectId, PortfolioFigureChecks.ItemsCount items)
    {
        const string k = "project.stats";
        var milestones = Arr(d, "milestones");
        var n = Equal(milestones.Count, Int(d, "milestonesTotal"), $"{k}: milestones")
              + Equal(Rows(milestones, m => Int(m, "status") == 3), Int(d, "milestonesDone"), $"{k}: done (Completed)")
              + Equal(Rows(milestones, m => Str(m, "forecast") is "Late" or "Overdue"), Int(d, "milestonesLate"), $"{k}: late")
              + Equal(Rows(milestones, m => Str(m, "forecast") == "AtRisk"), Int(d, "milestonesAtRisk"), $"{k}: at risk");
        return n + Equal(await items(k, $"projectId={projectId}&openOnly=true"), Int(d, "actionsOpen"), $"{k}: open actions")
                 + Equal(await items(k, $"projectId={projectId}&overdueOnly=true"), Int(d, "actionsOverdue"), $"{k}: overdue actions");
    }

    private static int Milestones(JsonNode d)
    {
        const string k = "project.milestones";
        var rows = Arr(d, "milestones");
        if (Bool(d, "keyOnly"))
            rows.Where(m => !Bool(m, "isGate") && !Bool(m, "isKeyMilestone")).Should().BeEmpty($"{k}: gates and key milestones only");
        rows.Where(m => Bool(m, "addedAfterApproval") && m!["varianceWorkingDays"] is not null).Should().BeEmpty(
            $"{k}: a milestone added after approval has no variance");
        return 1;
    }

    private static int History(JsonNode d)
    {
        const string k = "project.progress-history";
        var points = Arr(d, "points");
        var n = Equal(points.Count, Int(d, "weeks"), $"{k}: one point per week");
        n += Equal(Rows(points, p => Bool(p, "live")), 1, $"{k}: the current week is live");
        Bool(points[^1], "live").Should().BeTrue($"{k}: the live week is the last");
        return n;
    }

    private static int Decisions(JsonNode d)
    {
        const string k = "project.decisions";
        var rows = Arr(d, "decisions");
        return Equal(rows.Count, Int(d, "total"), $"{k}: total = the rows it lists")
             + Equal(Rows(rows, r => Bool(r, "isOld")), Int(d, "old"), $"{k}: old")
             + Equal(Rows(rows, r => Bool(r, "isOverdue")), Int(d, "overdue"), $"{k}: overdue");
    }

    private static int Risks(JsonNode d)
    {
        const string k = "project.risks-issues";
        var rows = Arr(d, "rows");
        return Equal(rows.Count, Int(d, "total"), $"{k}: total = the rows it lists")
             + Equal(Rows(rows, r => Str(r, "kind") == "Risk"), Int(d, "risks"), $"{k}: risks")
             + Equal(Rows(rows, r => Str(r, "kind") == "Issue"), Int(d, "issues"), $"{k}: issues");
    }
}
