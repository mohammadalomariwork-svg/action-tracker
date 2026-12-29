using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Features.Projects.Services;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Tests.Unit.ProjectClassifications;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-15 PC-1 — a project's Completion by working days (<see cref="ProjectRules.TimeCompletion"/>, Q15 / Q16),
/// hand-computed. The calendar: Monday to Friday, with a holiday on Wednesday 2031-03-12. The window of most cases:
/// Monday 2031-03-03 … Friday 2031-03-14 = 9 working days (03-03 … 03-07, 03-10, 03-11, 03-13, 03-14).
/// </summary>
public class ProjectTimeCompletionTests
{
    private static readonly DateOnly Holiday = new(2031, 3, 12);

    private static bool IsWorkingDay(DateOnly d) =>
        d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday) && d != Holiday;

    private static DateTime D(int month, int day, int hour = 0) => new(2031, month, day, hour, 0, 0, DateTimeKind.Utc);

    private static decimal Active(DateTime asOf, DateTime start, DateTime end) =>
        ProjectRules.TimeCompletion(ProjectStatus.Active, IsWorkingDay, asOf, start, end);

    // ── The rule (Q16) ───────────────────────────────────────────────────────

    [Theory]
    // Not started: before the start, and on the first day (nothing has passed by the start of it).
    [InlineData(3, 1, 0.0)]
    [InlineData(3, 3, 0.0)]
    // The first day has passed: 1 of 9.
    [InlineData(3, 4, 11.1)]
    // Mid-way across a weekend: 5 of 9 on Saturday, Sunday and Monday alike — the weekend adds nothing.
    [InlineData(3, 8, 55.6)]
    [InlineData(3, 9, 55.6)]
    [InlineData(3, 10, 55.6)]
    [InlineData(3, 11, 66.7)]
    // Across the holiday: 7 of 9 on Wednesday (the holiday) and on Thursday — the holiday adds nothing.
    [InlineData(3, 12, 77.8)]
    [InlineData(3, 13, 77.8)]
    // The last day: 8 of 9 have passed.
    [InlineData(3, 14, 88.9)]
    // After the end.
    [InlineData(3, 15, 100.0)]
    [InlineData(4, 30, 100.0)]
    public void An_active_project_reads_the_working_days_passed_over_its_window(int month, int day, double expected) =>
        Active(D(month, day, 9), D(3, 3), D(3, 14)).Should().Be((decimal)expected);

    [Fact]
    public void Start_equal_to_end_is_a_one_day_window()
    {
        Active(D(3, 4), D(3, 4), D(3, 4)).Should().Be(0m);
        Active(D(3, 5), D(3, 4), D(3, 4)).Should().Be(100m);
    }

    [Fact]
    public void A_window_without_a_working_day_is_0_until_it_has_passed()
    {
        // Saturday 03-08 … Sunday 03-09.
        Active(D(3, 8), D(3, 8), D(3, 9)).Should().Be(0m);
        Active(D(3, 9), D(3, 8), D(3, 9)).Should().Be(0m);
        Active(D(3, 10), D(3, 8), D(3, 9)).Should().Be(100m);
        // The holiday alone.
        Active(D(3, 12), D(3, 12), D(3, 12)).Should().Be(0m);
        Active(D(3, 13), D(3, 12), D(3, 12)).Should().Be(100m);
    }

    [Fact]
    public void Completed_is_100_and_Draft_and_Pending_Approval_are_0_whatever_the_dates()
    {
        foreach (var asOf in new[] { D(3, 1), D(3, 10), D(4, 30) })
        {
            ProjectRules.TimeCompletion(ProjectStatus.Completed, IsWorkingDay, asOf, D(3, 3), D(3, 14)).Should().Be(100m);
            ProjectRules.TimeCompletion(ProjectStatus.Draft, IsWorkingDay, asOf, D(3, 3), D(3, 14)).Should().Be(0m);
            ProjectRules.TimeCompletion(ProjectStatus.PendingApproval, IsWorkingDay, asOf, D(3, 3), D(3, 14)).Should().Be(0m);
        }
    }

    [Theory]
    [InlineData(ProjectStatus.Active)]
    [InlineData(ProjectStatus.OnHold)]
    [InlineData(ProjectStatus.Cancelled)]
    public void Active_On_Hold_and_Cancelled_follow_the_formula_not_frozen(ProjectStatus status)
    {
        ProjectRules.TimeCompletion(status, IsWorkingDay, D(3, 10), D(3, 3), D(3, 14)).Should().Be(55.6m);
        ProjectRules.TimeCompletion(status, IsWorkingDay, D(4, 30), D(3, 3), D(3, 14)).Should().Be(100m);
    }

    [Fact]
    public void It_is_the_portfolios_window_percent_rounded_to_one_decimal()
    {
        // 2 of 9 = 22.222… → 22.2; the times of day are ignored.
        Active(D(3, 5, 23), D(3, 3, 14), D(3, 14, 1)).Should().Be(22.2m);
        Active(D(3, 5), D(3, 3), D(3, 14)).Should().Be(
            Math.Round(PortfolioRules.WindowPercent(IsWorkingDay, new DateOnly(2031, 3, 5), new DateOnly(2031, 3, 3), new DateOnly(2031, 3, 14)), 1));
    }

    // ── One calendar per workspace (the list helper) ─────────────────────────

    private static ResolvedWorkCalendar Calendar(DateOnly? holiday = null)
    {
        var id = Guid.NewGuid();
        var calendar = new WorkCalendar { Id = id, Name = "TEST — PC-1", IsDefault = true, IsActive = true, TimeZoneId = "UTC" };
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var working = day is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            calendar.Days.Add(new WorkCalendarDay
            {
                WorkCalendarId = id, DayOfWeek = day, IsWorkingDay = working,
                StartTime = working ? new TimeOnly(8, 0) : null, EndTime = working ? new TimeOnly(17, 0) : null,
            });
        }
        if (holiday is { } h)
            calendar.Exceptions.Add(new WorkCalendarException { WorkCalendarId = id, Name = "TEST — Holiday", StartDate = h, EndDate = h, IsWorkingDay = false });
        return new ResolvedWorkCalendar(calendar);
    }

    [Fact]
    public async Task Each_workspace_is_resolved_once_and_each_project_counts_by_its_own_workspaces_calendar()
    {
        Guid plain = Guid.NewGuid(), withHoliday = Guid.NewGuid();
        var calendars = new Mock<IWorkCalendarService>();
        calendars.Setup(c => c.GetForWorkspaceAsync(plain, It.IsAny<CancellationToken>())).ReturnsAsync(Calendar());
        calendars.Setup(c => c.GetForWorkspaceAsync(withHoliday, It.IsAny<CancellationToken>())).ReturnsAsync(Calendar(Holiday));

        var completion = await ProjectTimeCompletion.ForWorkspacesAsync(
            calendars.Object, [plain, withHoliday, plain, plain, withHoliday], D(3, 13, 9), default);

        completion.AsOf.Should().Be(D(3, 13));
        // Up to Wednesday 03-12: 8 of 10 without the holiday, 7 of 9 with it.
        completion.Of(plain, ProjectStatus.Active, D(3, 3), D(3, 14)).Should().Be(80m);
        completion.Of(withHoliday, ProjectStatus.Active, D(3, 3), D(3, 14)).Should().Be(77.8m);
        calendars.Verify(c => c.GetForWorkspaceAsync(plain, It.IsAny<CancellationToken>()), Times.Once);
        calendars.Verify(c => c.GetForWorkspaceAsync(withHoliday, It.IsAny<CancellationToken>()), Times.Once);
    }

    // ── Project responses: a list of 100 projects ────────────────────────────

    private sealed class ListWorld : ClassificationTestBase
    {
        public async Task<(List<ProjectResponseDto> Items, Mock<IWorkCalendarService> Calendars)> ListAsync(
            DateTime now, int perWorkspace)
        {
            var codes = 0;
            foreach (var (ws, status) in new[] { (Alpha, ProjectStatus.Active), (Beta, ProjectStatus.OnHold) })
                for (var i = 0; i < perWorkspace; i++)
                {
                    var p = new Project
                    {
                        Id = Guid.NewGuid(), ProjectCode = $"PRJ-PC1-{++codes:000}", Name = $"PC-1 {codes}", WorkspaceId = ws,
                        ProjectType = ProjectType.Operational, Status = i == 0 ? ProjectStatus.Completed : status,
                        Priority = ActionPriority.Medium, ProjectManagerUserId = Admin,
                        PlannedStartDate = D(3, 3), PlannedEndDate = D(3, 14), CreatedAt = DateTime.UtcNow,
                    };
                    p.Sponsors.Add(new ProjectSponsor { ProjectId = p.Id, UserId = Admin });
                    Db.Projects.Add(p);
                }
            await Db.SaveChangesAsync();
            Db.ChangeTracker.Clear();

            var calendars = new Mock<IWorkCalendarService>();
            calendars.Setup(c => c.GetForWorkspaceAsync(Alpha, It.IsAny<CancellationToken>())).ReturnsAsync(Calendar());
            calendars.Setup(c => c.GetForWorkspaceAsync(Beta, It.IsAny<CancellationToken>())).ReturnsAsync(Calendar(Holiday));

            var provider = new Mock<IServiceProvider>();
            var scope = new Mock<IServiceScope>();
            scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
            var factory = new Mock<IServiceScopeFactory>();
            factory.Setup(f => f.CreateScope()).Returns(scope.Object);
            var service = new ProjectService(Db, NullLogger<ProjectService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
                Options.Create(new AppSettings { FrontendBaseUrl = "https://localhost:4200" }), factory.Object, calendars.Object, Classifications(),
                ActionTracker.Tests.Unit.ProjectPeople.ProjectPeopleTestHelpers.NewPeopleService(Db, factory.Object),
                clock: new FixedClock(now));

            var page = await As(Admin, () => service.GetAllAsync(new ProjectFilterDto { PageSize = 100 }, default));
            return (page.Items.ToList(), calendars);
        }
    }

    private sealed class FixedClock(DateTime utc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utc, TimeSpan.Zero);
    }

    [Fact]
    public async Task A_list_of_100_projects_resolves_each_workspaces_calendar_once_and_carries_each_projects_completion()
    {
        using var world = new ListWorld();
        var (items, calendars) = await world.ListAsync(D(3, 13, 9), perWorkspace: 50);

        items.Should().HaveCount(100);
        calendars.Verify(c => c.GetForWorkspaceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
        // Alpha (no holiday): Active 8 of 10 = 80; Beta (holiday 03-12): On Hold 7 of 9 = 77.8; the first of each Completed = 100.
        items.Where(i => i.Status == ProjectStatus.Active).Should().HaveCount(49).And.OnlyContain(i => i.TimeCompletion == 80m);
        items.Where(i => i.Status == ProjectStatus.OnHold).Should().HaveCount(49).And.OnlyContain(i => i.TimeCompletion == 77.8m);
        items.Where(i => i.Status == ProjectStatus.Completed).Should().HaveCount(2).And.OnlyContain(i => i.TimeCompletion == 100m);
    }
}
