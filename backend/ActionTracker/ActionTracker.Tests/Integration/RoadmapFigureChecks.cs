using System.Text.Json.Nodes;
using FluentAssertions;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 W-5 — every figure of the three roadmap widgets against the list its click opens. The roadmap's lists are the
/// widget's own data (a group's rows, a cell's milestones, a finding's projects and milestones), so each figure is compared
/// with the list it carries: a group's "N projects · xG yA zR" with its rows, a cell's and a month's count with their
/// milestones, a finding's count with the records it names. Dependencies and named records must be rows of the roadmap.
/// Shared by DB-1's "figure equals drill-down" table and <see cref="RoadmapWidgetsIntegrationTests"/>. Each check returns how
/// many comparisons it made.
/// </summary>
internal static class RoadmapFigureChecks
{
    public static readonly string[] Keys = ["roadmap.gantt", "roadmap.load-by-month", "roadmap.watch-list"];

    private static readonly string[] Rags = ["Green", "Amber", "Red"];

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

    public static int Check(string key, JsonNode? data)
    {
        data.Should().NotBeNull(key);
        if (Str(data, "state") != "Ready")
        {
            Str(data, "officeWorkspaceId").Should().BeNull(key);
            return 1;
        }
        return key switch
        {
            "roadmap.gantt"         => Gantt(data!),
            "roadmap.load-by-month" => Load(data!),
            "roadmap.watch-list"    => WatchList(data!),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key),
        };
    }

    private static int Gantt(JsonNode d)
    {
        const string k = "roadmap.gantt";
        var groups = Arr(d, "groups");
        var rows = groups.SelectMany(g => Arr(g, "rows")).ToList();
        var n = Equal(rows.Count, Int(d, "total"), $"{k}: total = every row");
        rows.Select(r => Id(r!["project"])).Should().OnlyHaveUniqueItems($"{k}: a project is in one group");
        foreach (var g in groups)
        {
            var own = Arr(g, "rows");
            var label = Str(g, "label");
            n += Equal(own.Count, Int(g, "count"), $"{k} {label}: N projects")
               + Equal(own.Count(r => Str(r!["project"], "rag") == "Green"), Int(g, "green"), $"{k} {label}: G")
               + Equal(own.Count(r => Str(r!["project"], "rag") == "Amber"), Int(g, "amber"), $"{k} {label}: A")
               + Equal(own.Count(r => Str(r!["project"], "rag") == "Red"), Int(g, "red"), $"{k} {label}: R");
            own.Select(r => Str(r!["project"], "rag")).Where(rag => !Rags.Contains(rag!)).Should()
                .BeEmpty($"{k}: the roadmap lists the projects with a RAG only");
        }

        var ids = rows.Select(r => Id(r!["project"])).ToHashSet();
        foreach (var dep in Arr(d, "dependencies"))
        {
            ids.Should().Contain(dep!["predecessor"]!["projectId"]!.GetValue<Guid>(), $"{k}: a dependency's predecessor is a row");
            ids.Should().Contain(dep["successor"]!["projectId"]!.GetValue<Guid>(), $"{k}: a dependency's successor is a row");
            Bool(dep, "isConflict").Should().Be(Int(dep, "slackWorkingDays") < 0, $"{k}: conflict = negative slack");
            n++;
        }
        if (!Bool(d, "showDependencies")) Arr(d, "dependencies").Should().BeEmpty($"{k}: dependencies off");
        if (!Bool(d, "showPeriods")) Arr(d, "periods").Should().BeEmpty($"{k}: periods off");
        if (!Bool(d, "showGates")) rows.Where(r => Arr(r, "milestones").Count > 0).Should().BeEmpty($"{k}: gates off");
        if (!Bool(d, "showBaseline")) rows.Where(r => r!["baselineEndDate"] != null).Should().BeEmpty($"{k}: baseline off");
        rows.SelectMany(r => Arr(r, "milestones")).Where(m => !Bool(m, "isGate") && !Bool(m, "isKeyMilestone")).Should()
            .BeEmpty($"{k}: only gates and key milestones are marked");
        return n;
    }

    private static int Load(JsonNode d)
    {
        const string k = "roadmap.load-by-month";
        var threshold = Int(d, "threshold");
        var listed = Arr(d, "milestones").Select(Id).ToList();
        listed.Should().OnlyHaveUniqueItems(k);
        var n = Equal(listed.Count, Int(d, "total"), $"{k}: total = the milestones it lists");
        var rows = Arr(d, "rows");
        var months = Arr(d, "months");
        var inCells = new List<Guid>();
        foreach (var r in rows)
        {
            var cells = Arr(r, "cells");
            cells.Count.Should().Be(months.Count, k);
            n += Equal(cells.Sum(c => Int(c, "count")), Int(r, "total"), $"{k} {Str(r, "name")}: row total");
            foreach (var c in cells)
            {
                var ids = Arr(c, "milestoneIds").Select(x => x!.GetValue<Guid>()).ToList();
                n += Equal(ids.Count, Int(c, "count"), $"{k} {Str(r, "name")} {Str(c, "month")}: the cell lists its milestones");
                Bool(c, "isOver").Should().Be(ids.Count > threshold, $"{k}: a cell is a peak above the threshold");
                inCells.AddRange(ids);
            }
        }
        inCells.Should().BeEquivalentTo(listed, $"{k}: every milestone listed is in exactly one cell");
        for (var i = 0; i < months.Count; i++)
        {
            var m = months[i];
            var ids = Arr(m, "milestoneIds").Select(x => x!.GetValue<Guid>()).ToList();
            n += Equal(ids.Count, Int(m, "total"), $"{k} {Str(m, "month")}: the month lists its milestones")
               + Equal(rows.Sum(r => Int(Arr(r, "cells")[i], "count")), Int(m, "total"), $"{k} {Str(m, "month")}: the month's total");
            Bool(m, "isOver").Should().Be(rows.Any(r => Bool(Arr(r, "cells")[i], "isOver")), $"{k}: a peak month holds a peak cell");
        }
        return n;
    }

    private static int WatchList(JsonNode d)
    {
        const string k = "roadmap.watch-list";
        var findings = Arr(d, "findings");
        var rules = Arr(d, "rules").Select(x => x!.GetValue<string>()).ToHashSet();
        var n = Equal(findings.Count, Math.Min(Int(d, "total"), Int(d, "maxFindings")), $"{k}: the first findings up to the maximum");
        foreach (var f in findings)
        {
            var rule = Str(f, "rule")!;
            rules.Should().Contain(rule, $"{k}: only the rules on");
            var projects = Arr(f, "projects");
            var milestones = Arr(f, "milestones");
            switch (rule)
            {
                case "peakMonth":
                case "gateCluster":
                    n += Equal(milestones.Count, Int(f, "count"), $"{k} {rule}: the milestones it names");
                    break;
                case "departmentLoad":
                    n += Equal(projects.Count, Int(f, "count"), $"{k} {rule}: the projects it names");
                    break;
                case "tightDependency":
                    f!["dependency"].Should().NotBeNull(k);
                    projects.Select(Id).Should().Contain(f["dependency"]!["successor"]!["projectId"]!.GetValue<Guid>(), k);
                    n++;
                    break;
                case "gateInFreeze":
                    milestones.Should().ContainSingle(k);
                    Str(f!["period"], "kind").Should().Be("freeze", k);
                    n++;
                    break;
            }
        }
        return n;
    }
}
