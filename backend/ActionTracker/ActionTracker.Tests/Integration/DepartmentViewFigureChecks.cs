using System.Text.Json.Nodes;
using FluentAssertions;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 W-2 — every figure of the three department view widgets against the list its drill-down opens, like
/// <see cref="PortfolioFigureChecks"/> for W-1: the project table's and the chart's project lists are the widget's own rows;
/// a project row's open and overdue actions and the office actions are listed through the widget's <c>/items</c> route
/// (the project as <c>projectId</c>; <c>createdByOfficeOf</c> = the office). Shared by DB-1's "figure equals drill-down"
/// table and <see cref="DepartmentViewWidgetsIntegrationTests"/>. Each check returns how many comparisons it made.
/// </summary>
internal static class DepartmentViewFigureChecks
{
    public static readonly string[] Keys = ["portfolio.project-table", "portfolio.baseline-vs-forecast", "office.actions-list"];

    private static int Int(JsonNode? node, string property) => node![property]!.GetValue<int>();
    private static JsonArray Arr(JsonNode? node, string property) => node![property]!.AsArray();
    private static string? Str(JsonNode? node, string property) => node![property]?.GetValue<string>();
    private static bool Bool(JsonNode? node, string property) => node![property]?.GetValue<bool>() == true;
    private static Guid Id(JsonNode? node) => node!["id"]!.GetValue<Guid>();

    private static int Equal(int actual, int expected, string what)
    {
        actual.Should().Be(expected, what);
        return 1;
    }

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
        return key switch
        {
            "portfolio.project-table"        => ProjectTableAsync(data!, items),
            "portfolio.baseline-vs-forecast" => Task.FromResult(BaselineForecast(data!)),
            "office.actions-list"            => OfficeActionsAsync(data!, items),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key),
        };
    }

    private static async Task<int> ProjectTableAsync(JsonNode d, PortfolioFigureChecks.ItemsCount items)
    {
        const string k = "portfolio.project-table";
        var rows = Arr(d, "rows");
        var n = Equal(rows.Count, Int(d, "total"), $"{k}: total = the rows it lists");
        if (!Bool(d, "includeNotStarted"))
            rows.Where(r => Str(r!["project"], "rag") is not ("Red" or "Amber" or "Green")).Should()
                .BeEmpty($"{k}: without Draft / Pending Approval it lists the projects with a RAG only");
        foreach (var r in rows)
        {
            var project = Id(r!["project"]);
            n += await SameAsync(items, k, $"projectId={project}&openOnly=true", Int(r, "actionsOpen"))
               + await SameAsync(items, k, $"projectId={project}&overdueOnly=true", Int(r, "actionsOverdue"));
        }
        return n;
    }

    private static int BaselineForecast(JsonNode d)
    {
        const string k = "portfolio.baseline-vs-forecast";
        var rows = Arr(d, "rows");
        var projects = Arr(d, "projects");
        var n = Equal(projects.Count, Int(d, "total"), $"{k}: \"View all\" lists every project counted");
        rows.Select(r => Id(r!["project"])).Should().Equal(projects.Take(rows.Count).Select(Id), $"{k}: the rows are the first of the list");
        if (rows.Count == projects.Count)
            n += Equal(rows.Count(r => Bool(r, "pastBaseline")), Int(d, "pastBaselineCount"), $"{k}: past baseline")
               + Equal(rows.Count(r => !Bool(r, "hasBaseline")), Int(d, "withoutBaseline"), $"{k}: without baseline");
        rows.Where(r => !Bool(r, "hasBaseline") && (r!["baselineEndDate"] is not null || Bool(r, "pastBaseline"))).Should()
            .BeEmpty($"{k}: without a baseline there is no baseline bar and nothing past it");
        return n;
    }

    private static async Task<int> OfficeActionsAsync(JsonNode d, PortfolioFigureChecks.ItemsCount items)
    {
        const string k = "office.actions-list";
        var office = $"createdByOfficeOf={Str(d, "officeWorkspaceId")}";
        var rows = Arr(d, "rows");
        rows.Count.Should().BeLessThanOrEqualTo(Int(d, "total"), k);
        rows.Select(r => Int(r, "daysOverdue")).Should().BeInDescendingOrder($"{k}: most days overdue first");
        return await SameAsync(items, k, $"{office}&openOnly=true", Int(d, "total"))
             + await SameAsync(items, k, $"{office}&overdueOnly=true", Int(d, "overdue"));
    }
}
