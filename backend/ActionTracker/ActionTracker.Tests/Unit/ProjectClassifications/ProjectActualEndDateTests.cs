using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Tests.Unit.ProjectClassifications;

/// <summary>
/// The project's actual end date (2026-12-08) — the pure rule <see cref="ProjectActualDates"/>:
/// set to today on the move into Completed unless supplied, editable while Completed, missing
/// keeps it, only on a Completed project, never after today or before the actual start; a stored
/// pair nobody touches never blocks a save.
/// </summary>
public class ProjectActualDatesTests
{
    private static readonly DateTime Today = new(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);
    private static DateTime Day(int month, int day) => new(2026, month, day, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(ProjectStatus.Active)]
    [InlineData(ProjectStatus.OnHold)]
    public void Moving_into_Completed_sets_today_unless_supplied(ProjectStatus from)
    {
        ProjectActualDates.ResolveEnd(from, ProjectStatus.Completed, null, null, Day(11, 2), false, Today)
            .Should().Be(Today);
        ProjectActualDates.ResolveEnd(from, ProjectStatus.Completed, null, Day(12, 1).AddHours(15), Day(11, 2), false, Today)
            .Should().Be(Day(12, 1), "a supplied value wins and is stored as the day");
    }

    [Fact]
    public void While_Completed_a_save_without_it_keeps_the_stored_value_and_a_supplied_one_replaces_it()
    {
        ProjectActualDates.ResolveEnd(ProjectStatus.Completed, ProjectStatus.Completed, Day(11, 30), null, Day(11, 2), false, Today)
            .Should().Be(Day(11, 30));
        ProjectActualDates.ResolveEnd(ProjectStatus.Completed, ProjectStatus.Completed, null, null, Day(11, 2), false, Today)
            .Should().BeNull("a project completed before the column existed stays empty until someone sets it");
        ProjectActualDates.ResolveEnd(ProjectStatus.Completed, ProjectStatus.Completed, Day(11, 30), Day(12, 4), Day(11, 2), false, Today)
            .Should().Be(Day(12, 4));
    }

    [Theory]
    [InlineData(ProjectStatus.Draft)]
    [InlineData(ProjectStatus.Active)]
    [InlineData(ProjectStatus.OnHold)]
    [InlineData(ProjectStatus.Cancelled)]
    public void Only_a_Completed_project_has_one(ProjectStatus status)
    {
        ProjectActualDates.ResolveEnd(status, status, null, null, null, false, Today).Should().BeNull();
        var act = () => ProjectActualDates.ResolveEnd(status, status, null, Day(12, 1), null, false, Today);
        act.Should().Throw<ProjectRuleViolationException>().WithMessage(ProjectActualDates.OnlyWhenCompleted);
    }

    [Fact]
    public void It_cannot_be_after_today()
    {
        var act = () => ProjectActualDates.ResolveEnd(ProjectStatus.Active, ProjectStatus.Completed, null, Today.AddDays(1), null, false, Today);
        act.Should().Throw<ProjectRuleViolationException>()
            .WithMessage("The actual end date (2026-12-09) cannot be after today (2026-12-08).");
        ProjectActualDates.ResolveEnd(ProjectStatus.Active, ProjectStatus.Completed, null, Today.AddHours(23), null, false, Today)
            .Should().Be(Today, "today itself is accepted, whatever the time");
    }

    [Fact]
    public void It_cannot_be_before_the_actual_start_when_this_save_sets_or_moves_either_date()
    {
        // Supplied before the start.
        var supplied = () => ProjectActualDates.ResolveEnd(ProjectStatus.Completed, ProjectStatus.Completed, Day(12, 1), Day(11, 1), Day(11, 2), false, Today);
        supplied.Should().Throw<ProjectRuleViolationException>()
            .WithMessage("The actual end date (2026-11-01) cannot be before the actual start date (2026-11-02).");
        // Completing today a project whose actual start was typed in the future.
        var automatic = () => ProjectActualDates.ResolveEnd(ProjectStatus.Active, ProjectStatus.Completed, null, null, Day(12, 20), false, Today);
        automatic.Should().Throw<ProjectRuleViolationException>().WithMessage("*cannot be before the actual start date (2026-12-20).");
        // The start moved after the stored end.
        var startMoved = () => ProjectActualDates.ResolveEnd(ProjectStatus.Completed, ProjectStatus.Completed, Day(12, 1), null, Day(12, 3), true, Today);
        startMoved.Should().Throw<ProjectRuleViolationException>();
        // The same day is fine.
        ProjectActualDates.ResolveEnd(ProjectStatus.Active, ProjectStatus.Completed, null, Day(11, 2), Day(11, 2).AddHours(9), false, Today)
            .Should().Be(Day(11, 2));
    }

    [Fact]
    public void A_stored_pair_nobody_touches_never_blocks_a_save()
    {
        ProjectActualDates.ResolveEnd(ProjectStatus.Completed, ProjectStatus.Completed, Day(11, 1), null, Day(11, 5), false, Today)
            .Should().Be(Day(11, 1));
    }
}

/// <summary>The actual end date through <c>ProjectService.UpdateAsync</c> (2026-12-08).</summary>
public class ProjectActualEndDateServiceTests : ClassificationTestBase
{
    /// <summary>
    /// Today as the service works it out: the day in the time zone of the workspace's calendar
    /// (here the default calendar, Asia/Dubai), not the UTC day — the two differ from 00:00 to
    /// 04:00 Gulf time.
    /// </summary>
    private DateTime WorkspaceToday => ActionItemActualDates.Today(
        Db.WorkCalendars.AsNoTracking().Single(c => c.IsDefault).TimeZoneId, DateTime.UtcNow);

    /// <summary>An update that repeats the stored project, changed by <paramref name="change"/>.</summary>
    private async Task<ProjectResponseDto> UpdateAsync(Guid projectId, Action<ProjectUpdateDto> change)
    {
        var p = await RawProjectAsync(projectId);
        var dto = new ProjectUpdateDto
        {
            Name = p.Name, Description = p.Description, ProjectType = p.ProjectType, Status = p.Status,
            Priority = p.Priority, ProjectManagerUserId = p.ProjectManagerUserId, SponsorUserIds = [Admin],
            PlannedStartDate = p.PlannedStartDate, PlannedEndDate = p.PlannedEndDate, ActualStartDate = p.ActualStartDate,
        };
        change(dto);
        return await As(Admin, () => Projects().UpdateAsync(projectId, dto, default));
    }

    private async Task<Project> ProjectAsync(ProjectStatus status, DateTime? actualStart = null, DateTime? actualEnd = null)
    {
        var project = await AddProjectAsync(Alpha, status: status);
        var row = await Db.Projects.IgnoreQueryFilters().FirstAsync(p => p.Id == project.Id);
        row.ActualStartDate = actualStart ?? WorkspaceToday.AddDays(-30);
        row.ActualEndDate = actualEnd;
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        return row;
    }

    [Fact]
    public async Task Completing_a_project_sets_today_and_the_response_carries_it()
    {
        var project = await ProjectAsync(ProjectStatus.Active);

        var response = await UpdateAsync(project.Id, d => d.Status = ProjectStatus.Completed);

        response.ActualEndDate.Should().Be(WorkspaceToday);
        (await RawProjectAsync(project.Id)).ActualEndDate.Should().Be(WorkspaceToday);
    }

    [Fact]
    public async Task Completing_with_a_typed_date_keeps_that_date()
    {
        var project = await ProjectAsync(ProjectStatus.OnHold);
        var typed = WorkspaceToday.AddDays(-3);

        (await UpdateAsync(project.Id, d => { d.Status = ProjectStatus.Completed; d.ActualEndDate = typed; }))
            .ActualEndDate.Should().Be(typed);
    }

    [Fact]
    public async Task An_actual_end_on_a_project_that_is_not_Completed_is_refused_and_nothing_changes()
    {
        var project = await ProjectAsync(ProjectStatus.Active);

        var act = () => UpdateAsync(project.Id, d => { d.Name = "Renamed"; d.ActualEndDate = WorkspaceToday; });

        await act.Should().ThrowAsync<ProjectRuleViolationException>().WithMessage(ProjectActualDates.OnlyWhenCompleted);
        var stored = await RawProjectAsync(project.Id);
        stored.Name.Should().Be(project.Name);
        stored.ActualEndDate.Should().BeNull();
    }

    [Fact]
    public async Task While_Completed_a_save_without_it_keeps_it_a_correction_replaces_it_and_a_future_date_is_refused()
    {
        var stored = WorkspaceToday.AddDays(-5);
        var project = await ProjectAsync(ProjectStatus.Completed, actualEnd: stored);

        (await UpdateAsync(project.Id, d => d.Name = "Renamed")).ActualEndDate.Should().Be(stored);
        (await UpdateAsync(project.Id, d => d.ActualEndDate = WorkspaceToday.AddDays(-2))).ActualEndDate.Should().Be(WorkspaceToday.AddDays(-2));

        var future = () => UpdateAsync(project.Id, d => d.ActualEndDate = WorkspaceToday.AddDays(1));
        await future.Should().ThrowAsync<ProjectRuleViolationException>().WithMessage("*cannot be after today*");
        (await RawProjectAsync(project.Id)).ActualEndDate.Should().Be(WorkspaceToday.AddDays(-2));
    }

    [Fact]
    public async Task A_project_completed_before_the_column_existed_stays_empty_until_someone_sets_it()
    {
        var project = await ProjectAsync(ProjectStatus.Completed);

        (await UpdateAsync(project.Id, d => d.Name = "Renamed")).ActualEndDate.Should().BeNull();
        (await UpdateAsync(project.Id, d => d.ActualEndDate = WorkspaceToday.AddDays(-1))).ActualEndDate.Should().Be(WorkspaceToday.AddDays(-1));
    }

    [Fact]
    public async Task An_end_before_the_actual_start_is_refused()
    {
        var project = await ProjectAsync(ProjectStatus.Active, actualStart: WorkspaceToday.AddDays(-2));

        var act = () => UpdateAsync(project.Id, d => { d.Status = ProjectStatus.Completed; d.ActualEndDate = WorkspaceToday.AddDays(-4); });

        await act.Should().ThrowAsync<ProjectRuleViolationException>().WithMessage("*cannot be before the actual start date*");
        (await RawProjectAsync(project.Id)).Status.Should().Be(ProjectStatus.Active);
    }
}
