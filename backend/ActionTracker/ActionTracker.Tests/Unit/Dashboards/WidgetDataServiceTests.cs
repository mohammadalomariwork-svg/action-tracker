using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.DTOs;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using ActionTracker.Application.Helpers;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-2: the batch route computes each source once per scope — however many widgets
/// read it — and a different scope (a widget link) or trend length gets its own computation.
/// </summary>
public class WidgetDataServiceTests
{
    private static readonly Guid DashboardId = Guid.NewGuid();
    private static readonly Guid LinkedWorkspace = Guid.NewGuid();

    private readonly Mock<IDashboardAnalyticsService> _analytics = new();
    private readonly Mock<IDashboardViewerService> _viewer = new();

    public WidgetDataServiceTests()
    {
        _analytics.Setup(a => a.GetActionItemsAsync(It.IsAny<DashboardNarrowing?>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new ActionItemsDashboardDto());
        _analytics.Setup(a => a.GetMyActionsAsync(It.IsAny<DashboardNarrowing?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MyActionsDashboardDto());
        _analytics.Setup(a => a.GetProjectsAsync(It.IsAny<DashboardNarrowing?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new ProjectsDashboardDto());
        _analytics.Setup(a => a.GetStrategyAsync(It.IsAny<int?>(), It.IsAny<DashboardNarrowing?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new StrategyDashboardDto());
    }

    private static readonly DashboardDataScope NoLink = new() { WorkspaceIds = null, IsLinked = false };
    private static readonly DashboardDataScope LinkedScope = new() { WorkspaceIds = [LinkedWorkspace], IsLinked = true };

    private static ShownWidget W(string key, DashboardDataScope? scope = null, string config = "{}") =>
        new() { Id = Guid.NewGuid(), WidgetKey = key, ConfigJson = config, Scope = scope ?? NoLink };

    private WidgetDataService Service(params ShownWidget[] widgets)
    {
        _viewer.Setup(v => v.GetShownWidgetsAsync(DashboardId, null, It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(widgets);
        _viewer.Setup(v => v.GetWorkspaceOptionsAsync(It.IsAny<IReadOnlyCollection<ShownWidget>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<DashboardWorkspaceOptionDto>());
        var providers = typeof(IWidgetDataProvider).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IWidgetDataProvider).IsAssignableFrom(t))
            .Select(t => (IWidgetDataProvider)Activator.CreateInstance(t)!)
            .ToList();
        var db = Mock.Of<IAppDbContext>();
        var factory = new WidgetSourceFactory(db, _analytics.Object, Mock.Of<IWorkspaceAccessResolver>(),
            Mock.Of<IWorkspaceService>(), Mock.Of<IActionItemService>(), Mock.Of<ITagSchemaState>(),
            Microsoft.Extensions.Options.Options.Create(new StaffPerformanceOptions()));
        return new WidgetDataService(_viewer.Object, providers, factory, Mock.Of<IActionItemService>(),
            Mock.Of<IWorkspaceAccessResolver>(), db, NullLogger<WidgetDataService>.Instance,
            Microsoft.Extensions.Options.Options.Create(new StaffPerformanceOptions()));
    }

    [Fact]
    public async Task Every_widget_of_one_scope_shares_one_computation_of_each_source()
    {
        var service = Service(
            W("actions.stats"), W("actions.summary"), W("actions.status"), W("actions.by-due"), W("actions.by-age"),
            W("actions.by-priority"), W("actions.by-workspace"), W("staff.team-activity"), W("staff.workload"),
            W("actions.created-vs-completed"),                                   // 8 weeks — the page's trend
            W("actions.my-actions"),
            W("projects.stats"), W("projects.health"), W("projects.milestones"), W("projects.attention"),
            W("strategy.stats"), W("strategy.plans"), W("strategy.kpis-weakest"));

        var data = await service.GetDashboardDataAsync(DashboardId, 2026);

        data.Widgets.Should().HaveCount(18).And.OnlyContain(w => w.Data != null && w.Note == null);
        _analytics.Verify(a => a.GetActionItemsAsync(null, 8, It.IsAny<CancellationToken>()), Times.Once);
        _analytics.Verify(a => a.GetMyActionsAsync(null, It.IsAny<CancellationToken>()), Times.Once);
        _analytics.Verify(a => a.GetProjectsAsync(null, It.IsAny<CancellationToken>()), Times.Once);
        _analytics.Verify(a => a.GetStrategyAsync(2026, null, It.IsAny<CancellationToken>()), Times.Once);
        _analytics.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task A_linked_widget_and_a_longer_trend_get_their_own_computation()
    {
        var service = Service(
            W("actions.stats"), W("actions.status"),
            W("actions.stats", LinkedScope), W("actions.by-due", LinkedScope),
            W("actions.created-vs-completed", config: """{"weeks":12}"""));

        await service.GetDashboardDataAsync(DashboardId, null);

        _analytics.Verify(a => a.GetActionItemsAsync(null, 8, It.IsAny<CancellationToken>()), Times.Once);
        _analytics.Verify(a => a.GetActionItemsAsync(null, 12, It.IsAny<CancellationToken>()), Times.Once);
        _analytics.Verify(a => a.GetActionItemsAsync(
            It.Is<DashboardNarrowing>(n => n != null && n.WorkspaceIds.SequenceEqual(new[] { LinkedWorkspace }) && n.ProjectIds.Count == 0),
            8, It.IsAny<CancellationToken>()), Times.Once);
        _analytics.VerifyNoOtherCalls();
    }

    /// <summary>WO-2026-11 D-5: every catalogue key has a provider; staff widgets of one period share one computation.</summary>
    [Fact]
    public async Task The_staff_widgets_share_one_computation_per_period_and_the_overdue_widget_reads_the_default_one()
    {
        _analytics.Setup(a => a.GetStaffPerformanceAsync(It.IsAny<DashboardNarrowing?>(), It.IsAny<int>(), It.IsAny<DateTime?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((DashboardNarrowing? _, int days, DateTime? since, CancellationToken _) =>
                new StaffPerformanceDto { PeriodDays = days, ActualDatesReliableFrom = since });
        var service = Service(
            W("staff.on-time-ranking"), W("staff.overdue-by-person"), W("staff.scorecard"),
            W("staff.scorecard", config: "{\"periodDays\":30}"));

        var data = await service.GetDashboardDataAsync(DashboardId, null);

        data.Widgets.Should().HaveCount(4).And.OnlyContain(w => w.Data != null && w.Note == null && !w.Failed);
        ((StaffPerformanceDto)data.Widgets[3].Data!).PeriodDays.Should().Be(30);
        var since = StaffPerformanceOptions.DefaultActualDatesReliableFrom;
        _analytics.Verify(a => a.GetStaffPerformanceAsync(null, 90, since, It.IsAny<CancellationToken>()), Times.Once);
        _analytics.Verify(a => a.GetStaffPerformanceAsync(null, 30, since, It.IsAny<CancellationToken>()), Times.Once);
        _analytics.VerifyNoOtherCalls();
    }

    [Fact]
    public void Every_catalogue_key_has_exactly_one_provider()
    {
        var keys = typeof(IWidgetDataProvider).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IWidgetDataProvider).IsAssignableFrom(t))
            .Select(t => ((IWidgetDataProvider)Activator.CreateInstance(t)!).Key)
            .ToList();
        keys.Should().OnlyHaveUniqueItems().And.BeEquivalentTo(WidgetCatalog.All.Select(d => d.Key));
    }

    /// <summary>WO-2026-11 D-3: one failing source marks its own widgets and nothing else, and is asked once.</summary>
    [Fact]
    public async Task A_failing_source_marks_its_widgets_failed_and_the_rest_of_the_dashboard_still_comes()
    {
        _analytics.Setup(a => a.GetProjectsAsync(It.IsAny<DashboardNarrowing?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TimeoutException("the projects query timed out"));
        var service = Service(W("actions.stats"), W("projects.stats"), W("projects.health"), W("actions.my-actions"));

        var data = await service.GetDashboardDataAsync(DashboardId, null);

        data.Widgets.Select(w => (w.WidgetKey, w.Failed, HasData: w.Data is not null)).Should().Equal(
            ("actions.stats", false, true), ("projects.stats", true, false),
            ("projects.health", true, false), ("actions.my-actions", false, true));
        _analytics.Verify(a => a.GetProjectsAsync(null, It.IsAny<CancellationToken>()), Times.Once,
            "the second widget must not wait for the same failure again");
    }

    [Fact]
    public async Task A_cancelled_request_is_not_reported_as_failed_widgets()
    {
        using var cancelled = new CancellationTokenSource();
        _analytics.Setup(a => a.GetProjectsAsync(It.IsAny<DashboardNarrowing?>(), It.IsAny<CancellationToken>()))
            .Returns(() => { cancelled.Cancel(); throw new OperationCanceledException(); });
        var service = Service(W("projects.stats"));

        var act = () => service.GetDashboardDataAsync(DashboardId, null, null, ct: cancelled.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task The_year_defaults_to_the_current_year()
    {
        var data = await Service(W("strategy.stats")).GetDashboardDataAsync(DashboardId, null);

        data.Year.Should().Be(DateTime.UtcNow.Year);
        _analytics.Verify(a => a.GetStrategyAsync(null, null, It.IsAny<CancellationToken>()), Times.Once);
    }
}
