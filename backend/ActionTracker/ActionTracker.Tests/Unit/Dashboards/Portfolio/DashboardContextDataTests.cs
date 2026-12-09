using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Serialization;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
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
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 F-8 — the dashboard context on the data routes (<see cref="WidgetDataService"/>): the context block only for a
/// dashboard that uses it, computed once and shared with the portfolio widgets; a required parameter that is missing or not
/// available leaves every widget uncomputed; unknown and hidden answered byte for byte alike; the other widgets ignore the
/// values; a malformed value is refused; a portfolio widget's drill-down lists exactly the rows its figure counted.
/// </summary>
public class DashboardContextDataTests : PortfolioTestData
{
    private const string PortfolioKey = "projects.portfolio";

    private sealed class TestPortfolioProvider : IPortfolioWidgetProvider
    {
        public string Key => PortfolioKey;

        public async Task<object> GetDataAsync(WidgetDataContext context, CancellationToken ct) =>
            await context.Sources.PortfolioDataAsync(null, ct);
    }

    private sealed class CountingSource(IPortfolioSource inner) : IPortfolioSource
    {
        public readonly List<PortfolioFilter?> Asked = new();

        public Task<PortfolioData> ComputeAsync(
            DashboardNarrowing? covered, PortfolioOfficeChoice office, PortfolioPeriod? period, PortfolioFilter? filter,
            CancellationToken ct)
        {
            Asked.Add(filter);
            return inner.ComputeAsync(covered, office, period, filter, ct);
        }
    }

    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly DashboardDataScope NotLinked = new() { WorkspaceIds = null, IsLinked = false };

    private readonly Mock<IDashboardViewerService> _viewer = new();
    private readonly Mock<IDashboardAnalyticsService> _analytics = new();
    private readonly Mock<IActionItemService> _actions = new();
    private readonly Guid _dashboard;
    private CountingSource _source = null!;
    private (ActionItemFilterDto Filter, Expression<Func<ActionItem, bool>>? Also)? _listed;

    public DashboardContextDataTests()
    {
        _dashboard = Dashboard("TEST — F-8 context");
        _analytics.Setup(a => a.GetProjectsAsync(It.IsAny<DashboardNarrowing?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new ProjectsDashboardDto());
        _actions.Setup(a => a.GetAllAsync(It.IsAny<ActionItemFilterDto>(), It.IsAny<Expression<Func<ActionItem, bool>>?>(), It.IsAny<CancellationToken>()))
            .Callback((ActionItemFilterDto f, Expression<Func<ActionItem, bool>>? also, CancellationToken _) => _listed = (f, also))
            .ReturnsAsync(new PagedResult<ActionItemResponseDto>());
        _actions.Setup(a => a.CountByStatusAsync(It.IsAny<ActionItemFilterDto>(), It.IsAny<Expression<Func<ActionItem, bool>>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<ActionStatus, int>());
        _actions.Setup(a => a.GetAllAsync(It.IsAny<ActionItemFilterDto>(), It.IsAny<CancellationToken>()))
            .Callback((ActionItemFilterDto f, CancellationToken _) => _listed = (f, null))
            .ReturnsAsync(new PagedResult<ActionItemResponseDto>());
    }

    private static ShownWidget Widget(string key, DashboardDataScope? scope = null) =>
        new() { Id = Guid.NewGuid(), WidgetKey = key, ConfigJson = "{}", Scope = scope ?? NotLinked, Covered = NotLinked };

    private static DashboardContextSettingsDto Settings(
        bool departments = true, DashboardParameter requires = DashboardParameter.None) => new()
    {
        FilterBar = new DashboardFilterBarDto { Departments = departments, ProjectType = true, Rag = true, Period = true },
        Requires = requires,
    };

    private WidgetDataService Service(IReadOnlyList<ShownWidget> widgets, DashboardContextSettingsDto? settings, params Guid[] offered)
    {
        _viewer.Setup(v => v.GetShownWidgetsAsync(_dashboard, It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid? widgetId, Guid? _, CancellationToken _) =>
                widgetId is { } id ? widgets.Where(w => w.Id == id).ToList() : widgets);
        _viewer.Setup(v => v.GetWorkspaceOptionsAsync(It.IsAny<IReadOnlyCollection<ShownWidget>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => offered.Select(id => new DashboardWorkspaceOptionDto { Id = id, Title = "Option" }).ToList());
        _viewer.Setup(v => v.GetContextSetupAsync(_dashboard, It.IsAny<CancellationToken>()))
            .ReturnsAsync(settings is null ? null : new DashboardContextSetup(settings, NotLinked));
        _source = new CountingSource(Source());

        var factory = new WidgetSourceFactory(Db, _analytics.Object, Access(), Mock.Of<IWorkspaceService>(), _actions.Object,
            Mock.Of<ITagSchemaState>(), Options.Create(new StaffPerformanceOptions()), _source);
        var providers = typeof(IWidgetDataProvider).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IWidgetDataProvider).IsAssignableFrom(t))
            .Select(t => (IWidgetDataProvider)Activator.CreateInstance(t)!)
            .Where(p => p.Key != PortfolioKey)
            .Append(new TestPortfolioProvider())
            .ToList();
        return new WidgetDataService(_viewer.Object, providers, factory, _actions.Object, Access(), Db,
            NullLogger<WidgetDataService>.Instance, Options.Create(new StaffPerformanceOptions()), _source, new FixedClock(Now));
    }

    private static DashboardContextQuery Q(
        string? dept = null, Guid? project = null, string? type = null, string? rag = null, string? period = null) =>
        new() { DepartmentId = dept, ProjectId = project, ProjectType = type, Rag = rag, Period = period };

    private static PortfolioData Portfolio(WidgetDataDto widget) => (PortfolioData)widget.Data!;

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, ApiJson);

    // ── Dashboards without the context ───────────────────────────────────────

    [Fact]
    public async Task A_dashboard_without_context_settings_answers_without_the_block_and_its_other_widgets_ignore_the_values()
    {
        var widgets = new[] { Widget("projects.stats"), Widget("projects.health") };

        var plain  = await As(Exec, () => Service(widgets, null, Office).GetDashboardDataAsync(_dashboard, 2031));
        var valued = await As(Exec, () => Service(widgets, null, Office).GetDashboardDataAsync(_dashboard, 2031, null,
            Q(UnitA.ToString(), P("PF-01"), "strategic", "red", "thisYear")));

        plain.Context.Should().BeNull();
        Json(valued).Should().Be(Json(plain));
        Json(plain).Should().NotContain("\"context\"");
        _source.Asked.Should().BeEmpty("nothing reads the portfolio");
    }

    [Fact]
    public async Task A_malformed_value_is_refused_after_the_dashboard_is_found()
    {
        var service = Service([Widget("projects.stats")], null, Office);

        await FluentActions.Awaiting(() => As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031, null, Q(rag: "Purple"))))
            .Should().ThrowAsync<DashboardContextRequestException>();
        await FluentActions.Awaiting(() => As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031, null, Q(period: "lastWeek"))))
            .Should().ThrowAsync<DashboardContextRequestException>();
        await FluentActions.Awaiting(() => As(Exec, () => service.GetWidgetDataAsync(_dashboard, Guid.NewGuid(), 2031, null, Q(type: "Both"))))
            .Should().ThrowAsync<InvalidOperationException>("an unknown widget is the viewer's 404, before the values are read");
    }

    // ── The context block ────────────────────────────────────────────────────

    [Fact]
    public async Task The_block_carries_the_tabs_the_period_data_as_of_and_the_office_and_shares_its_computation()
    {
        var service = Service([Widget(PortfolioKey), Widget("projects.stats")], Settings(), Office);

        var data = await As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031));

        var c = data.Context!;
        c.Departments.Select(d => (d.Key, d.Name, d.IsOther)).Should().Equal(
            (UnitA.ToString(), "Academic Affairs", false), (UnitB.ToString(), "Business Services", false), ("other", OfficeTitle, true));
        (c.Period, c.PeriodFrom, c.PeriodTo).Should().Be(("thisQuarter", new DateOnly(2031, 1, 1), new DateOnly(2031, 3, 31)));
        c.ComputedAt.Should().Be(Now);
        (c.OfficeState, c.Office!.WorkspaceId, c.Office.Title).Should().Be((PortfolioStates.Ready, Office, OfficeTitle));
        (c.DepartmentId, c.DepartmentUnavailable, c.ProjectId, c.ProjectUnavailable, c.Missing, c.Projects)
            .Should().Be(((string?)null, (bool?)null, (Guid?)null, (bool?)null, (DashboardParameter?)null, (List<PortfolioProjectOption>?)null));
        _source.Asked.Should().ContainSingle("the portfolio widget of the dashboard's own scope reads the context's computation");
        Portfolio(data.Widgets[0]).Projects.Should().HaveCount(ExpectedForExec.Count);
    }

    [Fact]
    public async Task The_values_narrow_the_portfolio_widgets_and_the_block_names_what_was_applied()
    {
        var service = Service([Widget(PortfolioKey), Widget("projects.stats")], Settings(), Office);

        var data = await As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031, null,
            Q(UnitA.ToString().ToUpperInvariant(), P("PF-04"), "OPERATIONAL", "green", "thisMonth")));

        var c = data.Context!;
        (c.DepartmentId, c.DepartmentName, c.ProjectId, c.ProjectCode, c.ProjectName, c.ProjectType, c.Rag)
            .Should().Be((UnitA.ToString(), "Academic Affairs", P("PF-04"), "PF-04", "TEST — Gate programme", "Operational", "Green"));
        (c.Period, c.PeriodFrom, c.PeriodTo).Should().Be(("thisMonth", new DateOnly(2031, 2, 1), new DateOnly(2031, 2, 28)));
        Portfolio(data.Widgets[0]).Projects.Select(p => p.Code).Should().Equal("PF-04");
        data.Widgets[1].Data.Should().NotBeNull();
        _analytics.Verify(a => a.GetProjectsAsync(null, It.IsAny<CancellationToken>()), Times.Once, "the other widgets ignore the values");
    }

    [Fact]
    public async Task An_unknown_and_a_hidden_department_or_project_are_answered_byte_for_byte_alike()
    {
        var service = Service([Widget(PortfolioKey), Widget("projects.stats")], Settings(), Office);
        Task<DashboardDataDto> Get(DashboardContextQuery q) => As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031, null, q));

        var campus  = await Get(Q(UnitC.ToString()));            // a child unit without a visible project
        var unknown = await Get(Q(Guid.NewGuid().ToString()));
        var vault   = await Get(Q(project: P("PF-12")));          // private, hidden from Exec
        var none    = await Get(Q(project: Guid.NewGuid()));

        Json(campus).Should().Be(Json(unknown));
        Json(vault).Should().Be(Json(none));
        campus.Context!.DepartmentUnavailable.Should().BeTrue();
        (campus.Context.DepartmentId, campus.Context.DepartmentName).Should().Be(((string?)null, (string?)null));
        vault.Context!.ProjectUnavailable.Should().BeTrue();
        (vault.Context.ProjectId, vault.Context.ProjectCode, vault.Context.ProjectName).Should().Be(((Guid?)null, (string?)null, (string?)null));
        Json(vault).Should().NotContain("Vault");
        Portfolio(vault.Widgets[0]).Projects.Should().BeEmpty();
    }

    // ── Required parameter ───────────────────────────────────────────────────

    [Fact]
    public async Task Without_its_required_department_no_widget_is_computed_and_the_tabs_are_the_picker()
    {
        var service = Service([Widget(PortfolioKey), Widget("projects.stats")], Settings(requires: DashboardParameter.Department), Office);

        var missing = await As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031));

        missing.Context!.Missing.Should().Be(DashboardParameter.Department);
        missing.Context.Departments.Should().HaveCount(3);
        missing.Widgets.Should().HaveCount(2).And.OnlyContain(w => w.Data == null && !w.Failed && w.Note == "Choose a department.");
        _analytics.Verify(a => a.GetProjectsAsync(It.IsAny<DashboardNarrowing?>(), It.IsAny<CancellationToken>()), Times.Never);
        _source.Asked.Should().ContainSingle("only the context was computed");
    }

    [Fact]
    public async Task An_unavailable_required_department_is_answered_like_a_missing_one_whatever_the_reason()
    {
        var service = Service([Widget(PortfolioKey)], Settings(requires: DashboardParameter.Department), Office);
        Task<DashboardDataDto> Get(string dept) => As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031, null, Q(dept)));

        var campus  = await Get(UnitC.ToString());
        var unknown = await Get(Guid.NewGuid().ToString());

        (campus.Context!.Missing, campus.Context.DepartmentUnavailable).Should().Be((DashboardParameter.Department, true));
        Json(campus).Should().Be(Json(unknown));
        campus.Widgets.Single().Note.Should().Be("Choose a department.");
    }

    [Fact]
    public async Task With_its_required_department_the_widgets_are_computed_for_it_and_other_counts_as_one()
    {
        var service = Service([Widget(PortfolioKey)], Settings(requires: DashboardParameter.Department), Office);

        var other = await As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031, null, Q("other")));

        (other.Context!.Missing, other.Context.DepartmentId, other.Context.DepartmentName).Should().Be(((DashboardParameter?)null, "other", OfficeTitle));
        Portfolio(other.Widgets.Single()).Projects.Select(p => p.Code).Should().Equal("PF-14", "PF-05");
    }

    [Fact]
    public async Task A_dashboard_that_requires_a_project_lists_the_picker_and_computes_once_one_is_chosen()
    {
        var service = Service([Widget(PortfolioKey)], Settings(requires: DashboardParameter.Project), Office);

        var missing = await As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031, null, Q(UnitB.ToString())));
        var chosen  = await As(Exec, () => service.GetDashboardDataAsync(_dashboard, 2031, null, Q(UnitB.ToString(), P("PF-06"))));

        missing.Context!.Missing.Should().Be(DashboardParameter.Project);
        missing.Context.Projects!.Select(p => p.Code).Should().Equal("PF-03", "PF-06", "PF-08", "PF-09", "PF-10");
        missing.Widgets.Single().Note.Should().Be("Choose a project.");
        chosen.Context!.Missing.Should().BeNull();
        Portfolio(chosen.Widgets.Single()).Projects.Select(p => p.Code).Should().Equal("PF-06");
    }

    [Fact]
    public async Task One_widgets_route_follows_the_required_parameter_too()
    {
        var widget = Widget(PortfolioKey);
        var stats = Widget("projects.stats");
        var service = Service([widget, stats], Settings(requires: DashboardParameter.Department), Office);

        var missing = await As(Exec, () => service.GetWidgetDataAsync(_dashboard, stats.Id, 2031));
        var given   = await As(Exec, () => service.GetWidgetDataAsync(_dashboard, widget.Id, 2031, null, Q(UnitA.ToString())));

        (missing.Data, missing.Note).Should().Be(((object?)null, "Choose a department."));
        Portfolio(given).Projects.Should().OnlyContain(p => p.DepartmentId == UnitA);
    }

    // ── Drill-down lists ─────────────────────────────────────────────────────

    private HashSet<string> Listed()
    {
        var rule = _listed!.Value.Also!.Compile();
        var names = Items.ToDictionary(kv => kv.Value, kv => kv.Key);
        return Db.ActionItems.IgnoreQueryFilters().AsNoTracking().ToList().Where(rule).Select(a => names[a.Id]).ToHashSet();
    }

    [Fact]
    public async Task A_portfolio_widgets_list_is_the_rows_its_figure_counted_and_its_workspace_is_the_office()
    {
        var widget = Widget(PortfolioKey);
        var service = Service([widget], Settings(), Office, SubA);

        await As(Exec, () => service.GetDrilldownItemsAsync(_dashboard, widget.Id, new ActionItemFilterDto { WorkspaceId = Office }, false,
            null, Q(UnitA.ToString())));

        _listed!.Value.Filter.WorkspaceId.Should().BeNull("the office is not an item filter");
        Listed().Should().BeEquivalentTo("i-01a", "i-01b", "i-04a", "i-04b", "i-04c", "i-s3");

        await As(Exec, () => service.GetDrilldownItemsAsync(_dashboard, widget.Id, new ActionItemFilterDto { WorkspaceId = Office }, false,
            null, Q("other")));
        Listed().Should().BeEquivalentTo("i-s1", "i-s4", "i-s6");

        await As(Exec, () => service.GetDrilldownStatusCountsAsync(_dashboard, widget.Id,
            new ActionItemFilterDto { WorkspaceId = Office, ProjectId = P("PF-04") }, false, null, Q(UnitA.ToString())));
        _actions.Verify(a => a.CountByStatusAsync(It.Is<ActionItemFilterDto>(f => f.WorkspaceId == null && f.ProjectId == P("PF-04")),
            It.Is<Expression<Func<ActionItem, bool>>?>(e => e != null), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_hidden_project_lists_nothing_like_an_unknown_one()
    {
        var widget = Widget(PortfolioKey);
        var service = Service([widget], Settings(), Office);

        await As(Exec, () => service.GetDrilldownItemsAsync(_dashboard, widget.Id, new ActionItemFilterDto { ProjectId = P("PF-12") }, false));
        var hidden = Listed();
        await As(Exec, () => service.GetDrilldownItemsAsync(_dashboard, widget.Id, new ActionItemFilterDto { ProjectId = Guid.NewGuid() }, false));

        hidden.Should().BeEmpty();
        Listed().Should().BeEmpty();
    }

    [Fact]
    public async Task Another_widgets_list_is_exactly_as_before_and_ignores_the_values()
    {
        var widget = Widget("projects.stats", new DashboardDataScope { WorkspaceIds = [SubA], IsLinked = true });
        var service = Service([widget], Settings(), Office, SubA);

        await As(Exec, () => service.GetDrilldownItemsAsync(_dashboard, widget.Id, new ActionItemFilterDto { WorkspaceId = SubA }, false,
            null, Q(UnitB.ToString(), null, "Strategic", "Red", "thisYear")));

        _listed!.Value.Filter.WorkspaceId.Should().Be(SubA);
        _listed.Value.Also.Should().BeNull();
        _listed.Value.Filter.VisibleWorkspaceIds.Should().Equal(SubA);
        _source.Asked.Should().BeEmpty();
    }
}
