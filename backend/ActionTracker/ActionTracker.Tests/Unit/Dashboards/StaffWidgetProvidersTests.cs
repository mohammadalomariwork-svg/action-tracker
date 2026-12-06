using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.DTOs;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Dashboards.Widgets.Providers;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-5 — what each staff widget takes from the shared source: who is listed, in which order,
/// with which period; the source itself is never changed. And the reliable-day setting's default and binding.
/// </summary>
public class StaffWidgetProvidersTests
{
    private static StaffMemberPerformanceDto P(string name, int onTime = 0, int late = 0, int overdue = 0, int? maxOverdue = null,
        int open = 0, int assigned = 0) => new()
    {
        UserId = "u-" + name.ToLowerInvariant(), UserName = name, OnTime = onTime, Late = late, Completed = onTime + late,
        OnTimeRate = StaffPerformanceRules.OnTimeRate(onTime, late), Overdue = overdue, MaxDaysOverdue = maxOverdue, Open = open,
        Assigned = assigned,
    };

    private static readonly StaffPerformanceDto Source = new()
    {
        PeriodDays = 30, NotJudgedItems = 2, NoActualEndItems = 1, ActualDatesReliableFrom = new DateTime(2026, 11, 24),
        People =
        [
            P("Ann", onTime: 1, late: 1, overdue: 1, maxOverdue: 4, open: 2),          // 50 %, 2 judged
            P("Ben", onTime: 3, late: 0, open: 5),                                     // 100 %, 3 judged
            P("Cat", onTime: 2, late: 2, overdue: 3, maxOverdue: 2, open: 3),          // 50 %, 4 judged
            P("Dan", overdue: 3, maxOverdue: 9, open: 3),                              // nothing judged
            P("Eve", onTime: 1, late: 0, open: 5),                                     // 100 %, 1 judged
            P("Fay", assigned: 2, open: 1),
        ],
    };

    private static (WidgetDataContext Context, Mock<IWidgetSources> Sources) Context(string key, string config = "{}")
    {
        var sources = new Mock<IWidgetSources>();
        sources.Setup(s => s.StaffPerformanceAsync(It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(Source);
        return (new WidgetDataContext { Sources = sources.Object, Settings = new WidgetSettingValues(WidgetCatalog.Find(key)!, config) }, sources);
    }

    [Fact]
    public async Task The_ranking_lists_people_with_a_judged_completion_highest_on_time_first_then_most_judged_then_name()
    {
        var (context, sources) = Context("staff.on-time-ranking", "{\"periodDays\":45}");
        var data = await new StaffOnTimeRankingProvider().GetAsync(context, default);

        data.People.Select(p => p.UserName).Should().Equal("Ben", "Eve", "Cat", "Ann");
        (data.PeriodDays, data.NotJudgedItems, data.NoActualEndItems, data.ActualDatesReliableFrom)
            .Should().Be((30, 2, 1, new DateTime(2026, 11, 24)), "the header is the source's");
        sources.Verify(s => s.StaffPerformanceAsync(45, It.IsAny<CancellationToken>()), Times.Once);
        Source.People.Should().HaveCount(6, "the shared source is not changed");
    }

    [Fact]
    public async Task The_overdue_list_is_people_with_overdue_items_most_first_then_the_oldest_then_name_on_the_default_period()
    {
        var (context, sources) = Context("staff.overdue-by-person");
        var data = await new StaffOverdueByPersonProvider().GetAsync(context, default);

        data.People.Select(p => p.UserName).Should().Equal("Dan", "Cat", "Ann");
        sources.Verify(s => s.StaffPerformanceAsync(StaffPerformanceRules.DefaultPeriodDays, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task The_scorecard_lists_everyone_most_overdue_first_then_largest_open_workload_then_name()
    {
        var (context, sources) = Context("staff.scorecard");
        var data = await new StaffScorecardProvider().GetAsync(context, default);

        data.People.Select(p => p.UserName).Should().Equal("Cat", "Dan", "Ann", "Ben", "Eve", "Fay");
        sources.Verify(s => s.StaffPerformanceAsync(90, It.IsAny<CancellationToken>()), Times.Once, "the setting's default");
    }

    [Fact]
    public void The_reliable_day_defaults_to_the_A1_migration_day_and_binds_from_its_section()
    {
        new StaffPerformanceOptions().ActualDatesReliableFrom.Should().Be(new DateTime(2026, 11, 24));
        StaffPerformanceOptions.Section.Should().Be("Dashboards:StaffPerformance");

        StaffPerformanceOptions Bound(Dictionary<string, string?> values)
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
            var services = new ServiceCollection();
            services.Configure<StaffPerformanceOptions>(configuration.GetSection(StaffPerformanceOptions.Section));
            return services.BuildServiceProvider().GetRequiredService<IOptions<StaffPerformanceOptions>>().Value;
        }

        Bound(new()).ActualDatesReliableFrom.Should().Be(new DateTime(2026, 11, 24), "missing = the default");
        Bound(new() { ["Dashboards:StaffPerformance:ActualDatesReliableFrom"] = "2027-01-15" })
            .ActualDatesReliableFrom.Should().Be(new DateTime(2027, 1, 15));
        Bound(new() { ["Dashboards:StaffPerformance:ActualDatesReliableFrom"] = "" })
            .ActualDatesReliableFrom.Should().Be(new DateTime(2026, 11, 24), "the binder keeps the default for an empty value");
    }
}
