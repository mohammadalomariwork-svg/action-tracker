using System.Text.Json.Nodes;

namespace ActionTracker.Tools.DemoData;

public sealed partial class DemoLoader
{
    /// <summary>
    /// One KPI of the story: quarterly targets from <paramref name="Base"/> moving by <paramref name="Step"/> a
    /// quarter; <paramref name="Factor"/> = how the actuals fare against the target (1 = exactly on it).
    /// </summary>
    private sealed record KpiSpec(string Name, string Unit, bool Lower, decimal Base, decimal Step, decimal Factor, string Source);

    private sealed record ObjectiveSpec(string Dept, string Statement, KpiSpec[] Kpis);

    private sealed class DemoKpi(KpiSpec spec, Guid id, string deptKey)
    {
        public KpiSpec Spec { get; } = spec;
        public Guid Id { get; } = id;
        public string DeptKey { get; } = deptKey;
        public Dictionary<(int Year, int Month), Guid> Targets { get; } = new();
    }

    private readonly List<DemoKpi> _kpis = [];

    private static readonly ObjectiveSpec[] Objectives =
    [
        new("FE", "Improve the condition of campus buildings",
        [
            new("Building condition index", "index", false, 70m, 0.5m, 0.97m, "Annual condition survey"),
            new("Planned maintenance completed on time", "%", false, 85m, 0.5m, 0.86m, "Maintenance system"),
        ]),
        new("FE", "Reduce energy use across campus",
        [
            new("Energy use per square metre", "kWh/m²", true, 46m, -0.5m, 0.84m, "Building management system"),
            new("Buildings with smart meters", "%", false, 40m, 4m, 0.95m, "Metering register"),
        ]),
        new("SC", "Deliver reliable campus connectivity",
        [
            new("Wi-Fi availability", "%", false, 99m, 0m, 0.995m, "Network monitoring"),
            new("Average network incident resolution time", "hours", true, 8m, -0.2m, 0.55m, "Service desk"),
        ]),
        new("SC", "Make campus services smart and self-service",
        [
            new("Services available online", "count", false, 12m, 1m, 0.93m, "Service catalogue"),
            new("Teaching spaces with occupancy sensors", "%", false, 30m, 3m, 0.72m, "Sensor platform"),
        ]),
        new("PC", "Get better value from contracts",
        [
            new("Savings achieved through sourcing", "AED m", false, 1.5m, 0.1m, 0.5m, "Finance"),
            new("Contracts managed in the system", "%", false, 50m, 4m, 0.94m, "Contract register"),
        ]),
        new("PC", "Speed up purchasing",
        [
            new("Average purchase order cycle time", "days", true, 12m, -0.3m, 0.91m, "ERP"),
            new("Suppliers onboarded through the portal", "count", false, 40m, 10m, 0.78m, "Supplier portal"),
        ]),
        new("HSE", "Keep the campus safe and compliant",
        [
            new("Fire safety inspections passed", "%", false, 95m, 0m, 0.98m, "Inspection records"),
            new("Lost-time incident rate", "per 200,000 hours", true, 0.8m, -0.02m, 0.5m, "Incident register"),
        ]),
        new("HSE", "Reduce waste and support staff wellbeing",
        [
            new("Waste diverted from landfill", "%", false, 45m, 1.5m, 0.9m, "Waste contractor reports"),
            new("Staff completing health screening", "%", false, 60m, 2m, 0.82m, "Occupational health clinic"),
        ]),
    ];

    private int PlanStartYear => _clock.Today.Year - 1;
    private const int PlanYears = 3;

    private static decimal TargetFor(KpiSpec kpi, int quarterIndex) => Math.Round(kpi.Base + kpi.Step * quarterIndex, 2);

    private async Task StrategyAsync()
    {
        _log("Strategy: plan, objectives, KPIs and targets; submitted by the strategy lead, approved by the VP");
        PlanId = (await _api.PostAsync(Admin, "api/strategic-plans", new
        {
            name = "Campus Operations Strategy",
            orgUnitId = Office.UnitId,
            startYear = PlanStartYear,
            durationYears = PlanYears,
        })).Id();
        await _api.PutAsync(Admin, $"api/strategic-plans/{PlanId}/approvers", new
        {
            approvers = new[] { new { userId = Vp.Id, order = 1 } },
        });

        foreach (var objective in Objectives)
        {
            var dept = Dept(objective.Dept);
            var objectiveId = await CreateDespiteRaceAsync(
                async () => (await _api.PostAsync(StrategyLead, "api/StrategicObjectives", new
                {
                    statement = objective.Statement,
                    description = $"{objective.Statement} — {dept.Name}.",
                    orgUnitId = dept.UnitId,
                    strategicPlanId = PlanId,
                })).Id(),
                async () => Items(await _api.GetAsync(StrategyLead, $"api/StrategicObjectives/by-plan/{PlanId}"))
                    .FirstOrDefault(o => o.Str("statement") == objective.Statement)?.Id());
            dept.Objectives.Add(objectiveId);

            foreach (var spec in objective.Kpis)
            {
                var kpiId = await CreateKpiAsync(spec, objectiveId);
                var kpi = new DemoKpi(spec, kpiId, dept.Key);
                _kpis.Add(kpi);

                for (var year = PlanStartYear; year < PlanStartYear + PlanYears; year++)
                {
                    var targets = Enumerable.Range(1, 4).Select(q => new
                    {
                        month = q * 3,
                        target = TargetFor(spec, (year - PlanStartYear) * 4 + q - 1),
                        baseline = spec.Base,
                        dataSource = spec.Source,
                        calculationNotes = "Quarter-end value.",
                        direction = spec.Lower ? 1 : 0,
                    }).ToArray();
                    var saved = await _api.PostAsync(StrategyLead, "api/Kpis/targets/bulk-upsert", new { kpiId, year, targets });
                    foreach (var row in saved!.AsArray())
                        kpi.Targets[(row!["year"]!.GetValue<int>(), row["month"]!.GetValue<int>())] = row.Id();
                }
            }
        }

        await _api.PostAsync(StrategyLead, "api/strategic-plans/workflow/submit", new
        {
            planId = PlanId, justification = "Targets agreed with the department heads.",
        });
        var requests = await _api.GetAsync(Vp, $"api/strategic-plans/workflow/plan/{PlanId}");
        var pending = Items(requests).First(r => r.Str("status").Equals("pending", StringComparison.OrdinalIgnoreCase));
        await _api.PutAsync(Vp, $"api/strategic-plans/workflow/requests/{pending.Id()}/review", new
        {
            requestId = pending.Id(), isApproved = true, reviewComment = "Approved.",
        });

        foreach (var unit in AllUnits)
            await _api.PutAsync(Admin, $"api/workspaces/{unit.WorkspaceId}/strategies", new { strategicPlanIds = new[] { PlanId } });
    }

    /// <summary>
    /// KPI actuals for every quarter that has ended: entered and submitted by the strategy lead, reviewed by the
    /// department head (the level-3 head). The last quarter stays partly open: some drafts, some awaiting review.
    /// </summary>
    private async Task KpiActualsAsync()
    {
        _log("Strategy: KPI actuals for every ended quarter");
        var quarters = new List<(int Year, int Quarter)>();
        for (var year = PlanStartYear; year <= _clock.Today.Year; year++)
            for (var q = 1; q <= 4; q++)
                if (new DateOnly(year, q * 3, 1).AddMonths(1) <= _clock.Today) quarters.Add((year, q));
        var last = quarters[^1];

        var index = 0;
        foreach (var kpi in _kpis)
        {
            index++;
            var head = Dept(kpi.DeptKey).Head;
            foreach (var (year, quarter) in quarters)
            {
                var qi = (year - PlanStartYear) * 4 + quarter - 1;
                var target = TargetFor(kpi.Spec, qi);
                // Earlier quarters fare a little better or worse than the KPI's story, the last one exactly as told.
                var drift = (decimal)(_random.NextDouble() * 0.06 - 0.03) + (qi < 4 ? 0.02m : 0m);
                var factor = (year, quarter) == last ? kpi.Spec.Factor : kpi.Spec.Factor + drift;
                var actual = kpi.Spec.Lower ? target / Math.Max(factor, 0.3m) : target * factor;
                actual = Math.Round(actual, kpi.Spec.Base < 5 ? 2 : 1);

                var created = await _api.PostAsync(StrategyLead, "api/kpis/actuals", new
                {
                    kpiTargetId = kpi.Targets[(year, quarter * 3)],
                    periodType = 0,   // Quarter
                    periodIndex = quarter,
                    year,
                    actualValue = actual,
                    notes = $"Q{quarter} {year} figure from {kpi.Spec.Source.ToLowerInvariant()}.",
                });
                var actualId = created.Id();

                var isLast = (year, quarter) == last;
                if (isLast && index % 6 == 0) continue;                       // still a draft
                await _api.PostAsync(StrategyLead, "api/kpis/actuals/workflow/submit", new { actualId });
                if (isLast && index % 4 == 1) continue;                       // awaiting the head's review
                await _api.PutAsync(head, $"api/kpis/actuals/workflow/requests/{actualId}/review", new
                {
                    actualId, isApproved = true, reviewComment = "Checked against the source.",
                });
            }
        }
    }

    /// <summary>
    /// StrategicObjectiveService.CreateAsync and KpiService.CreateAsync start their notification in the background
    /// with the request's own user lookup, which can collide with the rest of the request (a pre-existing race: the
    /// record is saved, the answer is an error). So a refused create is looked up before it is tried again — never
    /// created twice.
    /// </summary>
    private async Task<Guid> CreateDespiteRaceAsync(Func<Task<Guid>> create, Func<Task<Guid?>> find)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await create();
            }
            catch (DemoStepException e) when (attempt < 5 && IsContextRace(e.Message))
            {
                KpiRaceRetries++;
                await Task.Delay(300);
                if (await find() is { } saved) return saved;
            }
        }
    }

    private static bool IsContextRace(string message) =>
        message.Contains("second operation was started") || message.Contains("already an open DataReader");

    private Task<Guid> CreateKpiAsync(KpiSpec spec, Guid objectiveId) => CreateDespiteRaceAsync(
        async () => (await _api.PostAsync(StrategyLead, "api/Kpis", new
        {
            name = spec.Name,
            description = $"{spec.Name} ({spec.Unit}).",
            calculationMethod = spec.Lower ? "Lower is better; measured each quarter." : "Measured each quarter.",
            period = 2,   // Quarterly
            unit = spec.Unit,
            strategicObjectiveId = objectiveId,
        })).Id(),
        async () => Items(await _api.GetAsync(StrategyLead, $"api/Kpis/by-objective/{objectiveId}"))
            .FirstOrDefault(k => k.Str("name") == spec.Name)?.Id());

    /// <summary>How many creates the pre-existing notification race refused (each found saved, or tried again).</summary>
    public int KpiRaceRetries { get; private set; }

    private static IEnumerable<JsonNode> Items(JsonNode? node) => node switch
    {
        JsonArray array => array.OfType<JsonNode>(),
        JsonObject o when o["items"] is JsonArray items => items.OfType<JsonNode>(),
        JsonObject o when o["data"] is JsonArray data => data.OfType<JsonNode>(),
        _ => [],
    };
}
