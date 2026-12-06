using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.DTOs;

namespace ActionTracker.Application.Features.Dashboards.Widgets.Providers;

// Staff-performance widgets (WO-2026-11 D-5). Each slices the staff source of the widget's
// scope (StaffPerformanceRules): only the people with items in that scope, and their figures
// over those items alone. The source is shared, so a provider copies before it filters.

internal static class StaffSource
{
    /// <summary>The source with <paramref name="people"/> in place of its list (the source itself is never changed).</summary>
    public static StaffPerformanceDto With(StaffPerformanceDto source, IEnumerable<StaffMemberPerformanceDto> people) => new()
    {
        PeriodDays = source.PeriodDays, PeriodStart = source.PeriodStart, PeriodEnd = source.PeriodEnd,
        ActualDatesReliableFrom = source.ActualDatesReliableFrom,
        NotJudgedItems = source.NotJudgedItems, NoActualEndItems = source.NoActualEndItems,
        People = people.ToList(),
    };
}

/// <summary>
/// People with at least one completion judged in the period, highest on-time % first, then most
/// judged completions, then name. <c>topN</c> is how many show before "Show all".
/// </summary>
public sealed class StaffOnTimeRankingProvider : WidgetDataProvider<StaffPerformanceDto>
{
    public override string Key => "staff.on-time-ranking";

    public override async Task<StaffPerformanceDto> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.StaffPerformanceAsync(c.Settings.Int("periodDays"), ct);
        return StaffSource.With(d, d.People
            .Where(p => p.OnTime + p.Late > 0)
            .OrderByDescending(p => p.OnTimeRate)
            .ThenByDescending(p => p.OnTime + p.Late)
            .ThenBy(p => p.UserName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.UserId, StringComparer.Ordinal));
    }
}

/// <summary>
/// People with overdue items, most first, then the most overdue item, then name. Overdue is a
/// figure of today, so this widget has no period: it reads the default one, which the other staff
/// widgets share unless an administrator changed theirs.
/// </summary>
public sealed class StaffOverdueByPersonProvider : WidgetDataProvider<StaffOverdueData>
{
    public override string Key => "staff.overdue-by-person";

    public override async Task<StaffOverdueData> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.StaffPerformanceAsync(StaffPerformanceRules.DefaultPeriodDays, ct);
        return new StaffOverdueData
        {
            People = d.People
                .Where(p => p.Overdue > 0)
                .OrderByDescending(p => p.Overdue)
                .ThenByDescending(p => p.MaxDaysOverdue)
                .ThenBy(p => p.UserName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(p => p.UserId, StringComparer.Ordinal)
                .ToList(),
        };
    }
}

/// <summary>Everyone with a figure, most overdue first, then the largest open workload, then name.</summary>
public sealed class StaffScorecardProvider : WidgetDataProvider<StaffPerformanceDto>
{
    public override string Key => "staff.scorecard";

    public override async Task<StaffPerformanceDto> GetAsync(WidgetDataContext c, CancellationToken ct)
    {
        var d = await c.Sources.StaffPerformanceAsync(c.Settings.Int("periodDays"), ct);
        return StaffSource.With(d, d.People
            .OrderByDescending(p => p.Overdue)
            .ThenByDescending(p => p.Open)
            .ThenBy(p => p.UserName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.UserId, StringComparer.Ordinal));
    }
}
