using System.Text.Json;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Milestones.Services;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.ProjectClassifications.Interfaces;
using ActionTracker.Application.Features.ProjectDependencies;
using ActionTracker.Application.Features.ProjectDependencies.DTOs;
using ActionTracker.Application.Features.ProjectDependencies.Interfaces;
using ActionTracker.Application.Features.ProjectDependencies.Services;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.Services;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Services;
using ActionTracker.Tests.Unit.ProjectPeople;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectDependencies;

/// <summary>
/// WO-2026-12 F-4 on the EF model (InMemory), with the real access rules (query filters,
/// <see cref="ActionTracker.Application.Features.ProjectPeople.Services.ProjectAccessService"/>,
/// <see cref="WorkspaceAccessResolver"/>). The acceptance points: A → B → A is refused; a caller who
/// cannot see B gets no sign of A → B from the list, the candidates, a create or a delete. Also: who
/// may add and delete (the successor's managers, on an open successor — owner's carry-over: like
/// milestones), the ends and their rules, duplicates, slack in the list, and the cascade of a
/// project delete / restore and a milestone delete.
/// </summary>
public class ProjectDependencyServiceTests : IDisposable
{
    private const string Lead = "pd-lead", AddPm = "pd-addpm", Sponsor = "pd-sponsor", Viewer = "pd-viewer", Team = "pd-team",
        WsAdmin = "pd-wsadmin", Member = "pd-member", Outsider = "pd-outsider", AdminUser = "pd-admin", PmoHead = "pd-pmohead",
        PmoAnalyst = "pd-pmoanalyst", OtherLead = "pd-otherlead", PrivLead = "pd-privlead", PrivViewer = "pd-privviewer";

    private static readonly string[] Everyone =
    {
        Lead, AddPm, Sponsor, Viewer, Team, WsAdmin, Member, Outsider, AdminUser, PmoHead, PmoAnalyst, OtherLead, PrivLead, PrivViewer,
    };

    private static readonly Guid Pub = Guid.NewGuid(), Priv = Guid.NewGuid();

    // Projects of Lead in every status (A is the Active one), two more public ones of OtherLead, and H in the private workspace.
    private static readonly Guid A = Guid.NewGuid(), Draft = Guid.NewGuid(), OnHold = Guid.NewGuid(), Pending = Guid.NewGuid(),
        Completed = Guid.NewGuid(), Cancelled = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid(), H = Guid.NewGuid();

    private static readonly Guid A1 = Guid.NewGuid(), A2 = Guid.NewGuid(), AGeneral = Guid.NewGuid(), B1 = Guid.NewGuid(),
        BDeleted = Guid.NewGuid(), H1 = Guid.NewGuid();

    // 2031-01-06 is a Monday.
    private static readonly DateTime Jan6 = new(2031, 1, 6), Jan31 = new(2031, 1, 31), Feb3 = new(2031, 2, 3),
        Mar28 = new(2031, 3, 28), Mar31 = new(2031, 3, 31), Apr25 = new(2031, 4, 25), Jun27 = new(2031, 6, 27), Dec19 = new(2031, 12, 19);

    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private string? _user;
    private readonly Mock<IWorkCalendarService> _calendars = new();

    public ProjectDependencyServiceTests()
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.UserId).Returns(() => _user);
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_dbName).Options, currentUser.Object);
        _users = new UserManager<ApplicationUser>(
            new UserStore<ApplicationUser>(_db), Options.Create(new IdentityOptions()), new PasswordHasher<ApplicationUser>(),
            Array.Empty<IUserValidator<ApplicationUser>>(), Array.Empty<IPasswordValidator<ApplicationUser>>(),
            new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!,
            NullLogger<UserManager<ApplicationUser>>.Instance);
        _calendars.Setup(c => c.GetForWorkspaceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(MonToFri());
        Seed();
    }

    public void Dispose()
    {
        _users.Dispose();
        _db.Dispose();
    }

    /// <summary>A stand-in calendar: Monday to Friday.</summary>
    internal static ResolvedWorkCalendar MonToFri()
    {
        var calendar = new WorkCalendar { Id = Guid.NewGuid(), Name = "Mon-Fri" };
        foreach (DayOfWeek d in Enum.GetValues<DayOfWeek>())
            calendar.Days.Add(new WorkCalendarDay
            {
                DayOfWeek = d, IsWorkingDay = d is not (DayOfWeek.Saturday or DayOfWeek.Sunday),
                StartTime = new TimeOnly(8, 0), EndTime = new TimeOnly(17, 0),
            });
        return new ResolvedWorkCalendar(calendar);
    }

    // ── World ─────────────────────────────────────────────────────────────────

    private void Seed()
    {
        foreach (var id in Everyone)
            _db.Users.Add(new ApplicationUser
            {
                Id = id, UserName = id, Email = id + "@test.invalid", FirstName = "First-" + id[3..], LastName = "Last",
                IsActive = true, CreatedAt = DateTime.UtcNow,
            });
        TestRoles.Grant(_db, AdminUser, AppRoles.Admin);
        TestRoles.Grant(_db, PmoHead, AppRoles.PmoHead);
        TestRoles.Grant(_db, PmoAnalyst, AppRoles.PmoAnalyst);

        var pub = new Workspace { Id = Pub, Title = "Public", OrganizationUnit = "x", CreatedAt = DateTime.UtcNow };
        pub.Admins.Add(new WorkspaceAdmin { WorkspaceId = Pub, AdminUserId = WsAdmin, AdminUserName = WsAdmin });
        pub.Members.Add(new WorkspaceMember { WorkspaceId = Pub, UserId = Member, UserName = Member });
        var priv = new Workspace { Id = Priv, Title = "Private", OrganizationUnit = "x", IsPrivate = true, CreatedAt = DateTime.UtcNow };
        _db.Workspaces.AddRange(pub, priv);

        foreach (var (id, status, code) in new[]
                 {
                     (A, ProjectStatus.Active, "PRJ-A"), (Draft, ProjectStatus.Draft, "PRJ-DRAFT"), (OnHold, ProjectStatus.OnHold, "PRJ-ONHOLD"),
                     (Pending, ProjectStatus.PendingApproval, "PRJ-PENDING"), (Completed, ProjectStatus.Completed, "PRJ-COMPLETED"),
                     (Cancelled, ProjectStatus.Cancelled, "PRJ-CANCELLED"),
                 })
        {
            var p = Project(id, Pub, Lead, status, code, Jan6, Mar28);
            p.Sponsors.Add(new ProjectSponsor { ProjectId = id, UserId = Sponsor });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = AddPm, Role = ProjectMemberRole.ProjectManager });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = Viewer, Role = ProjectMemberRole.Viewer });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = Team, Role = ProjectMemberRole.TeamMember });
            _db.Projects.Add(p);
        }
        _db.Projects.AddRange(
            Project(B, Pub, OtherLead, ProjectStatus.Active, "PRJ-B", Mar31, Jun27),
            Project(C, Pub, OtherLead, ProjectStatus.Active, "PRJ-C", Jan6, Dec19));
        var hidden = Project(H, Priv, PrivLead, ProjectStatus.Active, "PRJ-HIDDEN", Jan6, Dec19);
        hidden.Name = "Hidden Name";
        hidden.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = H, UserId = PrivViewer, Role = ProjectMemberRole.Viewer });
        _db.Projects.Add(hidden);

        _db.Milestones.AddRange(
            Milestone(A1, A, "MS-A1", Jan6, Jan31),
            Milestone(A2, A, "MS-A2", Feb3, Mar28),
            Milestone(AGeneral, A, "MS-AGEN", Jan6, Mar28, general: true),
            Milestone(B1, B, "MS-B1", Mar31, Apr25),
            Milestone(BDeleted, B, "MS-BDEL", Mar31, Apr25, deleted: true),
            Milestone(H1, H, "MS-HIDDEN", Jan6, Jan31));

        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    private static Project Project(Guid id, Guid ws, string lead, ProjectStatus status, string code, DateTime start, DateTime end) => new()
    {
        Id = id, ProjectCode = code, Name = "Project " + code, WorkspaceId = ws,
        ProjectType = ProjectType.Operational, Status = status, Priority = ActionPriority.Medium, ProjectManagerUserId = lead,
        PlannedStartDate = start, PlannedEndDate = end, CreatedAt = DateTime.UtcNow.AddDays(-60),
    };

    private static Milestone Milestone(Guid id, Guid project, string code, DateTime start, DateTime due, bool general = false, bool deleted = false) => new()
    {
        Id = id, MilestoneCode = code, Name = "Milestone " + code, ProjectId = project, SequenceOrder = 1,
        PlannedStartDate = start, PlannedDueDate = due, CreatedAt = DateTime.UtcNow, IsGeneral = general, IsDeleted = deleted,
    };

    /// <summary>Stores a dependency in the system context (no rule applied) — for worlds a caller could not build.</summary>
    private Guid Seeded(Guid predecessor, Guid successor, Guid? predecessorMilestone = null, Guid? successorMilestone = null,
        bool deleted = false, DateTime? updatedAt = null)
    {
        var id = Guid.NewGuid();
        var previous = _user;
        _user = null;
        _db.ChangeTracker.Clear();
        _db.ProjectDependencies.Add(new ProjectDependency
        {
            Id = id, PredecessorProjectId = predecessor, PredecessorMilestoneId = predecessorMilestone,
            SuccessorProjectId = successor, SuccessorMilestoneId = successorMilestone,
            CreatedByUserId = Lead, CreatedAt = DateTime.UtcNow, IsDeleted = deleted, UpdatedAt = updatedAt,
        });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        _user = previous;
        return id;
    }

    private ProjectDependency Raw(Guid id) => _db.ProjectDependencies.IgnoreQueryFilters().AsNoTracking().Single(d => d.Id == id);

    private ProjectDependencyService Service() => new(
        _db, _calendars.Object, new WorkspaceAccessResolver(_db, _users), new ProjectDependencyWriteLock(_db),
        NullLogger<ProjectDependencyService>.Instance);

    private async Task<T> As<T>(string? userId, Func<ProjectDependencyService, Task<T>> act)
    {
        var previous = _user;
        _user = userId;
        _db.ChangeTracker.Clear();
        try { return await act(Service()); }
        finally { _user = previous; _db.ChangeTracker.Clear(); }
    }

    private Task As(string? userId, Func<ProjectDependencyService, Task> act) =>
        As<object?>(userId, async s => { await act(s); return null; });

    private static CreateProjectDependencyDto Needs(Guid predecessor, Guid? predecessorMilestone = null, Guid? successorMilestone = null,
        string? note = null) =>
        new() { PredecessorProjectId = predecessor, PredecessorMilestoneId = predecessorMilestone, SuccessorMilestoneId = successorMilestone, Note = note };

    private static int WorkingDays(DateTime first, DateTime last)
    {
        var n = 0;
        for (var d = first.Date; d <= last.Date; d = d.AddDays(1))
            if (d.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday)) n++;
        return n;
    }

    // ── Add, list ────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_dependency_shows_on_both_projects_with_its_slack_and_the_delete_right_of_the_successor()
    {
        var created = await As(Lead, s => s.CreateAsync(A, Needs(B, note: "  needs the platform  "), Lead));
        created.Predecessor.ProjectId.Should().Be(B);
        created.Successor.ProjectId.Should().Be(A);
        created.Note.Should().Be("needs the platform");
        created.CreatedByUserId.Should().Be(Lead);
        created.CreatedByName.Should().Be("First-lead Last");
        // B finishes on 27 June, A starts on 6 January: a conflict of every working day in between, both ends included.
        created.Predecessor.Date.Should().Be(new DateTime(2031, 6, 27, 0, 0, 0, DateTimeKind.Utc));
        created.Successor.Date.Should().Be(new DateTime(2031, 1, 6, 0, 0, 0, DateTimeKind.Utc));
        created.SlackWorkingDays.Should().Be(-WorkingDays(Jan6, Jun27));
        created.IsConflict.Should().BeTrue();
        created.CanDelete.Should().BeTrue();

        var onA = await As(Lead, s => s.GetListAsync(A));
        onA.Needs.Should().ContainSingle(d => d.Id == created.Id);
        onA.NeededBy.Should().BeEmpty();
        onA.CanAdd.Should().BeTrue();
        onA.ClosedReason.Should().BeNull();

        // On B, as B's lead: needed by A — B's lead does not manage A, so no delete.
        var onB = await As(OtherLead, s => s.GetListAsync(B));
        onB.NeededBy.Should().ContainSingle(d => d.Id == created.Id && !d.CanDelete);
        onB.Needs.Should().BeEmpty();
        onB.CanAdd.Should().BeTrue();
    }

    [Fact]
    public async Task Slack_follows_the_milestone_dates_and_the_three_lists_split_by_direction()
    {
        var ab = Seeded(A, B);                                                    // B needs A: Fri 28 Mar → Mon 31 Mar
        var inside = Seeded(A, A, predecessorMilestone: A1, successorMilestone: A2);   // A2 needs A1: Fri 31 Jan → Mon 3 Feb
        var conflict = Seeded(A, C, predecessorMilestone: A1);                   // C needs A1: C starts 6 Jan, A1 ends 31 Jan
        var b1 = Seeded(A, B, predecessorMilestone: A2, successorMilestone: B1); // B1 needs A2: Fri 28 Mar → Mon 31 Mar

        var list = await As(Lead, s => s.GetListAsync(A));
        list.Needs.Should().BeEmpty();
        list.NeededBy.Select(d => d.Id).Should().Equal(ab, b1, conflict);   // by the other end's code, then milestone
        list.Inside.Select(d => d.Id).Should().Equal(inside);

        list.NeededBy.Single(d => d.Id == ab).SlackWorkingDays.Should().Be(0);
        list.NeededBy.Single(d => d.Id == b1).Should().Match<ProjectDependencyDto>(d =>
            d.SlackWorkingDays == 0 && !d.IsConflict && d.Predecessor.MilestoneCode == "MS-A2" && d.Successor.MilestoneCode == "MS-B1");
        list.Inside.Single().Should().Match<ProjectDependencyDto>(d => d.SlackWorkingDays == 0 && !d.IsConflict);
        list.NeededBy.Single(d => d.Id == conflict).Should().Match<ProjectDependencyDto>(d =>
            d.SlackWorkingDays == -WorkingDays(Jan6, Jan31) && d.IsConflict);

        // Lead manages A but not B or C: the rows whose successor is B or C cannot be deleted by Lead.
        list.NeededBy.Should().OnlyContain(d => !d.CanDelete);
        list.Inside.Single().CanDelete.Should().BeTrue();
    }

    // ── Who may add and delete ───────────────────────────────────────────────

    [Fact]
    public async Task Only_whoever_manages_the_successor_project_may_add()
    {
        foreach (var user in new[] { Lead, AddPm, WsAdmin, AdminUser, PmoHead })
        {
            var created = await As(user, s => s.CreateAsync(A, Needs(C), user));
            created.CreatedByUserId.Should().Be(user);
            (await As(user, s => s.GetListAsync(A))).CanAdd.Should().BeTrue(user);
            await As(user, s => s.DeleteAsync(A, created.Id, user));
            Raw(created.Id).Should().Match<ProjectDependency>(d => d.IsDeleted && d.DeletedByUserId == user);
        }

        foreach (var user in new[] { Sponsor, Viewer, Team, Member, Outsider, PmoAnalyst, OtherLead, PrivLead })
        {
            var act = () => As(user, s => s.CreateAsync(A, Needs(C), user));
            await act.Should().ThrowAsync<ProjectAccessDeniedException>(user);
            (await As(user, s => s.GetListAsync(A))).Should().Match<ProjectDependencyListDto>(l => !l.CanAdd && l.ClosedReason == null, user);
        }
        _db.ProjectDependencies.IgnoreQueryFilters().Count().Should().Be(5, "only the five managers' creations were stored");
    }

    [Fact]
    public async Task Only_whoever_manages_the_successor_may_delete_from_either_project()
    {
        var id = Seeded(B, A);   // A needs B

        // B's lead sees it from B but does not manage A, the successor.
        var refused = () => As(OtherLead, s => s.DeleteAsync(B, id, OtherLead));
        await refused.Should().ThrowAsync<ProjectAccessDeniedException>();
        foreach (var user in new[] { Sponsor, Viewer, Team, Member, Outsider, PmoAnalyst })
        {
            var act = () => As(user, s => s.DeleteAsync(A, id, user));
            await act.Should().ThrowAsync<ProjectAccessDeniedException>(user);
        }
        Raw(id).IsDeleted.Should().BeFalse();

        // A's lead, from B's side.
        await As(Lead, s => s.DeleteAsync(B, id, Lead));
        Raw(id).Should().Match<ProjectDependency>(d => d.IsDeleted && d.DeletedByUserId == Lead);

        // Gone: a second delete, an unknown id and a dependency of other projects are all 404.
        var again = () => As(Lead, s => s.DeleteAsync(A, id, Lead));
        await again.Should().ThrowAsync<KeyNotFoundException>();
        var unknown = () => As(Lead, s => s.DeleteAsync(A, Guid.NewGuid(), Lead));
        await unknown.Should().ThrowAsync<KeyNotFoundException>();
        var other = Seeded(B, C);
        var elsewhere = () => As(Lead, s => s.DeleteAsync(A, other, Lead));
        await elsewhere.Should().ThrowAsync<KeyNotFoundException>();
        Raw(other).IsDeleted.Should().BeFalse();
    }

    [Theory]
    [InlineData("Pending")]
    [InlineData("Completed")]
    [InlineData("Cancelled")]
    public async Task A_closed_successor_refuses_add_and_delete_with_the_reason(string which)
    {
        var (project, reason) = which switch
        {
            "Pending"   => (Pending, ProjectDependencyRules.PendingApprovalLocked),
            "Completed" => (Completed, ProjectDependencyRules.CompletedLocked),
            _           => (Cancelled, ProjectDependencyRules.CancelledLocked),
        };
        var existing = Seeded(C, project);

        var add = () => As(Lead, s => s.CreateAsync(project, Needs(B), Lead));
        (await add.Should().ThrowAsync<ProjectClosedForChangesException>()).WithMessage(reason);
        var delete = () => As(Lead, s => s.DeleteAsync(project, existing, Lead));
        (await delete.Should().ThrowAsync<ProjectClosedForChangesException>()).WithMessage(reason);
        // From the predecessor's side as well: the rule is the successor's.
        var fromC = () => As(AdminUser, s => s.DeleteAsync(C, existing, AdminUser));
        (await fromC.Should().ThrowAsync<ProjectClosedForChangesException>()).WithMessage(reason);
        Raw(existing).IsDeleted.Should().BeFalse();

        var list = await As(Lead, s => s.GetListAsync(project));
        list.CanAdd.Should().BeFalse();
        list.ClosedReason.Should().Be(reason);
        list.Needs.Single().CanDelete.Should().BeFalse();
        // The reason is for those who manage the project; others are simply not offered the button.
        (await As(Viewer, s => s.GetListAsync(project))).ClosedReason.Should().BeNull();
        // Someone who cannot manage it gets 403 before the status is looked at.
        var team = () => As(Team, s => s.CreateAsync(project, Needs(B), Team));
        await team.Should().ThrowAsync<ProjectAccessDeniedException>();
    }

    [Fact]
    public async Task An_open_successor_in_any_open_status_accepts_and_the_predecessor_may_be_in_any_status()
    {
        foreach (var successor in new[] { Draft, A, OnHold })
            (await As(Lead, s => s.CreateAsync(successor, Needs(C), Lead))).Successor.ProjectId.Should().Be(successor);
        foreach (var predecessor in new[] { Pending, Completed, Cancelled, Draft, OnHold })
            (await As(Lead, s => s.CreateAsync(A, Needs(predecessor), Lead))).Predecessor.ProjectId.Should().Be(predecessor);
    }

    // ── The ends ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_ends_are_checked()
    {
        async Task Refused(CreateProjectDependencyDto dto, string message, Guid? successor = null)
        {
            var act = () => As(Lead, s => s.CreateAsync(successor ?? A, dto, Lead));
            (await act.Should().ThrowAsync<ProjectRuleViolationException>()).WithMessage(message);
        }

        await Refused(Needs(Guid.Empty), ProjectDependencyRules.PredecessorRequired);
        await Refused(Needs(A), ProjectDependencyRules.SelfLink);
        await Refused(Needs(A, predecessorMilestone: A1), ProjectDependencyRules.SelfLink);
        await Refused(Needs(A, successorMilestone: A1), ProjectDependencyRules.SelfLink);
        await Refused(Needs(A, predecessorMilestone: A1, successorMilestone: A1), ProjectDependencyRules.SelfLink);
        await Refused(Needs(B, note: new string('x', 501)), ProjectDependencyRules.NoteTooLong);
        await Refused(Needs(Guid.NewGuid()), ProjectDependencyRules.PredecessorNotFound);
        await Refused(Needs(B, predecessorMilestone: A1), ProjectDependencyRules.PredecessorMilestoneNotFound);
        await Refused(Needs(B, predecessorMilestone: BDeleted), ProjectDependencyRules.PredecessorMilestoneNotFound);
        await Refused(Needs(B, successorMilestone: B1), ProjectDependencyRules.SuccessorMilestoneNotFound);
        await Refused(Needs(B, successorMilestone: Guid.NewGuid()), ProjectDependencyRules.SuccessorMilestoneNotFound);
        await Refused(Needs(B, successorMilestone: AGeneral), ProjectDependencyRules.GeneralMilestoneEnd);
        await Refused(Needs(A, predecessorMilestone: AGeneral, successorMilestone: A2), ProjectDependencyRules.GeneralMilestoneEnd);

        // Inside one project, milestone to milestone, is fine.
        var inside = await As(Lead, s => s.CreateAsync(A, Needs(A, predecessorMilestone: A1, successorMilestone: A2), Lead));
        (await As(Lead, s => s.GetListAsync(A))).Inside.Should().ContainSingle(d => d.Id == inside.Id);
        _db.ProjectDependencies.IgnoreQueryFilters().Count().Should().Be(1, "no refused request stored anything");
    }

    [Fact]
    public async Task The_same_dependency_twice_is_refused_until_the_first_is_deleted()
    {
        var first = await As(Lead, s => s.CreateAsync(A, Needs(B, successorMilestone: A2), Lead));
        var again = () => As(AddPm, s => s.CreateAsync(A, Needs(B, successorMilestone: A2), AddPm));
        (await again.Should().ThrowAsync<ProjectDependencyConflictException>()).WithMessage(ProjectDependencyRules.Duplicate);

        // Other ends are other dependencies.
        await As(Lead, s => s.CreateAsync(A, Needs(B), Lead));
        await As(Lead, s => s.CreateAsync(A, Needs(B, predecessorMilestone: B1, successorMilestone: A2), Lead));

        await As(Lead, s => s.DeleteAsync(A, first.Id, Lead));
        (await As(Lead, s => s.CreateAsync(A, Needs(B, successorMilestone: A2), Lead))).Id.Should().NotBe(first.Id);
    }

    // ── Loops ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_needs_B_and_B_needs_A_is_refused_naming_the_loop()
    {
        await As(Lead, s => s.CreateAsync(A, Needs(B), Lead));            // A needs B: B → A
        var loop = () => As(OtherLead, s => s.CreateAsync(B, Needs(A), OtherLead));   // B needs A: A → B
        (await loop.Should().ThrowAsync<ProjectDependencyConflictException>())
            .WithMessage(ProjectDependencyRules.CycleMessage("PRJ-A → PRJ-B → PRJ-A"));

        // Through milestones too: B's milestone inside B cannot need A.
        var viaMilestone = () => As(OtherLead, s => s.CreateAsync(B, Needs(A, predecessorMilestone: A2, successorMilestone: B1), OtherLead));
        (await viaMilestone.Should().ThrowAsync<ProjectDependencyConflictException>())
            .WithMessage(ProjectDependencyRules.CycleMessage("PRJ-A MS-A2 → PRJ-B MS-B1, PRJ-B → PRJ-A"));
        _db.ProjectDependencies.IgnoreQueryFilters().Count().Should().Be(1);
    }

    [Fact]
    public async Task A_longer_loop_is_refused_and_a_chain_that_does_not_close_is_not()
    {
        await As(OtherLead, s => s.CreateAsync(B, Needs(A), OtherLead));   // A → B
        await As(OtherLead, s => s.CreateAsync(C, Needs(B), OtherLead));   // B → C
        await As(Lead, s => s.CreateAsync(Draft, Needs(A), Lead));         // A → Draft (beside, no loop)

        var loop = () => As(Lead, s => s.CreateAsync(A, Needs(C), Lead));  // C → A closes A → B → C → A
        (await loop.Should().ThrowAsync<ProjectDependencyConflictException>())
            .WithMessage(ProjectDependencyRules.CycleMessage("PRJ-C → PRJ-A → PRJ-B → PRJ-C"));

        // A → C beside A → B → C is not a loop; interleaved milestone hand-offs are not either.
        await As(OtherLead, s => s.CreateAsync(C, Needs(A), OtherLead));
        await As(OtherLead, s => s.CreateAsync(B, Needs(A, predecessorMilestone: A1, successorMilestone: B1), OtherLead));
    }

    // ── The private workspace: no sign of a dependency with a hidden end ─────

    [Fact]
    public async Task A_caller_who_cannot_see_the_other_end_gets_no_sign_of_the_dependency()
    {
        var hToA = Seeded(H, A);                                     // A needs H (H hidden from Lead)
        var aToH = Seeded(A, H, predecessorMilestone: A1, successorMilestone: H1);   // H1 needs A1
        var visible = Seeded(C, A);                                  // A needs C

        foreach (var user in new[] { Lead, AddPm, WsAdmin, AdminUser, PmoHead, Outsider, Viewer })
        {
            var list = await As(user, s => s.GetListAsync(A));
            list.Needs.Select(d => d.Id).Should().Equal(new[] { visible }, user);
            list.NeededBy.Should().BeEmpty(user);
            list.Inside.Should().BeEmpty(user);
            var json = JsonSerializer.Serialize(list);
            foreach (var secret in new[] { H.ToString(), H1.ToString(), hToA.ToString(), aToH.ToString(), "PRJ-HIDDEN", "Hidden Name", "MS-HIDDEN" })
                json.Should().NotContain(secret, user);

            // Not on the hidden project's own route, not among the candidates.
            var other = () => As(user, s => s.GetListAsync(H));
            await other.Should().ThrowAsync<KeyNotFoundException>(user);
        }

        foreach (var user in new[] { Lead, WsAdmin, AdminUser, PmoHead })
        {
            var candidates = await As(user, s => s.GetCandidatesAsync(A, null, user));
            candidates.Items.Should().NotContain(c => c.ProjectId == H, user);
            JsonSerializer.Serialize(candidates).Should().NotContain("PRJ-HIDDEN", user);
            (await As(user, s => s.GetCandidatesAsync(A, "HIDDEN", user))).Items.Should().ContainSingle(c => c.IsThisProject, user);

            // Deleting the hidden dependency by its id: exactly the answer to an id that does not exist.
            var delete = () => As(user, s => s.DeleteAsync(A, hToA, user));
            var deleteUnknown = () => As(user, s => s.DeleteAsync(A, Guid.NewGuid(), user));
            var e1 = await delete.Should().ThrowAsync<KeyNotFoundException>(user);
            var e2 = await deleteUnknown.Should().ThrowAsync<KeyNotFoundException>(user);
            e1.Which.GetType().Should().Be(e2.Which.GetType());

            // Naming the hidden project as predecessor: the answer to a project that does not exist.
            var create = () => As(user, s => s.CreateAsync(A, Needs(H), user));
            var createUnknown = () => As(user, s => s.CreateAsync(A, Needs(Guid.NewGuid()), user));
            (await create.Should().ThrowAsync<ProjectRuleViolationException>(user)).WithMessage(ProjectDependencyRules.PredecessorNotFound);
            (await createUnknown.Should().ThrowAsync<ProjectRuleViolationException>(user)).WithMessage(ProjectDependencyRules.PredecessorNotFound);
            // Its milestone through a visible project: not found either.
            var milestone = () => As(user, s => s.CreateAsync(A, Needs(C, predecessorMilestone: H1), user));
            (await milestone.Should().ThrowAsync<ProjectRuleViolationException>(user)).WithMessage(ProjectDependencyRules.PredecessorMilestoneNotFound);
        }
        Raw(hToA).IsDeleted.Should().BeFalse();

        // Whoever sees both ends sees them all.
        var privList = await As(PrivLead, s => s.GetListAsync(A));
        privList.Needs.Select(d => d.Id).Should().BeEquivalentTo(new[] { hToA, visible });
        privList.NeededBy.Select(d => d.Id).Should().Equal(aToH);
        var fromH = await As(PrivViewer, s => s.GetListAsync(H));
        fromH.NeededBy.Should().ContainSingle(d => d.Id == hToA);
        fromH.Needs.Should().ContainSingle(d => d.Id == aToH);
    }

    [Fact]
    public async Task A_loop_through_a_hidden_project_is_not_hinted_and_a_two_project_loop_cannot_be_built()
    {
        Seeded(A, H);   // H needs A   (A → H, hidden from Lead)
        Seeded(H, C);   // C needs H   (H → C, hidden from Lead)

        // The whole graph would close A → H → C → A; Lead sees neither hidden link, so the answer
        // cannot depend on them: accepted, like any other dependency (decision 3 of the plan).
        var created = await As(Lead, s => s.CreateAsync(A, Needs(C), Lead));
        created.Predecessor.ProjectCode.Should().Be("PRJ-C");

        // A two-project loop always has both ends in sight: Lead cannot even name H.
        var twoProject = () => As(Lead, s => s.CreateAsync(A, Needs(H), Lead));
        await twoProject.Should().ThrowAsync<ProjectRuleViolationException>();

        // Whoever sees H is told: H needs A again is a duplicate, H needs C closes H → C → H.
        var duplicate = () => As(PrivLead, s => s.CreateAsync(H, Needs(A), PrivLead));
        (await duplicate.Should().ThrowAsync<ProjectDependencyConflictException>()).WithMessage(ProjectDependencyRules.Duplicate);
        var loop = () => As(PrivLead, s => s.CreateAsync(H, Needs(C), PrivLead));
        (await loop.Should().ThrowAsync<ProjectDependencyConflictException>())
            .WithMessage(ProjectDependencyRules.CycleMessage("PRJ-C → PRJ-HIDDEN → PRJ-C"));
    }

    // ── Candidates ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Candidates_are_the_callers_project_list_this_project_first_with_milestones_but_not_General()
    {
        // The workspace admin's list: every project of the public workspace.
        var forAdmin = await As(WsAdmin, s => s.GetCandidatesAsync(A, null, WsAdmin));
        forAdmin.Items.First().Should().Match<DependencyCandidateDto>(c => c.IsThisProject && c.ProjectId == A);
        forAdmin.Items.Select(c => c.ProjectId).Should().BeEquivalentTo(new[] { A, Draft, OnHold, Pending, Completed, Cancelled, B, C });
        forAdmin.HasMore.Should().BeFalse();
        forAdmin.Items.Single(c => c.ProjectId == A).Milestones.Select(m => m.Code).Should().Equal("MS-A1", "MS-A2");
        forAdmin.Items.Single(c => c.ProjectId == B).Milestones.Select(m => m.Code).Should().Equal("MS-B1");

        // The lead PM's list: the projects they hold a role on (not B or C, which they could still name by id).
        var forLead = await As(Lead, s => s.GetCandidatesAsync(A, null, Lead));
        forLead.Items.Select(c => c.ProjectId).Should().BeEquivalentTo(new[] { A, Draft, OnHold, Pending, Completed, Cancelled });

        // Search on code or name, any case; this project stays first.
        (await As(WsAdmin, s => s.GetCandidatesAsync(A, "prj-b", WsAdmin))).Items.Select(c => c.ProjectCode).Should().Equal("PRJ-A", "PRJ-B");
        (await As(WsAdmin, s => s.GetCandidatesAsync(A, "  PROJECT prj-pend ", WsAdmin))).Items.Select(c => c.ProjectCode).Should().Equal("PRJ-A", "PRJ-PENDING");

        // Managers only.
        foreach (var user in new[] { Viewer, Team, Sponsor, Member, OtherLead })
        {
            var act = () => As(user, s => s.GetCandidatesAsync(A, null, user));
            await act.Should().ThrowAsync<ProjectAccessDeniedException>(user);
        }
        var hidden = () => As(Lead, s => s.GetCandidatesAsync(H, null, Lead));
        await hidden.Should().ThrowAsync<KeyNotFoundException>();
    }

    [Fact]
    public async Task Candidates_stop_at_fifty_and_say_there_are_more()
    {
        _user = null;
        for (var i = 0; i < IProjectDependencyService.MaxCandidates + 1; i++)
            _db.Projects.Add(Project(Guid.NewGuid(), Pub, OtherLead, ProjectStatus.Active, $"PRJ-Z{i:000}", Jan6, Mar28));
        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        var result = await As(WsAdmin, s => s.GetCandidatesAsync(A, "PRJ-Z", WsAdmin));
        result.Items.Should().HaveCount(IProjectDependencyService.MaxCandidates + 1, "this project and fifty others");
        result.HasMore.Should().BeTrue();
        (await As(WsAdmin, s => s.GetCandidatesAsync(A, "PRJ-Z00", WsAdmin))).HasMore.Should().BeFalse();
    }

    // ── They follow their projects and milestones ────────────────────────────

    private ProjectService Projects() => new(
        _db, NullLogger<ProjectService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
        Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" }), Mock.Of<IServiceScopeFactory>(), _calendars.Object,
        Mock.Of<IProjectClassificationService>(), ProjectPeopleTestHelpers.NewPeopleService(_db));

    private MilestoneService Milestones() => new(
        _db, NullLogger<MilestoneService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
        Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" }), Mock.Of<IServiceScopeFactory>(), _calendars.Object);

    [Fact]
    public async Task A_project_delete_takes_every_dependency_touching_it_and_restore_brings_back_exactly_those()
    {
        var needsB = Seeded(B, A);                                        // A needs B
        var neededByC = Seeded(A, C, predecessorMilestone: A1);           // C needs A1
        var inside = Seeded(A, A, predecessorMilestone: A1, successorMilestone: A2);
        var hidden = Seeded(A, H);                                        // H needs A — Lead cannot see H
        var earlier = Seeded(C, A, deleted: true, updatedAt: DateTime.UtcNow.AddDays(-3));   // deleted on its own before
        var unrelated = Seeded(B, C);

        _user = Lead;
        _db.ChangeTracker.Clear();
        await Projects().DeleteAsync(A, default);
        _user = null;

        var stamp = _db.Projects.IgnoreQueryFilters().AsNoTracking().Single(p => p.Id == A).UpdatedAt;
        stamp.Should().NotBeNull();
        foreach (var id in new[] { needsB, neededByC, inside, hidden })
            Raw(id).Should().Match<ProjectDependency>(d => d.IsDeleted && d.UpdatedAt == stamp && d.DeletedByUserId == Lead);
        Raw(earlier).UpdatedAt.Should().NotBe(stamp);
        Raw(unrelated).IsDeleted.Should().BeFalse();
        (await As(OtherLead, s => s.GetListAsync(B))).Should().Match<ProjectDependencyListDto>(l =>
            l.Needs.Count == 0 && l.NeededBy.Count == 1 && l.NeededBy[0].Id == unrelated);
        (await As(OtherLead, s => s.GetListAsync(C))).Should().Match<ProjectDependencyListDto>(l =>
            l.Needs.Count == 1 && l.Needs[0].Id == unrelated && l.NeededBy.Count == 0);

        _user = Lead;
        _db.ChangeTracker.Clear();
        await Projects().RestoreAsync(A, default);
        _user = null;

        foreach (var id in new[] { needsB, neededByC, inside, hidden })
            Raw(id).Should().Match<ProjectDependency>(d => !d.IsDeleted && d.DeletedByUserId == null);
        Raw(earlier).IsDeleted.Should().BeTrue("it was deleted before, on its own");
        (await As(Lead, s => s.GetListAsync(A))).Needs.Select(d => d.Id).Should().Equal(needsB);
        (await As(PrivLead, s => s.GetListAsync(A))).NeededBy.Select(d => d.Id).Should().BeEquivalentTo(new[] { neededByC, hidden });
    }

    [Fact]
    public async Task A_dependency_with_a_deleted_project_at_the_other_end_is_out_of_sight_and_comes_back_with_it()
    {
        var id = Seeded(B, A);   // A needs B
        _user = OtherLead;
        _db.ChangeTracker.Clear();
        await Projects().DeleteAsync(B, default);
        (await As(Lead, s => s.GetListAsync(A))).Needs.Should().BeEmpty();
        var delete = () => As(Lead, s => s.DeleteAsync(A, id, Lead));
        await delete.Should().ThrowAsync<KeyNotFoundException>();

        _user = OtherLead;
        _db.ChangeTracker.Clear();
        await Projects().RestoreAsync(B, default);
        (await As(Lead, s => s.GetListAsync(A))).Needs.Should().ContainSingle(d => d.Id == id);
    }

    [Fact]
    public async Task A_live_dependency_with_a_deleted_end_is_never_shown_or_deletable()
    {
        // Not reachable through the app (deletes cascade), but the filter must hold on its own.
        var gone = Guid.NewGuid();
        _user = null;
        var deletedProject = Project(gone, Pub, Lead, ProjectStatus.Active, "PRJ-GONE", Jan6, Mar28);
        deletedProject.IsDeleted = true;
        _db.Projects.Add(deletedProject);
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        var toDeletedProject = Seeded(gone, A);                                  // A needs a deleted project
        var toDeletedMilestone = Seeded(B, A, predecessorMilestone: BDeleted);   // A needs a deleted milestone of B
        var fromDeletedMilestone = Seeded(A, B, successorMilestone: BDeleted);   // a deleted milestone of B needs A

        var list = await As(Lead, s => s.GetListAsync(A));
        list.Needs.Should().BeEmpty();
        list.NeededBy.Should().BeEmpty();
        foreach (var id in new[] { toDeletedProject, toDeletedMilestone, fromDeletedMilestone })
        {
            var delete = () => As(AdminUser, s => s.DeleteAsync(A, id, AdminUser));
            await delete.Should().ThrowAsync<KeyNotFoundException>();
            Raw(id).IsDeleted.Should().BeFalse();
        }
        _user = null;
        _db.ChangeTracker.Clear();
        (await _db.ProjectDependencies.CountAsync()).Should().Be(0, "the query filter itself hides them, in the system context too");
    }

    [Fact]
    public async Task A_milestone_delete_takes_its_dependencies_only()
    {
        var neededByB = Seeded(A, B, predecessorMilestone: A1);             // B needs A1
        var inside = Seeded(A, A, predecessorMilestone: A1, successorMilestone: A2);
        var needsHidden = Seeded(H, A, successorMilestone: A1);             // A1 needs H (hidden)
        var project = Seeded(C, A);                                          // A needs C — not at A1
        var a2 = Seeded(C, A, successorMilestone: A2);                       // A2 needs C — not at A1

        _user = Lead;
        _db.ChangeTracker.Clear();
        await Milestones().DeleteAsync(A, A1, default);
        _user = null;

        foreach (var id in new[] { neededByB, inside, needsHidden })
            Raw(id).Should().Match<ProjectDependency>(d => d.IsDeleted && d.DeletedByUserId == Lead);
        Raw(project).IsDeleted.Should().BeFalse();
        Raw(a2).IsDeleted.Should().BeFalse();
        (await As(Lead, s => s.GetListAsync(A))).Needs.Select(d => d.Id).Should().BeEquivalentTo(new[] { project, a2 });
    }
}
