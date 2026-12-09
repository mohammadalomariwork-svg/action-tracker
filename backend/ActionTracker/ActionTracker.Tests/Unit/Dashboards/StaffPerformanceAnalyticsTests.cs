using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Services;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.DTOs;
using ActionTracker.Application.Features.Dashboard.Services;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Tests.Unit.Tags;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-5 — <c>GetStaffPerformanceAsync</c> on hand-built items: on time, late, on the due day,
/// before the reliable day, without an actual end, Deferred, Cancelled, a shared assignment, outside the
/// period, outside the caller's workspaces. Every figure equals the rows of the action-item list under the
/// same scope with the measure's predicate (what the drill-down route runs).
/// </summary>
public class StaffPerformanceAnalyticsTests : IDisposable
{
    private const string Alice = "u-alice", Bob = "u-bob", Carol = "u-carol", Dan = "u-dan";
    private static readonly Guid Ws1 = Guid.NewGuid(), Ws2 = Guid.NewGuid();

    private readonly AppDbContext _db;
    private readonly Mock<IWorkspaceAccessResolver> _access = new();
    private readonly DashboardAnalyticsService _service;

    private static DateTime Today => DateTime.UtcNow.Date;
    private static DateTime Since => Today.AddDays(-12);   // actual ends judged from here on

    public StaffPerformanceAnalyticsTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var me = new Mock<ICurrentUserService>();
        me.SetupGet(c => c.UserId).Returns("u-viewer");
        _access.Setup(a => a.GetVisibleWorkspaceIdsAsync(It.IsAny<string>())).ReturnsAsync(new List<Guid> { Ws1 });
        _access.Setup(a => a.GetProjectRoleProjectIdsAsync(It.IsAny<string>())).ReturnsAsync(new List<Guid>());
        _service = new DashboardAnalyticsService(_db, me.Object, _access.Object, Mock.Of<IStrategicScopeService>(),
            Mock.Of<IWorkCalendarService>(), Mock.Of<ILogger<DashboardAnalyticsService>>());

        foreach (var (id, first) in new[] { (Alice, "Alice"), (Bob, "Bob"), (Carol, "Carol"), (Dan, "Dan") })
            _db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = $"{id}@t", FirstName = first, LastName = "T", IsActive = true });
        _db.Workspaces.AddRange(
            new Workspace { Id = Ws1, Title = "One", OrganizationUnit = "O", CreatedAt = DateTime.UtcNow },
            new Workspace { Id = Ws2, Title = "Two", OrganizationUnit = "O", CreatedAt = DateTime.UtcNow });

        Item(ActionStatus.Done, -10, -12, Alice);          // on time, the reliable day itself
        Item(ActionStatus.Done, -10, -10, Alice);          // on time, on the due day
        Item(ActionStatus.Done, -10, -7, Alice);           // 3 days late
        Item(ActionStatus.Done, -20, -13, Alice);          // the day before the reliable day: completed, not judged
        Item(ActionStatus.Done, -5, null, Alice);          // Done without an actual end
        Item(ActionStatus.Done, -200, -100, Alice);        // completed before the period
        Item(ActionStatus.Deferred, -3, null, Alice);
        Item(ActionStatus.Cancelled, -3, null, Alice);
        Item(ActionStatus.ToDo, -2, null, Alice);          // overdue 2 days, assigned in the period
        Item(ActionStatus.InProgress, 5, null, Alice);     // open, planned end after today
        Item(ActionStatus.Overdue, 3, null, Alice);        // flagged Overdue before its date
        Item(ActionStatus.Done, -10, -7, Alice, Bob);      // shared: 3 days late for each
        Item(ActionStatus.ToDo, -30, null, Bob);           // overdue 30 days
        Item(ActionStatus.Cancelled, -1, null, Carol);     // only outside every figure
        Item(ActionStatus.ToDo, -40, null, Dan, workspace: Ws2);          // outside the caller's workspaces
        Item(ActionStatus.Done, -10, -20, Alice, workspace: Ws2);         // ... also for Alice
        Item(ActionStatus.ToDo, -8, null);                 // nobody's
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private void Item(ActionStatus status, int dueInDays, int? endInDays, params string[] assignees) =>
        Item(status, dueInDays, endInDays, assignees, Ws1);

    private void Item(ActionStatus status, int dueInDays, int? endInDays, string assignee, Guid workspace) =>
        Item(status, dueInDays, endInDays, [assignee], workspace);

    private void Item(ActionStatus status, int dueInDays, int? endInDays, string[] assignees, Guid workspace)
    {
        var item = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-" + Guid.NewGuid().ToString("N")[..6], Title = $"{status} {dueInDays}",
            Description = "x", WorkspaceId = workspace, IsStandalone = true, Status = status, Priority = ActionPriority.Medium,
            DueDate = Today.AddDays(dueInDays).AddHours(9), CreatedAt = Today.AddDays(-300),
            ActualEndDate = endInDays is { } e ? Today.AddDays(e) : null,
        };
        foreach (var user in assignees) item.Assignees.Add(new ActionItemAssignee { ActionItemId = item.Id, UserId = user });
        _db.ActionItems.Add(item);
    }

    private Task<StaffPerformanceDto> FiguresAsync(int days = 90, DateTime? since = null) =>
        _service.GetStaffPerformanceAsync(null, days, since ?? Since, CancellationToken.None);

    [Fact]
    public async Task Each_measure_counts_exactly_the_hand_built_cases()
    {
        var d = await FiguresAsync();

        (d.PeriodDays, d.PeriodStart, d.PeriodEnd, d.ActualDatesReliableFrom).Should().Be((90, Today.AddDays(-89), Today, Since));
        d.People.Select(p => p.UserId).Should().Equal(Alice, Bob);   // Carol: only Cancelled; Dan: outside the scope

        var alice = d.People.Single(p => p.UserId == Alice);
        alice.UserName.Should().Be("Alice T");
        (alice.Assigned, alice.Completed, alice.OnTime, alice.Late, alice.NotJudged).Should().Be((7, 5, 2, 2, 1));
        (alice.OnTimeRate, alice.AvgDaysLate).Should().Be((50.0m, 3.0m));
        (alice.Overdue, alice.MaxDaysOverdue, alice.Open).Should().Be((2, 2, 3));

        var bob = d.People.Single(p => p.UserId == Bob);
        (bob.Assigned, bob.Completed, bob.OnTime, bob.Late, bob.NotJudged).Should().Be((2, 1, 0, 1, 0));
        (bob.OnTimeRate, bob.AvgDaysLate).Should().Be((0m, 3.0m));
        (bob.Overdue, bob.MaxDaysOverdue, bob.Open).Should().Be((1, 30, 1));

        (d.NotJudgedItems, d.NoActualEndItems).Should().Be((1, 1));
    }

    [Fact]
    public async Task Without_a_reliable_day_every_actual_end_is_judged()
    {
        var d = await _service.GetStaffPerformanceAsync(null, 90, null, CancellationToken.None);
        var alice = d.People.Single(p => p.UserId == Alice);
        (alice.Completed, alice.OnTime, alice.Late, alice.NotJudged).Should().Be((5, 2, 3, 0));   // 7 days late — judged now
        alice.AvgDaysLate.Should().Be(4.3m);   // (3 + 7 + 3) / 3
        d.NotJudgedItems.Should().Be(0);
        d.ActualDatesReliableFrom.Should().BeNull();
    }

    [Fact]
    public async Task The_period_moves_the_boundaries()
    {
        var alice = (await FiguresAsync(days: 11)).People.Single(p => p.UserId == Alice);   // from today − 10
        (alice.Assigned, alice.Completed).Should().Be((6, 3));   // due −20 out; ends −12 and −13 out
        (alice.Overdue, alice.Open).Should().Be((2, 3), "overdue and open are figures of today");

        var all = (await FiguresAsync(days: 730)).People.Single(p => p.UserId == Alice);
        (all.Assigned, all.Completed).Should().Be((8, 6));
    }

    [Fact]
    public async Task A_link_narrows_the_people_and_their_figures()
    {
        var d = await _service.GetStaffPerformanceAsync(new DashboardNarrowing([Ws2], []), 90, Since, CancellationToken.None);
        d.People.Should().BeEmpty("Ws2 is outside what the caller sees: a link only narrows");
    }

    [Fact]
    public async Task Every_figure_equals_the_rows_of_the_list_with_its_predicate()
    {
        var d = await FiguresAsync();
        var from = StaffPerformanceRules.PeriodStart(90, Today);
        var list = new ActionItemService(_db, Mock.Of<ILogger<ActionItemService>>(), Mock.Of<IEmailSender>(),
            Mock.Of<INotificationService>(), Options.Create(new AppSettings()), Mock.Of<IServiceScopeFactory>(),
            Mock.Of<IWorkCalendarService>(), TagTestHelpers.NewTagService(_db), Mock.Of<IOfficeScopeService>());

        async Task<int> Rows(string? assignee, string? measure, bool overdue = false, bool open = false)
        {
            var filter = new ActionItemFilterDto
            {
                AssigneeId = assignee ?? string.Empty, OverdueOnly = overdue ? true : null, OpenOnly = open ? true : null,
                VisibleWorkspaceIds = [Ws1], RoleProjectIds = [], PageSize = 1,
            };
            var also = measure is null ? null : StaffPerformanceRules.MeasurePredicate(measure, from, Today, Since);
            var total = (await list.GetAllAsync(filter, also, CancellationToken.None)).TotalCount;
            (await list.CountByStatusAsync(filter, also, CancellationToken.None)).Values.Sum().Should().Be(total);
            return total;
        }

        foreach (var p in d.People)
        {
            (await Rows(p.UserId, StaffPerformanceRules.Assigned)).Should().Be(p.Assigned);
            (await Rows(p.UserId, StaffPerformanceRules.Completed)).Should().Be(p.Completed);
            (await Rows(p.UserId, StaffPerformanceRules.OnTime)).Should().Be(p.OnTime);
            (await Rows(p.UserId, StaffPerformanceRules.Late)).Should().Be(p.Late);
            (await Rows(p.UserId, StaffPerformanceRules.NotJudged)).Should().Be(p.NotJudged);
            (await Rows(p.UserId, null, overdue: true)).Should().Be(p.Overdue);
            (await Rows(p.UserId, null, open: true)).Should().Be(p.Open);
        }
        (await Rows(null, StaffPerformanceRules.NotJudged)).Should().Be(d.NotJudgedItems);
        (await Rows(null, StaffPerformanceRules.NoActualEnd)).Should().Be(d.NoActualEndItems);
    }

    [Fact]
    public async Task The_status_sort_groups_by_status_and_pages_stably()
    {
        var list = new ActionItemService(_db, Mock.Of<ILogger<ActionItemService>>(), Mock.Of<IEmailSender>(),
            Mock.Of<INotificationService>(), Options.Create(new AppSettings()), Mock.Of<IServiceScopeFactory>(),
            Mock.Of<IWorkCalendarService>(), TagTestHelpers.NewTagService(_db), Mock.Of<IOfficeScopeService>());
        var rows = new List<ActionItemResponseDto>();
        for (var page = 1; ; page++)
        {
            var result = await list.GetAllAsync(new ActionItemFilterDto
            {
                AssigneeId = Alice, VisibleWorkspaceIds = [Ws1], RoleProjectIds = [], SortBy = "statusDue", PageSize = 4, PageNumber = page,
            }, CancellationToken.None);
            rows.AddRange(result.Items);
            if (rows.Count >= result.TotalCount) break;
        }
        rows.Select(r => r.Id).Should().OnlyHaveUniqueItems().And.HaveCount(12);
        rows.Select(r => r.StatusCode).Should().BeInAscendingOrder();
        foreach (var group in rows.GroupBy(r => r.StatusCode))
            group.Select(r => r.DueDate).Should().BeInAscendingOrder();
    }
}
