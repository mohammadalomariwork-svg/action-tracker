using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.DTOs;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Interfaces;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using ActionTracker.Application.Helpers;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 F-6 — how the portfolio reaches a widget: only a portfolio provider (<see cref="IPortfolioWidgetProvider"/>)
/// gets the portfolio input and its own pool of sources, so every other widget's sources are exactly what they were;
/// two portfolio widgets of one scope share one computation; the office comes from the dashboard's pin, else the chosen
/// workspace, else the only one the dashboard offers — over the covered scope, not the one narrowed to the choice.
/// </summary>
public class PortfolioPlumbingTests : PortfolioTestData
{
    /// <summary>A catalogue key served here by a test portfolio provider (no catalogue widget reads the portfolio before W-1).</summary>
    private const string PortfolioKey = "projects.portfolio";

    private sealed class TestPortfolioProvider : IPortfolioWidgetProvider
    {
        public string Key => PortfolioKey;

        public async Task<object> GetDataAsync(WidgetDataContext context, CancellationToken ct) =>
            await context.Sources.PortfolioDataAsync(null, ct);
    }

    private sealed class CountingSource(IPortfolioSource inner) : IPortfolioSource
    {
        public readonly List<(DashboardNarrowing? Covered, PortfolioPeriod? Period)> Asked = new();

        public Task<PortfolioData> ComputeAsync(
            DashboardNarrowing? covered, PortfolioOfficeChoice office, PortfolioPeriod? period, PortfolioFilter? filter,
            CancellationToken ct)
        {
            Asked.Add((covered, period));
            return inner.ComputeAsync(covered, office, period, filter, ct);
        }
    }

    private sealed class RecordingFactory(IWidgetSourceFactory inner) : IWidgetSourceFactory
    {
        public readonly List<(DashboardNarrowing? Narrowing, PortfolioInput? Portfolio)> Created = new();

        public IWidgetSources Create(DashboardNarrowing? narrowing, int? year, PortfolioInput? portfolio = null)
        {
            Created.Add((narrowing, portfolio));
            return inner.Create(narrowing, year, portfolio);
        }
    }

    private readonly Mock<IDashboardViewerService> _viewer = new();
    private readonly Mock<IDashboardAnalyticsService> _analytics = new();
    private readonly Guid _dashboard;
    private CountingSource _source = null!;
    private RecordingFactory _factory = null!;

    public PortfolioPlumbingTests()
    {
        _dashboard = Dashboard("TEST — Portfolio board");
        _analytics.Setup(a => a.GetProjectsAsync(It.IsAny<DashboardNarrowing?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new ProjectsDashboardDto());
    }

    private void Pin(Guid? office)
    {
        Db.Dashboards.Single(d => d.Id == _dashboard).OfficeWorkspaceId = office;
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    private static readonly DashboardDataScope NotLinked = new() { WorkspaceIds = null, IsLinked = false };

    private static ShownWidget Widget(string key, DashboardDataScope? scope = null, DashboardDataScope? covered = null) =>
        new() { Id = Guid.NewGuid(), WidgetKey = key, ConfigJson = "{}", Scope = scope ?? NotLinked, Covered = covered ?? NotLinked };

    private WidgetSourceFactory RealFactory(IPortfolioSource? portfolio) =>
        new(Db, _analytics.Object, Access(), Mock.Of<IWorkspaceService>(), Mock.Of<IActionItemService>(), Mock.Of<ITagSchemaState>(),
            Options.Create(new StaffPerformanceOptions()), portfolio);

    private WidgetDataService Service(IReadOnlyList<ShownWidget> widgets, params Guid[] offered)
    {
        _viewer.Setup(v => v.GetShownWidgetsAsync(_dashboard, It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid? widgetId, Guid? _, CancellationToken _) =>
                widgetId is { } id ? widgets.Where(w => w.Id == id).ToList() : widgets);
        _viewer.Setup(v => v.GetWorkspaceOptionsAsync(It.IsAny<IReadOnlyCollection<ShownWidget>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => offered.Select(id => new DashboardWorkspaceOptionDto { Id = id, Title = "Option" }).ToList());
        _source  = new CountingSource(Source());
        _factory = new RecordingFactory(RealFactory(_source));

        var providers = typeof(IWidgetDataProvider).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IWidgetDataProvider).IsAssignableFrom(t))
            .Select(t => (IWidgetDataProvider)Activator.CreateInstance(t)!)
            .Where(p => p.Key != PortfolioKey)
            .Append(new TestPortfolioProvider())
            .ToList();
        return new WidgetDataService(_viewer.Object, providers, _factory, Mock.Of<IActionItemService>(), Access(), Db,
            NullLogger<WidgetDataService>.Instance, Options.Create(new StaffPerformanceOptions()));
    }

    private static PortfolioData Portfolio(WidgetDataDto widget) => (PortfolioData)widget.Data!;

    [Fact]
    public async Task Two_portfolio_widgets_share_one_computation_and_the_other_widgets_sources_are_untouched()
    {
        Pin(Office);
        var service = Service([Widget(PortfolioKey), Widget("projects.stats"), Widget(PortfolioKey)], SubA, Office);

        var data = await As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031));

        data.Widgets.Should().OnlyContain(w => !w.Failed && w.Data != null);
        var portfolios = data.Widgets.Where(w => w.WidgetKey == PortfolioKey).Select(Portfolio).ToList();
        portfolios.Should().HaveCount(2).And.OnlyContain(p => p.State == PortfolioStates.Ready);
        portfolios[0].Should().BeSameAs(portfolios[1]);
        (portfolios[0].Office!.WorkspaceId, portfolios[0].Office!.IsPinned).Should().Be((Office, true));
        portfolios[0].Projects.Should().HaveCount(ExpectedForExec.Count);

        _source.Asked.Should().HaveCount(1);
        _factory.Created.Should().HaveCount(2);
        _factory.Created.Should().ContainSingle(c => c.Portfolio == null && c.Narrowing == null, "projects.stats: as before");
        _analytics.Verify(a => a.GetProjectsAsync(null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_dashboard_without_portfolio_widgets_never_reads_the_pin_or_computes_the_portfolio()
    {
        var service = Service([Widget("projects.stats"), Widget("projects.health")], Office);

        var data = await As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031));

        data.Widgets.Should().OnlyContain(w => !w.Failed);
        _source.Asked.Should().BeEmpty();
        _factory.Created.Should().ContainSingle().Which.Portfolio.Should().BeNull();
    }

    [Fact]
    public async Task Without_a_pin_several_offered_workspaces_ask_for_a_choice_and_one_is_the_office()
    {
        var several = await As(Exec, () => Service([Widget(PortfolioKey)], Office, SubA).GetDashboardDataAsync(_dashboard, 2031));
        var one     = await As(Exec, () => Service([Widget(PortfolioKey)], Office).GetDashboardDataAsync(_dashboard, 2031));

        Portfolio(several.Widgets.Single()).State.Should().Be(PortfolioStates.ChooseWorkspace);
        Portfolio(one.Widgets.Single()).Office!.WorkspaceId.Should().Be(Office);
    }

    [Fact]
    public async Task The_chosen_workspace_is_the_office_and_the_portfolio_reads_the_scope_it_narrows_nothing_of()
    {
        // As the viewer answers with a workspace chosen: Scope narrowed to it, Covered as without a choice.
        var chosenScope = new DashboardDataScope { WorkspaceIds = [SubA], IsLinked = true };
        var service = Service([Widget(PortfolioKey, chosenScope), Widget("projects.stats", chosenScope)], Office, SubA);

        var data = await As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031, SubA));

        var portfolio = Portfolio(data.Widgets.Single(w => w.WidgetKey == PortfolioKey));
        (portfolio.Office!.WorkspaceId, portfolio.Office.IsPinned).Should().Be((SubA, false));
        _source.Asked.Single().Covered.Should().BeNull();
        _factory.Created.Should().Contain(c => c.Portfolio == null && c.Narrowing != null && c.Narrowing.WorkspaceIds.SequenceEqual(new[] { SubA }));
    }

    [Fact]
    public async Task A_link_on_the_widget_reaches_the_portfolio_as_its_covered_scope()
    {
        var linked = new DashboardDataScope { WorkspaceIds = [SubA], IsLinked = true };
        Pin(Office);
        var service = Service([Widget(PortfolioKey, linked, linked)], Office);

        var data = await As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031));

        _source.Asked.Single().Covered!.WorkspaceIds.Should().Equal(SubA);
        Portfolio(data.Widgets.Single()).Projects.Select(p => p.Code).Should().Equal("PF-07", "PF-02", "PF-04");
    }

    [Fact]
    public async Task One_widgets_route_reads_the_pin_else_the_dashboards_offered_workspaces()
    {
        var widget = Widget(PortfolioKey);
        var offeredOnly = await As(Exec, () => Service([widget, Widget("projects.stats")], Office)
            .GetWidgetDataAsync(_dashboard, widget.Id, 2031));
        Pin(SubA);
        var pinned = await As(Exec, () => Service([widget, Widget("projects.stats")], Office)
            .GetWidgetDataAsync(_dashboard, widget.Id, 2031));

        (Portfolio(offeredOnly).Office!.WorkspaceId, Portfolio(offeredOnly).Office!.IsPinned).Should().Be((Office, false));
        (Portfolio(pinned).Office!.WorkspaceId, Portfolio(pinned).Office!.IsPinned).Should().Be((SubA, true));
    }

    [Fact]
    public async Task The_preview_route_passes_its_office_choice()
    {
        var service = Service([], Office);
        var shown = new[] { Widget(PortfolioKey) };

        var data = await As(Exec, () => service.GetDataAsync(shown, 2031, PortfolioOfficeChoice.Fixed(SubA, null, [])));
        var none = await As(Exec, () => service.GetDataAsync(shown, 2031));

        (Portfolio(data.Single()).Office!.WorkspaceId, Portfolio(data.Single()).Office!.IsPinned).Should().Be((SubA, true));
        Portfolio(none.Single()).State.Should().Be(PortfolioStates.NoWorkspace);
    }

    // ── The sources ──────────────────────────────────────────────────────────

    [Fact]
    public async Task The_sources_compute_the_portfolio_once_per_period()
    {
        var source = new CountingSource(Source());
        var sources = RealFactory(source).Create(null, null, new PortfolioInput(null, PortfolioOfficeChoice.Fixed(Office, null, [])));

        var first = await As(Exec, () => sources.PortfolioDataAsync(null, default));
        var again = await As(Exec, () => sources.PortfolioDataAsync(null, default));
        var march = await As(Exec, () => sources.PortfolioDataAsync(
            new PortfolioPeriod(new DateOnly(2031, 3, 1), new DateOnly(2031, 3, 31)), default));

        again.Should().BeSameAs(first);
        march.Should().NotBeSameAs(first);
        source.Asked.Should().HaveCount(2);
    }

    [Fact]
    public async Task Sources_without_the_portfolio_input_refuse_to_read_it()
    {
        var sources = RealFactory(new CountingSource(Source())).Create(null, null);

        var read = () => sources.PortfolioDataAsync(null, default);

        await read.Should().ThrowAsync<InvalidOperationException>().WithMessage("*portfolio widgets*");
    }
}
