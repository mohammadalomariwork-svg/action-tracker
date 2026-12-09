using System.Reflection;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Dashboards.Widgets.Providers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 W-1 — the definitions of the portfolio overview widgets (<see cref="PortfolioWidgetRules"/>), each by itself,
/// and what two providers make of a hand-built row set (ordering, classification labels). The figures against their lists
/// through the real pipeline: <c>PortfolioWidgetsIntegrationTests</c>.
/// </summary>
public class PortfolioWidgetRulesTests
{
    private static readonly DateTime Today = new(2026, 12, 9);   // a Wednesday
    private static readonly PortfolioPeriod Q4 = new(new DateOnly(2026, 10, 1), new DateOnly(2026, 12, 31));
    private static DateTime D(int days) => Today.AddDays(days);

    // ── Milestones on time against the baseline ──────────────────────────────

    [Fact]
    public void A_milestone_is_counted_when_its_baseline_due_day_is_in_the_period_and_it_is_not_cancelled()
    {
        PortfolioWidgetRules.IsBaselineDueIn(MilestoneStatus.InProgress, D(5), Q4).Should().BeTrue();
        PortfolioWidgetRules.IsBaselineDueIn(MilestoneStatus.Completed, new DateTime(2026, 10, 1), Q4).Should().BeTrue("the first day counts");
        PortfolioWidgetRules.IsBaselineDueIn(MilestoneStatus.Completed, new DateTime(2026, 9, 30), Q4).Should().BeFalse();
        PortfolioWidgetRules.IsBaselineDueIn(MilestoneStatus.NotStarted, new DateTime(2027, 1, 1), Q4).Should().BeFalse();
        PortfolioWidgetRules.IsBaselineDueIn(MilestoneStatus.Cancelled, D(5), Q4).Should().BeFalse();
        PortfolioWidgetRules.IsBaselineDueIn(MilestoneStatus.InProgress, null, Q4).Should().BeFalse("no baseline: added after approval");
    }

    [Theory]
    // status, planned due, baseline due, completed on, expected
    [InlineData(MilestoneStatus.Completed,  -10, -10, -10, true)]    // done on its baseline day
    [InlineData(MilestoneStatus.Completed,  -10, -10, -12, true)]    // done early
    [InlineData(MilestoneStatus.Completed,  -10, -10,  -9, false)]   // done a day late
    [InlineData(MilestoneStatus.Completed,  -10, -10, null, false)]  // done, no day: not judged
    [InlineData(MilestoneStatus.InProgress,   5,   5, null, true)]   // open, planned on its baseline
    [InlineData(MilestoneStatus.NotStarted,   3,   5, null, true)]   // open, planned earlier
    [InlineData(MilestoneStatus.InProgress,   8,   5, null, false)]  // open, moved after its baseline
    [InlineData(MilestoneStatus.InProgress,  -1,  -1, null, false)]  // open past its day: late
    [InlineData(MilestoneStatus.Delayed,      5,   5, null, false)]  // flagged Delayed: late
    [InlineData(MilestoneStatus.InProgress,   0,   0, null, true)]   // due today, not yet late
    public void On_time_compares_with_the_baseline_day(MilestoneStatus status, int planned, int baseline, int? completed, bool expected) =>
        PortfolioWidgetRules.IsOnTimeAgainstBaseline(status, D(planned), D(baseline), completed is { } c ? D(c) : null, Q4, Today)
            .Should().Be(expected);

    [Fact]
    public void A_share_has_one_decimal_and_none_without_a_whole()
    {
        PortfolioWidgetRules.Percent(1, 3).Should().Be(33.3m);
        PortfolioWidgetRules.Percent(2, 2).Should().Be(100m);
        PortfolioWidgetRules.Percent(0, 0).Should().BeNull();
    }

    // ── Actions done vs plan (AM-11) ─────────────────────────────────────────

    [Fact]
    public void Done_vs_plan_compares_the_projects_with_a_baseline_and_the_gap_is_the_difference_shown()
    {
        var figures = PortfolioWidgetRules.DoneVsPlan([(40m, 50m), (45.5m, 61m), (90m, null)]);
        figures.Should().Be(new PortfolioWidgetRules.DoneVsPlanFigures(3, 2, 42.8m, 55.5m, -12.7m));
        figures.WithoutBaseline.Should().Be(1);

        PortfolioWidgetRules.DoneVsPlan([(70m, null)]).Should().Be(new PortfolioWidgetRules.DoneVsPlanFigures(1, 0, null, null, null));
        PortfolioWidgetRules.DoneVsPlan([]).Should().Be(new PortfolioWidgetRules.DoneVsPlanFigures(0, 0, null, null, null));
    }

    [Fact]
    public void No_W1_figure_carries_Completion_so_nothing_compares_it_with_plan()
    {
        var types = typeof(PortfolioWidgetData).Assembly.GetTypes()
            .Where(t => t.Namespace == typeof(PortfolioWidgetData).Namespace
                        && t.Name.StartsWith("Portfolio", StringComparison.Ordinal) || t.Name.StartsWith("OfficeA", StringComparison.Ordinal))
            .ToList();
        types.Should().Contain([typeof(PortfolioStatsData), typeof(PortfolioProjectRef), typeof(OfficeActionsByDepartmentData)]);
        types.SelectMany(t => t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Select(p => p.Name).Should().NotContain(n => n.Contains("TimeCompletion") || n == "Completion");
    }

    // ── Behind schedule, risks ───────────────────────────────────────────────

    [Fact]
    public void Behind_schedule_is_a_positive_variance_and_days_behind_add_only_those()
    {
        PortfolioWidgetRules.IsBehindSchedule(1).Should().BeTrue();
        PortfolioWidgetRules.IsBehindSchedule(0).Should().BeFalse();
        PortfolioWidgetRules.IsBehindSchedule(-3).Should().BeFalse();
        PortfolioWidgetRules.IsBehindSchedule(null).Should().BeFalse("no baseline");
        PortfolioWidgetRules.DaysBehind([4, null, -2, 0, 3]).Should().Be(7);
        PortfolioWidgetRules.DaysBehind([]).Should().Be(0);
        PortfolioWidgetRules.HighRisks(2, 3).Should().Be(5);
    }

    // ── Attention ────────────────────────────────────────────────────────────

    [Fact]
    public void Attention_lists_red_and_by_the_setting_amber_red_first_then_most_days_behind()
    {
        PortfolioWidgetRules.NeedsAttention("Red", false).Should().BeTrue();
        PortfolioWidgetRules.NeedsAttention("Amber", true).Should().BeTrue();
        PortfolioWidgetRules.NeedsAttention("Amber", false).Should().BeFalse();
        PortfolioWidgetRules.NeedsAttention("Green", true).Should().BeFalse();
        PortfolioWidgetRules.NeedsAttention(null, true).Should().BeFalse();

        var rows = new (string Name, string Rag, int? Variance)[] { ("a1", "Amber", 9), ("r0", "Red", null), ("r12", "Red", 12), ("a3", "Amber", 3) };
        rows.OrderBy(r => PortfolioWidgetRules.AttentionOrder(r.Rag, r.Variance)).Select(r => r.Name)
            .Should().Equal("r12", "r0", "a1", "a3");
    }

    private static readonly HealthThresholds Thresholds = new(1, 10);

    [Theory]
    [InlineData("Green", null, 3, 0, 0, null)]
    [InlineData(null, null, 30, 0, 0, null)]
    [InlineData("Red", ProjectRules.HealthDelayed, 30, 2, 1, "Past its planned end")]
    [InlineData("Red", ProjectRules.HealthOnTrack, 11, 2, 1, "11 working days behind baseline")]
    [InlineData("Amber", ProjectRules.HealthAtRisk, 0, 2, 1, "2 overdue action items and 1 overdue milestone")]
    [InlineData("Amber", ProjectRules.HealthAtRisk, 0, 1, 0, "1 overdue action item")]
    [InlineData("Amber", ProjectRules.HealthAtRisk, 0, 0, 3, "3 overdue milestones")]
    [InlineData("Amber", ProjectRules.HealthOnTrack, 1, 0, 0, "1 working day behind baseline")]
    [InlineData("Amber", ProjectRules.HealthAtRisk, 4, 0, 0, "4 working days behind baseline")]
    public void The_rule_in_words_is_the_first_that_applies(
        string? rag, string? health, int? variance, int actionsOverdue, int milestonesOverdue, string? expected) =>
        PortfolioWidgetRules.RuleWords(rag, health, variance, Thresholds, actionsOverdue, milestonesOverdue).Should().Be(expected);

    [Fact]
    public void The_issue_and_the_ask_come_from_the_first_source_that_has_one()
    {
        PortfolioWidgetRules.Issue("Vendor slipped", "Supplier", "Past its planned end").Should().Be(("update", "Vendor slipped"));
        PortfolioWidgetRules.Issue("  ", "Supplier", "Past its planned end").Should().Be(("risk", "Supplier"));
        PortfolioWidgetRules.Issue(null, null, "Past its planned end").Should().Be(("rule", "Past its planned end"));
        PortfolioWidgetRules.Issue(null, null, null).Should().Be(((string?)null, (string?)null));

        PortfolioWidgetRules.Ask("Choose the vendor", "Approve the budget").Should().Be(("decision", "Choose the vendor"));
        PortfolioWidgetRules.Ask(null, "Approve the budget").Should().Be(("update", "Approve the budget"));
        PortfolioWidgetRules.Ask("", " ").Should().Be(((string?)null, (string?)null));
    }

    // ── Upcoming gates ───────────────────────────────────────────────────────

    [Fact]
    public void Gates_and_key_milestones_are_listed_while_open_overdue_ones_until_done_never_the_General_one()
    {
        bool Listed(MilestoneStatus s, int due, bool gate = true, bool key = false, bool general = false, bool all = false, int days = 30) =>
            PortfolioWidgetRules.IsUpcomingGate(s, D(due), gate, key, general, all, days, Today);

        Listed(MilestoneStatus.NotStarted, 10).Should().BeTrue();
        Listed(MilestoneStatus.NotStarted, 10, gate: false, key: true).Should().BeTrue();
        Listed(MilestoneStatus.NotStarted, 10, gate: false).Should().BeFalse("neither a gate nor a key milestone");
        Listed(MilestoneStatus.NotStarted, 10, gate: false, all: true).Should().BeTrue("all milestones");
        Listed(MilestoneStatus.NotStarted, 10, general: true, all: true).Should().BeFalse("never the General milestone");
        Listed(MilestoneStatus.Completed, 10).Should().BeFalse();
        Listed(MilestoneStatus.Cancelled, 10).Should().BeFalse();
        Listed(MilestoneStatus.InProgress, -200).Should().BeTrue("overdue: listed until done");
        Listed(MilestoneStatus.Delayed, 60).Should().BeTrue("flagged Delayed is late");
        Listed(MilestoneStatus.NotStarted, 6, days: 7).Should().BeTrue();
        Listed(MilestoneStatus.NotStarted, 7, days: 7).Should().BeFalse("before today + days, as 'due soon'");
    }

    [Fact]
    public void Thirty_days_ahead_lists_what_milestones_next_30_days_counts_plus_the_overdue_ones()
    {
        foreach (var status in Enum.GetValues<MilestoneStatus>())
            for (var due = -40; due <= 45; due++)
                PortfolioWidgetRules.IsUpcomingGate(status, D(due), true, false, false, false, PortfolioRules.DueSoonDays, Today)
                    .Should().Be(PortfolioRules.IsDueSoon(status, D(due), Today) || ProjectRules.IsMilestoneLate(status, D(due), Today)
                                 && BaselineRules.IsOpenMilestone(status), $"{status}, due {due}");
        PortfolioWidgetRules.GatesDaysDefault.Should().Be(PortfolioRules.DueSoonDays);
    }

    // ── Office actions ───────────────────────────────────────────────────────

    [Fact]
    public void Due_this_week_is_the_action_dashboards_next_7_days()
    {
        foreach (var status in Enum.GetValues<ActionStatus>())
            for (var due = -3; due <= 10; due++)
                PortfolioWidgetRules.IsDueThisWeek(status, D(due), Today)
                    .Should().Be(ActionItemRules.DueBucket(status, D(due), Today) == ActionItemRules.DueNext7, $"{status}, due {due}");
    }

    /// <summary>The function and the D-5 predicate the drill-down lists with must agree on every item (change both together).</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Closed_on_time_and_late_equal_the_D5_measures_on_every_item(bool withReliableDay)
    {
        var from = Today.AddDays(-30);
        DateTime? reliable = withReliableDay ? Today.AddDays(-10) : null;
        var onTime = StaffPerformanceRules.MeasurePredicate(StaffPerformanceRules.OnTime, from, Today, reliable)!.Compile();
        var late   = StaffPerformanceRules.MeasurePredicate(StaffPerformanceRules.Late, from, Today, reliable)!.Compile();

        var checkedItems = 0;
        foreach (var status in Enum.GetValues<ActionStatus>())
            foreach (int? end in new int?[] { null, -40, -30, -11, -10, -5, -1, 0 })
                foreach (var due in new[] { -35, -10, -6, -5, -4, 0, 3 })
                    foreach (var assigned in new[] { true, false })
                    {
                        var item = new ActionItem
                        {
                            Status = status, DueDate = D(due).AddHours(17), ActualEndDate = end is { } e ? D(e).AddHours(9) : null,
                        };
                        if (assigned) item.Assignees.Add(new ActionItemAssignee { UserId = "u" });
                        var what = $"{status}, end {end}, due {due}, assigned {assigned}";
                        PortfolioWidgetRules.IsClosedOnTime(status, item.DueDate, item.ActualEndDate, assigned, from, reliable)
                            .Should().Be(onTime(item), what);
                        PortfolioWidgetRules.IsClosedLate(status, item.DueDate, item.ActualEndDate, assigned, from, reliable)
                            .Should().Be(late(item), what);
                        checkedItems++;
                    }
        checkedItems.Should().BeGreaterThan(500);
    }

    // ── Trend ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null, null, 1, 5, "None")]
    [InlineData(1, null, 1, 5, "None")]
    [InlineData(1, 5, 2, 5, "Worse")]
    [InlineData(1, 5, 1, 6, "Worse")]
    [InlineData(2, 5, 1, 9, "Worse")]    // fewer red but more days behind: worse
    [InlineData(2, 5, 1, 5, "Better")]
    [InlineData(1, 5, 1, 2, "Better")]
    [InlineData(1, 5, 1, 5, "Same")]
    public void The_department_trend_follows_red_projects_and_days_behind(int? prevRed, int? prevBehind, int red, int behind, string expected) =>
        PortfolioWidgetRules.DepartmentTrend(prevRed, prevBehind, red, behind).Should().Be(expected);

    [Fact]
    public void Each_trend_has_its_words()
    {
        PortfolioWidgetRules.TrendLabel(PortfolioWidgetRules.TrendWorse).Should().Be("Worse");
        PortfolioWidgetRules.TrendLabel(PortfolioRules.TrendNone).Should().Be("No trend yet");
    }

    // ── Two providers on a hand-built row set ────────────────────────────────

    private static PortfolioProjectRow Row(string code, string? rag, int? variance = null, Guid? classification = null,
        string? classificationName = null, string workspace = "Alpha", ProjectType type = ProjectType.Operational) => new()
    {
        Id = Guid.NewGuid(), Code = code, Name = code, Rag = rag, VarianceWorkingDays = variance, ProjectType = (int)type,
        TypeLabel = type.ToString(), InternalClassificationId = classification, InternalClassificationName = classificationName,
        WorkspaceTitle = workspace, PlannedEndDate = Today.AddDays(30), StatusLabel = "Active",
    };

    private static WidgetDataContext Context(string key, PortfolioData data, string config = "{}")
    {
        var sources = new Mock<IWidgetSources>();
        sources.Setup(s => s.PortfolioDataAsync(null, It.IsAny<CancellationToken>())).ReturnsAsync(data);
        return new WidgetDataContext { Sources = sources.Object, Settings = new WidgetSettingValues(WidgetCatalog.Find(key)!, config) };
    }

    private static PortfolioData Data(params PortfolioProjectRow[] rows) => new()
    {
        State = PortfolioStates.Ready, AsOf = Today, PeriodFrom = Q4.From, PeriodTo = Q4.To, Projects = rows.ToList(),
        Office = new PortfolioOfficeDto { WorkspaceId = Guid.NewGuid(), Title = "Office" },
    };

    [Fact]
    public async Task Attention_lists_red_before_amber_worst_first_and_leaves_green_and_unstarted_projects_out()
    {
        var data = Data(Row("A-3", "Amber", 3), Row("G-1", "Green"), Row("R-1", "Red", 2), Row("R-12", "Red", 12), Row("D-1", null));
        var result = await new PortfolioAttentionProvider().GetAsync(Context("portfolio.attention", data), default);

        result.Rows.Select(r => r.Project.Code).Should().Equal("R-12", "R-1", "A-3");
        result.Total.Should().Be(3);
        result.Rows[0].Issue.Should().Be("12 working days behind baseline", "no update, no risk: the rule in words");
        (await new PortfolioAttentionProvider().GetAsync(Context("portfolio.attention", data, """{"includeAmber":false}"""), default))
            .Rows.Select(r => r.Project.Code).Should().Equal("R-12", "R-1");
    }

    [Fact]
    public async Task Grouped_by_classification_two_workspaces_names_alike_are_told_apart_and_the_unclassified_come_last()
    {
        Guid c1 = Guid.NewGuid(), c2 = Guid.NewGuid(), c3 = Guid.NewGuid();
        var data = Data(
            Row("P1", "Red", classification: c1, classificationName: "Capital", workspace: "Alpha"),
            Row("P2", "Green", classification: c2, classificationName: "capital", workspace: "Beta"),
            Row("P3", "Amber", classification: c3, classificationName: "Bridges"),
            Row("P4", "Green"),
            Row("P5", null, classification: c3, classificationName: "Bridges"));   // no RAG: not counted
        var result = await new PortfolioTypeSplitProvider().GetAsync(Context("portfolio.type-split", data, """{"groupBy":"classification"}"""), default);

        result.Rows.Select(r => (r.Label, r.Projects)).Should().Equal(
            ("Bridges", 1), ("Capital (Alpha)", 1), ("capital (Beta)", 1), ("No classification", 1));
        result.Rows.Should().OnlyContain(r => r.ProjectType == null);

        var byType = await new PortfolioTypeSplitProvider().GetAsync(Context("portfolio.type-split", data), default);
        byType.Rows.Select(r => (r.Key, r.Projects)).Should().Equal(("Strategic", 0), ("Operational", 4));
    }

    [Fact]
    public async Task A_portfolio_that_is_not_ready_comes_with_its_sentence_and_no_figures()
    {
        var data = new PortfolioData { State = PortfolioStates.ChooseWorkspace, Message = PortfolioStates.ChooseWorkspaceMessage, AsOf = Today };
        var result = await new PortfolioStatsProvider().GetAsync(Context("portfolio.stats", data), default);

        (result.State, result.Message, result.OfficeWorkspaceId).Should().Be((PortfolioStates.ChooseWorkspace, PortfolioStates.ChooseWorkspaceMessage, (Guid?)null));
        (result.ActiveProjects, result.Projects.Count, result.Tiles.Count).Should().Be((0, 0, 0));
    }
}
