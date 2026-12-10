using System.Text.Json;
using System.Text.Json.Serialization;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Dashboards.Widgets.Providers;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using ActionTracker.Application.Common.Interfaces;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 W-7 — roadmap scenario mode on the F-6 fixture (viewer Exec, office = Office, Wednesday 12 Feb 2031; the gantt's
/// months 1 Dec 2030 … 29 Feb 2032): a scenario equals the portfolio source recomputed with the dates changed in the database,
/// never changes the live rows, ignores a move on a record off the viewer's roadmap exactly like a made-up id, and lands each
/// move inside the months on a working day of the project's own calendar.
/// </summary>
public class RoadmapScenarioTests : PortfolioTestData
{
    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static string Json(object data) => JsonSerializer.Serialize(data, data.GetType(), ApiJson);

    private static DateOnly D(int month, int day, int year = 2031) => new(year, month, day);

    private static readonly PortfolioPeriod Months = new(new DateOnly(2030, 12, 1), new DateOnly(2032, 2, 29));

    private Guid M(string code) => Milestones[code];

    private static RoadmapScenarioRules.Move End(Guid project, DateOnly day) => new(project, null, day);
    private static RoadmapScenarioRules.Move Due(Guid milestone, DateOnly day) => new(null, milestone, day);

    private Task<PortfolioData> LiveAsync() => ComputeAsync(Exec, chosen: Office);

    private Task<Dictionary<Guid, ResolvedWorkCalendar>> CalendarsOfAsync(PortfolioData data) => As(Exec, async () =>
    {
        var calendars = new Dictionary<Guid, ResolvedWorkCalendar>();
        foreach (var ws in data.Projects.Select(p => p.WorkspaceId).Distinct())
            calendars[ws] = await Calendars().GetForWorkspaceAsync(ws);
        return calendars;
    });

    private async Task<PortfolioScenario.Outcome> ApplyAsync(PortfolioData live, params RoadmapScenarioRules.Move[] moves) =>
        PortfolioScenario.Apply(live, moves, await CalendarsOfAsync(live), Months);

    private void Change(Action change)
    {
        change();
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    private static DateTime Utc(DateOnly day) => day.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    // ── The moves of the equivalence test ─────────────────────────────────────

    private RoadmapScenarioRules.Move[] Moves() =>
    [
        End(P("PF-01"), D(3, 14)),     // Red (past its end) → a later end
        End(P("PF-06"), D(3, 19)),     // SubB's holiday: lands on Tuesday 18 March (its own calendar)
        Due(M("PF04-M2"), D(3, 21)),   // gate + key: start moves 10 working days with it (10 → 24 Feb)
        Due(M("PF14-M1"), D(3, 12)),   // key: earlier by 7 working days (start 10 Mar → 27 Feb)
        Due(M("PF02-M1"), D(2, 11)),   // key: yesterday → overdue (late), PF-02 at risk
    ];

    /// <summary>Moves on records that are not on Exec's roadmap: hidden, Completed, General, Cancelled, plain, made up.</summary>
    private RoadmapScenarioRules.Move[] Ignored() =>
    [
        End(P("PF-12"), D(3, 14)),          // private workspace Exec is not in
        Due(M("PF12-M1"), D(3, 14)),        // its gate
        End(P("PF-13"), D(3, 14)),          // deleted
        Due(M("PF13-M1"), D(3, 14)),
        End(P("PF-08"), D(3, 14)),          // Completed: not on the roadmap
        End(P("PF-09"), D(9, 1)),           // Draft
        End(P("PF-11"), D(3, 14)),          // outside the office
        Due(M("PF04-M3"), D(3, 14)),        // the General milestone
        Due(M("PF04-M4"), D(3, 14)),        // Cancelled
        Due(M("PF02-M2"), D(3, 14)),        // neither gate nor key
        End(Guid.NewGuid(), D(3, 14)),      // made up
        Due(Guid.NewGuid(), D(3, 14)),
    ];

    [Fact]
    public async Task A_scenario_equals_the_portfolio_source_recomputed_with_the_dates_changed_in_the_database()
    {
        var live = await LiveAsync();
        var outcome = await ApplyAsync(live, Moves());

        outcome.Applied.Should().Equal(
            new PortfolioScenario.AppliedMove(P("PF-01"), null, D(3, 14), null),
            new PortfolioScenario.AppliedMove(P("PF-06"), null, D(3, 18), null),
            new PortfolioScenario.AppliedMove(null, M("PF04-M2"), D(3, 21), D(2, 24)),
            new PortfolioScenario.AppliedMove(null, M("PF14-M1"), D(3, 12), D(2, 27)),
            new PortfolioScenario.AppliedMove(null, M("PF02-M1"), D(2, 11), D(1, 15)));

        // The same dates written to the database, and the source asked again.
        Change(() =>
        {
            foreach (var a in outcome.Applied)
            {
                if (a.ProjectId is { } p)
                    Db.Projects.IgnoreQueryFilters().Single(x => x.Id == p).PlannedEndDate = Utc(a.NewDate);
                else
                {
                    var m = Db.Milestones.IgnoreQueryFilters().Single(x => x.Id == a.MilestoneId);
                    (m.PlannedStartDate, m.PlannedDueDate) = (Utc(a.NewStartDate!.Value), Utc(a.NewDate));
                }
            }
        });
        var expected = await LiveAsync();

        outcome.Data.Projects.Select(p => p.Id).Should().BeEquivalentTo(expected.Projects.Select(p => p.Id));
        var expectedProjects = expected.Projects.ToDictionary(p => p.Id);
        foreach (var row in outcome.Data.Projects)
            Json(row).Should().Be(Json(expectedProjects[row.Id]), row.Code);
        var expectedMilestones = expected.Milestones.ToDictionary(m => m.Id);
        outcome.Data.Milestones.Select(m => m.Id).Should().BeEquivalentTo(expectedMilestones.Keys);
        foreach (var m in outcome.Data.Milestones)
            Json(m).Should().Be(Json(expectedMilestones[m.Id]), m.Code);

        // And the scenario does change what it should.
        var before = live.Projects.ToDictionary(p => p.Id);
        var after = outcome.Data.Projects.ToDictionary(p => p.Id);
        (before[P("PF-01")].Health, after[P("PF-01")].Health).Should().Be((ProjectRules.HealthDelayed, ProjectRules.HealthAtRisk),
            "past its end live; with its end after today only its overdue work counts");
        after[P("PF-01")].VarianceWorkingDays.Should().BeGreaterThan(before[P("PF-01")].VarianceWorkingDays!.Value);
        (before[P("PF-02")].MilestonesLate, after[P("PF-02")].MilestonesLate).Should().Be((0, 1), "PF02-M1 is due yesterday in the scenario");
        after[P("PF-02")].Health.Should().Be(ProjectRules.HealthAtRisk);
    }

    [Fact]
    public async Task The_live_rows_are_never_changed_and_untouched_rows_are_the_same_objects()
    {
        var live = await LiveAsync();
        var text = Json(live);
        var projects = live.Projects.ToList();
        var milestones = live.Milestones.ToList();

        var outcome = await ApplyAsync(live, Moves());

        Json(live).Should().Be(text, "the live row set is never written to");
        live.Projects.Should().Equal(projects, ReferenceEquals);
        live.Milestones.Should().Equal(milestones, ReferenceEquals);
        outcome.Data.Should().NotBeSameAs(live);
        var touched = new HashSet<Guid> { P("PF-01"), P("PF-06"), P("PF-04"), P("PF-14"), P("PF-02") };
        foreach (var (row, i) in outcome.Data.Projects.Select((r, i) => (r, i)))
        {
            if (touched.Contains(row.Id)) row.Should().NotBeSameAs(projects[i], row.Code);
            else row.Should().BeSameAs(projects[i], row.Code);
        }
        outcome.Data.Projects.Select(p => p.Id).Should().Equal(projects.Select(p => p.Id), "the live order is kept");
        outcome.Data.Departments.Should().BeSameAs(live.Departments, "the roll-up keeps the live figures");
    }

    [Fact]
    public async Task A_move_off_the_viewers_roadmap_is_ignored_exactly_like_a_made_up_id()
    {
        var live = await LiveAsync();

        var none = await ApplyAsync(live, Ignored());
        none.Applied.Should().BeEmpty();
        none.Data.Should().BeSameAs(live, "nothing taken: the live set itself");

        var mixed = await ApplyAsync(live, [.. Ignored().Take(6), .. Moves(), .. Ignored().Skip(6)]);
        var clean = await ApplyAsync(live, Moves());
        Json(mixed.Data).Should().Be(Json(clean.Data));
        mixed.Applied.Should().Equal(clean.Applied);

        var hidden = await ApplyAsync(live, End(P("PF-12"), D(3, 14)), Due(M("PF12-M1"), D(3, 14)));
        var madeUp = await ApplyAsync(live, End(Guid.NewGuid(), D(3, 14)), Due(Guid.NewGuid(), D(3, 14)));
        Json(hidden.Data).Should().Be(Json(madeUp.Data));
        hidden.Applied.Should().BeEmpty();
    }

    [Fact]
    public async Task A_move_lands_inside_the_months_on_a_working_day_and_an_end_never_before_its_start()
    {
        var live = await LiveAsync();

        (await ApplyAsync(live, End(P("PF-01"), new DateOnly(2029, 1, 1)))).Applied.Single().NewDate
            .Should().Be(D(1, 6), "not before its planned start (Monday 6 January)");
        (await ApplyAsync(live, End(P("PF-01"), new DateOnly(2040, 1, 1)))).Applied.Single().NewDate
            .Should().Be(new DateOnly(2032, 2, 27), "the last working day of the months (29 Feb 2032 is a Sunday)");
        (await ApplyAsync(live, Due(M("PF04-M2"), new DateOnly(2020, 1, 1)))).Applied.Single().NewDate
            .Should().Be(new DateOnly(2030, 12, 2), "the months start on Sunday 1 Dec 2030: the first working day after it");
        (await ApplyAsync(live, End(P("PF-01"), D(2, 15)))).Applied.Single().NewDate
            .Should().Be(D(2, 14), "a Saturday lands on the Friday before");
        (await ApplyAsync(live, End(P("PF-06"), SubBHoliday))).Applied.Single().NewDate
            .Should().Be(D(3, 18), "SubB's holiday, on its own calendar");
        (await ApplyAsync(live, End(P("PF-03"), SubBHoliday.AddDays(-7)))).Applied.Single().NewDate
            .Should().Be(SubBHoliday.AddDays(-7), "the week before is a working day");
        (await ApplyAsync(live, End(P("PF-01"), D(2, 7)))).Applied.Should().BeEmpty("its own planned end: no move");
    }

    [Fact]
    public async Task A_projects_RAG_follows_its_scenario_end()
    {
        var live = await LiveAsync();
        live.Projects.Single(p => p.Code == "PF-02").Rag.Should().Be(PortfolioRules.RagAmber);
        var row = (await ApplyAsync(live, End(P("PF-02"), D(3, 14)))).Data.Projects.Single(p => p.Code == "PF-02");
        (row.Rag, row.VarianceWorkingDays, row.PlannedEndDate).Should().Be((PortfolioRules.RagGreen, 0, Utc(D(3, 14))),
            "back on its baseline end");
    }

    // ── The providers ────────────────────────────────────────────────────────

    private IWidgetDataProvider Provider(string key) => key switch
    {
        "roadmap.gantt"         => new RoadmapGanttProvider(Calendars(), Options.Create(new PortfolioOptions())),
        "roadmap.load-by-month" => new RoadmapLoadByMonthProvider(Calendars(), Options.Create(new PortfolioOptions())),
        "roadmap.watch-list"    => new RoadmapWatchListProvider(Calendars(), Options.Create(new PortfolioOptions())),
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    private IWidgetSources Sources() =>
        new WidgetSourceFactory(Db, Mock.Of<IDashboardAnalyticsService>(), Access(), Mock.Of<IWorkspaceService>(),
                Mock.Of<IActionItemService>(), Mock.Of<ITagSchemaState>(), Options.Create(new StaffPerformanceOptions()), Source())
            .Create(null, null, new PortfolioInput(null, PortfolioOfficeChoice.Fixed(null, Office, [Office]),
                new PortfolioRequest(new PortfolioFilter(null, null, null, null), null)));

    private Task<T> Run<T>(string key, RoadmapScenario? scenario, string config = "{}") where T : class =>
        As(Exec, async () => (T)await Provider(key).GetDataAsync(new WidgetDataContext
        {
            Sources = Sources(), Settings = new WidgetSettingValues(WidgetCatalog.Find(key)!, config), Scenario = scenario,
        }, default));

    private static RoadmapScenario Scenario(params RoadmapScenarioRules.Move[] moves) => new(moves, 2, 12);

    [Fact]
    public async Task Without_a_scenario_each_roadmap_widget_answers_as_before_and_with_none_taken_the_same_figures()
    {
        foreach (var key in new[] { "roadmap.gantt", "roadmap.load-by-month", "roadmap.watch-list" })
        {
            var plain = Json(await Run<object>(key, null));
            plain.Should().NotContain("\"scenario\"", key);
            var empty = System.Text.Json.Nodes.JsonNode.Parse(Json(await Run<object>(key, Scenario())))!.AsObject();
            if (key == "roadmap.gantt")
            {
                empty["scenario"]!["applied"]!.AsArray().Should().BeEmpty();
                empty.Remove("scenario").Should().BeTrue();
            }
            empty.ToJsonString().Should().Be(System.Text.Json.Nodes.JsonNode.Parse(plain)!.ToJsonString(), key);
            Json(await Run<object>(key, Scenario(Ignored()))).Should().Be(Json(await Run<object>(key, Scenario())), key);
        }
    }

    [Fact]
    public async Task The_roadmap_draws_the_scenario_and_gives_the_calendars_the_moves_snap_to()
    {
        var live = await Run<RoadmapGanttData>("roadmap.gantt", null);
        var data = await Run<RoadmapGanttData>("roadmap.gantt", Scenario(Moves()));

        var rows = data.Groups.SelectMany(g => g.Rows).ToDictionary(r => r.Project.Id);
        rows[P("PF-01")].PlannedEndDate.Should().Be(Utc(D(3, 14)));
        rows[P("PF-06")].PlannedEndDate.Should().Be(Utc(D(3, 18)));
        rows[P("PF-04")].Milestones.Single(m => m.Id == M("PF04-M2")).PlannedDueDate.Should().Be(Utc(D(3, 21)));

        // The dependency PF04-M2 → PF14-M1 (slack 0 live) becomes a conflict when the gate moves after the key milestone starts.
        live.Dependencies.Single().IsConflict.Should().BeFalse();
        var dependency = data.Dependencies.Single();
        (dependency.Predecessor.Date, dependency.Successor.Date, dependency.IsConflict).Should().Be((D(3, 21), D(2, 27), true));

        data.Scenario!.Applied.Select(a => (a.ProjectId ?? a.MilestoneId, a.NewDate)).Should().Equal(
            (P("PF-01"), D(3, 14)), (P("PF-06"), D(3, 18)), (M("PF04-M2"), D(3, 21)), (M("PF14-M1"), D(3, 12)), (M("PF02-M1"), D(2, 11)));
        data.Scenario.Calendars.SelectMany(c => c.ProjectIds).Should().BeEquivalentTo(rows.Keys, "every row has its calendar");
        var business = data.Scenario.Calendars.Single(c => c.ProjectIds.Contains(P("PF-06")));
        business.ProjectIds.Should().BeEquivalentTo([P("PF-03"), P("PF-06")]);
        business.Calendar.CalendarId.Should().Be(BusinessCalendar);
        (business.Calendar.From, business.Calendar.To).Should().Be((Months.From, Months.To), "the roadmap's months");
        business.Calendar.Exceptions.Select(e => e.StartDate).Should().Equal(SubBHoliday);
    }

    [Fact]
    public async Task The_load_and_the_watch_list_count_the_scenarios_dates()
    {
        string A = UnitA.ToString();
        int Count(RoadmapLoadData load, DateOnly month) =>
            load.Rows.Single(r => r.Key == A).Cells.Single(c => c.Month == month).Count;

        var live = await Run<RoadmapLoadData>("roadmap.load-by-month", null);
        var moved = await Run<RoadmapLoadData>("roadmap.load-by-month", Scenario(Due(M("PF04-M2"), D(4, 4))));
        (Count(live, D(3, 1)), Count(live, D(4, 1))).Should().Be((1, 0), "PF04-M2 is due 7 March");
        (Count(moved, D(3, 1)), Count(moved, D(4, 1))).Should().Be((0, 1), "moved to 4 April");
        moved.Milestones.Single(m => m.Id == M("PF04-M2")).PlannedDueDate.Should().Be(Utc(D(4, 4)));

        const string tight = """{"rules":["tightDependency"]}""";
        var watch = await Run<RoadmapWatchListData>("roadmap.watch-list", null, tight);
        var conflict = await Run<RoadmapWatchListData>("roadmap.watch-list", Scenario(Due(M("PF04-M2"), D(3, 21))), tight);
        watch.Findings.Single().Severity.Should().NotBe("high", "slack 0 live");
        var finding = conflict.Findings.Single();
        (finding.Severity, finding.Dependency!.IsConflict).Should().Be(("high", true));
    }

    // ── The rules ────────────────────────────────────────────────────────────

    [Fact]
    public void A_request_is_checked_before_anything_is_computed()
    {
        var p = Guid.NewGuid();
        var m = Guid.NewGuid();
        RoadmapScenarioRules.Validate(null).Should().BeEmpty();
        RoadmapScenarioRules.Validate([(p, null, D(3, 3)), (null, m, D(3, 4))]).Should().Equal(
            new RoadmapScenarioRules.Move(p, null, D(3, 3)), new RoadmapScenarioRules.Move(null, m, D(3, 4)));

        void Refused(string message, params (Guid?, Guid?, DateOnly?)[] moves) =>
            FluentActions.Invoking(() => RoadmapScenarioRules.Validate(moves))
                .Should().Throw<RoadmapScenarioRequestException>().WithMessage(message);

        Refused(RoadmapScenarioRules.OneRecordMessage, (p, m, D(3, 3)));
        Refused(RoadmapScenarioRules.OneRecordMessage, (null, null, D(3, 3)));
        Refused(RoadmapScenarioRules.NewDateMessage, (p, null, null));
        Refused(RoadmapScenarioRules.DuplicateMessage, (p, null, D(3, 3)), (p, null, D(3, 4)));
        Refused(RoadmapScenarioRules.DuplicateMessage, (null, m, D(3, 3)), (null, m, D(3, 4)));
        RoadmapScenarioRules.Validate([(p, null, D(3, 3)), (null, p, D(3, 4))]).Should().HaveCount(2,
            "a project and a milestone are told apart by the field, not by the id");

        var most = Enumerable.Range(0, RoadmapScenarioRules.MaxMoves).Select(_ => ((Guid?)Guid.NewGuid(), (Guid?)null, (DateOnly?)D(3, 3))).ToList();
        RoadmapScenarioRules.Validate(most).Should().HaveCount(200);
        most.Add((Guid.NewGuid(), null, D(3, 3)));
        FluentActions.Invoking(() => RoadmapScenarioRules.Validate(most))
            .Should().Throw<RoadmapScenarioRequestException>().WithMessage(RoadmapScenarioRules.TooManyMessage);
    }

    [Fact]
    public void A_move_is_placed_on_the_nearest_working_day_inside_its_bounds()
    {
        static bool Weekday(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
        RoadmapScenarioRules.Place(D(2, 12), D(1, 1), D(3, 31), Weekday).Should().Be(D(2, 12));
        RoadmapScenarioRules.Place(D(2, 16), D(1, 1), D(3, 31), Weekday).Should().Be(D(2, 14), "Sunday → the Friday before");
        RoadmapScenarioRules.Place(D(2, 15), D(2, 15), D(3, 31), Weekday).Should().Be(D(2, 17), "nothing before inside: the Monday after");
        RoadmapScenarioRules.Place(D(1, 1, 2020), D(2, 3), D(3, 31), Weekday).Should().Be(D(2, 3));
        RoadmapScenarioRules.Place(D(1, 1, 2040), D(2, 3), D(3, 29), Weekday).Should().Be(D(3, 28));
        RoadmapScenarioRules.Place(D(2, 15), D(2, 15), D(2, 16), Weekday).Should().BeNull("a weekend holds no working day");
        RoadmapScenarioRules.Place(D(2, 12), D(3, 1), D(2, 1), Weekday).Should().BeNull("no bounds");
    }

    [Fact]
    public void A_milestone_start_moves_by_the_working_days_between_its_old_and_new_due_days()
    {
        static bool Weekday(DateOnly d) => d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
        RoadmapScenarioRules.SignedWorkingDays(Weekday, D(3, 7), D(3, 21)).Should().Be(10);
        RoadmapScenarioRules.SignedWorkingDays(Weekday, D(3, 21), D(3, 12)).Should().Be(-7);
        RoadmapScenarioRules.SignedWorkingDays(Weekday, D(3, 7), D(3, 7)).Should().Be(0);
        RoadmapScenarioRules.SignedWorkingDays(Weekday, D(3, 8), D(3, 10)).Should().Be(1, "from a Saturday to the Monday");
        RoadmapScenarioRules.SignedWorkingDays(Weekday, D(3, 10), D(3, 7)).Should().Be(-1);
    }
}
