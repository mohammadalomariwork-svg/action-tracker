using System.Text.Json.Nodes;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 W-1 — every figure of the six portfolio overview widgets against the list its drill-down opens. Project and
/// milestone lists are the widget's own rows (the drawer lists exactly those, as for the other project widgets); the office
/// actions are listed through the widget's <c>/items</c> route with <c>createdByOfficeOf</c> = the office, the figure's own
/// filter (open, overdue, due in 7 days, closed on time / late, age) and the department as the dashboard context. Shared by
/// DB-1's "figure equals drill-down" table and <see cref="PortfolioWidgetsIntegrationTests"/>. Each check returns how many
/// comparisons it made.
/// </summary>
internal static class PortfolioFigureChecks
{
    /// <summary>The <c>totalCount</c> of the widget's <c>/items</c> list for a query (the caller adds the office as <c>workspaceId</c>).</summary>
    public delegate Task<int> ItemsCount(string key, string query);

    public static readonly string[] Keys =
    [
        "portfolio.stats", "portfolio.department-health", "portfolio.attention", "portfolio.type-split",
        "portfolio.upcoming-gates", "office.actions-by-department",
    ];

    private static int Int(JsonNode? node, string property) => node![property]!.GetValue<int>();
    private static JsonArray Arr(JsonNode? node, string property) => node![property]!.AsArray();
    private static string? Str(JsonNode? node, string property) => node![property]?.GetValue<string>();
    private static bool Bool(JsonNode? node, string property) => node![property]?.GetValue<bool>() == true;
    private static int Rows(JsonArray rows, Func<JsonNode, bool> match) => rows.Count(r => match(r!));
    private static int Sum(JsonArray rows, string property) => rows.Sum(r => Int(r, property));
    private static string Q(string value) => Uri.EscapeDataString(value);

    private static int Equal(int actual, int expected, string what)
    {
        actual.Should().Be(expected, what);
        return 1;
    }

    private static async Task<int> SameAsync(ItemsCount items, string key, string query, int figure)
    {
        (await items(key, query)).Should().Be(figure, $"{key} ?{query}");
        return 1;
    }

    public static Task<int> CheckAsync(string key, JsonNode? data, ItemsCount items)
    {
        data.Should().NotBeNull(key);
        if (Str(data, "state") != "Ready")
        {
            // No office: no figures, and nothing to list.
            Str(data, "officeWorkspaceId").Should().BeNull(key);
            return Task.FromResult(1);
        }
        return key switch
        {
            "portfolio.stats"              => StatsAsync(data!, items),
            "portfolio.department-health"  => DepartmentHealthAsync(data!, items),
            "portfolio.attention"          => Task.FromResult(Attention(data!)),
            "portfolio.type-split"         => Task.FromResult(TypeSplit(data!)),
            "portfolio.upcoming-gates"     => Task.FromResult(Gates(data!)),
            "office.actions-by-department" => OfficeActionsAsync(data!, items),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key),
        };
    }

    /// <summary>The office-action lists of one department (null = every department).</summary>
    private static string Office(JsonNode data, string? department) =>
        $"createdByOfficeOf={Str(data, "officeWorkspaceId")}" + (department is null ? "" : $"&departmentId={Q(department)}");

    private static int ProjectFigures(string what, JsonArray projects, JsonNode figures, bool withTypes)
    {
        string Rag(JsonNode p) => Str(p, "rag")!;
        var n = Equal(Rows(projects, p => Rag(p) == "Red"), Int(figures, "red"), $"{what}: red")
              + Equal(Rows(projects, p => Rag(p) == "Amber"), Int(figures, "amber"), $"{what}: amber")
              + Equal(Rows(projects, p => Rag(p) == "Green"), Int(figures, "green"), $"{what}: green")
              + Equal(Rows(projects, p => p["plannedPercent"] is not null), Int(figures, "compared"), $"{what}: compared with plan (AM-11)");
        if (withTypes)
            n += Equal(Rows(projects, p => Int(p, "projectType") == (int)ProjectType.Strategic), Int(figures, "strategic"), $"{what}: strategic")
               + Equal(Rows(projects, p => Int(p, "projectType") == (int)ProjectType.Operational), Int(figures, "operational"), $"{what}: operational");
        return n;
    }

    private static async Task<int> StatsAsync(JsonNode d, ItemsCount items)
    {
        const string k = "portfolio.stats";
        var projects = Arr(d, "projects");
        var milestones = Arr(d, "milestones");
        var n = Equal(projects.Count, Int(d, "activeProjects"), $"{k}: active projects")
              + ProjectFigures(k, projects, d, withTypes: true)
              + Equal(Rows(projects, p => Bool(p, "isBehindSchedule")), Int(d, "behindSchedule"), $"{k}: behind schedule")
              + Equal(Rows(projects, p => p["plannedPercent"] is null), Int(d, "withoutBaseline"), $"{k}: without baseline")
              + Equal(Sum(projects, "decisionsPending"), Int(d, "decisionsPending"), $"{k}: decisions pending")
              + Equal(Sum(projects, "decisionsOld"), Int(d, "decisionsOld"), $"{k}: old decisions")
              + Equal(Sum(projects, "highRisks"), Int(d, "highRisks"), $"{k}: high risks")
              + Equal(Rows(milestones, m => Bool(m, "dueInPeriod")), Int(d, "milestonesDueInPeriod"), $"{k}: milestones due in the period")
              + Equal(Rows(milestones, m => Bool(m, "onTimeInPeriod")), Int(d, "milestonesOnTimeInPeriod"), $"{k}: milestones on time")
              + Equal(Rows(milestones, m => Bool(m, "next30")), Int(d, "milestonesNext30"), $"{k}: milestones next 30 days")
              + Equal(Rows(milestones, m => Bool(m, "overdue")), Int(d, "milestonesOverdue"), $"{k}: overdue milestones");
        milestones.Where(m => Bool(m, "onTimeInPeriod") && !Bool(m, "dueInPeriod")).Should().BeEmpty("on time is counted among those due");

        var office = Office(d, null);
        return n + await SameAsync(items, k, $"{office}&openOnly=true", Int(d, "officeActionsOpen"))
                 + await SameAsync(items, k, $"{office}&overdueOnly=true", Int(d, "officeActionsOverdue"))
                 + await SameAsync(items, k, $"{office}&dueBucket=next7", Int(d, "officeActionsDueThisWeek"));
    }

    private static async Task<int> DepartmentHealthAsync(JsonNode d, ItemsCount items)
    {
        const string k = "portfolio.department-health";
        var projects = Arr(d, "projects");
        var milestones = Arr(d, "milestones");
        var n = 0;
        foreach (var row in Arr(d, "departments"))
        {
            var key = Str(row, "key")!;
            var mine = new JsonArray(projects.Where(p => Str(p, "departmentKey") == key).Select(p => p!.DeepClone()).ToArray());
            var what = $"{k}: {Str(row, "name")}";
            n += Equal(mine.Count, Int(row, "underWay"), $"{what}: under way")
               + ProjectFigures(what, mine, row!, withTypes: true)
               + Equal(Rows(milestones, m => Str(m, "departmentKey") == key && Bool(m, "next30")), Int(row, "milestonesNext30"), $"{what}: next 30 days")
               + Equal(Rows(milestones, m => Str(m, "departmentKey") == key && Bool(m, "overdue")), Int(row, "milestonesOverdue"), $"{what}: overdue milestones")
               + await SameAsync(items, k, $"{Office(d, key)}&openOnly=true", Int(row, "officeActionsOpen"))
               + await SameAsync(items, k, $"{Office(d, key)}&overdueOnly=true", Int(row, "officeActionsOverdue"));
        }
        Equal(projects.Count, Sum(Arr(d, "departments"), "underWay"), $"{k}: every project listed is in one department row");
        return n + 1;
    }

    private static int Attention(JsonNode d)
    {
        const string k = "portfolio.attention";
        var rows = Arr(d, "rows");
        var includeAmber = Bool(d, "includeAmber");
        rows.Where(r => !(Str(r!["project"], "rag") == "Red" || (includeAmber && Str(r!["project"], "rag") == "Amber"))).Should().BeEmpty(k);
        return Equal(rows.Count, Int(d, "total"), $"{k}: total = the rows it lists");
    }

    private static int TypeSplit(JsonNode d)
    {
        const string k = "portfolio.type-split";
        var projects = Arr(d, "projects");
        var byId = projects.ToDictionary(p => p!["id"]!.GetValue<Guid>());
        var n = 0;
        foreach (var row in Arr(d, "rows"))
        {
            var ids = Arr(row, "projectIds").Select(x => x!.GetValue<Guid>()).ToList();
            ids.Where(id => !byId.ContainsKey(id)).Should().BeEmpty($"{k}: a row lists only projects of the widget");
            var mine = new JsonArray(ids.Select(id => byId[id]!.DeepClone()).ToArray());
            var what = $"{k}: {Str(row, "label")}";
            n += Equal(mine.Count, Int(row, "projects"), $"{what}: projects")
               + ProjectFigures(what, mine, row!, withTypes: false)
               + Equal(Rows(mine, p => Bool(p, "isBehindSchedule")), Int(row, "behindSchedule"), $"{what}: behind schedule");
        }
        return n + Equal(Sum(Arr(d, "rows"), "projects"), projects.Count, $"{k}: the rows split the projects");
    }

    private static int Gates(JsonNode d)
    {
        const string k = "portfolio.upcoming-gates";
        var rows = Arr(d, "milestones");
        if (!Bool(d, "allMilestones"))
            rows.Where(m => !(Bool(m, "isGate") || Bool(m, "isKeyMilestone"))).Should().BeEmpty($"{k}: gates and key milestones only");
        return Equal(rows.Count, Int(d, "total"), $"{k}: total")
             + Equal(Rows(rows, m => Bool(m, "overdue")), Int(d, "overdue"), $"{k}: overdue");
    }

    private static async Task<int> OfficeActionsAsync(JsonNode d, ItemsCount items)
    {
        const string k = "office.actions-by-department";
        async Task<int> RowAsync(JsonNode row, string? department)
        {
            var q = Office(d, department);
            return await SameAsync(items, k, $"{q}&openOnly=true", Int(row, "open"))
                 + await SameAsync(items, k, $"{q}&overdueOnly=true", Int(row, "overdue"))
                 + await SameAsync(items, k, $"{q}&dueBucket=next7", Int(row, "dueThisWeek"))
                 + await SameAsync(items, k, $"{q}&measure=onTime", Int(row, "closedOnTime"))
                 + await SameAsync(items, k, $"{q}&measure=late", Int(row, "closedLate"));
        }

        var n = await RowAsync(d["total"]!, null);
        foreach (var row in Arr(d, "departments"))
            n += await RowAsync(row!, Str(row, "key"));
        foreach (var bar in Arr(d, "ageing"))
            n += await SameAsync(items, k, $"{Office(d, null)}&openOnly=true&officeAgeBucket={Q(Str(bar, "key")!)}", Int(bar, "count"));
        return n + Equal(Sum(Arr(d, "ageing"), "count"), Int(d["total"], "open"), $"{k}: the ages add up to the open total");
    }
}
