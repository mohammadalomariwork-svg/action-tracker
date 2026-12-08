using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.PlanningPeriods;
using ActionTracker.Application.Features.PlanningPeriods.DTOs;
using ActionTracker.Application.Features.PlanningPeriods.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectDependencies;

/// <summary>
/// WO-2026-12 F-4: planning periods (freeze and information windows) on the EF model. The admin side:
/// the field rules, a live calendar (or none = every calendar), soft delete and restore, the window
/// filter. The project side: a period applies to a project when it is active and set for the calendar
/// its workspace uses (its own, else the default) or for every calendar, and lies in the window; the
/// project must be one the caller sees (404 otherwise, the private workspace included). Planning
/// periods change no working-day maths and are not held to the working-day rule themselves.
/// </summary>
public class PlanningPeriodServiceTests : IDisposable
{
    private const string Lead = "pp-lead", Outsider = "pp-outsider", Admin = "pp-admin";

    private static readonly Guid Pub = Guid.NewGuid(), Priv = Guid.NewGuid(), Project = Guid.NewGuid(), Hidden = Guid.NewGuid(),
        WorkspaceCalendar = Guid.NewGuid(), OtherCalendar = Guid.NewGuid(), DeletedCalendar = Guid.NewGuid();

    private readonly AppDbContext _db;
    private string? _user;
    private readonly Mock<IWorkCalendarService> _calendars = new();

    public PlanningPeriodServiceTests()
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.UserId).Returns(() => _user);
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, currentUser.Object);
        _calendars.Setup(c => c.GetForWorkspaceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ResolvedWorkCalendar(new WorkCalendar { Id = WorkspaceCalendar, Name = "Workspace's" }));
        Seed();
    }

    public void Dispose() => _db.Dispose();

    private void Seed()
    {
        foreach (var id in new[] { Lead, Outsider, Admin })
            _db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@t", FirstName = id, LastName = "x", IsActive = true });
        _db.Workspaces.AddRange(
            new Workspace { Id = Pub, Title = "Public", OrganizationUnit = "x" },
            new Workspace { Id = Priv, Title = "Private", OrganizationUnit = "x", IsPrivate = true });
        _db.Projects.AddRange(NewProject(Project, Pub), NewProject(Hidden, Priv));
        _db.WorkCalendars.AddRange(
            new WorkCalendar { Id = WorkspaceCalendar, Name = "Workspace's" },
            new WorkCalendar { Id = OtherCalendar, Name = "Other" },
            new WorkCalendar { Id = DeletedCalendar, Name = "Deleted", IsDeleted = true });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    private static Project NewProject(Guid id, Guid ws) => new()
    {
        Id = id, ProjectCode = "PRJ-" + id.ToString("N")[..6], Name = "P", WorkspaceId = ws, ProjectType = ProjectType.Operational,
        Status = ProjectStatus.Active, Priority = ActionPriority.Medium, ProjectManagerUserId = Lead,
        PlannedStartDate = new DateTime(2031, 1, 6), PlannedEndDate = new DateTime(2031, 12, 19), CreatedAt = DateTime.UtcNow,
    };

    private PlanningPeriodService Service() => new(_db, _calendars.Object, NullLogger<PlanningPeriodService>.Instance);

    private async Task<T> As<T>(string? user, Func<PlanningPeriodService, Task<T>> act)
    {
        _user = user;
        _db.ChangeTracker.Clear();
        try { return await act(Service()); }
        finally { _db.ChangeTracker.Clear(); }
    }

    private static PlanningPeriodInputDto Input(string name, DateOnly start, DateOnly end, PlanningPeriodKind kind = PlanningPeriodKind.Freeze,
        Guid? calendar = null, bool active = true) =>
        new() { Name = name, StartDate = start, EndDate = end, Kind = kind, WorkCalendarId = calendar, IsActive = active };

    private static readonly DateOnly Dec1 = new(2031, 12, 1), Dec31 = new(2031, 12, 31);

    // ── Admin ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_period_is_stored_as_given_and_named_with_its_calendar()
    {
        var created = await As(Admin, s => s.CreateAsync(Input("  Year-end freeze  ", Dec1, Dec31, calendar: OtherCalendar), Admin));
        created.Should().Match<PlanningPeriodDto>(p => p.Name == "Year-end freeze" && p.StartDate == Dec1 && p.EndDate == Dec31
            && p.Kind == PlanningPeriodKind.Freeze && p.WorkCalendarId == OtherCalendar && p.WorkCalendarName == "Other"
            && !p.WorkCalendarDeleted && p.IsActive && !p.IsDeleted && p.CreatedBy == Admin);

        // A Saturday start and a one-day period are fine: no working-day rule on the period itself.
        var saturday = new DateOnly(2031, 1, 11);
        saturday.DayOfWeek.Should().Be(DayOfWeek.Saturday);
        (await As(Admin, s => s.CreateAsync(Input("One day", saturday, saturday, PlanningPeriodKind.Information), Admin)))
            .Should().Match<PlanningPeriodDto>(p => p.WorkCalendarId == null && p.WorkCalendarName == null && p.Kind == PlanningPeriodKind.Information);

        var inactive = await As(Admin, s => s.CreateAsync(Input("Off", Dec1, Dec31, active: false), Admin));
        _db.PlanningPeriods.AsNoTracking().Single(p => p.Id == inactive.Id).IsActive.Should().BeFalse("an inactive period stays inactive (no store default)");
    }

    [Fact]
    public async Task The_fields_are_checked()
    {
        async Task Refused(PlanningPeriodInputDto dto, string message)
        {
            var act = () => As(Admin, s => s.CreateAsync(dto, Admin));
            (await act.Should().ThrowAsync<ProjectRuleViolationException>()).WithMessage(message);
        }

        await Refused(Input("  ", Dec1, Dec31), PlanningPeriodRules.NameRequired);
        await Refused(Input(new string('n', 101), Dec1, Dec31), PlanningPeriodRules.NameTooLong);
        await Refused(new PlanningPeriodInputDto { Name = "x", EndDate = Dec31 }, PlanningPeriodRules.DatesRequired);
        await Refused(new PlanningPeriodInputDto { Name = "x", StartDate = Dec1 }, PlanningPeriodRules.DatesRequired);
        await Refused(Input("x", Dec31, Dec1), PlanningPeriodRules.EndBeforeStart);
        await Refused(Input("x", Dec1, Dec31, (PlanningPeriodKind)7), PlanningPeriodRules.KindUnknown);
        await Refused(Input("x", Dec1, Dec31, calendar: Guid.NewGuid()), PlanningPeriodRules.CalendarNotFound);
        await Refused(Input("x", Dec1, Dec31, calendar: DeletedCalendar), PlanningPeriodRules.CalendarNotFound);
        (await As(Admin, s => s.CreateAsync(Input(new string('n', 100), Dec1, Dec1), Admin))).Name.Should().HaveLength(100);
        _db.PlanningPeriods.IgnoreQueryFilters().Count().Should().Be(1);
    }

    [Fact]
    public async Task An_update_keeps_a_calendar_deleted_since_but_cannot_choose_one()
    {
        var created = await As(Admin, s => s.CreateAsync(Input("Freeze", Dec1, Dec31, calendar: OtherCalendar), Admin));
        _user = null;
        _db.WorkCalendars.Single(c => c.Id == OtherCalendar).IsDeleted = true;
        _db.SaveChanges();

        var kept = await As(Admin, s => s.UpdateAsync(created.Id, Input("Renamed", Dec1, Dec31, calendar: OtherCalendar), Admin));
        kept.Should().Match<PlanningPeriodDto>(p => p.Name == "Renamed" && p.WorkCalendarId == OtherCalendar && p.WorkCalendarDeleted
            && p.UpdatedBy == Admin && p.UpdatedAt != null);

        var chosen = () => As(Admin, s => s.UpdateAsync(created.Id, Input("Renamed", Dec1, Dec31, calendar: DeletedCalendar), Admin));
        (await chosen.Should().ThrowAsync<ProjectRuleViolationException>()).WithMessage(PlanningPeriodRules.CalendarNotFound);
        var unknown = () => As(Admin, s => s.UpdateAsync(Guid.NewGuid(), Input("x", Dec1, Dec31), Admin));
        await unknown.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Delete_hides_and_restore_brings_back()
    {
        var created = await As(Admin, s => s.CreateAsync(Input("Freeze", Dec1, Dec31), Admin));
        await As<object?>(Admin, async s => { await s.DeleteAsync(created.Id, Admin); return null; });

        (await As(Admin, s => s.GetAllAsync(null, null, false))).Should().BeEmpty();
        (await As(Admin, s => s.GetAllAsync(null, null, true))).Should().ContainSingle(p => p.Id == created.Id && p.IsDeleted);
        var get = () => As(Admin, s => s.GetAsync(created.Id));
        await get.Should().ThrowAsync<KeyNotFoundException>();
        var again = () => As<object?>(Admin, async s => { await s.DeleteAsync(created.Id, Admin); return null; });
        await again.Should().ThrowAsync<KeyNotFoundException>();
        var update = () => As(Admin, s => s.UpdateAsync(created.Id, Input("x", Dec1, Dec31), Admin));
        await update.Should().ThrowAsync<KeyNotFoundException>();
        (await As(Lead, s => s.GetForProjectAsync(Project, Dec1, Dec31))).Should().BeEmpty();

        (await As(Admin, s => s.RestoreAsync(created.Id, Admin))).IsDeleted.Should().BeFalse();
        var live = () => As(Admin, s => s.RestoreAsync(created.Id, Admin));
        await live.Should().ThrowAsync<KeyNotFoundException>("only a deleted period can be restored");
        (await As(Lead, s => s.GetForProjectAsync(Project, Dec1, Dec31))).Should().ContainSingle();
    }

    [Fact]
    public async Task The_admin_list_filters_by_window_overlap()
    {
        await As(Admin, s => s.CreateAsync(Input("Nov", new DateOnly(2031, 11, 1), new DateOnly(2031, 11, 30)), Admin));
        await As(Admin, s => s.CreateAsync(Input("Dec", Dec1, Dec31), Admin));
        await As(Admin, s => s.CreateAsync(Input("Span", new DateOnly(2031, 11, 25), new DateOnly(2031, 12, 5)), Admin));

        (await As(Admin, s => s.GetAllAsync(null, null, false))).Select(p => p.Name).Should().Equal("Nov", "Span", "Dec");
        (await As(Admin, s => s.GetAllAsync(Dec1, null, false))).Select(p => p.Name).Should().Equal("Span", "Dec");
        (await As(Admin, s => s.GetAllAsync(null, new DateOnly(2031, 11, 30), false))).Select(p => p.Name).Should().Equal("Nov", "Span");
        (await As(Admin, s => s.GetAllAsync(new DateOnly(2031, 11, 30), new DateOnly(2031, 11, 30), false))).Select(p => p.Name).Should().Equal("Nov", "Span");
        var reversed = () => As(Admin, s => s.GetAllAsync(Dec31, Dec1, false));
        (await reversed.Should().ThrowAsync<ProjectRuleViolationException>()).WithMessage(PlanningPeriodRules.WindowEndBeforeStart);
    }

    // ── One project ──────────────────────────────────────────────────────────

    [Fact]
    public async Task A_project_gets_the_active_periods_of_its_calendar_or_of_every_calendar_in_the_window()
    {
        await As(Admin, s => s.CreateAsync(Input("Everyone", Dec1, Dec31), Admin));
        await As(Admin, s => s.CreateAsync(Input("Mine", Dec1, Dec31, calendar: WorkspaceCalendar), Admin));
        await As(Admin, s => s.CreateAsync(Input("Info", Dec1, Dec31, PlanningPeriodKind.Information), Admin));
        await As(Admin, s => s.CreateAsync(Input("Other calendar", Dec1, Dec31, calendar: OtherCalendar), Admin));
        await As(Admin, s => s.CreateAsync(Input("Inactive", Dec1, Dec31, active: false), Admin));
        await As(Admin, s => s.CreateAsync(Input("Earlier", new DateOnly(2031, 6, 1), new DateOnly(2031, 6, 30)), Admin));
        var deleted = await As(Admin, s => s.CreateAsync(Input("Deleted", Dec1, Dec31), Admin));
        await As<object?>(Admin, async s => { await s.DeleteAsync(deleted.Id, Admin); return null; });
        // On a calendar deleted since: it applies to no project (no workspace can use a deleted calendar).
        var onDeleted = await As(Admin, s => s.CreateAsync(Input("Deleted calendar", Dec1, Dec31, calendar: OtherCalendar), Admin));
        _user = null;
        _db.WorkCalendars.Single(c => c.Id == OtherCalendar).IsDeleted = true;
        _db.SaveChanges();

        var periods = await As(Outsider, s => s.GetForProjectAsync(Project, new DateOnly(2031, 11, 1), new DateOnly(2032, 1, 31)));
        periods.Select(p => p.Name).Should().BeEquivalentTo("Everyone", "Mine", "Info");
        periods.Single(p => p.Name == "Info").Kind.Should().Be(PlanningPeriodKind.Information);
        periods.Should().NotContain(p => p.Id == onDeleted.Id);

        (await As(Lead, s => s.GetForProjectAsync(Project, new DateOnly(2031, 6, 30), new DateOnly(2031, 6, 30))))
            .Select(p => p.Name).Should().Equal("Earlier");
        (await As(Lead, s => s.GetForProjectAsync(Project, new DateOnly(2031, 7, 1), new DateOnly(2031, 11, 30)))).Should().BeEmpty();
        _calendars.Verify(c => c.GetForWorkspaceAsync(Pub, It.IsAny<CancellationToken>()), Times.AtLeastOnce());
    }

    [Fact]
    public async Task A_project_the_caller_cannot_see_is_not_found_and_the_window_is_bounded()
    {
        await As(Admin, s => s.CreateAsync(Input("Everyone", Dec1, Dec31), Admin));

        var hidden = () => As(Outsider, s => s.GetForProjectAsync(Hidden, null, null));
        await hidden.Should().ThrowAsync<KeyNotFoundException>();
        var hiddenToAdmin = () => As(Admin, s => s.GetForProjectAsync(Hidden, null, null));
        await hiddenToAdmin.Should().ThrowAsync<KeyNotFoundException>("Admin is not part of the private workspace");
        var unknown = () => As(Lead, s => s.GetForProjectAsync(Guid.NewGuid(), null, null));
        await unknown.Should().ThrowAsync<KeyNotFoundException>();

        var reversed = () => As(Lead, s => s.GetForProjectAsync(Project, Dec31, Dec1));
        (await reversed.Should().ThrowAsync<ProjectRuleViolationException>()).WithMessage(PlanningPeriodRules.WindowEndBeforeStart);
        var tooLong = () => As(Lead, s => s.GetForProjectAsync(Project, new DateOnly(2030, 1, 1), new DateOnly(2030, 1, 1).AddDays(WorkCalendarService.MaxWindowDays)));
        await tooLong.Should().ThrowAsync<ProjectRuleViolationException>();
        (await As(Lead, s => s.GetForProjectAsync(Project, new DateOnly(2030, 1, 1), new DateOnly(2030, 1, 1).AddDays(WorkCalendarService.MaxWindowDays - 1))))
            .Should().ContainSingle();
        // No window: the calendar route's default — a year back, three years ahead of today.
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var soon = await As(Admin, s => s.CreateAsync(Input("Soon", today.AddDays(30), today.AddDays(40)), Admin));
        await As(Admin, s => s.CreateAsync(Input("Far", today.AddDays(1200), today.AddDays(1210)), Admin));
        await As(Admin, s => s.CreateAsync(Input("Long ago", today.AddDays(-400), today.AddDays(-390)), Admin));
        (await As(Lead, s => s.GetForProjectAsync(Project, null, null))).Select(p => p.Id).Should().Equal(soon.Id);
    }
}
