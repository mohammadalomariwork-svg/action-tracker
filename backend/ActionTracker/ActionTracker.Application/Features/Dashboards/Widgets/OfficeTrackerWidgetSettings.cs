using System.Linq.Expressions;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Entities;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>
/// The settings of the office action tracker widgets (WO-2026-12 W-4, Appendix A). Kept beside the catalogue, which
/// lists the five keys with these (<see cref="WidgetCatalog"/>); the client copy is <c>widget-catalog.json</c> —
/// change both together.
/// </summary>
public static class OfficeTrackerWidgetSettings
{
    private static WidgetSettingOption O(string value, string label) => new(value, label);

    // ── office.actions-stats ────────────────────────────────────────────────

    public static readonly WidgetSettingDefinition StatsTiles = WidgetSettingDefinition.SomeOf("tiles", "Tiles",
        [
            O(OfficeTrackerRules.TileOpen, "Open"),
            O(OfficeTrackerRules.TileOverdue, "Overdue"),
            O(OfficeTrackerRules.TileDueThisWeek, "Due this week"),
            O(OfficeTrackerRules.TileOnTime, "On-time closure"),
            O(OfficeTrackerRules.TileDaysToClose, "Average days to close"),
            O(OfficeTrackerRules.TileExtensions, "Extension requests"),
        ],
        [
            OfficeTrackerRules.TileOpen, OfficeTrackerRules.TileOverdue, OfficeTrackerRules.TileDueThisWeek,
            OfficeTrackerRules.TileOnTime, OfficeTrackerRules.TileDaysToClose, OfficeTrackerRules.TileExtensions,
        ]);

    public static readonly WidgetSettingDefinition OnTimeTarget = new("onTimeTarget", "On-time target (%)",
        WidgetSettingType.Integer, OfficeTrackerRules.OnTimeTargetMin, OfficeTrackerRules.OnTimeTargetMax,
        OfficeTrackerRules.OnTimeTargetDefault);

    public static readonly WidgetSettingDefinition DaysTarget = new("daysTarget", "Days-to-close target",
        WidgetSettingType.Integer, OfficeTrackerRules.DaysTargetMin, OfficeTrackerRules.DaysTargetMax,
        OfficeTrackerRules.DaysTargetDefault);

    // ── office.actions-tracker ──────────────────────────────────────────────

    public static readonly WidgetSettingDefinition DefaultView = WidgetSettingDefinition.OneOf("view", "Default view",
        [O(OfficeTrackerRules.ViewTable, "Table"), O(OfficeTrackerRules.ViewBoard, "Board"), O(OfficeTrackerRules.ViewOwner, "By owner")],
        OfficeTrackerRules.ViewTable);

    /// <summary>The table's columns in the order chosen (the action's title always shows).</summary>
    public static readonly IReadOnlyList<WidgetSettingOption> TrackerColumnOptions =
    [
        O("id", "ID"),
        O("department", "Department"),
        O("owner", "Owner"),
        O("source", "Source"),
        O("priority", "Priority"),
        O("assigned", "Assigned"),
        O("due", "Planned end"),
        O("daysOverdue", "Days overdue"),
        O("status", "Status"),
        O("lastUpdate", "Last update"),
        O("project", "Project"),
    ];

    public static readonly WidgetSettingDefinition TrackerColumns = WidgetSettingDefinition.SomeOf("columns", "Columns",
        TrackerColumnOptions, TrackerColumnOptions.Select(o => o.Value).ToList());

    public static readonly WidgetSettingDefinition TrackerPageSize = new("pageSize", "Rows per page", WidgetSettingType.Integer,
        OfficeTrackerRules.PageSizeMin, OfficeTrackerRules.PageSizeMax, OfficeTrackerRules.PageSizeDefault);

    public static readonly WidgetSettingDefinition ShowNewAction = WidgetSettingDefinition.Switch("showNew", "Show \"New action\"", true);
    public static readonly WidgetSettingDefinition ShowExport = WidgetSettingDefinition.Switch("showExport", "Show \"Export to Excel\"", true);

    // ── office.actions-by-source ────────────────────────────────────────────

    public static readonly WidgetSettingDefinition SourceCount = WidgetSettingDefinition.OneOf("count", "Count",
        [O(OfficeTrackerRules.CountOpen, "Open only"), O(OfficeTrackerRules.CountPeriod, "All created in the period")],
        OfficeTrackerRules.CountOpen);

    // ── office.actions-closed-per-week ──────────────────────────────────────

    public const string ClosedPerWeekKey = "office.actions-closed-per-week";

    public static readonly WidgetSettingDefinition ClosedWeeks =
        new("weeks", "Weeks", WidgetSettingType.Integer, 4, 26, 4);
}

/// <summary>
/// The list measures of the office action tracker widgets (WO-2026-12 W-4) on the widget's <c>/items</c>: their period —
/// <c>periodDays</c>, or the weeks of "closed per week" — and the W-4 measures (<see cref="OfficeTrackerRules.Measures"/>),
/// which only the five W-4 widgets take. Every other widget keeps the D-5 rule exactly (a <c>periodDays</c> setting and
/// the staff measures).
/// </summary>
public static class OfficeTrackerMeasures
{
    /// <summary>The five W-4 keys.</summary>
    public static readonly IReadOnlySet<string> Keys = new HashSet<string>(StringComparer.Ordinal)
    {
        "office.actions-stats", "office.actions-tracker", "office.actions-by-owner", "office.actions-by-source",
        OfficeTrackerWidgetSettings.ClosedPerWeekKey,
    };

    /// <summary>The first day of the widget's period from its stored settings; null for a widget without one.</summary>
    public static DateTime? PeriodStart(WidgetDefinition definition, string? configJson, DateTime today)
    {
        if (definition.Settings.Any(s => s.Name == WidgetCatalog.PeriodDays.Name))
            return StaffPerformanceRules.PeriodStart(
                new WidgetSettingValues(definition, configJson).Int(WidgetCatalog.PeriodDays.Name), today);
        if (definition.Key == OfficeTrackerWidgetSettings.ClosedPerWeekKey)
            return OfficeTrackerRules.WeekStarts(
                new WidgetSettingValues(definition, configJson).Int(OfficeTrackerWidgetSettings.ClosedWeeks.Name), today)[0];
        return null;
    }

    /// <summary>A W-4 measure's condition on a W-4 widget; null otherwise (the staff measures decide).</summary>
    public static Expression<Func<ActionItem, bool>>? Predicate(
        WidgetDefinition definition, string measure, DateTime from, DateTime? reliableFrom) =>
        Keys.Contains(definition.Key) ? OfficeTrackerRules.MeasurePredicate(measure, from, reliableFrom) : null;

    /// <summary>The measures a widget takes, for the refusal's sentence.</summary>
    public static IEnumerable<string> MeasuresOf(WidgetDefinition definition) =>
        Keys.Contains(definition.Key)
            ? StaffPerformanceRules.Measures.Concat(OfficeTrackerRules.Measures)
            : StaffPerformanceRules.Measures;
}
