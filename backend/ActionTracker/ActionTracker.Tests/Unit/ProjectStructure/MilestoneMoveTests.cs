using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Milestones.DTOs;
using ActionTracker.Application.Features.Milestones.Services;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Data.Seeders;
using ActionTracker.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectStructure;

/// <summary>
/// WO-2026-11 P-3 (item 7): moving a milestone with its action items — the milestone PUT with
/// <c>MoveActionItems</c>. On the EF model (InMemory) with the seeded "KU Standard" calendar
/// (Mon–Fri). Project 2030-06-03 (Mon) – 07-19 (Fri); milestone M 06-10 (Mon) – 06-21 (Fri) with
/// item 1 06-10 – 06-14 (sub-items S1 06-11 – 06-13, S2 no start – 06-14, S3 deleted), item 2
/// 06-17 – 06-21, item 3 no start – 06-19 (Wed), a deleted item; milestone M2 06-24 – 07-05 with
/// its own item. Rules: both dates move by the same N working days (else 400); every item whose
/// planned dates the caller could change moves N working days and is recorded after the baseline
/// (cause FollowsMilestone, the milestone's reason); a Done item stays and refuses a move that
/// leaves it outside; a Cancelled item moves but its sub-items stay; an item the caller cannot see
/// refuses the move (409); one save, so a refusal changes nothing; without the option, as before.
/// </summary>
public class MilestoneMoveTests : IDisposable
{
    private const string Lead = "mm-lead", WsAdmin = "mm-wsadmin", Creator = "mm-creator", Assignee = "mm-assignee", Team = "mm-team";
    private static readonly string[] People = { Lead, WsAdmin, Creator, Assignee, Team };

    private static DateTime D(int m, int d) => new(2030, m, d, 0, 0, 0, DateTimeKind.Utc);

    private string? _user;
    private readonly AppDbContext _db;
    private readonly WorkCalendarService _calendars;
    private Guid _ws, _project, _m, _m2, _i1, _i2, _i3, _iDeleted, _iOther, _s1, _s2, _s3;

    public MilestoneMoveTests()
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.UserId).Returns(() => _user);
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, currentUser.Object);
        var resolver = new Mock<IWorkspaceAccessResolver>();
        resolver.Setup(r => r.GetVisibleWorkspaceIdsAsync(It.IsAny<string>())).ReturnsAsync((List<Guid>?)null);
        _calendars = new WorkCalendarService(_db, resolver.Object, new WorkCalendarCache(), NullLogger<WorkCalendarService>.Instance);
        WorkCalendarSeeder.SeedAsync(_db, NullLogger.Instance).GetAwaiter().GetResult();
        foreach (var id in People)
            _db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@ku.test", FirstName = id, LastName = "x", IsActive = true });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private async Task SeedAsync(ProjectStatus status = ProjectStatus.Draft, bool baseline = false,
        ActionStatus item1Status = ActionStatus.ToDo, bool hiddenItem = false)
    {
        _user = null;
        var ws = new Workspace { Id = Guid.NewGuid(), Title = "WS", OrganizationUnit = "Org" };
        ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = ws.Id, AdminUserId = WsAdmin, AdminUserName = WsAdmin });
        ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = Creator, UserName = Creator });
        ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = Assignee, UserName = Assignee });
        _db.Workspaces.Add(ws);

        var p = new Project
        {
            Id = Guid.NewGuid(), ProjectCode = "PRJ-MM-" + Guid.NewGuid().ToString("N")[..5], Name = "Move project",
            WorkspaceId = ws.Id, ProjectType = ProjectType.Operational, Status = status, Priority = ActionPriority.Medium,
            ProjectManagerUserId = Lead, PlannedStartDate = D(6, 3), PlannedEndDate = D(7, 19), CreatedAt = DateTime.UtcNow,
        };
        p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = p.Id, UserId = Team, Role = ProjectMemberRole.TeamMember });
        _db.Projects.Add(p);

        var m = Milestone(p.Id, "M", D(6, 10), D(6, 21));
        var m2 = Milestone(p.Id, "M2", D(6, 24), D(7, 5));
        _db.Milestones.AddRange(m, m2);

        var i1 = Item(ws.Id, p.Id, m.Id, "one", D(6, 10), D(6, 14), Assignee, item1Status);
        var i2 = Item(ws.Id, p.Id, m.Id, "two", D(6, 17), D(6, 21), Team);
        var i3 = Item(ws.Id, p.Id, m.Id, "three", null, D(6, 19), Assignee);
        var del = Item(ws.Id, p.Id, m.Id, "deleted", D(6, 10), D(6, 14), Assignee);
        del.IsDeleted = true;
        var other = Item(ws.Id, p.Id, m2.Id, "other", D(6, 24), D(6, 28), Assignee);
        _db.ActionItems.AddRange(i1, i2, i3, del, other);

        var s1 = new ActionItemSubItem { Id = Guid.NewGuid(), ActionItemId = i1.Id, Title = "S1", StartDate = D(6, 11), EndDate = D(6, 13), SortOrder = 1 };
        var s2 = new ActionItemSubItem { Id = Guid.NewGuid(), ActionItemId = i1.Id, Title = "S2", EndDate = D(6, 14), SortOrder = 2 };
        var s3 = new ActionItemSubItem { Id = Guid.NewGuid(), ActionItemId = i1.Id, Title = "S3", StartDate = D(6, 12), EndDate = D(6, 12), SortOrder = 3, IsDeleted = true };
        _db.ActionItemSubItems.AddRange(s1, s2, s3);

        if (hiddenItem)
        {
            // Legacy data: an item of this milestone kept in a private workspace the workspace admin is not part of.
            var secret = new Workspace { Id = Guid.NewGuid(), Title = "Secret", OrganizationUnit = "Org", IsPrivate = true };
            _db.Workspaces.Add(secret);
            _db.ActionItems.Add(Item(secret.Id, p.Id, m.Id, "hidden", D(6, 10), D(6, 14), Assignee));
        }
        await _db.SaveChangesAsync();
        (_ws, _project, _m, _m2, _i1, _i2, _i3, _iDeleted, _iOther, _s1, _s2, _s3) =
            (ws.Id, p.Id, m.Id, m2.Id, i1.Id, i2.Id, i3.Id, del.Id, other.Id, s1.Id, s2.Id, s3.Id);

        if (baseline)
        {
            var tracked = await _db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == p.Id);
            (await ProjectBaseline.CaptureAsync(_db, tracked)).Should().BeTrue();
            await _db.SaveChangesAsync();
        }
        _db.ChangeTracker.Clear();
    }

    private static Milestone Milestone(Guid project, string name, DateTime start, DateTime due) => new()
    {
        Id = Guid.NewGuid(), MilestoneCode = "MS-MM-" + Guid.NewGuid().ToString("N")[..5], Name = name, ProjectId = project,
        SequenceOrder = 1, PlannedStartDate = start, PlannedDueDate = due, CreatedAt = DateTime.UtcNow,
    };

    private static ActionItem Item(Guid ws, Guid project, Guid milestone, string title, DateTime? start, DateTime due, string assignee,
        ActionStatus status = ActionStatus.ToDo)
    {
        var item = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-MM-" + Guid.NewGuid().ToString("N")[..5], Title = title, Description = "",
            WorkspaceId = ws, ProjectId = project, MilestoneId = milestone, IsStandalone = false, Priority = ActionPriority.Medium,
            Status = status, StartDate = start, DueDate = due, CreatedByUserId = Creator, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        item.Assignees.Add(new ActionItemAssignee { ActionItemId = item.Id, UserId = assignee });
        return item;
    }

    private MilestoneMoveTests As(string? user)
    {
        _user = user;
        _db.ChangeTracker.Clear();
        return this;
    }

    private MilestoneService Milestones()
    {
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(new Mock<IServiceProvider>().Object);
        var factory = new Mock<IServiceScopeFactory>();
        factory.Setup(f => f.CreateScope()).Returns(scope.Object);
        return new MilestoneService(_db, NullLogger<MilestoneService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
            Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" }), factory.Object, _calendars);
    }

    private async Task<MilestoneUpdateDto> PutAsync(DateTime start, DateTime due, bool move = true, string? reason = null, string? name = null)
    {
        var u = _user;
        _user = null;
        var m = await _db.Milestones.IgnoreQueryFilters().AsNoTracking().FirstAsync(x => x.Id == _m);
        _user = u;
        return new MilestoneUpdateDto
        {
            Name = name ?? m.Name, SequenceOrder = m.SequenceOrder, Phase = m.Phase, PlannedStartDate = start, PlannedDueDate = due,
            Status = m.Status, CompletionPercentage = m.CompletionPercentage, ScheduleChangeReason = reason, MoveActionItems = move,
        };
    }

    private Task<MilestoneResponseDto> MoveAsync(string user, DateTime start, DateTime due, bool move = true, string? reason = null, string? name = null) =>
        Run(user, async () => await As(user).Milestones().UpdateAsync(_project, _m, await PutAsync(start, due, move, reason, name), default));

    private async Task<T> Run<T>(string user, Func<Task<T>> action)
    {
        _user = user;
        return await action();
    }

    private async Task<(DateTime? Start, DateTime Due)> ItemDates(Guid id)
    {
        _user = null; _db.ChangeTracker.Clear();
        var i = await _db.ActionItems.IgnoreQueryFilters().AsNoTracking().FirstAsync(a => a.Id == id);
        return (i.StartDate, i.DueDate);
    }

    private async Task<(DateTime? Start, DateTime End)> SubDates(Guid id)
    {
        _user = null; _db.ChangeTracker.Clear();
        var s = await _db.ActionItemSubItems.IgnoreQueryFilters().AsNoTracking().FirstAsync(x => x.Id == id);
        return (s.StartDate, s.EndDate);
    }

    private async Task<(DateTime Start, DateTime Due)> MilestoneDates(Guid id)
    {
        _user = null; _db.ChangeTracker.Clear();
        var m = await _db.Milestones.IgnoreQueryFilters().AsNoTracking().FirstAsync(x => x.Id == id);
        return (m.PlannedStartDate, m.PlannedDueDate);
    }

    private async Task<List<ProjectScheduleChange>> ChangesAsync()
    {
        _user = null; _db.ChangeTracker.Clear();
        return await _db.ProjectScheduleChanges.IgnoreQueryFilters().AsNoTracking().Where(c => c.ProjectId == _project).ToListAsync();
    }

    /// <summary>Everything the seed put in the milestone, as it is stored now (to prove "nothing changed").</summary>
    private async Task<string> SnapshotAsync()
    {
        var parts = new List<string> { (await MilestoneDates(_m)).ToString() };
        foreach (var id in new[] { _i1, _i2, _i3, _iDeleted, _iOther }) parts.Add((await ItemDates(id)).ToString());
        foreach (var id in new[] { _s1, _s2, _s3 }) parts.Add((await SubDates(id)).ToString());
        return string.Join(" | ", parts);
    }

    // ── The move ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Moving_shifts_every_item_and_its_sub_items_by_the_same_working_days()
    {
        await SeedAsync();

        await MoveAsync(Lead, D(6, 17), D(6, 28));   // +5 working days

        (await MilestoneDates(_m)).Should().Be((D(6, 17), D(6, 28)));
        (await ItemDates(_i1)).Should().Be(((DateTime?)D(6, 17), D(6, 21)));
        (await ItemDates(_i2)).Should().Be(((DateTime?)D(6, 24), D(6, 28)));
        (await ItemDates(_i3)).Should().Be(((DateTime?)null, D(6, 26)), "no start stays no start");
        (await SubDates(_s1)).Should().Be(((DateTime?)D(6, 18), D(6, 20)));
        (await SubDates(_s2)).Should().Be(((DateTime?)null, D(6, 21)));
        (await SubDates(_s3)).Should().Be(((DateTime?)D(6, 12), D(6, 12)), "a deleted sub-item stays");
        (await ItemDates(_iDeleted)).Should().Be(((DateTime?)D(6, 10), D(6, 14)), "a deleted item stays");
        (await ItemDates(_iOther)).Should().Be(((DateTime?)D(6, 24), D(6, 28)), "another milestone's item stays");
        (await ChangesAsync()).Should().BeEmpty("nothing is recorded before the baseline");
    }

    [Fact]
    public async Task A_move_counts_working_days_skips_weekends_and_holidays_and_goes_backwards_too()
    {
        await SeedAsync();
        // A holiday on Wednesday 12 June (KU Standard is the workspace's calendar).
        var calendar = await _db.WorkCalendars.FirstAsync(c => c.IsDefault);
        _db.WorkCalendarExceptions.Add(new WorkCalendarException
        {
            WorkCalendarId = calendar.Id, Name = "Holiday", StartDate = new DateOnly(2030, 6, 12), EndDate = new DateOnly(2030, 6, 12), IsWorkingDay = false,
        });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        await MoveAsync(Lead, D(6, 7), D(6, 20));   // −1 working day: Mon → Fri before, Fri → Thu

        (await ItemDates(_i1)).Should().Be(((DateTime?)D(6, 7), D(6, 13)));
        (await ItemDates(_i2)).Should().Be(((DateTime?)D(6, 14), D(6, 20)));
        (await ItemDates(_i3)).Should().Be(((DateTime?)null, D(6, 18)));
        (await SubDates(_s1)).Should().Be(((DateTime?)D(6, 10), D(6, 11)), "13 June − 1 working day skips the holiday on the 12th");
    }

    [Fact]
    public async Task A_change_that_is_not_the_same_number_of_working_days_at_both_ends_is_refused_and_changes_nothing()
    {
        await SeedAsync();
        var before = await SnapshotAsync();

        var resize = () => MoveAsync(Lead, D(6, 17), D(6, 27));   // start +5, end +4
        (await resize.Should().ThrowAsync<ProjectRuleViolationException>()).WithMessage(MilestoneService.MoveNotAShift);
        var oneEnd = () => MoveAsync(Lead, D(6, 10), D(6, 28));   // only the end moves
        await oneEnd.Should().ThrowAsync<ProjectRuleViolationException>();

        (await SnapshotAsync()).Should().Be(before);
    }

    [Fact]
    public async Task Without_the_option_a_move_that_leaves_items_outside_is_refused_as_before()
    {
        await SeedAsync();
        var before = await SnapshotAsync();
        var plain = () => MoveAsync(Lead, D(6, 17), D(6, 28), move: false);
        (await plain.Should().ThrowAsync<PlannedDatesOutsideException>()).Which.Message.Should().Contain("one").And.Contain("Change the action items' planned dates first");
        (await SnapshotAsync()).Should().Be(before);

        // Without the option, a resize that keeps them inside still saves and moves nothing.
        await MoveAsync(Lead, D(6, 10), D(6, 28), move: false);
        (await ItemDates(_i1)).Should().Be(((DateTime?)D(6, 10), D(6, 14)));
    }

    [Fact]
    public async Task Unchanged_dates_with_the_option_save_as_a_plain_edit()
    {
        await SeedAsync();
        var saved = await MoveAsync(Lead, D(6, 10), D(6, 21), name: "Renamed");
        saved.Name.Should().Be("Renamed");
        (await ItemDates(_i1)).Should().Be(((DateTime?)D(6, 10), D(6, 14)));
    }

    // ── History ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task After_the_baseline_each_moved_item_is_recorded_as_following_its_milestone_with_the_reason()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);

        await MoveAsync(Lead, D(6, 17), D(6, 28), reason: " Supplier late ");

        var changes = await ChangesAsync();
        changes.Should().HaveCount(4, "the milestone and its three live items; sub-items are never recorded");
        changes.Single(c => c.RecordType == ScheduleChangeRecordType.Milestone).Cause.Should().Be(ScheduleChangeCause.Direct);
        var items = changes.Where(c => c.RecordType == ScheduleChangeRecordType.ActionItem).ToList();
        items.Select(c => c.RecordId).Should().BeEquivalentTo(new[] { _i1, _i2, _i3 });
        items.Should().OnlyContain(c => c.Cause == ScheduleChangeCause.FollowsMilestone && c.Reason == "Supplier late" && c.ChangedByUserId == Lead);
        var one = items.Single(c => c.RecordId == _i1);
        (one.OldStartDate, one.OldEndDate, one.NewStartDate, one.NewEndDate).Should().Be(((DateTime?)D(6, 10), D(6, 14), (DateTime?)D(6, 17), D(6, 21)));
    }

    // ── Items that do not move ────────────────────────────────────────────────

    [Fact]
    public async Task A_done_item_stays_and_refuses_a_move_that_would_leave_it_outside()
    {
        await SeedAsync(item1Status: ActionStatus.Done);
        var before = await SnapshotAsync();

        var leaves = () => MoveAsync(Lead, D(6, 17), D(6, 28));
        (await leaves.Should().ThrowAsync<PlannedDatesOutsideException>()).Which.Message.Should().Contain("one");
        (await SnapshotAsync()).Should().Be(before, "one save: a refusal changes nothing");

        // A move that keeps the Done item inside: it stays, the others move.
        await MoveAsync(Lead, D(6, 7), D(6, 20));
        (await ItemDates(_i1)).Should().Be(((DateTime?)D(6, 10), D(6, 14)));
        (await SubDates(_s1)).Should().Be(((DateTime?)D(6, 11), D(6, 13)), "its sub-items stay with it");
        (await ItemDates(_i2)).Should().Be(((DateTime?)D(6, 14), D(6, 20)));
    }

    [Fact]
    public async Task A_cancelled_item_moves_but_its_sub_items_stay_locked()
    {
        await SeedAsync(item1Status: ActionStatus.Cancelled);
        await MoveAsync(Lead, D(6, 17), D(6, 28));
        (await ItemDates(_i1)).Should().Be(((DateTime?)D(6, 17), D(6, 21)));
        (await SubDates(_s1)).Should().Be(((DateTime?)D(6, 11), D(6, 13)));
    }

    [Fact]
    public async Task A_milestone_holding_an_item_the_caller_cannot_see_is_not_moved()
    {
        await SeedAsync(hiddenItem: true);
        var before = await SnapshotAsync();
        var move = () => MoveAsync(WsAdmin, D(6, 17), D(6, 28));
        (await move.Should().ThrowAsync<ProjectRuleConflictException>()).Which.Message.Should().Contain("cannot see");
        (await SnapshotAsync()).Should().Be(before);
    }

    // ── The rules that already applied ────────────────────────────────────────

    [Fact]
    public async Task The_moved_milestone_must_stay_inside_the_project()
    {
        await SeedAsync();
        var past = () => MoveAsync(Lead, D(7, 15), D(7, 26));   // +25 working days: ends after 19 July
        await past.Should().ThrowAsync<PlannedDatesOutsideException>();
    }

    [Fact]
    public async Task Only_someone_who_manages_an_open_project_moves_its_milestones()
    {
        await SeedAsync();
        var worker = () => MoveAsync(Assignee, D(6, 17), D(6, 28));
        await worker.Should().ThrowAsync<ProjectAccessDeniedException>();

        await SeedAsync(ProjectStatus.Completed);
        var closed = () => MoveAsync(Lead, D(6, 17), D(6, 28));
        await closed.Should().ThrowAsync<ProjectClosedForChangesException>();
    }

    [Fact]
    public async Task A_workspace_admin_who_manages_the_project_moves_it_too()
    {
        await SeedAsync(ProjectStatus.OnHold);
        await MoveAsync(WsAdmin, D(6, 17), D(6, 28));
        (await ItemDates(_i2)).Should().Be(((DateTime?)D(6, 24), D(6, 28)));
    }
}
