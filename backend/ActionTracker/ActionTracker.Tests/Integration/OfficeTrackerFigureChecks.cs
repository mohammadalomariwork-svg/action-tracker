using System.Text.Json.Nodes;
using FluentAssertions;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 W-4 — every figure of the five office action tracker widgets against the list its drill-down opens, like
/// <see cref="PortfolioFigureChecks"/> (W-1) and <see cref="DepartmentViewFigureChecks"/> (W-2): each number is listed
/// through the widget's <c>/items</c> route with <c>createdByOfficeOf</c> = the office and the F-5 filters or a measure.
/// Shared by DB-1's "figure equals drill-down" table and <see cref="OfficeTrackerWidgetsIntegrationTests"/>. Each check
/// returns how many comparisons it made.
/// </summary>
internal static class OfficeTrackerFigureChecks
{
    public static readonly string[] Keys =
    [
        "office.actions-stats", "office.actions-tracker", "office.actions-by-owner", "office.actions-by-source",
        "office.actions-closed-per-week",
    ];

    private static int Int(JsonNode? node, string property) => node![property]!.GetValue<int>();
    private static JsonArray Arr(JsonNode? node, string property) => node![property]!.AsArray();
    private static string? Str(JsonNode? node, string property) => node![property]?.GetValue<string>();
    private static decimal? Dec(JsonNode? node, string property) => node![property]?.GetValue<decimal>();
    private static string Day(JsonNode? node, string property) => Str(node, property)![..10];

    private static async Task<int> SameAsync(PortfolioFigureChecks.ItemsCount items, string key, string query, int figure)
    {
        (await items(key, query)).Should().Be(figure, $"{key} ?{query}");
        return 1;
    }

    public static Task<int> CheckAsync(string key, JsonNode? data, PortfolioFigureChecks.ItemsCount items)
    {
        data.Should().NotBeNull(key);
        if (Str(data, "state") != "Ready")
        {
            Str(data, "officeWorkspaceId").Should().BeNull(key);
            return Task.FromResult(1);
        }
        var office = $"createdByOfficeOf={Str(data, "officeWorkspaceId")}";
        return key switch
        {
            "office.actions-stats"           => StatsAsync(data!, office, items),
            "office.actions-tracker"         => TrackerAsync(data!, office, items),
            "office.actions-by-owner"        => ByOwnerAsync(data!, office, items),
            "office.actions-by-source"       => BySourceAsync(data!, office, items),
            "office.actions-closed-per-week" => ClosedPerWeekAsync(data!, office, items),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key),
        };
    }

    private static async Task<int> StatsAsync(JsonNode d, string office, PortfolioFigureChecks.ItemsCount items)
    {
        const string k = "office.actions-stats";
        var open = Int(d, "open");
        Dec(d, "overduePercent").Should().Be(open == 0 ? null : Math.Round((decimal)Int(d, "overdue") / open * 100m, 1), $"{k}: overdue % of open");
        return await SameAsync(items, k, $"{office}&openOnly=true", open)
             + await SameAsync(items, k, $"{office}&overdueOnly=true", Int(d, "overdue"))
             + await SameAsync(items, k, $"{office}&dueBucket=next7", Int(d, "dueThisWeek"))
             + await SameAsync(items, k, $"{office}&measure=onTime", Int(d, "closedOnTime"))
             + await SameAsync(items, k, $"{office}&measure=late", Int(d, "closedLate"))
             + await SameAsync(items, k, $"{office}&measure=daysToClose", Int(d, "daysToCloseCount"))
             + await SameAsync(items, k, $"{office}&measure=extensionRequest", Int(d, "extensionRequests"));
    }

    private static async Task<int> TrackerAsync(JsonNode d, string office, PortfolioFigureChecks.ItemsCount items)
    {
        const string k = "office.actions-tracker";
        Arr(d, "items").Count.Should().Be(Int(d, "total"), $"{k}: a fact per office action");
        var n = await SameAsync(items, k, office, Int(d, "total"))
              + await SameAsync(items, k, $"{office}&openOnly=true", Int(d, "open"))
              + await SameAsync(items, k, $"{office}&overdueOnly=true", Int(d, "overdue"));
        foreach (var owner in Arr(d, "owners"))
            n += await SameAsync(items, k, $"{office}&assigneeId={Str(owner, "userId")}&openOnly=true", Int(owner, "open"));
        return n;
    }

    private static async Task<int> ByOwnerAsync(JsonNode d, string office, PortfolioFigureChecks.ItemsCount items)
    {
        const string k = "office.actions-by-owner";
        var owners = Arr(d, "owners");
        owners.Count.Should().BeLessThanOrEqualTo(Int(d, "topN"), k);
        Int(d, "ownerCount").Should().BeGreaterThanOrEqualTo(owners.Count, k);
        owners.Select(o => Int(o, "open")).Should().BeInDescendingOrder($"{k}: most open first");
        Int(d, "maxOpen").Should().Be(owners.Count == 0 ? 0 : owners.Max(o => Int(o, "open")), k);
        var n = await SameAsync(items, k, $"{office}&openOnly=true", Int(d, "openActions"));
        foreach (var owner in owners)
        {
            var who = $"{office}&assigneeId={Str(owner, "userId")}";
            n += await SameAsync(items, k, $"{who}&openOnly=true", Int(owner, "open"))
               + await SameAsync(items, k, $"{who}&overdueOnly=true", Int(owner, "overdue"));
        }
        return n;
    }

    private static async Task<int> BySourceAsync(JsonNode d, string office, PortfolioFigureChecks.ItemsCount items)
    {
        const string k = "office.actions-by-source";
        var bars = Arr(d, "bars");
        bars.Select(b => Str(b, "label")).Should().Equal(["Meeting", "E-mail", "Manual", "Project milestone"], $"{k}: the four sources in order");
        Int(d, "total").Should().Be(bars.Sum(b => Int(b, "count")), k);
        var which = Str(d, "count") == "period" ? "measure=created" : "openOnly=true";
        var n = 0;
        foreach (var bar in bars)
            n += await SameAsync(items, k, $"{office}&source={Int(bar, "sourceCode")}&{which}", Int(bar, "count"));
        return n;
    }

    private static async Task<int> ClosedPerWeekAsync(JsonNode d, string office, PortfolioFigureChecks.ItemsCount items)
    {
        const string k = "office.actions-closed-per-week";
        var rows = Arr(d, "rows");
        rows.Count.Should().Be(Int(d, "weeks"), k);
        (Int(d, "onTime"), Int(d, "late"), Int(d, "notJudged")).Should().Be(
            (rows.Sum(r => Int(r, "onTime")), rows.Sum(r => Int(r, "late")), rows.Sum(r => Int(r, "notJudged"))), $"{k}: totals = the weeks");
        var n = 0;
        foreach (var row in rows)
        {
            var week = $"{office}&actualEndFrom={Day(row, "weekStart")}&actualEndTo={Day(row, "weekEnd")}";
            n += await SameAsync(items, k, $"{week}&measure=onTime", Int(row, "onTime"))
               + await SameAsync(items, k, $"{week}&measure=late", Int(row, "late"))
               + await SameAsync(items, k, $"{week}&measure=notJudged", Int(row, "notJudged"));
        }
        return n;
    }
}
