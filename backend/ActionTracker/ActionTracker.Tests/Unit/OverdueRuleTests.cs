using ActionTracker.Application.Features.Dashboard.Interfaces;
using System.Globalization;
using System.Text;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Mappers;
using ActionTracker.Application.Features.ActionItems.Services;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Services;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Workflow.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Tests.Unit.Tags;
using CsvHelper;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ActionTracker.Tests.Unit;

/// <summary>
/// One overdue rule everywhere: <see cref="ActionItemRules"/> (Features/Dashboard/DashboardRules.cs)
/// — open (To Do, In Progress, In Review, Overdue) and either flagged Overdue or past its planned
/// end by date. A Done, Deferred or Cancelled item is never overdue, and no item is overdue on its
/// due day. Covered here: the response's <c>isOpen</c> / <c>isOverdue</c>, the overdue job,
/// PATCH /status, the My Actions card, the /management and Reports figures and the at-risk list.
/// Also the server CSV export, which writes formula-like cells as text.
/// </summary>
public class OverdueRuleTests : IDisposable
{
    private const string Me    = "user-me";
    private const string Other = "user-other";

    private static readonly DateTime Today = DateTime.UtcNow.Date;

    private readonly AppDbContext _db;
    private readonly WorkCalendarService _calendars;
    private Guid? _workspaceId;
    private Guid? _projectId;

    public OverdueRuleTests()
    {
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var access = new Mock<IWorkspaceAccessResolver>();
        access.Setup(r => r.GetVisibleWorkspaceIdsAsync(It.IsAny<string>())).ReturnsAsync((List<Guid>?)null);
        _calendars = new WorkCalendarService(_db, access.Object, new WorkCalendarCache(), NullLogger<WorkCalendarService>.Instance);
    }

    public void Dispose() => _db.Dispose();

    // ── Helpers ───────────────────────────────────────────────────────────────

    private ActionItemService NewService()
    {
        var provider = new Mock<IServiceProvider>();
        provider.Setup(p => p.GetService(typeof(IActionItemWorkflowService))).Returns(Mock.Of<IActionItemWorkflowService>());
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
        var factory = new Mock<IServiceScopeFactory>();
        factory.Setup(f => f.CreateScope()).Returns(scope.Object);
        return new ActionItemService(_db, NullLogger<ActionItemService>.Instance, Mock.Of<IEmailSender>(),
            Mock.Of<INotificationService>(), Options.Create(new AppSettings { FrontendBaseUrl = "https://localhost:4200" }),
            factory.Object, _calendars, TagTestHelpers.NewTagService(_db), Mock.Of<IOfficeScopeService>());
    }

    private DashboardService NewDashboardService() => new(_db, NullLogger<DashboardService>.Instance);

    private async Task<ActionItem> AddAsync(
        ActionStatus status, int dueInDays, string assignee = Me, bool deleted = false, string? title = null)
    {
        if (_workspaceId is null)
        {
            var ws = new Workspace { Id = Guid.NewGuid(), Title = "Workspace", OrganizationUnit = "Org", CreatedAt = DateTime.UtcNow };
            _db.Workspaces.Add(ws);
            _db.Users.AddRange(
                new ApplicationUser { Id = Me,    UserName = "me@x",    Email = "me@x",    FirstName = "Mona", LastName = "Me",    IsActive = true },
                new ApplicationUser { Id = Other, UserName = "other@x", Email = "other@x", FirstName = "Omar", LastName = "Other", IsActive = true });
            // Project items: PATCH /status applies a Deferred / Cancelled / Done request at once
            // (a standalone item raises a status-change request instead).
            var project = new Project
            {
                Id = Guid.NewGuid(), ProjectCode = "PRJ-OD", Name = "Active project", WorkspaceId = ws.Id,
                ProjectType = ProjectType.Operational, Status = ProjectStatus.Active, Priority = ActionPriority.Medium,
                ProjectManagerUserId = Me, PlannedStartDate = Today.AddDays(-60), PlannedEndDate = Today.AddDays(60),
                Currency = "AED", CreatedBy = Me, CreatedAt = DateTime.UtcNow,
            };
            _db.Projects.Add(project);
            _workspaceId = ws.Id;
            _projectId = project.Id;
        }

        var item = new ActionItem
        {
            Id          = Guid.NewGuid(),
            ActionId    = "ACT-" + Guid.NewGuid().ToString("N")[..5],
            Title       = title ?? $"{status} {dueInDays:+0;-0;0}d",
            Description = "",
            WorkspaceId = _workspaceId.Value,
            ProjectId   = _projectId,
            IsStandalone = false,
            Status      = status,
            Priority    = ActionPriority.Medium,
            DueDate     = Today.AddDays(dueInDays),
            Progress    = status == ActionStatus.Done ? 100 : 0,
            IsDeleted   = deleted,
            CreatedByUserId = Me,
            CreatedAt   = DateTime.UtcNow.AddDays(-30),
        };
        item.Assignees.Add(new ActionItemAssignee { ActionItemId = item.Id, UserId = assignee });
        _db.ActionItems.Add(item);
        await _db.SaveChangesAsync();
        return item;
    }

    private async Task<ActionStatus> StoredStatusAsync(Guid id)
    {
        _db.ChangeTracker.Clear();
        return (await _db.ActionItems.IgnoreQueryFilters().FirstAsync(a => a.Id == id)).Status;
    }

    /// <summary>
    /// Mine: 3 overdue (To Do yesterday, In Review last week, flagged Overdue due in 3 days);
    /// not overdue: In Progress due today, To Do in 5 days, Deferred last week, Cancelled
    /// yesterday, Done yesterday, a deleted To Do yesterday. Someone else's: 1 overdue (To Do yesterday).
    /// </summary>
    private async Task SeedWorldAsync()
    {
        await AddAsync(ActionStatus.ToDo,       -1);
        await AddAsync(ActionStatus.InReview,   -7);
        await AddAsync(ActionStatus.Overdue,     3);
        await AddAsync(ActionStatus.InProgress,  0);
        await AddAsync(ActionStatus.ToDo,        5);
        await AddAsync(ActionStatus.Deferred,   -7);
        await AddAsync(ActionStatus.Cancelled,  -1);
        await AddAsync(ActionStatus.Done,       -1);
        await AddAsync(ActionStatus.ToDo,       -1, deleted: true);
        await AddAsync(ActionStatus.ToDo,       -1, assignee: Other);
    }

    // ── The response: isOpen and isOverdue ────────────────────────────────────

    [Theory]
    [InlineData(ActionStatus.ToDo,       -1, true)]
    [InlineData(ActionStatus.InProgress, -7, true)]
    [InlineData(ActionStatus.InReview,   -1, true)]
    [InlineData(ActionStatus.Overdue,     3, true)]    // flagged Overdue counts before its planned end
    [InlineData(ActionStatus.ToDo,        0, false)]   // not on its due day
    [InlineData(ActionStatus.InProgress,  0, false)]
    [InlineData(ActionStatus.InReview,    1, false)]
    [InlineData(ActionStatus.Deferred,   -7, false)]
    [InlineData(ActionStatus.Cancelled,  -1, false)]
    [InlineData(ActionStatus.Done,       -1, false)]
    public void Response_IsOverdue_IsTheDashboardsRule(ActionStatus status, int dueInDays, bool expected)
    {
        var dto = new ActionItemResponseDto { Status = status, DueDate = Today.AddDays(dueInDays) };

        dto.IsOverdue.Should().Be(expected);
        dto.IsOverdue.Should().Be(ActionItemRules.IsOverdue(status, dto.DueDate, Today));
        dto.DaysUntilDue.Should().Be(dueInDays);
    }

    [Theory]
    [InlineData(ActionStatus.ToDo, true)]
    [InlineData(ActionStatus.InProgress, true)]
    [InlineData(ActionStatus.InReview, true)]
    [InlineData(ActionStatus.Overdue, true)]
    [InlineData(ActionStatus.Done, false)]
    [InlineData(ActionStatus.Deferred, false)]
    [InlineData(ActionStatus.Cancelled, false)]
    public void Response_IsOpen_IsTheDashboardsRule(ActionStatus status, bool expected)
    {
        var dto = new ActionItemResponseDto { Status = status, DueDate = Today.AddDays(-3) };

        dto.IsOpen.Should().Be(expected);
        dto.IsOpen.Should().Be(ActionItemRules.IsOpen(status));
    }

    // ── The overdue job ───────────────────────────────────────────────────────

    [Fact]
    public async Task ProcessOverdue_FlagsOnlyOpenItemsPastTheirPlannedEnd()
    {
        var toDoLate       = await AddAsync(ActionStatus.ToDo,       -1);
        var inProgressLate = await AddAsync(ActionStatus.InProgress, -7);
        var inReviewLate   = await AddAsync(ActionStatus.InReview,   -1);
        var dueToday       = await AddAsync(ActionStatus.ToDo,        0);
        var dueTomorrow    = await AddAsync(ActionStatus.InProgress,  1);
        var deferred       = await AddAsync(ActionStatus.Deferred,   -7);
        var cancelled      = await AddAsync(ActionStatus.Cancelled,  -1);
        var done           = await AddAsync(ActionStatus.Done,       -1);
        var flagged        = await AddAsync(ActionStatus.Overdue,     2);

        (await NewService().ProcessOverdueItemsAsync(default)).Should().Be(3);

        (await StoredStatusAsync(toDoLate.Id)).Should().Be(ActionStatus.Overdue);
        (await StoredStatusAsync(inProgressLate.Id)).Should().Be(ActionStatus.Overdue);
        (await StoredStatusAsync(inReviewLate.Id)).Should().Be(ActionStatus.Overdue);
        (await StoredStatusAsync(dueToday.Id)).Should().Be(ActionStatus.ToDo, "an item is not overdue on its due day");
        (await StoredStatusAsync(dueTomorrow.Id)).Should().Be(ActionStatus.InProgress);
        (await StoredStatusAsync(deferred.Id)).Should().Be(ActionStatus.Deferred, "a Deferred item is never overwritten");
        (await StoredStatusAsync(cancelled.Id)).Should().Be(ActionStatus.Cancelled, "a Cancelled item is never overwritten");
        (await StoredStatusAsync(done.Id)).Should().Be(ActionStatus.Done);
        (await StoredStatusAsync(flagged.Id)).Should().Be(ActionStatus.Overdue);
    }

    [Fact]
    public async Task ProcessOverdue_DoesNotChangeWhatTheDashboardsCountAsOverdue()
    {
        await SeedWorldAsync();
        var before = (await NewDashboardService().GetKpisAsync(default)).OverdueCount;

        await NewService().ProcessOverdueItemsAsync(default);

        (await NewDashboardService().GetKpisAsync(default)).OverdueCount.Should().Be(before);
    }

    // ── PATCH /status ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ActionStatus.ToDo,       ActionStatus.Deferred,   -7, ActionStatus.Deferred)]
    [InlineData(ActionStatus.InProgress, ActionStatus.Cancelled,  -1, ActionStatus.Cancelled)]
    [InlineData(ActionStatus.InProgress, ActionStatus.ToDo,       -1, ActionStatus.Overdue)]
    [InlineData(ActionStatus.ToDo,       ActionStatus.InProgress, -1, ActionStatus.Overdue)]
    [InlineData(ActionStatus.ToDo,       ActionStatus.InReview,   -7, ActionStatus.Overdue)]
    [InlineData(ActionStatus.ToDo,       ActionStatus.InProgress,  0, ActionStatus.InProgress)]   // due day
    [InlineData(ActionStatus.ToDo,       ActionStatus.InReview,    1, ActionStatus.InReview)]
    [InlineData(ActionStatus.InReview,   ActionStatus.Done,       -1, ActionStatus.Done)]
    public async Task UpdateStatus_StoresOverdueOnlyForAnOpenStatusPastThePlannedEnd(
        ActionStatus from, ActionStatus requested, int dueInDays, ActionStatus stored)
    {
        var item = await AddAsync(from, dueInDays);

        await NewService().UpdateStatusAsync(item.Id, requested, default);

        (await StoredStatusAsync(item.Id)).Should().Be(stored);
    }

    // ── Counts ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task MyStats_OverdueCount_EqualsTheItemsShownOverdue()
    {
        await SeedWorldAsync();

        var stats = await NewService().GetMyStatsAsync(Me, default);

        stats.OverdueCount.Should().Be(3);
        var mine = await _db.ActionItems.Include(a => a.Assignees)
            .Where(a => !a.IsDeleted && a.Assignees.Any(x => x.UserId == Me)).ToListAsync();
        stats.OverdueCount.Should().Be(mine.Select(ActionItemMapper.ToDto).Count(d => d.IsOverdue),
            "the card counts the rows the list shows red");
    }

    [Fact]
    public async Task ManagementKpis_OverdueCount_IsTheDashboardsRule()
    {
        await SeedWorldAsync();

        var kpis = await NewDashboardService().GetKpisAsync(default);

        kpis.OverdueCount.Should().Be(4);
        var all = await _db.ActionItems.ToListAsync();
        kpis.OverdueCount.Should().Be(all.Count(a => ActionItemRules.IsOverdue(a.Status, a.DueDate, Today)));
    }

    [Fact]
    public async Task TeamWorkload_OverdueCount_IsTheDashboardsRulePerPerson()
    {
        await SeedWorldAsync();

        var workload = await NewDashboardService().GetTeamWorkloadAsync(default);

        workload.Single(w => w.UserId == Me).OverdueCount.Should().Be(3);
        workload.Single(w => w.UserId == Other).OverdueCount.Should().Be(1);
    }

    [Fact]
    public async Task ManagementAtRisk_ListsOpenItemsOnly()
    {
        await SeedWorldAsync();

        var dashboard = await NewDashboardService().GetManagementDashboardAsync(default);

        dashboard.AtRiskItems.Select(r => r.Status).Should()
            .NotContain(new[] { "Deferred", "Cancelled", "Done" });
        dashboard.AtRiskItems.Should().HaveCount(5);
        dashboard.AtRiskItems.Select(r => r.Title).Should().BeEquivalentTo(
            "InReview -7d", "ToDo -1d", "ToDo -1d", "InProgress 0d", "Overdue +3d");
        dashboard.Kpis.OverdueCount.Should().Be(4);
        dashboard.TeamWorkload.Single(w => w.UserId == Me).OverdueCount.Should().Be(3);
    }

    // ── Server CSV export ─────────────────────────────────────────────────────

    private static ActionItemResponseDto CsvItem(string title, string description = "", string workspace = "Digital Services",
        string assignee = "Mona Me") => new()
    {
        Id = Guid.NewGuid(), ActionId = "ACT-1001", Title = title, Description = description, WorkspaceTitle = workspace,
        Status = ActionStatus.ToDo, Priority = ActionPriority.High, DueDate = new DateTime(2026, 12, 10), Progress = 40,
        CreatedAt = new DateTime(2026, 11, 20, 6, 15, 42),
        Assignees = new() { new AssigneeDto { UserId = Me, FullName = assignee } },
    };

    private static async Task<List<Dictionary<string, string>>> ExportAsync(params ActionItemResponseDto[] items)
    {
        var bytes = await new CsvExportHelper().ExportActionItemsToCsvAsync(items.ToList(), default);
        using var reader = new StringReader(new UTF8Encoding(true).GetString(bytes).TrimStart('﻿'));
        using var csv = new CsvReader(reader, CultureInfo.InvariantCulture);
        csv.Read();
        csv.ReadHeader();
        var rows = new List<Dictionary<string, string>>();
        while (csv.Read())
            rows.Add(csv.HeaderRecord!.ToDictionary(h => h, h => csv.GetField(h)!));
        return rows;
    }

    [Theory]
    [InlineData("=HYPERLINK(\"http://example.org\",\"Open\")")]
    [InlineData("+1+1")]
    [InlineData("-2+3")]
    [InlineData("@SUM(1,2)")]
    [InlineData("\t=1+1")]
    [InlineData("\r=1+1")]
    public async Task Csv_WritesACellThatWouldRunAsAFormulaAsText(string value)
    {
        var rows = await ExportAsync(CsvItem(value, description: value, workspace: value, assignee: value));

        foreach (var column in new[] { "Title", "Description", "Workspace", "Assignees" })
            rows[0][column].Should().Be("'" + value, column);
    }

    [Fact]
    public async Task Csv_LeavesOtherCellsAsTheyAre()
    {
        var rows = await ExportAsync(CsvItem("Plan - phase 2 = done", description: "Costs: -5% @ HQ", workspace: "Digital Services"));

        rows[0]["Title"].Should().Be("Plan - phase 2 = done");
        rows[0]["Description"].Should().Be("Costs: -5% @ HQ");
        rows[0]["Workspace"].Should().Be("Digital Services");
        rows[0]["Assignees"].Should().Be("Mona Me");
        rows[0]["Due Date"].Should().Be("2026-12-10");
        rows[0]["Progress (%)"].Should().Be("40");
        rows[0]["Created At"].Should().Be("2026-11-20 06:15:42");
    }
}
