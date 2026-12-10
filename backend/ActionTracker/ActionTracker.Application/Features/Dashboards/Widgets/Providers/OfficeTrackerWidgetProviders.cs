using ActionTracker.Application.Common.Extensions;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Domain.Enums;

namespace ActionTracker.Application.Features.Dashboards.Widgets.Providers;

// WO-2026-12 W-4 — the office action tracker widgets (Appendix A, slide 6). Each is a portfolio widget
// (IPortfolioWidgetProvider): the office actions are the F-6 row set's (IOfficeScopeService, AM-2 / AM-9) — already
// narrowed to what the viewer sees, the widget's links and the dashboard context — and every figure is a rule of
// ActionItemRules / StaffPerformanceRules / OfficeTrackerRules over them. The facts the row lacks (source, owners,
// extension requests, last update) come from IWidgetSources.OfficeActionFactsAsync, for exactly those items. Every list
// behind a figure is the widget's /items: the action-item list with createdByOfficeOf and the F-5 filters.

// ── office.actions-stats ─────────────────────────────────────────────────────

public sealed class OfficeActionsStatsProvider : PortfolioWidgetProvider<OfficeActionsStatsData>
{
    public override string Key => "office.actions-stats";

    protected override async Task<OfficeActionsStatsData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var tiles = c.Settings.Choices(OfficeTrackerWidgetSettings.StatsTiles.Name).ToList();
        var days = c.Settings.Int(WidgetCatalog.PeriodDays.Name);
        var onTimeTarget = c.Settings.Int(OfficeTrackerWidgetSettings.OnTimeTarget.Name);
        var daysTarget = c.Settings.Int(OfficeTrackerWidgetSettings.DaysTarget.Name);
        var today = data.AsOf;
        var from = StaffPerformanceRules.PeriodStart(days, today);
        var reliable = c.Sources.ActualDatesReliableFrom;
        var all = data.OfficeActions;

        var open = all.Count(a => a.IsOpen);
        var overdue = all.Count(a => a.IsOverdue);
        var onTime = all.Count(a => PortfolioWidgetRules.IsClosedOnTime(
            (ActionStatus)a.Status, a.DueDate, a.ActualEndDate, a.HasAssignee, from, reliable));
        var late = all.Count(a => PortfolioWidgetRules.IsClosedLate(
            (ActionStatus)a.Status, a.DueDate, a.ActualEndDate, a.HasAssignee, from, reliable));
        var rate = StaffPerformanceRules.OnTimeRate(onTime, late);
        var closeDays = all
            .Where(a => ActionItemRules.CountsForDaysToClose((ActionStatus)a.Status, a.ActualEndDate, from, reliable))
            .Select(a => ActionItemRules.DaysToClose((ActionStatus)a.Status, a.CreatedAt, a.ActualEndDate, reliable)!.Value)
            .ToList();
        var average = OfficeTrackerRules.AverageDaysToClose(closeDays);

        // The facts are read only when the tile that needs them is shown.
        var extensions = 0;
        if (tiles.Contains(OfficeTrackerRules.TileExtensions) && all.Count > 0)
        {
            var facts = await c.Sources.OfficeActionFactsAsync(ct);
            extensions = all.Count(a => facts.TryGetValue(a.Id, out var f) && f.HasExtensionRequest);
        }

        return new OfficeActionsStatsData
        {
            Tiles = tiles, PeriodDays = days, PeriodStart = from, OnTimeTarget = onTimeTarget, DaysTarget = daysTarget,
            Open = open, Overdue = overdue, OverduePercent = PortfolioWidgetRules.Percent(overdue, open),
            DueThisWeek = all.Count(a => PortfolioWidgetRules.IsDueThisWeek((ActionStatus)a.Status, a.DueDate, today)),
            ClosedOnTime = onTime, ClosedLate = late, OnTimePercent = rate,
            OnTimeMeetsTarget = OfficeTrackerRules.MeetsOnTimeTarget(rate, onTimeTarget),
            DaysToCloseCount = closeDays.Count, AverageDaysToClose = average,
            DaysMeetsTarget = OfficeTrackerRules.MeetsDaysTarget(average, daysTarget),
            ExtensionRequests = extensions,
            JudgedFrom = reliable?.Date,
        };
    }
}

// ── office.actions-by-owner ──────────────────────────────────────────────────

public sealed class OfficeActionsByOwnerProvider : PortfolioWidgetProvider<OfficeActionsByOwnerData>
{
    public override string Key => "office.actions-by-owner";

    protected override async Task<OfficeActionsByOwnerData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var topN = c.Settings.Int("topN");
        var open = data.OfficeActions.Where(a => a.IsOpen).ToList();
        var facts = open.Count == 0
            ? new Dictionary<Guid, OfficeActionFacts>()
            : await c.Sources.OfficeActionFactsAsync(ct);

        // A shared item counts for each of its owners (said in the widget's foot note).
        var owners = open
            .SelectMany(a => (facts.TryGetValue(a.Id, out var f) ? f.Owners : []).Select(o => (Owner: o, Action: a)))
            .GroupBy(x => x.Owner.UserId, StringComparer.Ordinal)
            .Select(g =>
            {
                var departments = g.GroupBy(x => x.Action.DepartmentId)
                    .Select(d => (Id: d.Key, Count: d.Count(), Name: PortfolioRefs.DepartmentName(data, d.Key) ?? string.Empty))
                    .OrderByDescending(d => d.Count).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var main = departments[0];
                var grouped = data.Office?.HasOrgUnit == true;
                return new OfficeActionOwnerRow
                {
                    UserId = g.Key, Name = g.First().Owner.Name,
                    DepartmentKey = PortfolioRefs.DepartmentKey(data, main.Id),
                    DepartmentName = PortfolioRefs.DepartmentName(data, main.Id),
                    OtherDepartments = grouped ? departments.Count - 1 : 0,
                    Open = g.Count(), Overdue = g.Count(x => x.Action.IsOverdue),
                };
            })
            .ToList();

        var ordered = OfficeTrackerRules.OwnersFirst(owners, o => (o.Open, o.Overdue, o.Name, o.UserId)).ToList();
        return new OfficeActionsByOwnerData
        {
            TopN = topN, Owners = ordered.Take(topN).ToList(), OwnerCount = ordered.Count, OpenActions = open.Count,
            MaxOpen = ordered.Count == 0 ? 0 : ordered.Max(o => o.Open),
        };
    }
}

// ── office.actions-by-source ─────────────────────────────────────────────────

public sealed class OfficeActionsBySourceProvider : PortfolioWidgetProvider<OfficeActionsBySourceData>
{
    public override string Key => "office.actions-by-source";

    protected override async Task<OfficeActionsBySourceData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var count = c.Settings.Choice(OfficeTrackerWidgetSettings.SourceCount.Name);
        var days = c.Settings.Int(WidgetCatalog.PeriodDays.Name);
        var from = StaffPerformanceRules.PeriodStart(days, data.AsOf);
        var counted = data.OfficeActions
            .Where(a => OfficeTrackerRules.CountsForSource(count, (ActionStatus)a.Status, a.CreatedAt, from))
            .ToList();
        var facts = counted.Count == 0
            ? new Dictionary<Guid, OfficeActionFacts>()
            : await c.Sources.OfficeActionFactsAsync(ct);

        var bars = OfficeTrackerRules.SourceOrder
            .Select(s => new OfficeActionSourceBar
            {
                Source = s, SourceCode = (int)s, Label = s.GetDescription(),
                Count = counted.Count(a => facts.TryGetValue(a.Id, out var f) && f.Source == s),
            })
            .ToList();

        return new OfficeActionsBySourceData
        {
            Count = count, PeriodDays = days, PeriodStart = from, Bars = bars, Total = bars.Sum(b => b.Count),
        };
    }
}

// ── office.actions-closed-per-week ───────────────────────────────────────────

public sealed class OfficeActionsClosedPerWeekProvider : PortfolioWidgetProvider<OfficeActionsClosedPerWeekData>
{
    public override string Key => OfficeTrackerWidgetSettings.ClosedPerWeekKey;

    protected override Task<OfficeActionsClosedPerWeekData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var weeks = c.Settings.Int(OfficeTrackerWidgetSettings.ClosedWeeks.Name);
        var starts = OfficeTrackerRules.WeekStarts(weeks, data.AsOf);
        var reliable = c.Sources.ActualDatesReliableFrom;

        // The D-5 measures over the weeks shown (the period starts on the oldest Monday), by the week of the actual end.
        var closures = data.OfficeActions
            .Select(a => (Action: a, Kind: OfficeTrackerRules.ClosureOf(
                (ActionStatus)a.Status, a.DueDate, a.ActualEndDate, a.HasAssignee, starts[0], reliable)))
            .Where(x => x.Kind is not null)
            .ToList();

        var rows = starts
            .Select(start =>
            {
                var inWeek = closures.Where(x => OfficeTrackerRules.IsInWeek(x.Action.ActualEndDate!.Value, start)).ToList();
                return new OfficeActionWeekRow
                {
                    WeekStart = start, WeekEnd = start.AddDays(6), IsCurrent = start == starts[^1],
                    OnTime = inWeek.Count(x => x.Kind == OfficeTrackerRules.ClosedOnTime),
                    Late = inWeek.Count(x => x.Kind == OfficeTrackerRules.ClosedLate),
                    NotJudged = inWeek.Count(x => x.Kind == OfficeTrackerRules.ClosedNotJudged),
                };
            })
            .ToList();

        return Task.FromResult(new OfficeActionsClosedPerWeekData
        {
            Weeks = weeks, Rows = rows,
            OnTime = rows.Sum(r => r.OnTime), Late = rows.Sum(r => r.Late), NotJudged = rows.Sum(r => r.NotJudged),
            JudgedFrom = reliable?.Date,
        });
    }
}

// ── office.actions-tracker ───────────────────────────────────────────────────

public sealed class OfficeActionsTrackerProvider : PortfolioWidgetProvider<OfficeActionsTrackerData>
{
    public override string Key => "office.actions-tracker";

    protected override async Task<OfficeActionsTrackerData> BuildAsync(PortfolioData data, WidgetDataContext c, CancellationToken ct)
    {
        var all = data.OfficeActions;
        var facts = all.Count == 0
            ? new Dictionary<Guid, OfficeActionFacts>()
            : await c.Sources.OfficeActionFactsAsync(ct);

        var owners = all
            .SelectMany(a => (facts.TryGetValue(a.Id, out var f) ? f.Owners : []).Select(o => (Owner: o, a.IsOpen)))
            .GroupBy(x => x.Owner.UserId, StringComparer.Ordinal)
            .Select(g => new OfficeTrackerOwnerOption { UserId = g.Key, Name = g.First().Owner.Name, Open = g.Count(x => x.IsOpen) })
            .OrderBy(o => o.Name, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.UserId, StringComparer.Ordinal)
            .ToList();

        return new OfficeActionsTrackerData
        {
            DefaultView = c.Settings.Choice(OfficeTrackerWidgetSettings.DefaultView.Name),
            Columns = c.Settings.Choices(OfficeTrackerWidgetSettings.TrackerColumns.Name).ToList(),
            PageSize = c.Settings.Int(OfficeTrackerWidgetSettings.TrackerPageSize.Name),
            ShowNewAction = c.Settings.Bool(OfficeTrackerWidgetSettings.ShowNewAction.Name),
            ShowExport = c.Settings.Bool(OfficeTrackerWidgetSettings.ShowExport.Name),
            Total = all.Count, Open = all.Count(a => a.IsOpen), Overdue = all.Count(a => a.IsOverdue),
            Owners = owners,
            Items = all
                .Select(a => new OfficeTrackerItemFacts
                {
                    Id = a.Id,
                    DepartmentKey = PortfolioRefs.DepartmentKey(data, a.DepartmentId),
                    DepartmentName = PortfolioRefs.DepartmentName(data, a.DepartmentId),
                    DaysOverdue = ActionItemRules.DaysOverdue((ActionStatus)a.Status, a.DueDate, data.AsOf),
                    LastUpdateAt = facts.GetValueOrDefault(a.Id)?.LastUpdateAt,
                    HasExtensionRequest = facts.GetValueOrDefault(a.Id)?.HasExtensionRequest == true,
                })
                .ToList(),
        };
    }
}
