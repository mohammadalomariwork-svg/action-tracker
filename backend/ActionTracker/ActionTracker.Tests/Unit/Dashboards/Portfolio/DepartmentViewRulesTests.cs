using System.Reflection;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 W-2 — the definitions of the department view widgets (<see cref="DepartmentViewRules"/>), each by itself: which
/// projects the table lists and in which order, the months the baseline-vs-forecast chart covers, past baseline, overlap with
/// the range, and the office actions' urgency order. The figures against their lists through the real pipeline:
/// <c>DepartmentViewWidgetsIntegrationTests</c>.
/// </summary>
public class DepartmentViewRulesTests
{
    private static readonly DateTime Today = new(2026, 12, 9);   // a Wednesday
    private static DateTime D(int days) => Today.AddDays(days);

    // ── Which projects the table lists ───────────────────────────────────────

    [Theory]
    [InlineData(ProjectStatus.Active,          false, true)]
    [InlineData(ProjectStatus.OnHold,          false, true)]
    [InlineData(ProjectStatus.Draft,           false, false)]
    [InlineData(ProjectStatus.PendingApproval, false, false)]
    [InlineData(ProjectStatus.Completed,       false, false)]
    [InlineData(ProjectStatus.Cancelled,       false, false)]
    [InlineData(ProjectStatus.Active,          true,  true)]
    [InlineData(ProjectStatus.OnHold,          true,  true)]
    [InlineData(ProjectStatus.Draft,           true,  true)]
    [InlineData(ProjectStatus.PendingApproval, true,  true)]
    [InlineData(ProjectStatus.Completed,       true,  false)]
    [InlineData(ProjectStatus.Cancelled,       true,  false)]
    public void The_table_lists_projects_with_a_RAG_and_not_yet_started_ones_only_with_the_switch(
        ProjectStatus status, bool includeNotStarted, bool listed) =>
        DepartmentViewRules.IsListed(status, includeNotStarted).Should().Be(listed);

    // ── Sort orders ──────────────────────────────────────────────────────────

    private static readonly Guid IdA = new("00000000-0000-0000-0000-00000000000a");
    private static readonly Guid IdB = new("00000000-0000-0000-0000-00000000000b");

    private static DepartmentViewRules.TableKey K(string code, string? rag, int? variance, int endInDays = 30, int? updatedDaysAgo = null,
        string? name = null, Guid? id = null) =>
        new(id ?? Guid.NewGuid(), code, name ?? code, rag, variance, D(endInDays), updatedDaysAgo is { } u ? D(-u) : null);

    private static IEnumerable<string> Codes(IEnumerable<DepartmentViewRules.TableKey> rows, string sortBy) =>
        DepartmentViewRules.Sort(rows, r => r, sortBy).Select(r => r.Code);

    [Fact]
    public void By_RAG_red_comes_first_then_the_most_days_behind_and_a_project_without_a_baseline_last_in_its_colour()
    {
        var rows = new[]
        {
            K("G1", "Green", 0), K("A1", "Amber", 3), K("R1", "Red", 12), K("R2", "Red", null), K("R3", "Red", 20),
            K("N1", null, 50), K("A2", "Amber", 5),
        };
        Codes(rows, DepartmentViewRules.SortRag).Should().Equal("R3", "R1", "R2", "A2", "A1", "G1", "N1");
        Codes(rows, "not a sort").Should().Equal(Codes(rows, DepartmentViewRules.SortRag), "an unknown value sorts by RAG");
    }

    [Fact]
    public void By_variance_the_most_days_behind_comes_first_ahead_of_schedule_after_on_schedule_and_no_baseline_last()
    {
        var rows = new[] { K("A", "Green", -4), K("B", "Red", 15), K("C", "Amber", null), K("D", "Green", 0), K("E", "Amber", 3) };
        Codes(rows, DepartmentViewRules.SortVariance).Should().Equal("B", "E", "D", "A", "C");
    }

    [Fact]
    public void By_planned_end_the_soonest_comes_first_by_day_not_by_time()
    {
        var late = K("B", "Green", 0, endInDays: 5) with { PlannedEndDate = D(5).AddHours(1) };
        var early = K("C", "Green", 0, endInDays: 5) with { PlannedEndDate = D(5).AddHours(23) };
        var rows = new[] { K("D", "Green", 0, endInDays: 40), early, late, K("A", "Green", 0, endInDays: 60) };
        Codes(rows, DepartmentViewRules.SortPlannedEnd).Should().Equal(["B", "C", "D", "A"], "the same day: by code");
    }

    [Fact]
    public void By_last_update_never_updated_comes_first_then_the_longest_ago()
    {
        var rows = new[] { K("A", "Green", 0, updatedDaysAgo: 2), K("B", "Green", 0), K("C", "Green", 0, updatedDaysAgo: 30) };
        Codes(rows, DepartmentViewRules.SortLastUpdate).Should().Equal("B", "C", "A");
    }

    [Fact]
    public void By_code_ordinally_and_by_name_without_regard_to_case()
    {
        var rows = new[] { K("b-2", "Red", 1, name: "beta"), K("A-1", "Red", 1, name: "Gamma"), K("a-3", "Red", 1, name: "alpha") };
        Codes(rows, DepartmentViewRules.SortCode).Should().Equal("A-1", "a-3", "b-2");
        Codes(rows, DepartmentViewRules.SortName).Should().Equal("a-3", "b-2", "A-1");
    }

    [Fact]
    public void Ties_are_broken_by_code_then_id_so_every_request_has_the_same_order()
    {
        var b = K("SAME", "Red", 5, id: IdB);
        var a = K("SAME", "Red", 5, id: IdA);
        DepartmentViewRules.Sort(new[] { b, a }, r => r, DepartmentViewRules.SortRag).Select(r => r.Id).Should().Equal(IdA, IdB);
        DepartmentViewRules.Sort(new[] { a, b }, r => r, DepartmentViewRules.SortRag).Select(r => r.Id).Should().Equal(IdA, IdB);
        var z = K("Z", "Red", 5); var y = K("Y", "Red", 5);
        Codes(new[] { z, y }, DepartmentViewRules.SortVariance).Should().Equal("Y", "Z");
    }

    // ── The chart's months ───────────────────────────────────────────────────

    [Theory]
    [InlineData(1, 7, "2026-11-01", "2027-07-31")]     // the defaults: last month to seven months ahead
    [InlineData(0, 1, "2026-12-01", "2027-01-31")]
    [InlineData(12, 24, "2025-12-01", "2028-12-31")]   // the limits
    [InlineData(2, 2, "2026-10-01", "2027-02-28")]     // February's last day
    public void The_range_runs_from_the_first_of_a_month_back_to_the_last_of_a_month_ahead(int back, int ahead, string from, string to)
    {
        var range = DepartmentViewRules.MonthRange(Today, back, ahead);
        (range.From.ToString("yyyy-MM-dd"), range.To.ToString("yyyy-MM-dd")).Should().Be((from, to));
        DepartmentViewRules.MonthRange(new DateTime(2026, 12, 31, 23, 0, 0), back, ahead).Should().Be(range, "any day of the month");
    }

    [Fact]
    public void Past_baseline_means_a_later_finish_day_than_the_baseline_end_and_never_without_a_baseline()
    {
        DepartmentViewRules.IsPastBaseline(D(10), D(9)).Should().BeTrue();
        DepartmentViewRules.IsPastBaseline(D(10).AddHours(20), D(10)).Should().BeFalse("the same day");
        DepartmentViewRules.IsPastBaseline(D(8), D(10)).Should().BeFalse("ahead of the baseline");
        DepartmentViewRules.IsPastBaseline(D(10), null).Should().BeFalse("no baseline");
    }

    [Fact]
    public void A_span_overlaps_the_range_when_any_of_its_days_is_inside()
    {
        var range = DepartmentViewRules.MonthRange(Today, 0, 1);   // 2026-12-01 … 2027-01-31
        DepartmentViewRules.Overlaps(new DateTime(2026, 10, 1), new DateTime(2026, 12, 1), range).Should().BeTrue("ends on the first day");
        DepartmentViewRules.Overlaps(new DateTime(2027, 1, 31), new DateTime(2027, 6, 1), range).Should().BeTrue("starts on the last day");
        DepartmentViewRules.Overlaps(new DateTime(2026, 1, 1), new DateTime(2028, 1, 1), range).Should().BeTrue("covers the whole range");
        DepartmentViewRules.Overlaps(new DateTime(2026, 10, 1), new DateTime(2026, 11, 30), range).Should().BeFalse("before it");
        DepartmentViewRules.Overlaps(new DateTime(2027, 2, 1), new DateTime(2027, 3, 1), range).Should().BeFalse("after it");
        DepartmentViewRules.Overlaps(null, new DateTime(2026, 12, 15), range).Should().BeTrue("no start: the end day alone");
        DepartmentViewRules.Overlaps(null, new DateTime(2026, 11, 15), range).Should().BeFalse();
        DepartmentViewRules.Overlaps(new DateTime(2027, 5, 1), new DateTime(2026, 11, 15), range).Should()
            .BeFalse("a start after the end counts as the end day");
    }

    // ── AM-11: Completion only as its own column ─────────────────────────────

    [Fact]
    public void Completion_is_only_the_project_tables_own_column_and_no_W2_figure_compares_it_with_plan()
    {
        static IEnumerable<string> Completions(Type t) => t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.Name).Where(n => n.Contains("Completion", StringComparison.OrdinalIgnoreCase));

        Completions(typeof(ProjectTableRow)).Should().Equal(["TimeCompletion"], "the table's Completion column, beside Actions done / plan");
        foreach (var t in new[] { typeof(ProjectTableData), typeof(BaselineForecastRow), typeof(BaselineForecastData),
                                  typeof(OfficeActionListRow), typeof(OfficeActionsListData), typeof(PortfolioProjectRef) })
            Completions(t).Should().BeEmpty($"{t.Name}: \"vs plan\" is Actions done against the planned % (AM-11)");
        // The table's "Actions done / plan" reads the project reference's two figures, which W-1's rule test pins.
        typeof(PortfolioProjectRef).GetProperty(nameof(PortfolioProjectRef.ActionsDone)).Should().NotBeNull();
        typeof(PortfolioProjectRef).GetProperty(nameof(PortfolioProjectRef.PlannedPercent)).Should().NotBeNull();
    }

    // ── Office actions: the most urgent first ────────────────────────────────

    private sealed record Item(string Name, ActionStatus Status, int DueInDays, int CreatedDaysAgo, Guid Id);

    [Fact]
    public void Office_actions_list_open_items_only_most_days_overdue_first_then_the_earliest_planned_end_the_oldest_and_the_id()
    {
        var items = new[]
        {
            new Item("later",        ActionStatus.ToDo,       20,  5, Guid.NewGuid()),
            new Item("overdue2",     ActionStatus.InProgress, -2,  5, Guid.NewGuid()),
            new Item("done",         ActionStatus.Done,      -30,  5, Guid.NewGuid()),
            new Item("deferred",     ActionStatus.Deferred,  -30,  5, Guid.NewGuid()),
            new Item("cancelled",    ActionStatus.Cancelled, -30,  5, Guid.NewGuid()),
            new Item("overdue9",     ActionStatus.Overdue,   -9,   5, Guid.NewGuid()),
            new Item("today",        ActionStatus.InReview,   0,   5, Guid.NewGuid()),
            new Item("soon-new",     ActionStatus.ToDo,       3,   1, Guid.NewGuid()),
            new Item("soon-old",     ActionStatus.ToDo,       3,   9, Guid.NewGuid()),
            new Item("flagged",      ActionStatus.Overdue,    4,   5, Guid.NewGuid()),
        };
        DepartmentViewRules.MostUrgentFirst(items, i => (i.Status, D(i.DueInDays), D(-i.CreatedDaysAgo), i.Id), Today)
            .Select(i => i.Name).Should().Equal("overdue9", "overdue2", "today", "soon-old", "soon-new", "flagged", "later");
    }

    [Fact]
    public void Office_actions_with_the_same_planned_end_and_creation_are_ordered_by_id()
    {
        var a = new Item("a", ActionStatus.ToDo, -1, 1, IdA);
        var b = new Item("b", ActionStatus.ToDo, -1, 1, IdB);
        DepartmentViewRules.MostUrgentFirst(new[] { b, a }, i => (i.Status, D(i.DueInDays), D(-i.CreatedDaysAgo), i.Id), Today)
            .Select(i => i.Name).Should().Equal("a", "b");
    }
}
