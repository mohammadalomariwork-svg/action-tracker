using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Services;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Milestones;
using ActionTracker.Application.Features.Milestones.DTOs;
using ActionTracker.Application.Features.Milestones.Services;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Notifications.DTOs;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Features.Projects.Services;
using ActionTracker.Application.Features.Workflow.DTOs;
using ActionTracker.Application.Features.Workflow.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Data.Seeders;
using ActionTracker.Infrastructure.Services;
using ActionTracker.Tests.Unit.ProjectPeople;
using ActionTracker.Tests.Unit.Tags;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectStructure;

/// <summary>
/// WO-2026-11 P-4b (AM-6) on the EF model (InMemory) with real people and the seeded
/// "KU Standard" calendar (Mon–Fri): rule 1 the baseline (approval, operational submit,
/// never changed by an edit); rules 2–4 who changes planned dates in each status; rule 5
/// nesting and working days still apply to a direct change, and the General milestone
/// widens and follows for a manager; rule 6 the schedule-change history; rule 7 variance and
/// "added after approval"; rule 8 the notification; decisions D1 (reviewer), D2 (approval
/// re-checks and records), D3 (reason), D6 (no re-baselining), D8 (a move clears the baseline).
/// Project 2030-06-03 (Mon) – 2030-06-28 (Fri); milestone M 06-03 – 06-21 (Fri); item 1 in M
/// 06-03 – 06-14 (Fri), created by Creator, assigned to Assignee; item 2 in M 06-10 – 06-14,
/// assigned to the team member.
/// </summary>
public class ScheduleBaselineTests : IDisposable
{
    private const string Lead = "s-lead", AddPm = "s-addpm", WsAdmin = "s-wsadmin", Sponsor = "s-sponsor",
        Viewer = "s-viewer", Team = "s-team", Creator = "s-creator", Assignee = "s-assignee", Outsider = "s-outsider",
        Approver = "s-approver", Inactive = "s-inactive";

    private static readonly string[] People =
        { Lead, AddPm, WsAdmin, Sponsor, Viewer, Team, Creator, Assignee, Outsider, Approver, Inactive };

    private static DateTime Utc(int y, int m, int d) => new(y, m, d, 0, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime Start = Utc(2030, 6, 3), End = Utc(2030, 6, 28), MsDue = Utc(2030, 6, 21),
        ItemDue = Utc(2030, 6, 14), Mon10 = Utc(2030, 6, 10), Wed12 = Utc(2030, 6, 12), Sat15 = Utc(2030, 6, 15),
        Wed19 = Utc(2030, 6, 19), Thu20 = Utc(2030, 6, 20), Wed26 = Utc(2030, 6, 26), Fri5Jul = Utc(2030, 7, 5);

    private string? _user;
    private readonly AppDbContext _db;
    private readonly WorkCalendarService _calendars;
    private Guid _ws, _project, _milestone, _item1, _item2, _itemDeleted;

    public ScheduleBaselineTests()
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.UserId).Returns(() => _user);
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, currentUser.Object);
        var resolver = new Mock<IWorkspaceAccessResolver>();
        resolver.Setup(r => r.GetVisibleWorkspaceIdsAsync(It.IsAny<string>())).ReturnsAsync((List<Guid>?)null);
        _calendars = new WorkCalendarService(_db, resolver.Object, new WorkCalendarCache(), NullLogger<WorkCalendarService>.Instance);
        WorkCalendarSeeder.SeedAsync(_db, NullLogger.Instance).GetAwaiter().GetResult();
        foreach (var id in People)
            _db.Users.Add(new ApplicationUser
            {
                Id = id, UserName = id, Email = id + "@ku.test", FirstName = id, LastName = "x", IsActive = id != Inactive,
            });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    // ── World ─────────────────────────────────────────────────────────────────

    private async Task SeedAsync(ProjectStatus status, ProjectType type = ProjectType.Operational, bool isPrivate = false, bool baseline = false)
    {
        _user = null;
        var ws = new Workspace { Id = Guid.NewGuid(), Title = "WS", OrganizationUnit = "Org", IsPrivate = isPrivate };
        ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = ws.Id, AdminUserId = WsAdmin, AdminUserName = WsAdmin });
        foreach (var member in new[] { Creator, Assignee })
            ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = member, UserName = member });
        _db.Workspaces.Add(ws);
        _db.WorkspaceStrategicProjectApprovers.Add(new WorkspaceStrategicProjectApprover { WorkspaceId = ws.Id, UserId = Approver, UserName = Approver, Order = 1 });

        var p = new Project
        {
            Id = Guid.NewGuid(), ProjectCode = "PRJ-SB-" + Guid.NewGuid().ToString("N")[..5], Name = "Schedule project",
            WorkspaceId = ws.Id, ProjectType = type, Status = status, Priority = ActionPriority.Medium,
            ProjectManagerUserId = Lead, PlannedStartDate = Start, PlannedEndDate = End, CreatedAt = DateTime.UtcNow,
            StrategicObjectiveId = type == ProjectType.Strategic ? Guid.NewGuid() : null,
        };
        p.Sponsors.Add(new ProjectSponsor { ProjectId = p.Id, UserId = Sponsor });
        p.Sponsors.Add(new ProjectSponsor { ProjectId = p.Id, UserId = Inactive });
        p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = p.Id, UserId = AddPm, Role = ProjectMemberRole.ProjectManager });
        p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = p.Id, UserId = Viewer, Role = ProjectMemberRole.Viewer });
        p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = p.Id, UserId = Team, Role = ProjectMemberRole.TeamMember });
        _db.Projects.Add(p);

        var m = new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = "MS-SB-" + Guid.NewGuid().ToString("N")[..5], Name = "M", ProjectId = p.Id,
            SequenceOrder = 1, Phase = ProjectPhase.Planning, PlannedStartDate = Start, PlannedDueDate = MsDue, CreatedAt = DateTime.UtcNow,
        };
        _db.Milestones.Add(m);
        var i1 = NewItem(ws.Id, p.Id, m.Id, Creator, Assignee, Start, ItemDue);
        var i2 = NewItem(ws.Id, p.Id, m.Id, Lead, Team, Mon10, ItemDue);
        var del = NewItem(ws.Id, p.Id, m.Id, Creator, Assignee, Start, ItemDue);
        del.IsDeleted = true;
        _db.ActionItems.AddRange(i1, i2, del);
        await _db.SaveChangesAsync();
        (_ws, _project, _milestone, _item1, _item2, _itemDeleted) = (ws.Id, p.Id, m.Id, i1.Id, i2.Id, del.Id);

        if (baseline)
        {
            var tracked = await _db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == p.Id);
            (await ProjectBaseline.CaptureAsync(_db, tracked)).Should().BeTrue();
            await _db.SaveChangesAsync();
        }
        _db.ChangeTracker.Clear();
    }

    private static ActionItem NewItem(Guid ws, Guid project, Guid milestone, string creator, string assignee, DateTime start, DateTime due)
    {
        var item = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-SB-" + Guid.NewGuid().ToString("N")[..5], Title = "Item " + assignee,
            Description = "", WorkspaceId = ws, ProjectId = project, MilestoneId = milestone, IsStandalone = false,
            Priority = ActionPriority.Medium, Status = ActionStatus.ToDo, StartDate = start, DueDate = due,
            CreatedByUserId = creator, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        item.Assignees.Add(new ActionItemAssignee { ActionItemId = item.Id, UserId = assignee });
        return item;
    }

    private ScheduleBaselineTests As(string? user)
    {
        _user = user;
        _db.ChangeTracker.Clear();
        return this;
    }

    private async Task SetStatusAsync(ProjectStatus status)
    {
        var u = _user;
        _user = null;
        (await _db.Projects.IgnoreQueryFilters().FirstAsync(p => p.Id == _project)).Status = status;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        _user = u;
    }

    // ── Services ──────────────────────────────────────────────────────────────

    private static IOptions<AppSettings> Settings() => Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" });

    private static IServiceScopeFactory ScopeFactory(IActionItemWorkflowService? workflow = null)
    {
        var provider = new Mock<IServiceProvider>();
        if (workflow is not null)
            provider.Setup(p => p.GetService(typeof(IActionItemWorkflowService))).Returns(workflow);
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
        var factory = new Mock<IServiceScopeFactory>();
        factory.Setup(f => f.CreateScope()).Returns(scope.Object);
        return factory.Object;
    }

    private ActionItemWorkflowService Workflow() =>
        new(_db, Mock.Of<INotificationService>(), Mock.Of<IEmailSender>(), Settings(), ScopeFactory(),
            NullLogger<ActionItemWorkflowService>.Instance, _calendars);

    private ActionItemService Items() =>
        new(_db, NullLogger<ActionItemService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
            Settings(), ScopeFactory(Workflow()), _calendars, TagTestHelpers.NewTagService(_db), Mock.Of<IOfficeScopeService>());

    private MilestoneService Milestones() =>
        new(_db, NullLogger<MilestoneService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
            Settings(), ScopeFactory(), _calendars);

    private ProjectService Projects() =>
        new(_db, NullLogger<ProjectService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
            Settings(), ScopeFactory(), _calendars,
            Mock.Of<ActionTracker.Application.Features.ProjectClassifications.Interfaces.IProjectClassificationService>(),
            ProjectPeopleTestHelpers.NewPeopleService(_db));

    private ProjectWorkflowService ProjectWorkflow() =>
        new(_db, Mock.Of<INotificationService>(), Mock.Of<IEmailSender>(), Settings(), NullLogger<ProjectWorkflowService>.Instance);

    // ── Payloads ──────────────────────────────────────────────────────────────

    private async Task<ProjectUpdateDto> ProjectPutAsync(DateTime? start = null, DateTime? end = null, string? reason = null)
    {
        var u = _user;
        _user = null;
        var p = await _db.Projects.IgnoreQueryFilters().AsNoTracking().FirstAsync(x => x.Id == _project);
        _user = u;
        return new ProjectUpdateDto
        {
            Name = p.Name, ProjectType = p.ProjectType, Status = p.Status, Priority = p.Priority,
            StrategicObjectiveId = p.StrategicObjectiveId,
            ProjectManagerUserId = p.ProjectManagerUserId, SponsorUserIds = new List<string> { Sponsor, Inactive },
            PlannedStartDate = start ?? p.PlannedStartDate, PlannedEndDate = end ?? p.PlannedEndDate,
            ActualStartDate = p.ActualStartDate, ScheduleChangeReason = reason,
        };
    }

    private async Task<MilestoneUpdateDto> MilestonePutAsync(Guid? milestoneId = null, DateTime? start = null, DateTime? due = null, string? reason = null)
    {
        var u = _user;
        _user = null;
        var m = await _db.Milestones.IgnoreQueryFilters().AsNoTracking().FirstAsync(x => x.Id == (milestoneId ?? _milestone));
        _user = u;
        return new MilestoneUpdateDto
        {
            Name = m.Name, SequenceOrder = m.SequenceOrder, Phase = m.Phase, PlannedStartDate = start ?? m.PlannedStartDate,
            PlannedDueDate = due ?? m.PlannedDueDate, Status = m.Status, CompletionPercentage = m.CompletionPercentage,
            ScheduleChangeReason = reason,
        };
    }

    private static ActionItemUpdateDto ItemDates(Guid id, DateTime? start = null, DateTime? due = null, string? reason = null) =>
        new() { Id = id, StartDate = start, DueDate = due, ScheduleChangeReason = reason };

    private async Task<T> Stored<T>(Func<AppDbContext, IQueryable<T>> query)
    {
        var u = _user;
        _user = null;
        _db.ChangeTracker.Clear();
        var result = await query(_db).FirstAsync();
        _user = u;
        return result;
    }

    private Task<Project> StoredProject() => Stored(db => db.Projects.IgnoreQueryFilters().AsNoTracking().Where(p => p.Id == _project));
    private Task<Milestone> StoredMilestone(Guid? id = null)
    {
        var target = id ?? _milestone;
        return Stored(db => db.Milestones.IgnoreQueryFilters().AsNoTracking().Where(m => m.Id == target));
    }
    private Task<ActionItem> StoredItem(Guid id) => Stored(db => db.ActionItems.IgnoreQueryFilters().AsNoTracking().Where(a => a.Id == id));

    private async Task<List<ProjectScheduleChange>> ChangesAsync()
    {
        var u = _user;
        _user = null;
        _db.ChangeTracker.Clear();
        var rows = await _db.ProjectScheduleChanges.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.ProjectId == _project).OrderBy(c => c.ChangedAt).ToListAsync();
        _user = u;
        return rows;
    }

    // ── Rule 1: the baseline ─────────────────────────────────────────────────

    [Fact]
    public async Task Approval_writes_the_baseline_of_the_project_its_milestones_and_its_items_and_a_later_edit_never_changes_it()
    {
        await SeedAsync(ProjectStatus.Draft, ProjectType.Strategic);

        var submitted = await As(Lead).ProjectWorkflow().SubmitForApprovalAsync(new SubmitProjectApprovalRequestDto { ProjectId = _project, Reason = "Go" }, Lead);
        (await StoredProject()).BaselinePlannedEndDate.Should().BeNull("submitted, not yet approved");

        await As(Approver).ProjectWorkflow().ReviewApprovalRequestAsync(new ReviewProjectApprovalRequestDto { RequestId = submitted.Id, IsApproved = true }, Approver);

        var project = await StoredProject();
        project.Status.Should().Be(ProjectStatus.Active);
        (project.BaselinePlannedStartDate, project.BaselinePlannedEndDate, project.IsBaselined).Should().Be((Start, End, true));
        var m = await StoredMilestone();
        (m.BaselinePlannedStartDate, m.BaselinePlannedDueDate).Should().Be((Start, MsDue));
        var i1 = await StoredItem(_item1);
        (i1.BaselineStartDate, i1.BaselineDueDate).Should().Be((Start, ItemDue));
        (await StoredItem(_item2)).BaselineDueDate.Should().Be(ItemDue);
        (await StoredItem(_itemDeleted)).BaselineDueDate.Should().BeNull("a soft-deleted item gets none");

        // A later edit by a manager changes the plan, never the baseline.
        await As(Lead).Projects().UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul, reason: "Scope grew"), default);
        await As(Lead).Milestones().UpdateAsync(_project, _milestone, await MilestonePutAsync(due: Wed26), default);
        await As(Lead).Items().UpdateAsync(_item1, ItemDates(_item1, due: Wed19), Lead, default);

        project = await StoredProject();
        (project.PlannedEndDate, project.BaselinePlannedEndDate).Should().Be((Fri5Jul, End));
        m = await StoredMilestone();
        (m.PlannedDueDate, m.BaselinePlannedDueDate).Should().Be((Wed26, MsDue));
        i1 = await StoredItem(_item1);
        (i1.DueDate, i1.BaselineDueDate).Should().Be((Wed19, ItemDue));
    }

    [Fact]
    public async Task Operational_submit_writes_the_baseline_and_a_second_capture_changes_nothing()
    {
        await SeedAsync(ProjectStatus.Draft);
        await As(Lead).ProjectWorkflow().SubmitForApprovalAsync(new SubmitProjectApprovalRequestDto { ProjectId = _project, Reason = "Go" }, Lead);

        var project = await StoredProject();
        (project.Status, project.BaselinePlannedEndDate, project.IsBaselined).Should().Be((ProjectStatus.Active, End, true));
        (await StoredMilestone()).BaselinePlannedDueDate.Should().Be(MsDue);
        (await StoredItem(_item1)).BaselineDueDate.Should().Be(ItemDue);

        // Taken once: a second capture (after a manager moved the plan) changes nothing.
        await As(Lead).Projects().UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul, reason: "Later"), default);
        As(null);
        var tracked = await _db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == _project);
        (await ProjectBaseline.CaptureAsync(_db, tracked)).Should().BeFalse();
        await _db.SaveChangesAsync();
        (await StoredProject()).BaselinePlannedEndDate.Should().Be(End);
    }

    [Fact]
    public async Task The_baseline_reaches_rows_the_approver_cannot_see_in_a_private_workspace()
    {
        await SeedAsync(ProjectStatus.Active, isPrivate: true);
        As(Outsider);
        (await _db.Milestones.AnyAsync(m => m.ProjectId == _project)).Should().BeFalse("the outsider sees nothing of it");
        var tracked = await _db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == _project);
        await ProjectBaseline.CaptureAsync(_db, tracked);
        await _db.SaveChangesAsync();

        (await StoredMilestone()).BaselinePlannedDueDate.Should().Be(MsDue);
        (await StoredItem(_item2)).BaselineDueDate.Should().Be(ItemDue);
    }

    // ── Rules 2, 3, 6: Active and On Hold ────────────────────────────────────

    [Theory]
    [InlineData(ProjectStatus.Active, Lead)]
    [InlineData(ProjectStatus.Active, AddPm)]
    [InlineData(ProjectStatus.Active, WsAdmin)]
    [InlineData(ProjectStatus.OnHold, Lead)]
    public async Task A_manager_changes_project_milestone_and_item_dates_directly_and_each_change_is_recorded(ProjectStatus status, string manager)
    {
        await SeedAsync(status, baseline: true);

        await As(manager).Projects().UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul, reason: "Supplier late"), default);
        await As(manager).Milestones().UpdateAsync(_project, _milestone, await MilestonePutAsync(due: Wed26, reason: "Testing takes longer"), default);
        await As(manager).Items().UpdateAsync(_item1, ItemDates(_item1, start: Mon10, due: Wed19), manager, default);

        var changes = await ChangesAsync();
        changes.Should().HaveCount(3);
        changes.Should().OnlyContain(c => c.ChangedByUserId == manager && c.Cause == ScheduleChangeCause.Direct);

        var p = changes.Single(c => c.RecordType == ScheduleChangeRecordType.Project);
        (p.OldStartDate, p.OldEndDate, p.NewStartDate, p.NewEndDate, p.Reason).Should().Be((Start, End, Start, Fri5Jul, "Supplier late"));
        var m = changes.Single(c => c.RecordType == ScheduleChangeRecordType.Milestone);
        (m.RecordId, m.OldEndDate, m.NewEndDate, m.Reason).Should().Be((_milestone, MsDue, Wed26, "Testing takes longer"));
        var i = changes.Single(c => c.RecordType == ScheduleChangeRecordType.ActionItem);
        (i.RecordId, i.OldStartDate, i.OldEndDate, i.NewStartDate, i.NewEndDate, i.Reason)
            .Should().Be((_item1, Start, ItemDue, Mon10, Wed19, (string?)null));

        // The project was not sent back for approval (rule 8).
        (await StoredProject()).Status.Should().Be(status);
    }

    [Theory]
    [InlineData(ProjectStatus.Active)]
    [InlineData(ProjectStatus.OnHold)]
    public async Task An_assignee_who_does_not_manage_is_refused_and_can_raise_a_request_and_a_reader_is_refused(ProjectStatus status)
    {
        await SeedAsync(status, baseline: true);

        foreach (var (worker, item) in new[] { (Assignee, _item1), (Creator, _item1), (Team, _item2) })
        {
            await As(worker).Items().Invoking(s => s.UpdateAsync(item, ItemDates(item, due: Wed19), worker, default))
                .Should().ThrowAsync<ProjectAccessDeniedException>().WithMessage(ProjectAccessDeniedException.PlannedDatesManagersOnly);
        }

        var request = await As(Assignee).Workflow().CreateDateChangeRequestAsync(
            new CreateDateChangeRequestDto { ActionItemId = _item1, NewStartDate = Start, NewDueDate = Wed19, Reason = "Waiting for parts" }, Assignee);
        request.Status.Should().Be("Pending");
        (await StoredItem(_item1)).DueDate.Should().Be(ItemDue, "a request changes nothing until it is approved");

        // Readers: the viewer and the sponsor of the project, and an unlinked workspace member.
        foreach (var reader in new[] { Viewer, Sponsor, Outsider })
        {
            await As(reader).Items().Invoking(s => s.UpdateAsync(_item1, ItemDates(_item1, due: Wed19), reader, default))
                .Should().ThrowAsync<ProjectAccessDeniedException>(reader);
            await As(reader).Milestones().Invoking(async s => await s.UpdateAsync(_project, _milestone, await MilestonePutAsync(due: Wed26), default))
                .Should().ThrowAsync<ProjectAccessDeniedException>(reader);
            await As(reader).Projects().Invoking(async s => await s.UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul, reason: "x"), default))
                .Should().ThrowAsync<ProjectAccessDeniedException>(reader);
        }
        (await ChangesAsync()).Should().BeEmpty();
    }

    // ── Rule 4: closed projects and Draft ────────────────────────────────────

    [Theory]
    [InlineData(ProjectStatus.PendingApproval)]
    [InlineData(ProjectStatus.Completed)]
    [InlineData(ProjectStatus.Cancelled)]
    public async Task Pending_Approval_Completed_and_Cancelled_refuse_every_planned_date_change(ProjectStatus status)
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);
        var request = await As(Assignee).Workflow().CreateDateChangeRequestAsync(
            new CreateDateChangeRequestDto { ActionItemId = _item1, NewStartDate = Start, NewDueDate = Wed19, Reason = "r" }, Assignee);
        await SetStatusAsync(status);

        await As(Lead).Projects().Invoking(async s => await s.UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul, reason: "x"), default))
            .Should().ThrowAsync<ProjectClosedForChangesException>().WithMessage(ProjectContentRules.PlannedDatesClosedReason(status)!);
        await As(Lead).Milestones().Invoking(async s => await s.UpdateAsync(_project, _milestone, await MilestonePutAsync(due: Wed26), default))
            .Should().ThrowAsync<ProjectClosedForChangesException>();
        await As(Lead).Items().Invoking(s => s.UpdateAsync(_item1, ItemDates(_item1, due: Wed19), Lead, default))
            .Should().ThrowAsync<ProjectClosedForChangesException>();
        await As(Team).Workflow().Invoking(s => s.CreateDateChangeRequestAsync(
                new CreateDateChangeRequestDto { ActionItemId = _item2, NewDueDate = Wed19, Reason = "r" }, Team))
            .Should().ThrowAsync<ProjectClosedForChangesException>();

        // D2: an earlier request cannot be approved into a closed project either.
        await As(Lead).Workflow().Invoking(s => s.ReviewRequestAsync(request.Id, new ReviewWorkflowRequestDto { IsApproved = true }, Lead))
            .Should().ThrowAsync<ProjectClosedForChangesException>();

        (await StoredItem(_item1)).DueDate.Should().Be(ItemDue);
        (await StoredProject()).PlannedEndDate.Should().Be(End);
        (await ChangesAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Draft_behaves_as_before_workers_change_item_dates_nothing_is_recorded_no_reason_is_needed()
    {
        await SeedAsync(ProjectStatus.Draft);

        (await As(Assignee).Items().UpdateAsync(_item1, ItemDates(_item1, due: Wed19), Assignee, default)).DueDate.Should().Be(Wed19);
        await As(Lead).Milestones().UpdateAsync(_project, _milestone, await MilestonePutAsync(due: Wed26), default);
        await As(Lead).Projects().UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul), default);

        (await StoredProject()).PlannedEndDate.Should().Be(Fri5Jul);
        (await ChangesAsync()).Should().BeEmpty("no baseline yet");
        await As(Viewer).Items().Invoking(s => s.UpdateAsync(_item1, ItemDates(_item1, due: Thu20), Viewer, default))
            .Should().ThrowAsync<ProjectAccessDeniedException>("a reader is refused in Draft too");
    }

    // ── Rule 5: nesting and working days still apply ─────────────────────────

    [Fact]
    public async Task A_direct_change_that_breaks_nesting_or_lands_on_a_non_working_day_is_refused_with_the_reason()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);

        await As(Lead).Items().Invoking(s => s.UpdateAsync(_item1, ItemDates(_item1, due: Sat15), Lead, default))
            .Should().ThrowAsync<NonWorkingDateException>().WithMessage("*2030-06-15 (Saturday) is not a working day*");
        await As(Lead).Items().Invoking(s => s.UpdateAsync(_item1, ItemDates(_item1, due: Wed26), Lead, default))
            .Should().ThrowAsync<PlannedDatesOutsideException>().WithMessage("*after the end of milestone*\"M\"*");
        await As(Lead).Milestones().Invoking(async s => await s.UpdateAsync(_project, _milestone, await MilestonePutAsync(due: Wed12), default))
            .Should().ThrowAsync<PlannedDatesOutsideException>().WithMessage("*Item s-assignee*");
        await As(Lead).Projects().Invoking(async s => await s.UpdateAsync(_project, await ProjectPutAsync(end: Wed19), default))
            .Should().ThrowAsync<PlannedDatesOutsideException>().WithMessage("*\"M\"*");
        await As(Lead).Milestones().Invoking(async s => await s.UpdateAsync(_project, _milestone, await MilestonePutAsync(due: Fri5Jul), default))
            .Should().ThrowAsync<PlannedDatesOutsideException>("a milestone stays inside the project");

        (await ChangesAsync()).Should().BeEmpty("nothing refused is recorded");
    }

    [Fact]
    public async Task On_an_active_project_General_widens_for_a_manager_and_never_for_a_worker_and_the_widening_is_recorded()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);
        As(null);
        var general = new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = "MS-SB-GEN", Name = "General", ProjectId = _project, SequenceOrder = 2,
            IsGeneral = true, PlannedStartDate = Mon10, PlannedDueDate = ItemDue, CreatedAt = DateTime.UtcNow,
        };
        _db.Milestones.Add(general);
        await _db.SaveChangesAsync();

        // A worker moving their item into General would widen it: refused.
        await As(Assignee).Items().Invoking(s => s.UpdateAsync(_item1, new ActionItemUpdateDto { Id = _item1, MilestoneId = Guid.Empty }, Assignee, default))
            .Should().ThrowAsync<PlannedDatesOutsideException>().WithMessage("*" + GeneralMilestone.WidenManagersOnly);

        // A manager adding an item outside it: widened, within the project, and recorded.
        await As(Lead).Items().CreateAsync(new ActionItemCreateDto
        {
            Title = "New", Description = "", WorkspaceId = _ws, ProjectId = _project, AssigneeIds = new List<string> { Assignee },
            Priority = ActionPriority.Medium, Status = ActionStatus.ToDo, StartDate = Start, DueDate = Thu20,
        }, Lead, default);
        var widened = await StoredMilestone(general.Id);
        (widened.PlannedStartDate, widened.PlannedDueDate).Should().Be((Start, Thu20));
        var change = (await ChangesAsync()).Should().ContainSingle().Subject;
        (change.RecordId, change.Cause, change.OldStartDate, change.OldEndDate, change.NewStartDate, change.NewEndDate, change.ChangedByUserId)
            .Should().Be((general.Id, ScheduleChangeCause.WidenedForItem, Mon10, ItemDue, Start, Thu20, Lead));
    }

    [Fact]
    public async Task D7_on_an_active_project_General_follows_a_change_of_the_projects_dates_and_that_is_recorded()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);
        As(null);
        var general = new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = "MS-SB-GEN", Name = "General", ProjectId = _project, SequenceOrder = 2,
            IsGeneral = true, PlannedStartDate = Start, PlannedDueDate = End, CreatedAt = DateTime.UtcNow,
        };
        _db.Milestones.Add(general);
        await _db.SaveChangesAsync();

        await As(Lead).Projects().UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul, reason: "More scope"), default);

        (await StoredMilestone(general.Id)).PlannedDueDate.Should().Be(Fri5Jul);
        var changes = await ChangesAsync();
        changes.Should().HaveCount(2);
        var follows = changes.Single(c => c.RecordType == ScheduleChangeRecordType.Milestone);
        (follows.RecordId, follows.Cause, follows.OldEndDate, follows.NewEndDate).Should().Be((general.Id, ScheduleChangeCause.FollowsProject, End, Fri5Jul));
    }

    // ── Rule 7: variance and "added after approval" ──────────────────────────

    [Fact]
    public async Task A_record_added_after_the_baseline_shows_no_variance_and_is_marked_added_after_approval()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);

        var newMilestone = await As(Lead).Milestones().CreateAsync(_project, new MilestoneCreateDto
        {
            Name = "Added", SequenceOrder = 3, PlannedStartDate = Mon10, PlannedDueDate = Wed26,
        }, default);
        var newItem = await As(Lead).Items().CreateAsync(new ActionItemCreateDto
        {
            Title = "Added item", Description = "", WorkspaceId = _ws, ProjectId = _project, MilestoneId = newMilestone.Id,
            AssigneeIds = new List<string> { Assignee }, Priority = ActionPriority.Medium, Status = ActionStatus.ToDo,
            StartDate = Mon10, DueDate = Wed19,
        }, Lead, default);

        newItem.AddedAfterBaseline.Should().BeTrue();
        (newItem.BaselineDueDate, newItem.PlannedEndBaselineVarianceDays, newItem.ActualEndBaselineVarianceDays)
            .Should().Be(((DateTime?)null, (int?)null, (int?)null));
        var milestones = await As(Viewer).Milestones().GetByProjectAsync(_project, default);
        var added = milestones.Single(m => m.Id == newMilestone.Id);
        (added.AddedAfterBaseline, added.PlannedEndBaselineVarianceDays).Should().Be((true, (int?)null));

        // A baselined record: no flag, the variance once the plan moves.
        await As(Lead).Items().UpdateAsync(_item1, ItemDates(_item1, due: Wed19), Lead, default);
        var moved = (await As(Viewer).Items().GetByIdAsync(_item1, default))!;
        (moved.AddedAfterBaseline, moved.BaselineDueDate, moved.PlannedEndBaselineVarianceDays).Should().Be((false, ItemDue, 5));
        var m = (await As(Viewer).Milestones().GetByProjectAsync(_project, default)).Single(x => x.Id == _milestone);
        (m.AddedAfterBaseline, m.PlannedEndBaselineVarianceDays).Should().Be((false, 0));

        await As(Lead).Projects().UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul, reason: "Later"), default);
        var project = (await As(Viewer).Projects().GetByIdAsync(_project, default))!;
        (project.HasBaseline, project.BaselinePlannedEndDate, project.PlannedEndBaselineVarianceDays).Should().Be((true, End, 7));
    }

    // ── D3, D8, D6 ────────────────────────────────────────────────────────────

    [Fact]
    public async Task D3_a_reason_is_required_when_the_projects_planned_end_moves_later_after_the_baseline_and_optional_otherwise()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);

        await As(Lead).Projects().Invoking(async s => await s.UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul), default))
            .Should().ThrowAsync<ProjectRuleViolationException>().WithMessage(ScheduleChangeLog.ReasonRequiredForLaterEnd);
        await As(Lead).Projects().Invoking(async s => await s.UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul, reason: new string('x', 1001)), default))
            .Should().ThrowAsync<ProjectRuleViolationException>().WithMessage(ScheduleChangeLog.ReasonTooLong);

        await As(Lead).Projects().UpdateAsync(_project, await ProjectPutAsync(start: Utc(2030, 5, 27)), default);   // start earlier: no reason needed
        await As(Lead).Milestones().UpdateAsync(_project, _milestone, await MilestonePutAsync(due: Wed26), default);   // milestone end later: optional
        await As(Lead).Projects().UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul, reason: "  Scope added  "), default);

        (await ChangesAsync()).Select(c => c.Reason).Should().Equal(null, null, "Scope added");
    }

    [Fact]
    public async Task D8_moving_an_item_to_another_project_clears_its_baseline()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);
        As(null);
        var other = new Project
        {
            Id = Guid.NewGuid(), ProjectCode = "PRJ-SB-OTHER", Name = "Other", WorkspaceId = _ws, ProjectType = ProjectType.Operational,
            Status = ProjectStatus.Draft, Priority = ActionPriority.Medium, ProjectManagerUserId = Lead,
            PlannedStartDate = Start, PlannedEndDate = End, CreatedAt = DateTime.UtcNow,
        };
        _db.Projects.Add(other);
        await _db.SaveChangesAsync();

        await As(WsAdmin).Items().UpdateAsync(_item1, new ActionItemUpdateDto { Id = _item1, ProjectId = other.Id }, WsAdmin, default);
        var moved = await StoredItem(_item1);
        (moved.ProjectId, moved.BaselineStartDate, moved.BaselineDueDate).Should().Be((other.Id, (DateTime?)null, (DateTime?)null));
    }

    [Fact]
    public void D6_the_re_baselining_endpoint_is_gone()
    {
        typeof(ActionTracker.API.Controllers.MilestonesController).GetMethods()
            .Should().NotContain(m => m.Name == "Baseline");
        typeof(ActionTracker.Application.Features.Milestones.Interfaces.IMilestoneService).GetMethods()
            .Should().NotContain(m => m.Name == "BaselineMilestonesAsync");
    }

    // ── D1, D2: requests on project items ────────────────────────────────────

    [Fact]
    public async Task D1_project_item_requests_are_reviewed_by_the_projects_managers_and_never_by_the_requester()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);
        var request = await As(Assignee).Workflow().CreateDateChangeRequestAsync(
            new CreateDateChangeRequestDto { ActionItemId = _item1, NewDueDate = Wed19, Reason = "r" }, Assignee);

        // The item's creator (not a manager) no longer reviews a project item's request.
        (await As(Creator).Workflow().CanUserReviewAsync(_item1, Creator)).Should().BeFalse();
        (await As(Creator).Workflow().GetPendingRequestsForReviewerAsync(Creator, 1, 20)).Items.Should().BeEmpty();
        await As(Creator).Workflow().Invoking(s => s.ReviewRequestAsync(request.Id, new ReviewWorkflowRequestDto { IsApproved = true }, Creator))
            .Should().ThrowAsync<ProjectAccessDeniedException>().WithMessage(ProjectAccessDeniedException.ProjectRequestReviewersOnly);
        await As(Assignee).Workflow().Invoking(s => s.ReviewRequestAsync(request.Id, new ReviewWorkflowRequestDto { IsApproved = true }, Assignee))
            .Should().ThrowAsync<ProjectAccessDeniedException>().WithMessage(ProjectAccessDeniedException.OwnRequest);

        foreach (var manager in new[] { Lead, AddPm, WsAdmin })
        {
            (await As(manager).Workflow().CanUserReviewAsync(_item1, manager)).Should().BeTrue(manager);
            (await As(manager).Workflow().GetPendingRequestsForReviewerAsync(manager, 1, 20)).Items.Select(r => r.Id).Should().Contain(request.Id, manager);
            (await As(manager).Workflow().GetPendingSummaryAsync(manager)).PendingDateChanges.Should().Be(1, manager);
        }

        // A manager's own request is reviewed by another manager.
        var own = await As(Lead).Workflow().CreateDateChangeRequestAsync(
            new CreateDateChangeRequestDto { ActionItemId = _item2, NewDueDate = Wed19, Reason = "mine" }, Lead);
        (await As(Lead).Workflow().GetPendingRequestsForReviewerAsync(Lead, 1, 20)).Items.Select(r => r.Id).Should().NotContain(own.Id);
        await As(Lead).Workflow().Invoking(s => s.ReviewRequestAsync(own.Id, new ReviewWorkflowRequestDto { IsApproved = true }, Lead))
            .Should().ThrowAsync<ProjectAccessDeniedException>().WithMessage(ProjectAccessDeniedException.OwnRequest);
        await As(AddPm).Workflow().ReviewRequestAsync(own.Id, new ReviewWorkflowRequestDto { IsApproved = true }, AddPm);
        (await StoredItem(_item2)).DueDate.Should().Be(Wed19);

        // Standalone items: unchanged — the creator reviews.
        As(null);
        var standalone = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-SB-ST", Title = "Standalone", Description = "", WorkspaceId = _ws, IsStandalone = true,
            Priority = ActionPriority.Medium, Status = ActionStatus.ToDo, StartDate = Start, DueDate = ItemDue,
            CreatedByUserId = Creator, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        standalone.Assignees.Add(new ActionItemAssignee { ActionItemId = standalone.Id, UserId = Assignee });
        _db.ActionItems.Add(standalone);
        await _db.SaveChangesAsync();
        var standaloneRequest = await As(Assignee).Workflow().CreateDateChangeRequestAsync(
            new CreateDateChangeRequestDto { ActionItemId = standalone.Id, NewDueDate = Wed19, Reason = "r" }, Assignee);
        (await As(Creator).Workflow().GetPendingRequestsForReviewerAsync(Creator, 1, 20)).Items.Select(r => r.Id).Should().Contain(standaloneRequest.Id);
        await As(Creator).Workflow().ReviewRequestAsync(standaloneRequest.Id, new ReviewWorkflowRequestDto { IsApproved = true }, Creator);
    }

    [Fact]
    public async Task D2_approval_rechecks_nesting_and_records_the_change_by_the_reviewer_with_the_requests_reason()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);
        var request = await As(Assignee).Workflow().CreateDateChangeRequestAsync(
            new CreateDateChangeRequestDto { ActionItemId = _item1, NewStartDate = Start, NewDueDate = Thu20, Reason = "Parts arrive late" }, Assignee);

        // The milestone shrinks meanwhile (the item's current dates still fit): the approval no longer fits.
        await As(Lead).Milestones().UpdateAsync(_project, _milestone, await MilestonePutAsync(due: Wed19), default);
        await As(Lead).Workflow().Invoking(s => s.ReviewRequestAsync(request.Id, new ReviewWorkflowRequestDto { IsApproved = true }, Lead))
            .Should().ThrowAsync<PlannedDatesOutsideException>().WithMessage("*Requested planned end*");

        await As(Lead).Milestones().UpdateAsync(_project, _milestone, await MilestonePutAsync(due: MsDue), default);
        await As(AddPm).Workflow().ReviewRequestAsync(request.Id, new ReviewWorkflowRequestDto { IsApproved = true }, AddPm);

        (await StoredItem(_item1)).DueDate.Should().Be(Thu20);
        var change = (await ChangesAsync()).Single(c => c.RecordType == ScheduleChangeRecordType.ActionItem);
        (change.Cause, change.ChangedByUserId, change.Reason, change.WorkflowRequestId, change.OldEndDate, change.NewEndDate)
            .Should().Be((ScheduleChangeCause.ApprovedRequest, AddPm, "Parts arrive late", (Guid?)request.Id, ItemDue, Thu20));
    }

    // ── Rule 8 (D4): the notification ────────────────────────────────────────

    [Fact]
    public async Task D4_a_new_planned_end_is_told_to_the_lead_PM_the_additional_PMs_and_the_sponsors_never_the_actor()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);
        As(null);
        (await _db.Projects.FirstAsync(p => p.Id == _project)).Name = "<b>Big</b> & co";
        await _db.SaveChangesAsync();
        var notifications = new List<CreateNotificationDto>();
        var notifier = new Mock<INotificationService>();
        notifier.Setup(n => n.CreateAsync(It.IsAny<CreateNotificationDto>()))
            .Callback<CreateNotificationDto>(notifications.Add).ReturnsAsync(new NotificationDto());
        var mails = new List<(string Key, Dictionary<string, string> Values, List<string> To)>();
        var sender = new Mock<IEmailSender>();
        sender.Setup(s => s.SendEmailAsync(It.IsAny<string>(), It.IsAny<Dictionary<string, string>>(), It.IsAny<List<string>>(),
                It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<string?>()))
            .Callback<string, Dictionary<string, string>, List<string>, string?, Guid?, string?>((k, v, to, _, _, _) => mails.Add((k, v, to)))
            .Returns(Task.CompletedTask);
        var helper = new WorkflowNotificationHelper(_db, notifier.Object, sender.Object, Settings(), NullLogger<WorkflowNotificationHelper>.Instance);

        await helper.NotifyProjectPlannedEndChangedAsync(_project, End, Fri5Jul, "Late <supplier>", AddPm);

        notifications.Select(n => n.UserId).Should().BeEquivalentTo(new[] { Lead, Sponsor }, "the actor (an additional PM) and the inactive sponsor are left out");
        mails.Should().OnlyContain(m => m.Key == "Project.PlannedEndChanged");
        mails.SelectMany(m => m.To).Should().BeEquivalentTo(new[] { Lead + "@ku.test", Sponsor + "@ku.test" });
        var values = mails[0].Values;
        values["ProjectName"].Should().Be("&lt;b&gt;Big&lt;/b&gt; &amp; co");
        values["Reason"].Should().Be("Late &lt;supplier&gt;");
        (values["OldPlannedEnd"], values["NewPlannedEnd"], values["BaselineEnd"]).Should().Be(("2030-06-28", "2030-07-05", "2030-06-28"));
        values["VarianceText"].Should().Be("7 days later than the baseline");

        // The additional PM is told when someone else changes it.
        notifications.Clear();
        await helper.NotifyProjectPlannedEndChangedAsync(_project, Fri5Jul, End, null, Lead);
        notifications.Select(n => n.UserId).Should().BeEquivalentTo(new[] { AddPm, Sponsor });
        EmailTemplateSeeder.SeedTemplates().Should().ContainSingle(t => t.TemplateKey == "Project.PlannedEndChanged");
    }

    // ── Rule 6: the list ─────────────────────────────────────────────────────

    [Fact]
    public async Task Schedule_changes_are_listed_newest_first_for_everyone_who_sees_the_project_and_hidden_from_others()
    {
        await SeedAsync(ProjectStatus.Active, isPrivate: true, baseline: true);
        await As(Lead).Items().UpdateAsync(_item1, ItemDates(_item1, due: Wed19), Lead, default);
        await As(Lead).Projects().UpdateAsync(_project, await ProjectPutAsync(end: Fri5Jul, reason: "Later"), default);
        await As(Lead).Items().DeleteAsync(_item1, default);

        foreach (var reader in new[] { Viewer, Sponsor, Team, WsAdmin })
        {
            var list = (await As(reader).Projects().GetScheduleChangesAsync(_project, default))!;
            list.HasBaseline.Should().BeTrue(reader);
            list.Changes.Select(c => c.RecordType).Should().Equal(new[] { ScheduleChangeRecordType.Project, ScheduleChangeRecordType.ActionItem }, reader);
            var item = list.Changes[1];
            (item.EndShiftDays, item.RecordAvailable, item.ChangedByName).Should().Be((5, false, Lead + " x"), "the deleted item is not linked");
        }
        (await As(Outsider).Projects().GetScheduleChangesAsync(_project, default)).Should().BeNull("a private workspace's outsider");
        (await As(Lead).Projects().GetScheduleChangesAsync(Guid.NewGuid(), default)).Should().BeNull();
    }

    // ── Pure rules ────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ProjectStatus.Draft, false, true)]
    [InlineData(ProjectStatus.Draft, true, true)]
    [InlineData(ProjectStatus.Active, true, true)]
    [InlineData(ProjectStatus.OnHold, true, true)]
    [InlineData(ProjectStatus.Active, false, false)]
    [InlineData(ProjectStatus.OnHold, false, false)]
    [InlineData(ProjectStatus.PendingApproval, true, false)]
    [InlineData(ProjectStatus.Completed, true, false)]
    [InlineData(ProjectStatus.Cancelled, true, false)]
    public void Planned_dates_are_editable_in_Draft_and_by_managers_on_Active_and_On_Hold(ProjectStatus status, bool manages, bool editable)
        => ProjectContentRules.PlannedDatesEditable(status, manages).Should().Be(editable);

    [Fact]
    public void Variance_and_reason_helpers()
    {
        ProjectBaseline.VarianceDays(Wed19, ItemDue).Should().Be(5);
        ProjectBaseline.VarianceDays(Start, ItemDue).Should().Be(-11);
        ProjectBaseline.VarianceDays(null, ItemDue).Should().BeNull();
        ScheduleChangeLog.CleanReason("   ").Should().BeNull();
        ScheduleChangeLog.CleanReason(" ok ").Should().Be("ok");
        FluentActions.Invoking(() => ScheduleChangeLog.CleanReason(new string('x', 1001))).Should().Throw<ProjectRuleViolationException>();
    }
}
