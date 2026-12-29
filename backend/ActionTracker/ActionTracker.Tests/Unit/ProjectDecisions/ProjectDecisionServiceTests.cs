using System.Text.RegularExpressions;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Notifications.DTOs;
using ActionTracker.Application.Features.ProjectDecisions;
using ActionTracker.Application.Features.ProjectDecisions.DTOs;
using ActionTracker.Application.Features.ProjectDecisions.Services;
using ActionTracker.Application.Features.ProjectDecisions.Validators;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Workflow.Interfaces;
using ActionTracker.Domain.Constants;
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

namespace ActionTracker.Tests.Unit.ProjectDecisions;

/// <summary>
/// WO-2026-12 F-3 on the EF model (InMemory). The acceptance points: a person who does not see
/// the project cannot be chosen as decision owner (Q7; a project-only caller of a private
/// workspace: the project's own people only — P-2 D4); a team member cannot raise; a sponsor can
/// decide; the stats equal the list's rows for the same caller. Also the owner's three changes
/// (needed-by optional and on a working day when set or changed, overdue only with a date; raise /
/// edit / delete / restore only on an open project, decide / withdraw always; an in-app note to the
/// owner on withdraw), the read-only decided / withdrawn state, codes, milestones, the field rules,
/// the private workspace, "mine", the notifications and their recipients, and the templates.
/// </summary>
public class ProjectDecisionServiceTests : IDisposable
{
    private const string Lead = "dc-lead", AddPm = "dc-addpm", InactivePm = "dc-inactivepm", Sponsor = "dc-sponsor",
        Viewer = "dc-viewer", Team = "dc-team", WsAdmin = "dc-wsadmin", Member = "dc-member", InactiveMember = "dc-inactivemember",
        Outsider = "dc-outsider", AdminUser = "dc-admin", PmoHead = "dc-pmohead", PmoAnalyst = "dc-pmoanalyst",
        OtherLead = "dc-otherlead", PrivLead = "dc-privlead", PrivViewer = "dc-privviewer", PrivAdmin = "dc-privadmin",
        PrivMember = "dc-privmember";

    private static readonly string[] Everyone =
    {
        Lead, AddPm, InactivePm, Sponsor, Viewer, Team, WsAdmin, Member, InactiveMember, Outsider, AdminUser, PmoHead,
        PmoAnalyst, OtherLead, PrivLead, PrivViewer, PrivAdmin, PrivMember,
    };

    private static readonly Guid Pub = Guid.NewGuid(), Priv = Guid.NewGuid(),
        ActivePub = Guid.NewGuid(), DraftPub = Guid.NewGuid(), OnHoldPub = Guid.NewGuid(), PendingPub = Guid.NewGuid(),
        CompletedPub = Guid.NewGuid(), CancelledPub = Guid.NewGuid(), OtherPub = Guid.NewGuid(), ActivePriv = Guid.NewGuid(),
        MsActive = Guid.NewGuid(), MsOther = Guid.NewGuid(), MsDeleted = Guid.NewGuid();

    private static readonly Guid[] OpenProjects = { DraftPub, ActivePub, OnHoldPub };
    private static readonly Guid[] ClosedProjects = { PendingPub, CompletedPub, CancelledPub };

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly AppDbContext _db;
    private string? _user = Lead;
    private readonly ManualClock _clock = new() { Now = new DateTimeOffset(DateTime.UtcNow.Date.AddHours(6), TimeSpan.Zero) };
    private readonly Mock<IWorkflowNotificationHelper> _notify = new();
    private readonly Mock<IWorkCalendarService> _calendar = new();
    private readonly List<(Guid? Workspace, WorkingDateCheck Check)> _checks = new();

    private static DateTime Today => DateTime.UtcNow.Date;

    public ProjectDecisionServiceTests()
    {
        _db = NewContext(() => _user);
        _calendar.Setup(c => c.EnsureWorkingDaysAsync(It.IsAny<Guid?>(), It.IsAny<IReadOnlyCollection<WorkingDateCheck>>(), It.IsAny<CancellationToken>()))
            .Returns<Guid?, IReadOnlyCollection<WorkingDateCheck>, CancellationToken>((ws, checks, _) =>
            {
                foreach (var c in checks) _checks.Add((ws, c));
                // A stand-in calendar: Saturdays are not working days; unchanged days are never checked.
                foreach (var c in checks)
                {
                    if (c.Value is not { } v) continue;
                    if (c.Current is { } cur && cur.Date == v.Date) continue;
                    if (v.DayOfWeek == DayOfWeek.Saturday)
                        throw new ArgumentException($"{c.Field} {v:yyyy-MM-dd} is not a working day.");
                }
                return Task.CompletedTask;
            });
        Seed();
    }

    public void Dispose() => _db.Dispose();

    private AppDbContext NewContext(Func<string?> user)
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.UserId).Returns(user);
        return new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_dbName).Options, currentUser.Object);
    }

    // ── World ─────────────────────────────────────────────────────────────────

    private void Seed()
    {
        foreach (var id in Everyone)
            _db.Users.Add(new ApplicationUser
            {
                Id = id, UserName = id, Email = id + "@test.invalid", FirstName = "First-" + id[3..], LastName = "Last",
                IsActive = id is not (InactivePm or InactiveMember), CreatedAt = DateTime.UtcNow,
            });
        TestRoles.Grant(_db, AdminUser, AppRoles.Admin);
        TestRoles.Grant(_db, PmoHead, AppRoles.PmoHead);
        TestRoles.Grant(_db, PmoAnalyst, AppRoles.PmoAnalyst);

        var pub = new Workspace { Id = Pub, Title = "Public", OrganizationUnit = "x", CreatedAt = DateTime.UtcNow };
        pub.Admins.Add(new WorkspaceAdmin { WorkspaceId = Pub, AdminUserId = WsAdmin, AdminUserName = WsAdmin });
        pub.Members.Add(new WorkspaceMember { WorkspaceId = Pub, UserId = Member, UserName = Member });
        pub.Members.Add(new WorkspaceMember { WorkspaceId = Pub, UserId = InactiveMember, UserName = InactiveMember });
        var priv = new Workspace { Id = Priv, Title = "Private", OrganizationUnit = "x", IsPrivate = true, CreatedAt = DateTime.UtcNow };
        priv.Admins.Add(new WorkspaceAdmin { WorkspaceId = Priv, AdminUserId = PrivAdmin, AdminUserName = PrivAdmin });
        priv.Members.Add(new WorkspaceMember { WorkspaceId = Priv, UserId = PrivMember, UserName = PrivMember });
        _db.Workspaces.AddRange(pub, priv);

        foreach (var (id, status) in new[]
                 {
                     (ActivePub, ProjectStatus.Active), (OnHoldPub, ProjectStatus.OnHold), (DraftPub, ProjectStatus.Draft),
                     (CompletedPub, ProjectStatus.Completed), (PendingPub, ProjectStatus.PendingApproval),
                     (CancelledPub, ProjectStatus.Cancelled),
                 })
        {
            var p = Project(id, Pub, Lead, status);
            p.Sponsors.Add(new ProjectSponsor { ProjectId = id, UserId = Sponsor });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = AddPm, Role = ProjectMemberRole.ProjectManager });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = InactivePm, Role = ProjectMemberRole.ProjectManager });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = Viewer, Role = ProjectMemberRole.Viewer });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = Team, Role = ProjectMemberRole.TeamMember });
            _db.Projects.Add(p);
        }
        _db.Projects.Add(Project(OtherPub, Pub, OtherLead, ProjectStatus.Active));

        var privProject = Project(ActivePriv, Priv, PrivLead, ProjectStatus.Active);
        privProject.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = ActivePriv, UserId = PrivViewer, Role = ProjectMemberRole.Viewer });
        _db.Projects.Add(privProject);

        _db.Milestones.AddRange(
            Milestone(MsActive, ActivePub), Milestone(MsOther, OtherPub), Milestone(MsDeleted, ActivePub, deleted: true));

        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    private static Project Project(Guid id, Guid ws, string lead, ProjectStatus status) => new()
    {
        Id = id, ProjectCode = "PRJ-" + id.ToString("N")[..6], Name = "P <" + id.ToString("N")[..4] + ">", WorkspaceId = ws,
        ProjectType = ProjectType.Operational, Status = status, Priority = ActionPriority.Medium, ProjectManagerUserId = lead,
        PlannedStartDate = new DateTime(2026, 6, 1), PlannedEndDate = new DateTime(2027, 6, 30), CreatedAt = DateTime.UtcNow.AddDays(-60),
    };

    private static Milestone Milestone(Guid id, Guid project, bool deleted = false) => new()
    {
        Id = id, MilestoneCode = "MS-" + id.ToString("N")[..6], Name = "M " + id.ToString("N")[..4], ProjectId = project,
        SequenceOrder = 1, PlannedStartDate = new DateTime(2026, 6, 1), PlannedDueDate = new DateTime(2027, 6, 30),
        CreatedAt = DateTime.UtcNow, IsDeleted = deleted,
    };

    private IServiceScopeFactory ScopeFactory()
    {
        var provider = new Mock<IServiceProvider>();
        provider.Setup(p => p.GetService(typeof(IWorkflowNotificationHelper))).Returns(_notify.Object);
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
        var factory = new Mock<IServiceScopeFactory>();
        factory.Setup(f => f.CreateScope()).Returns(scope.Object);
        return factory.Object;
    }

    private ProjectDecisionService Service(AppDbContext? db = null) => new(
        db ?? _db, _calendar.Object, ScopeFactory(), NullLogger<ProjectDecisionService>.Instance,
        Options.Create(new PortfolioOptions()), _clock);

    private async Task<T> As<T>(string? userId, Func<ProjectDecisionService, Task<T>> act)
    {
        var previous = _user;
        _user = userId;
        _db.ChangeTracker.Clear();
        try { return await act(Service()); }
        finally { _user = previous; _db.ChangeTracker.Clear(); }
    }

    private Task As(string? userId, Func<ProjectDecisionService, Task> act) =>
        As<object?>(userId, async s => { await act(s); return null; });

    private async Task<Exception?> Refusal(string? userId, Func<ProjectDecisionService, Task> act)
    {
        try { await As(userId, act); return null; }
        catch (Exception ex) { return ex; }
    }

    private static CreateProjectDecisionDto Body(string owner = Member, DateTime? neededBy = null, Guid? milestone = null,
        string title = "Choose the vendor") => new()
    {
        Title = title, Description = "Two offers", ImpactIfLate = "Go-live slips", NeededByDate = neededBy,
        MilestoneId = milestone, DecisionOwnerUserId = owner,
    };

    private static UpdateProjectDecisionDto Edit(ProjectDecisionDto d, string? owner = null, DateTime? neededBy = null,
        bool keepDate = true, Guid? milestone = null, bool keepMilestone = true, string? title = null) => new()
    {
        Title = title ?? d.Title, Description = d.Description, ImpactIfLate = d.ImpactIfLate,
        NeededByDate = keepDate ? d.NeededByDate : neededBy, MilestoneId = keepMilestone ? d.MilestoneId : milestone,
        DecisionOwnerUserId = owner ?? d.DecisionOwnerUserId,
    };

    private static DecideProjectDecisionDto Decision(string text = "  Vendor A.  ") => new() { DecisionText = text };

    private ProjectDecision Row(Guid id) => _db.ProjectDecisions.IgnoreQueryFilters().AsNoTracking().First(d => d.Id == id);

    /// <summary>Inserts a decision as it would stand after its history (system context).</summary>
    private Guid Add(Guid project, string code, ProjectDecisionStatus status = ProjectDecisionStatus.Pending,
        DateTime? raisedAt = null, DateTime? neededBy = null, string owner = Member, string raisedBy = Lead, bool deleted = false,
        string? decidedBy = null)
    {
        var id = Guid.NewGuid();
        var at = raisedAt ?? DateTime.UtcNow.AddDays(-1);
        _db.ProjectDecisions.Add(new ProjectDecision
        {
            Id = id, ProjectId = project, DecisionCode = code, Title = "T " + code, DecisionOwnerUserId = owner, Status = status,
            RaisedByUserId = raisedBy, RaisedAt = at, CreatedAt = at, NeededByDate = neededBy, IsDeleted = deleted,
            DecisionText = status == ProjectDecisionStatus.Decided ? "Done" : null,
            DecidedByUserId = status == ProjectDecisionStatus.Decided ? decidedBy ?? Sponsor : null,
            DecidedAt = status == ProjectDecisionStatus.Decided ? at.AddHours(1) : null,
            WithdrawnByUserId = status == ProjectDecisionStatus.Withdrawn ? Lead : null,
            WithdrawnAt = status == ProjectDecisionStatus.Withdrawn ? at.AddHours(1) : null,
        });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        return id;
    }

    private async Task WaitForNotificationAsync(int count = 1)
    {
        for (var i = 0; i < 100 && _notify.Invocations.Count < count; i++)
            await Task.Delay(20);
    }

    /// <summary>Gives a queued (wrongly sent) notification the time to arrive before asserting there is none.</summary>
    private static Task SettleAsync() => Task.Delay(150);

    // ── Acceptance 1: the decision owner must already see the project (Q7) ─────

    [Fact]
    public async Task Only_people_who_already_see_the_project_can_be_chosen_as_owner()
    {
        var candidates = await As(Lead, s => s.GetOwnerCandidatesAsync(ActivePub));
        candidates.Select(c => c.UserId).Should().BeEquivalentTo(new[] { Lead, AddPm, Sponsor, Viewer, Team, WsAdmin, Member });
        candidates.Single(c => c.UserId == Lead).Links.Should().Equal(DecisionPeople.LeadProjectManager);
        candidates.Single(c => c.UserId == Member).Links.Should().Equal(DecisionPeople.WorkspaceMember);
        candidates.Single(c => c.UserId == Member).FullName.Should().Be("First-member Last");

        foreach (var nobody in new[] { Outsider, InactiveMember, InactivePm, AdminUser, PmoHead, OtherLead, PrivLead, "no-such-user" })
        {
            var ex = await Refusal(Lead, s => s.CreateAsync(ActivePub, Body(owner: nobody), Lead));
            ex.Should().BeOfType<ProjectRuleViolationException>(nobody).Which.Message.Should().Be(ProjectDecisionRules.OwnerMustSeeProject);
        }
        _db.ProjectDecisions.IgnoreQueryFilters().Should().BeEmpty();

        var made = await As(Lead, s => s.CreateAsync(ActivePub, Body(owner: Member.ToUpperInvariant()), Lead));
        made.DecisionOwnerUserId.Should().Be(Member, "the stored id is the user's own");
        (await As(Lead, s => s.CreateAsync(ActivePub, Body(owner: Lead), Lead))).DecisionOwnerUserId.Should().Be(Lead);

        // An edit that changes the owner is checked the same way; the owner stays.
        (await Refusal(Lead, s => s.UpdateAsync(ActivePub, made.Id, Edit(made, owner: Outsider), Lead)))
            .Should().BeOfType<ProjectRuleViolationException>();
        Row(made.Id).DecisionOwnerUserId.Should().Be(Member);
    }

    [Fact]
    public async Task An_owner_who_has_since_lost_the_link_does_not_block_other_edits()
    {
        var d = await As(Lead, s => s.CreateAsync(ActivePub, Body(owner: Member), Lead));
        _db.WorkspaceMembers.Remove(_db.WorkspaceMembers.Single(m => m.UserId == Member && m.WorkspaceId == Pub));
        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        var edited = await As(Lead, s => s.UpdateAsync(ActivePub, d.Id, Edit(d, title: "Renamed"), Lead));
        edited.Title.Should().Be("Renamed");
        edited.DecisionOwnerUserId.Should().Be(Member);
    }

    [Fact]
    public async Task A_project_only_manager_of_a_private_workspace_sees_and_may_choose_only_the_projects_own_people()
    {
        // PrivLead reaches the project only through being its lead PM (P-2, D4).
        (await As(PrivLead, s => s.GetOwnerCandidatesAsync(ActivePriv))).Select(c => c.UserId)
            .Should().BeEquivalentTo(new[] { PrivLead, PrivViewer });
        var ex = await Refusal(PrivLead, s => s.CreateAsync(ActivePriv, Body(owner: PrivMember), PrivLead));
        ex.Should().BeOfType<ProjectRuleViolationException>().Which.Message.Should().Be(ProjectDecisionRules.OwnerMustBeProjectPerson);
        (await As(PrivLead, s => s.CreateAsync(ActivePriv, Body(owner: PrivViewer), PrivLead))).DecisionOwnerUserId.Should().Be(PrivViewer);

        // The workspace's own admin sees the workspace's people too.
        (await As(PrivAdmin, s => s.GetOwnerCandidatesAsync(ActivePriv))).Select(c => c.UserId)
            .Should().BeEquivalentTo(new[] { PrivLead, PrivViewer, PrivAdmin, PrivMember });
        (await As(PrivAdmin, s => s.CreateAsync(ActivePriv, Body(owner: PrivMember), PrivAdmin))).DecisionOwnerUserId.Should().Be(PrivMember);

        // Those who cannot see the project, Admin included: 404.
        foreach (var u in new[] { AdminUser, Outsider, PmoHead, Lead })
            (await Refusal(u, s => s.GetOwnerCandidatesAsync(ActivePriv))).Should().BeOfType<KeyNotFoundException>(u);
        // Seeing is not managing.
        (await Refusal(PrivViewer, s => s.GetOwnerCandidatesAsync(ActivePriv))).Should().BeOfType<ProjectAccessDeniedException>();
    }

    // ── Acceptance 2: only those who manage the project raise (a team member cannot) ──

    [Fact]
    public async Task Only_those_who_manage_the_project_can_raise_edit_withdraw_delete_and_restore()
    {
        var pending = Add(ActivePub, "DEC-001");
        var deleted = Add(ActivePub, "DEC-002", deleted: true);

        foreach (var u in new[] { Team, Viewer, Sponsor, Member, Outsider, PmoAnalyst, OtherLead })
        {
            (await As(u, s => s.GetListAsync(ActivePub, null, false))).CanRaise.Should().BeFalse(u);
            (await Refusal(u, s => s.CreateAsync(ActivePub, Body(), u))).Should().BeOfType<ProjectAccessDeniedException>(u);
            var dto = await As(u, s => s.GetAsync(ActivePub, pending));
            (dto.CanManage || dto.CanWithdraw || dto.CanRestore).Should().BeFalse(u);
            (await Refusal(u, s => s.UpdateAsync(ActivePub, pending, Edit(dto, title: "x"), u))).Should().BeOfType<ProjectAccessDeniedException>(u);
            (await Refusal(u, s => s.WithdrawAsync(ActivePub, pending, u))).Should().BeOfType<ProjectAccessDeniedException>(u);
            (await Refusal(u, s => s.DeleteAsync(ActivePub, pending, u))).Should().BeOfType<ProjectAccessDeniedException>(u);
            (await Refusal(u, s => s.RestoreAsync(ActivePub, deleted, u))).Should().BeOfType<ProjectAccessDeniedException>(u);
            (await Refusal(u, s => s.GetListAsync(ActivePub, null, true))).Should().BeOfType<ProjectAccessDeniedException>(u);
        }
        Row(pending).Status.Should().Be(ProjectDecisionStatus.Pending);
        Row(pending).Title.Should().Be("T DEC-001");
        Row(deleted).IsDeleted.Should().BeTrue();

        foreach (var u in new[] { Lead, AddPm, WsAdmin, AdminUser, PmoHead })
        {
            (await As(u, s => s.GetListAsync(ActivePub, null, false))).CanRaise.Should().BeTrue(u);
            var d = await As(u, s => s.CreateAsync(ActivePub, Body(), u));
            d.CanManage.Should().BeTrue(u);
            d.CanWithdraw.Should().BeTrue(u);
            d.RaisedByUserId.Should().Be(u);
        }
    }

    // ── Acceptance 3: the owner, a sponsor or an Admin decides ────────────────

    [Fact]
    public async Task The_decision_owner_a_sponsor_or_an_Admin_can_decide_and_nobody_else()
    {
        foreach (var decider in new[] { Sponsor, Member, AdminUser })
        {
            var id = Add(ActivePub, "DEC-" + decider[3..], owner: Member);
            (await As(decider, s => s.GetAsync(ActivePub, id))).CanDecide.Should().BeTrue(decider);
            var done = await As(decider, s => s.DecideAsync(ActivePub, id, Decision(), decider));
            done.Status.Should().Be(ProjectDecisionStatus.Decided);
            done.DecisionText.Should().Be("Vendor A.");
            done.DecidedByUserId.Should().Be(decider);
            done.DecidedAt.Should().Be(_clock.Now.UtcDateTime);
            (done.CanDecide || done.CanManage || done.CanWithdraw).Should().BeFalse();
        }

        var open = Add(ActivePub, "DEC-OPEN", owner: Member);
        foreach (var u in new[] { Lead, AddPm, WsAdmin, PmoHead, PmoAnalyst, Viewer, Team, Outsider })
        {
            (await As(u, s => s.GetAsync(ActivePub, open))).CanDecide.Should().BeFalse(u);
            var ex = await Refusal(u, s => s.DecideAsync(ActivePub, open, Decision(), u));
            ex.Should().BeOfType<ProjectAccessDeniedException>(u).Which.Message.Should().Be(ProjectAccessDeniedException.DecidersOnly);
        }
        Row(open).Status.Should().Be(ProjectDecisionStatus.Pending);

        // The decision text is required.
        var blank = await Refusal(Member, s => s.DecideAsync(ActivePub, open, Decision("   "), Member));
        blank.Should().BeOfType<ProjectRuleViolationException>().Which.Message.Should().Be(ProjectDecisionFieldRules.DecisionTextRequired);
        Row(open).Status.Should().Be(ProjectDecisionStatus.Pending);
    }

    // ── Acceptance 4: the stats equal the list's rows for the same caller ─────

    [Fact]
    public async Task The_stats_equal_the_lists_rows_for_the_same_caller()
    {
        Add(ActivePub, "DEC-001", raisedAt: Today.AddDays(-11).AddHours(9));                                   // pending, old
        Add(ActivePub, "DEC-002", raisedAt: Today.AddDays(-10).AddHours(23), neededBy: Today.AddDays(-1));      // pending, overdue, not old
        Add(ActivePub, "DEC-003", raisedAt: Today.AddDays(-30));                                               // pending, old, no date
        Add(ActivePub, "DEC-004", raisedAt: Today.AddDays(-2), neededBy: Today);                               // pending, due today: not overdue
        Add(ActivePub, "DEC-005", ProjectDecisionStatus.Decided, raisedAt: Today.AddDays(-40), neededBy: Today.AddDays(-20));
        Add(ActivePub, "DEC-006", ProjectDecisionStatus.Withdrawn, raisedAt: Today.AddDays(-40), neededBy: Today.AddDays(-20));
        Add(ActivePub, "DEC-007", raisedAt: Today.AddDays(-40), neededBy: Today.AddDays(-20), deleted: true);   // deleted: not counted
        Add(OtherPub, "DEC-001", raisedAt: Today.AddDays(-40), neededBy: Today.AddDays(-20));                  // another project

        foreach (var u in new[] { Lead, Sponsor, Viewer, Team, Member, AdminUser, PmoAnalyst })
        {
            var stats = await As(u, s => s.GetStatsAsync(ActivePub));
            var list = (await As(u, s => s.GetListAsync(ActivePub, null, false))).Items;
            stats.Total.Should().Be(list.Count, u);
            stats.Pending.Should().Be(list.Count(i => i.Status == ProjectDecisionStatus.Pending), u);
            stats.Decided.Should().Be(list.Count(i => i.Status == ProjectDecisionStatus.Decided), u);
            stats.Withdrawn.Should().Be(list.Count(i => i.Status == ProjectDecisionStatus.Withdrawn), u);
            stats.OldPending.Should().Be(list.Count(i => i.IsOld), u);
            stats.OverduePending.Should().Be(list.Count(i => i.IsOverdue), u);
            foreach (var status in new[] { "Pending", "decided", "WITHDRAWN" })
                (await As(u, s => s.GetListAsync(ActivePub, status, false))).Items.Should()
                    .OnlyContain(i => i.Status.ToString().Equals(status, StringComparison.OrdinalIgnoreCase));
            (await As(u, s => s.GetListAsync(ActivePub, "pending", false))).Items.Count.Should().Be(stats.Pending, u);

            stats.Should().BeEquivalentTo(new
            {
                Total = 6, Pending = 4, Decided = 1, Withdrawn = 1, OldPending = 2, OverduePending = 1, OldAfterDays = 10,
            }, o => o.ExcludingMissingMembers(), u);
        }

        var rows = (await As(Lead, s => s.GetListAsync(ActivePub, null, false))).Items;
        rows.Single(r => r.DecisionCode == "DEC-001").DaysPending.Should().Be(11);
        rows.Single(r => r.DecisionCode == "DEC-005").DaysPending.Should().BeNull();
        // Pending first, by needed-by (none last), then raised; then the others.
        rows.Select(r => r.DecisionCode).Should().Equal("DEC-002", "DEC-004", "DEC-003", "DEC-001", "DEC-005", "DEC-006");

        foreach (var bad in new[] { "bogus", "1", "Pending,Decided" })
            (await Refusal(Lead, s => s.GetListAsync(ActivePub, bad, false))).Should().BeOfType<ArgumentException>(bad);
    }

    [Fact]
    public async Task Every_decision_carries_the_number_of_its_own_files()
    {
        // 2026-12-08: files on decisions. The count is of the decision's own files only.
        var a = Add(ActivePub, "DEC-001");
        var b = Add(ActivePub, "DEC-002", ProjectDecisionStatus.Decided);
        foreach (var (type, id, n) in new[] { ("ProjectDecision", a, 2), ("ProjectDecision", b, 1), ("ProjectStatusUpdate", a, 4) })
            for (var i = 0; i < n; i++)
                _db.Documents.Add(new Document { Id = Guid.NewGuid(), Name = "f", FileName = "f.pdf", ContentType = "application/pdf", RelatedEntityType = type, RelatedEntityId = id, UploadedByUserId = Lead });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        var list = (await As(Lead, s => s.GetListAsync(ActivePub, null, false))).Items;
        list.Single(d => d.Id == a).DocumentCount.Should().Be(2, "a status update's files with the same id are not the decision's");
        list.Single(d => d.Id == b).DocumentCount.Should().Be(1);
        (await As(Lead, s => s.GetAsync(ActivePub, a))).DocumentCount.Should().Be(2);
        (await As(Member, s => s.GetMineAsync(Member))).Single(d => d.Id == a).DocumentCount.Should().Be(2);
    }

    // ── Owner's change 2: the open-project rule ───────────────────────────────

    [Fact]
    public async Task Raise_edit_delete_and_restore_need_an_open_project_while_decide_and_withdraw_do_not()
    {
        foreach (var project in ClosedProjects)
        {
            var status = _db.Projects.AsNoTracking().Single(p => p.Id == project).Status;
            var reason = ProjectDecisionRules.ClosedReason(status)!;
            var toEdit = Add(project, "DEC-001");
            var toWithdraw = Add(project, "DEC-002");
            var toDecide = Add(project, "DEC-003", owner: Member);
            var deleted = Add(project, "DEC-004", deleted: true);

            var list = await As(Lead, s => s.GetListAsync(project, null, false));
            list.CanRaise.Should().BeFalse(status.ToString());
            list.ClosedReason.Should().Be(reason);
            list.Items.Should().OnlyContain(i => !i.CanManage && i.CanWithdraw);
            (await As(Lead, s => s.GetListAsync(project, null, true))).Items.Should().ContainSingle(i => i.Id == deleted && !i.CanRestore);
            (await As(Viewer, s => s.GetListAsync(project, null, false))).ClosedReason.Should().BeNull("only managers are told why");

            async Task Closed(Func<ProjectDecisionService, Task> act) =>
                (await Refusal(Lead, act)).Should().BeOfType<ProjectClosedForChangesException>(status.ToString()).Which.Message.Should().Be(reason);
            await Closed(s => s.CreateAsync(project, Body(), Lead));
            var dto = await As(Lead, s => s.GetAsync(project, toEdit));
            await Closed(s => s.UpdateAsync(project, toEdit, Edit(dto, title: "x"), Lead));
            await Closed(s => s.DeleteAsync(project, toEdit, Lead));
            await Closed(s => s.RestoreAsync(project, deleted, Lead));
            // Those without the right get 403, not the closed reason.
            (await Refusal(Viewer, s => s.CreateAsync(project, Body(), Viewer))).Should().BeOfType<ProjectAccessDeniedException>();

            (await As(Lead, s => s.WithdrawAsync(project, toWithdraw, Lead))).Status.Should().Be(ProjectDecisionStatus.Withdrawn);
            (await As(Sponsor, s => s.DecideAsync(project, toDecide, Decision(), Sponsor))).Status.Should().Be(ProjectDecisionStatus.Decided);
            Row(toEdit).Title.Should().Be("T DEC-001");
            Row(toEdit).IsDeleted.Should().BeFalse();
            Row(deleted).IsDeleted.Should().BeTrue();
        }

        foreach (var project in OpenProjects)
        {
            var list = await As(Lead, s => s.GetListAsync(project, null, false));
            list.CanRaise.Should().BeTrue();
            list.ClosedReason.Should().BeNull();
            var d = await As(Lead, s => s.CreateAsync(project, Body(), Lead));
            d = await As(Lead, s => s.UpdateAsync(project, d.Id, Edit(d, title: "Edited"), Lead));
            d.Title.Should().Be("Edited");
            await As(Lead, s => s.DeleteAsync(project, d.Id, Lead));
            (await As(Lead, s => s.GetListAsync(project, null, true))).Items.Should().ContainSingle(i => i.Id == d.Id && i.CanRestore);
            (await As(Lead, s => s.RestoreAsync(project, d.Id, Lead))).IsDeleted.Should().BeFalse();
        }
    }

    // ── Decided / withdrawn: read-only for every role ─────────────────────────

    [Fact]
    public async Task A_decided_or_withdrawn_decision_is_read_only_for_everyone_Admin_included()
    {
        var decided = Add(ActivePub, "DEC-001", ProjectDecisionStatus.Decided);
        var withdrawn = Add(ActivePub, "DEC-002", ProjectDecisionStatus.Withdrawn);

        foreach (var (id, message) in new[] { (decided, ProjectDecisionLockedException.DecidedMessage), (withdrawn, ProjectDecisionLockedException.WithdrawnMessage) })
        {
            var before = Row(id);
            foreach (var u in new[] { Lead, AdminUser, PmoHead, WsAdmin, Sponsor, Member, Viewer, Team })
            {
                var dto = await As(u, s => s.GetAsync(ActivePub, id));
                (dto.CanManage || dto.CanWithdraw || dto.CanDecide || dto.CanRestore).Should().BeFalse(u);
                foreach (var act in new Func<ProjectDecisionService, Task>[]
                         {
                             s => s.UpdateAsync(ActivePub, id, Edit(dto, title: "x"), u),
                             s => s.WithdrawAsync(ActivePub, id, u),
                             s => s.DecideAsync(ActivePub, id, Decision(), u),
                             s => s.DeleteAsync(ActivePub, id, u),
                         })
                    (await Refusal(u, act)).Should().BeOfType<ProjectDecisionLockedException>(u).Which.Message.Should().Be(message);
            }
            Row(id).Should().BeEquivalentTo(before);
        }
        await SettleAsync();
        _notify.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task Two_people_deciding_at_the_same_moment_cannot_both_win()
    {
        var id = Add(ActivePub, "DEC-001", owner: Member);

        // Both read the pending decision; the first save wins, the second finds it decided.
        using var second = NewContext(() => Sponsor);
        var first = Service();
        _user = Member;
        var loser = Service(second);
        var tracked = await second.ProjectDecisions.FirstAsync(d => d.Id == id);   // the second request has read it
        await first.DecideAsync(ActivePub, id, Decision("A"), Member);

        tracked.Status = ProjectDecisionStatus.Decided;
        tracked.DecisionText = "B";
        var ex = await Record.ExceptionAsync(() => second.SaveChangesAsync());
        ex.Should().BeAssignableTo<DbUpdateConcurrencyException>("Status is a concurrency token");

        second.ChangeTracker.Clear();
        (await Record.ExceptionAsync(() => loser.DecideAsync(ActivePub, id, Decision("B"), Sponsor)))
            .Should().BeOfType<ProjectDecisionLockedException>();
        Row(id).DecisionText.Should().Be("A");
        Row(id).DecidedByUserId.Should().Be(Member);
    }

    // ── Owner's change 1: needed-by optional, on a working day when set or changed ──

    [Fact]
    public async Task Needed_by_is_optional_and_follows_the_working_day_rule_when_set_or_changed()
    {
        var monday = NextDay(DayOfWeek.Monday);
        var saturday = monday.AddDays(5);

        var none = await As(Lead, s => s.CreateAsync(ActivePub, Body(neededBy: null), Lead));
        none.NeededByDate.Should().BeNull();
        none.IsOverdue.Should().BeFalse();

        _checks.Clear();
        var dated = await As(Lead, s => s.CreateAsync(ActivePub, Body(neededBy: monday.AddHours(15)), Lead));
        _checks.Should().ContainSingle().Which.Should().Be(((Guid?)Pub, WorkingDateCheck.New(ProjectDecisionService.NeededByField, monday.AddHours(15))));
        dated.NeededByDate.Should().Be(monday);
        Row(dated.Id).NeededByDate!.Value.Kind.Should().Be(DateTimeKind.Utc);

        (await Refusal(Lead, s => s.CreateAsync(ActivePub, Body(neededBy: saturday), Lead))).Should().BeAssignableTo<ArgumentException>();
        _db.ProjectDecisions.Count().Should().Be(2);

        // An edit checks only a changed day.
        _checks.Clear();
        await As(Lead, s => s.UpdateAsync(ActivePub, dated.Id, Edit(dated, title: "Same day"), Lead));
        _checks.Should().ContainSingle().Which.Check.Current.Should().Be(monday);
        (await Refusal(Lead, s => s.UpdateAsync(ActivePub, dated.Id, Edit(dated, neededBy: saturday, keepDate: false), Lead)))
            .Should().BeAssignableTo<ArgumentException>();
        Row(dated.Id).NeededByDate.Should().Be(monday);
        (await As(Lead, s => s.UpdateAsync(ActivePub, dated.Id, Edit(dated, neededBy: null, keepDate: false), Lead)))
            .NeededByDate.Should().BeNull("needed-by can be cleared");
    }

    private static DateTime NextDay(DayOfWeek day)
    {
        var d = Today.AddDays(1);
        while (d.DayOfWeek != day) d = d.AddDays(1);
        return DateTime.SpecifyKind(d, DateTimeKind.Utc);
    }

    // ── Milestone, codes, fields ──────────────────────────────────────────────

    [Fact]
    public async Task The_milestone_must_be_a_live_milestone_of_the_same_project()
    {
        foreach (var bad in new[] { MsOther, MsDeleted, Guid.NewGuid() })
            (await Refusal(Lead, s => s.CreateAsync(ActivePub, Body(milestone: bad), Lead)))
                .Should().BeOfType<ProjectRuleViolationException>().Which.Message.Should().Be(ProjectDecisionRules.MilestoneOfThisProject);

        var d = await As(Lead, s => s.CreateAsync(ActivePub, Body(milestone: MsActive), Lead));
        d.MilestoneId.Should().Be(MsActive);
        d.MilestoneCode.Should().StartWith("MS-");

        // Deleted since: kept, shown without code / name, and an edit that keeps it passes.
        var ms = _db.Milestones.Single(m => m.Id == MsActive);
        ms.IsDeleted = true;
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        var again = await As(Lead, s => s.UpdateAsync(ActivePub, d.Id, Edit(d, title: "Kept"), Lead));
        again.MilestoneId.Should().Be(MsActive);
        again.MilestoneCode.Should().BeNull();
        again.MilestoneName.Should().BeNull();
    }

    [Fact]
    public async Task Codes_are_DEC_NNN_per_project_and_never_reused()
    {
        var a = await As(Lead, s => s.CreateAsync(ActivePub, Body(), Lead));
        var b = await As(Lead, s => s.CreateAsync(ActivePub, Body(), Lead));
        a.DecisionCode.Should().Be("DEC-001");
        b.DecisionCode.Should().Be("DEC-002");
        await As(Lead, s => s.DeleteAsync(ActivePub, b.Id, Lead));
        (await As(Lead, s => s.CreateAsync(ActivePub, Body(), Lead))).DecisionCode.Should().Be("DEC-003");
        (await As(Lead, s => s.CreateAsync(DraftPub, Body(), Lead))).DecisionCode.Should().Be("DEC-001");
    }

    [Fact]
    public async Task The_field_rules_hold_and_texts_are_stored_trimmed()
    {
        async Task Refused(CreateProjectDecisionDto body, string message) =>
            (await Refusal(Lead, s => s.CreateAsync(ActivePub, body, Lead))).Should().BeOfType<ProjectRuleViolationException>()
                .Which.Message.Should().Be(message);

        await Refused(Body(title: "  "), ProjectDecisionFieldRules.TitleRequired);
        await Refused(Body(title: new string('t', 256)), "Title must not exceed 255 characters.");
        await Refused(new CreateProjectDecisionDto { Title = "T", Description = new string('d', 4001), DecisionOwnerUserId = Member },
            "Description must not exceed 4,000 characters.");
        await Refused(new CreateProjectDecisionDto { Title = "T", ImpactIfLate = new string('i', 501), DecisionOwnerUserId = Member },
            "Impact if late must not exceed 500 characters.");
        await Refused(Body(owner: " "), ProjectDecisionFieldRules.OwnerRequired);
        _db.ProjectDecisions.Should().BeEmpty();

        var d = await As(Lead, s => s.CreateAsync(ActivePub, new CreateProjectDecisionDto
        {
            Title = "  " + new string('t', 255) + "  ", Description = "   ", ImpactIfLate = "  late  ", DecisionOwnerUserId = " " + Member + " ",
        }, Lead));
        d.Title.Should().HaveLength(255);
        d.Description.Should().BeNull();
        d.ImpactIfLate.Should().Be("late");
        d.DecisionOwnerUserId.Should().Be(Member);

        var long4000 = new string('x', 4000);
        (await Refusal(Member, s => s.DecideAsync(ActivePub, d.Id, Decision(long4000 + "x"), Member)))
            .Should().BeOfType<ProjectRuleViolationException>().Which.Message.Should().Be("Decision must not exceed 4,000 characters.");
        _db.ChangeTracker.Clear();
        (await _db.ProjectDecisions.SingleAsync(x => x.Id == d.Id)).Status.Should().Be(ProjectDecisionStatus.Pending);
        (await As(Member, s => s.DecideAsync(ActivePub, d.Id, Decision(" " + long4000 + " "), Member))).DecisionText.Should().Be(long4000);
    }

    [Theory]
    [InlineData("Title", null, null, "owner", true)]
    [InlineData(" ", null, null, "owner", false)]
    [InlineData(null, null, null, "owner", false)]
    [InlineData("Title", null, null, " ", false)]
    [InlineData("Title", 4001, null, "owner", false)]
    [InlineData("Title", 4000, 500, "owner", true)]
    [InlineData("Title", null, 501, "owner", false)]
    public void The_validators_apply_the_field_rules(string? title, int? descriptionLength, int? impactLength, string owner, bool valid)
    {
        var description = descriptionLength is { } dl ? new string('d', dl) : null;
        var impact = impactLength is { } il ? new string('i', il) : null;
        new CreateProjectDecisionValidator().Validate(new CreateProjectDecisionDto
        {
            Title = title!, Description = description, ImpactIfLate = impact, DecisionOwnerUserId = owner,
        }).IsValid.Should().Be(valid);
        new UpdateProjectDecisionValidator().Validate(new UpdateProjectDecisionDto
        {
            Title = title!, Description = description, ImpactIfLate = impact, DecisionOwnerUserId = owner,
        }).IsValid.Should().Be(valid);
    }

    [Fact]
    public void The_decide_validator_needs_a_text_of_at_most_4000_characters()
    {
        var v = new DecideProjectDecisionValidator();
        v.Validate(new DecideProjectDecisionDto { DecisionText = " " }).IsValid.Should().BeFalse();
        v.Validate(new DecideProjectDecisionDto { DecisionText = new string('x', 4001) }).IsValid.Should().BeFalse();
        v.Validate(new DecideProjectDecisionDto { DecisionText = "  " + new string('x', 4000) + "  " }).IsValid.Should().BeTrue();
    }

    // ── Private workspace, deleted project, "mine" ────────────────────────────

    [Fact]
    public async Task A_private_projects_decisions_are_404_for_everyone_outside_it_on_every_route()
    {
        var id = Add(ActivePriv, "DEC-001", owner: PrivViewer, raisedBy: PrivLead);
        var deleted = Add(ActivePriv, "DEC-002", owner: PrivViewer, raisedBy: PrivLead, deleted: true);

        (await As(PrivViewer, s => s.GetListAsync(ActivePriv, null, false))).Items.Should().ContainSingle(i => i.Id == id);
        (await As(PrivViewer, s => s.GetMineAsync(PrivViewer))).Should().ContainSingle(i => i.Id == id);

        foreach (var u in new[] { AdminUser, PmoHead, Outsider, Lead, Member })
        {
            var dto = new ProjectDecisionDto { Title = "x", DecisionOwnerUserId = PrivViewer };
            foreach (var act in new Func<ProjectDecisionService, Task>[]
                     {
                         s => s.GetListAsync(ActivePriv, null, false), s => s.GetListAsync(ActivePriv, null, true),
                         s => s.GetAsync(ActivePriv, id), s => s.GetStatsAsync(ActivePriv), s => s.GetOwnerCandidatesAsync(ActivePriv),
                         s => s.CreateAsync(ActivePriv, Body(owner: PrivViewer), u), s => s.UpdateAsync(ActivePriv, id, Edit(dto), u),
                         s => s.WithdrawAsync(ActivePriv, id, u), s => s.DecideAsync(ActivePriv, id, Decision(), u),
                         s => s.DeleteAsync(ActivePriv, id, u), s => s.RestoreAsync(ActivePriv, deleted, u),
                     })
                (await Refusal(u, act)).Should().BeOfType<KeyNotFoundException>(u);
            (await As(u, s => s.GetMineAsync(u))).Should().BeEmpty(u);
        }
        Row(id).Status.Should().Be(ProjectDecisionStatus.Pending);

        // An owner who no longer sees the project no longer finds it in "mine" or by id.
        _db.ProjectMembers.Remove(_db.ProjectMembers.Single(m => m.UserId == PrivViewer));
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        (await As(PrivViewer, s => s.GetMineAsync(PrivViewer))).Should().BeEmpty();
        (await Refusal(PrivViewer, s => s.GetAsync(ActivePriv, id))).Should().BeOfType<KeyNotFoundException>();
        (await Refusal(PrivViewer, s => s.DecideAsync(ActivePriv, id, Decision(), PrivViewer))).Should().BeOfType<KeyNotFoundException>();
    }

    [Fact]
    public async Task An_Admin_who_reaches_a_private_project_only_through_a_project_role_decides_only_as_its_owner()
    {
        // The P-2 ceiling: through a project role the Admin role adds nothing — a viewer of the
        // project decides only what they own, like any other viewer.
        TestRoles.Grant(_db, PrivViewer, AppRoles.Admin);
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        var other = Add(ActivePriv, "DEC-001", owner: PrivLead, raisedBy: PrivLead);
        var own = Add(ActivePriv, "DEC-002", owner: PrivViewer, raisedBy: PrivLead);

        var list = await As(PrivViewer, s => s.GetListAsync(ActivePriv, null, false));
        list.Items.Single(i => i.Id == other).CanDecide.Should().BeFalse();
        list.Items.Single(i => i.Id == own).CanDecide.Should().BeTrue();
        (await As(PrivViewer, s => s.GetMineAsync(PrivViewer))).Should().ContainSingle(i => i.Id == own);

        (await Refusal(PrivViewer, s => s.DecideAsync(ActivePriv, other, Decision(), PrivViewer)))
            .Should().BeOfType<ProjectAccessDeniedException>().Which.Message.Should().Be(ProjectAccessDeniedException.DecidersOnly);
        Row(other).Status.Should().Be(ProjectDecisionStatus.Pending);

        (await As(PrivViewer, s => s.DecideAsync(ActivePriv, own, Decision(), PrivViewer)))
            .Status.Should().Be(ProjectDecisionStatus.Decided);
    }

    [Fact]
    public async Task A_deleted_project_and_a_decision_of_another_project_are_not_found()
    {
        var id = Add(ActivePub, "DEC-001");
        (await Refusal(Lead, s => s.GetAsync(OtherPub, id))).Should().BeOfType<KeyNotFoundException>();
        (await Refusal(AdminUser, s => s.DecideAsync(OtherPub, id, Decision(), AdminUser))).Should().BeOfType<KeyNotFoundException>();

        var p = _db.Projects.Single(x => x.Id == ActivePub);
        p.IsDeleted = true;
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        (await Refusal(Lead, s => s.GetListAsync(ActivePub, null, false))).Should().BeOfType<KeyNotFoundException>();
        (await Refusal(Member, s => s.DecideAsync(ActivePub, id, Decision(), Member))).Should().BeOfType<KeyNotFoundException>();
        (await As(Member, s => s.GetMineAsync(Member))).Should().BeEmpty();
    }

    [Fact]
    public async Task Mine_lists_my_pending_decisions_by_needed_by_date_over_the_projects_I_see()
    {
        var noDate = Add(ActivePub, "DEC-001", owner: Member);
        var tomorrow = Add(DraftPub, "DEC-001", owner: Member, neededBy: Today.AddDays(1));
        var yesterday = Add(CompletedPub, "DEC-001", owner: Member, neededBy: Today.AddDays(-1));
        Add(ActivePub, "DEC-002", ProjectDecisionStatus.Decided, owner: Member);
        Add(ActivePub, "DEC-003", ProjectDecisionStatus.Withdrawn, owner: Member);
        Add(ActivePub, "DEC-004", owner: Member, deleted: true);
        Add(ActivePub, "DEC-005", owner: Viewer);

        var mine = await As(Member, s => s.GetMineAsync(Member));
        mine.Select(m => m.Id).Should().Equal(yesterday, tomorrow, noDate);
        mine.Should().OnlyContain(m => m.CanDecide && !m.CanManage && m.ProjectName.Length > 0);
        mine.First().IsOverdue.Should().BeTrue();
        (await As(Viewer, s => s.GetMineAsync(Viewer))).Should().ContainSingle();
        (await As(Lead, s => s.GetMineAsync(Lead))).Should().BeEmpty();
    }

    // ── Notifications from the service (queued after the save) ────────────────

    [Fact]
    public async Task Each_change_queues_the_right_notification_and_refusals_queue_none()
    {
        var d = await As(Lead, s => s.CreateAsync(ActivePub, Body(owner: Member), Lead));
        await WaitForNotificationAsync(1);
        _notify.Verify(n => n.NotifyDecisionRaisedAsync(d.Id, Lead), Times.Once);

        await As(AddPm, s => s.UpdateAsync(ActivePub, d.Id, Edit(d, title: "Same owner"), AddPm));
        await SettleAsync();
        _notify.Invocations.Should().HaveCount(1, "an edit that keeps the owner tells nobody");

        await As(AddPm, s => s.UpdateAsync(ActivePub, d.Id, Edit(d, owner: Viewer), AddPm));
        await WaitForNotificationAsync(2);
        _notify.Verify(n => n.NotifyDecisionRaisedAsync(d.Id, AddPm), Times.Once);

        await As(Viewer, s => s.DecideAsync(ActivePub, d.Id, Decision(), Viewer));
        await WaitForNotificationAsync(3);
        _notify.Verify(n => n.NotifyDecisionDecidedAsync(d.Id), Times.Once);

        var w = await As(Lead, s => s.CreateAsync(ActivePub, Body(owner: Member), Lead));
        await As(Lead, s => s.WithdrawAsync(ActivePub, w.Id, Lead));
        await WaitForNotificationAsync(5);
        _notify.Verify(n => n.NotifyDecisionWithdrawnAsync(w.Id), Times.Once);

        var x = await As(Lead, s => s.CreateAsync(ActivePub, Body(owner: Member), Lead));
        await WaitForNotificationAsync(6);
        await As(Lead, s => s.DeleteAsync(ActivePub, x.Id, Lead));
        await As(Lead, s => s.RestoreAsync(ActivePub, x.Id, Lead));
        await Refusal(Lead, s => s.CreateAsync(ActivePub, Body(owner: Outsider), Lead));
        await Refusal(Team, s => s.CreateAsync(ActivePub, Body(owner: Member), Team));
        await Refusal(Lead, s => s.DecideAsync(ActivePub, x.Id, Decision(), Lead));
        await SettleAsync();
        _notify.Invocations.Should().HaveCount(6, "delete, restore and refused requests tell nobody");
    }

    // ── The notification helper: recipients, channels, placeholders ──────────

    private WorkflowNotificationHelper Helper(Mock<INotificationService> notifications, Mock<IEmailSender> email)
    {
        _user = null;   // the background send runs in the system context (F-2 rule)
        _db.ChangeTracker.Clear();
        return new WorkflowNotificationHelper(_db, notifications.Object, email.Object,
            Options.Create(new AppSettings { FrontendBaseUrl = "https://localhost:4200" }), NullLogger<WorkflowNotificationHelper>.Instance);
    }

    private static IEnumerable<CreateNotificationDto> Sent(Mock<INotificationService> n) =>
        n.Invocations.Select(i => (CreateNotificationDto)i.Arguments[0]);

    [Fact]
    public async Task Raised_tells_the_active_owner_in_app_and_by_e_mail_never_the_actor()
    {
        var id = Add(ActivePub, "DEC-001", owner: Member, neededBy: new DateTime(2030, 6, 3));
        var notifications = new Mock<INotificationService>();
        var email = new Mock<IEmailSender>();
        await Helper(notifications, email).NotifyDecisionRaisedAsync(id, Lead);

        Sent(notifications).Should().ContainSingle().Which.Should().Match<CreateNotificationDto>(d =>
            d.UserId == Member && d.ActionType == "DecisionRaised" && d.Type == "Project" && d.RelatedEntityId == ActivePub
            && d.Url == $"/projects/{ActivePub}?view=decisions" && d.CreatedByUserId == Lead
            && d.Message.StartsWith("First-lead Last asked you to decide DEC-001: T DEC-001 on "));
        email.Verify(e => e.SendEmailAsync(WorkflowNotificationHelper.ProjectDecisionRaisedTemplateKey,
            It.Is<Dictionary<string, string>>(p => p["RecipientName"] == "First-member Last" && p["RaisedByName"] == "First-lead Last"
                && p["ProjectName"].Contains("&lt;") && p["NeededByText"] == "Needed by 2030-06-03."
                && p["DecisionUrl"] == $"https://localhost:4200/projects/{ActivePub}?view=decisions"),
            It.Is<List<string>>(r => r.Single() == Member + "@test.invalid"), "Project", ActivePub, Lead), Times.Once);
        email.VerifyNoOtherCalls();

        // The owner raised it themselves, or is inactive: nobody is told.
        foreach (var (owner, actor) in new[] { (Lead, Lead), (InactiveMember, Lead) })
        {
            var other = Add(ActivePub, "DEC-" + owner[3..], owner: owner);
            var n = new Mock<INotificationService>();
            var e = new Mock<IEmailSender>();
            await Helper(n, e).NotifyDecisionRaisedAsync(other, actor);
            n.Invocations.Should().BeEmpty(owner);
            e.Invocations.Should().BeEmpty(owner);
        }
    }

    [Fact]
    public async Task Decided_tells_the_raiser_and_the_active_project_managers_never_the_decider()
    {
        var id = Add(ActivePub, "DEC-001", ProjectDecisionStatus.Decided, raisedBy: WsAdmin, decidedBy: Sponsor);
        var notifications = new Mock<INotificationService>();
        var email = new Mock<IEmailSender>();
        await Helper(notifications, email).NotifyDecisionDecidedAsync(id);

        Sent(notifications).Select(d => d.UserId).Should().BeEquivalentTo(new[] { WsAdmin, Lead, AddPm });
        Sent(notifications).Should().OnlyContain(d => d.ActionType == "DecisionDecided" && d.CreatedByUserId == Sponsor
            && d.Url == $"/projects/{ActivePub}?view=decisions" && d.Message.StartsWith("First-sponsor Last decided DEC-001"));
        email.Verify(e => e.SendEmailAsync(WorkflowNotificationHelper.ProjectDecisionDecidedTemplateKey,
            It.Is<Dictionary<string, string>>(p => p["DecidedByName"] == "First-sponsor Last" && p["DecisionText"] == "Done"),
            It.Is<List<string>>(r => r.Count == 1), "Project", ActivePub, Sponsor), Times.Exactly(3));
        email.VerifyNoOtherCalls();

        // Decided by the lead PM: the lead is left out; a pending decision sends nothing.
        var byLead = Add(ActivePub, "DEC-002", ProjectDecisionStatus.Decided, raisedBy: Lead, decidedBy: Lead);
        var n2 = new Mock<INotificationService>();
        await Helper(n2, new Mock<IEmailSender>()).NotifyDecisionDecidedAsync(byLead);
        Sent(n2).Select(d => d.UserId).Should().BeEquivalentTo(new[] { AddPm });
        var stillPending = Add(ActivePub, "DEC-003");
        var n3 = new Mock<INotificationService>();
        await Helper(n3, new Mock<IEmailSender>()).NotifyDecisionDecidedAsync(stillPending);
        n3.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task Withdrawn_tells_the_active_owner_in_app_only_unless_the_owner_withdrew_it()
    {
        var id = Add(ActivePub, "DEC-001", ProjectDecisionStatus.Withdrawn, owner: Member);   // withdrawn by the lead
        var notifications = new Mock<INotificationService>();
        var email = new Mock<IEmailSender>();
        await Helper(notifications, email).NotifyDecisionWithdrawnAsync(id);
        Sent(notifications).Should().ContainSingle().Which.Should().Match<CreateNotificationDto>(d =>
            d.UserId == Member && d.ActionType == "DecisionWithdrawn" && d.CreatedByUserId == Lead
            && d.Url == $"/projects/{ActivePub}?view=decisions");
        email.Invocations.Should().BeEmpty("withdraw sends no e-mail");

        foreach (var owner in new[] { Lead, InactiveMember })
        {
            var other = Add(ActivePub, "DEC-" + owner[3..], ProjectDecisionStatus.Withdrawn, owner: owner);
            var n = new Mock<INotificationService>();
            await Helper(n, new Mock<IEmailSender>()).NotifyDecisionWithdrawnAsync(other);
            n.Invocations.Should().BeEmpty(owner);
        }
    }

    [Fact]
    public async Task Nothing_is_sent_for_a_private_project_decision_to_someone_who_no_longer_sees_it()
    {
        // The owner was removed from the private project after it was raised; the background send
        // runs in the system context, so it is the recipient rule (a link to the project) that decides.
        var id = Add(ActivePriv, "DEC-001", owner: PrivViewer, raisedBy: PrivLead);
        _db.ProjectMembers.Remove(_db.ProjectMembers.Single(m => m.UserId == PrivViewer));
        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        var n = new Mock<INotificationService>();
        var e = new Mock<IEmailSender>();
        await Helper(n, e).NotifyDecisionRaisedAsync(id, PrivLead);
        n.Invocations.Should().BeEmpty();
        e.Invocations.Should().BeEmpty();
    }

    private static readonly Regex Placeholder = new(@"\{\{([^}]+)\}\}");

    [Fact]
    public void Both_templates_are_seeded_and_get_every_placeholder_they_use_html_encoded()
    {
        var templates = EmailTemplateSeeder.SeedTemplates();
        var raised = templates.Single(t => t.TemplateKey == WorkflowNotificationHelper.ProjectDecisionRaisedTemplateKey);
        var decided = templates.Single(t => t.TemplateKey == WorkflowNotificationHelper.ProjectDecisionDecidedTemplateKey);
        templates.Select(t => t.Id).Should().OnlyHaveUniqueItems();
        templates.Select(t => t.TemplateKey).Should().OnlyHaveUniqueItems();

        var r = WorkflowNotificationHelper.BuildDecisionRaisedPlaceholders(
            "Plan <b>&</b>", "PRJ-1", "R&D <Lab>", "DEC-001", "Pick <one>", "Dana <D>", "Rae", "Needed by <x>", "<late>", "http://x/p?view=decisions");
        Placeholder.Matches(raised.Subject + raised.HtmlBody).Select(m => m.Groups[1].Value).ToHashSet()
            .Should().BeSubsetOf(r.Keys.ToHashSet());
        r["ProjectName"].Should().Be("Plan &lt;b&gt;&amp;&lt;/b&gt;");
        r["DecisionTitle"].Should().Be("Pick &lt;one&gt;");
        r["RaisedByName"].Should().Be("Dana &lt;D&gt;");
        r["ImpactIfLate"].Should().Be("&lt;late&gt;");
        WorkflowNotificationHelper.BuildDecisionRaisedPlaceholders("P", "C", null, "D", "T", "R", "N", "x", null, "u")["ImpactIfLate"]
            .Should().Be("Not stated.");
        EmailSender.ResolveSubject(raised.Subject, r).Should().Be("Decision needed: DEC-001 Pick <one> (PRJ-1)");

        var d = WorkflowNotificationHelper.BuildDecisionDecidedPlaceholders(
            "Plan", "PRJ-1", "DEC-001", "Pick", "Sam <S>", "Rae", "Go with <A> & B", "http://x");
        Placeholder.Matches(decided.Subject + decided.HtmlBody).Select(m => m.Groups[1].Value).ToHashSet()
            .Should().BeSubsetOf(d.Keys.ToHashSet());
        d["DecisionText"].Should().Be("Go with &lt;A&gt; &amp; B");
        d["DecidedByName"].Should().Be("Sam &lt;S&gt;");
        EmailSender.ResolveSubject(decided.Subject, d).Should().Be("Decision made: DEC-001 Pick (PRJ-1)");
    }

    // ── Gaps the rule-removal mutations found (Section 6.7) ───────────────────

    [Fact]
    public async Task A_decision_changed_after_it_was_read_is_refused_by_the_save_and_never_overwritten()
    {
        // Decided meanwhile: the second request still holds the pending row it read; its save hits the Status token.
        var a = Add(ActivePub, "DEC-001", owner: Member);
        using (var stale = NewContext(() => _user))
        {
            _user = Sponsor;
            await stale.ProjectDecisions.FirstAsync(d => d.Id == a);
            await As(Member, s => s.DecideAsync(ActivePub, a, Decision("A"), Member));
            var ex = await Record.ExceptionAsync(() => Service(stale).DecideAsync(ActivePub, a, Decision("B"), Sponsor));
            ex.Should().BeOfType<ProjectDecisionLockedException>().Which.Message.Should().Be(ProjectDecisionLockedException.DecidedMessage);
            _user = null;
        }
        Row(a).DecisionText.Should().Be("A");
        Row(a).DecidedByUserId.Should().Be(Member);

        // Deleted meanwhile: only the IsDeleted token notices (Status is unchanged) — 404, nothing written.
        var b = Add(ActivePub, "DEC-002", owner: Member);
        using (var stale = NewContext(() => _user))
        {
            _user = Lead;
            await stale.ProjectDecisions.FirstAsync(d => d.Id == b);
            await As(Lead, s => s.DeleteAsync(ActivePub, b, Lead));
            var ex = await Record.ExceptionAsync(() => Service(stale).WithdrawAsync(ActivePub, b, Lead));
            ex.Should().BeOfType<KeyNotFoundException>();
            _user = null;
        }
        Row(b).Status.Should().Be(ProjectDecisionStatus.Pending);
        Row(b).IsDeleted.Should().BeTrue();
    }

    [Fact]
    public async Task The_live_list_and_the_deleted_list_hold_exactly_their_own_rows_in_order()
    {
        Add(ActivePub, "DEC-001", neededBy: Today.AddDays(5), raisedAt: Today.AddDays(-3));
        Add(ActivePub, "DEC-002", neededBy: Today.AddDays(2), raisedAt: Today.AddDays(-1));
        Add(ActivePub, "DEC-003", raisedAt: Today.AddDays(-6));
        Add(ActivePub, "DEC-004", raisedAt: Today.AddDays(-4));
        Add(ActivePub, "DEC-005", ProjectDecisionStatus.Decided, raisedAt: Today.AddDays(-10));
        Add(ActivePub, "DEC-006", ProjectDecisionStatus.Withdrawn, raisedAt: Today.AddDays(-2));
        Add(ActivePub, "DEC-007", deleted: true);
        Add(ActivePub, "DEC-008", ProjectDecisionStatus.Decided, deleted: true);

        // Pending first by needed-by (none last), then by raised; then decided / withdrawn, newest first.
        (await As(Lead, s => s.GetListAsync(ActivePub, null, false))).Items.Select(i => i.DecisionCode)
            .Should().Equal("DEC-002", "DEC-001", "DEC-003", "DEC-004", "DEC-006", "DEC-005");
        (await As(Lead, s => s.GetListAsync(ActivePub, null, true))).Items.Select(i => i.DecisionCode)
            .Should().BeEquivalentTo(new[] { "DEC-007", "DEC-008" }, "the deleted list holds the deleted rows and nothing else");
    }

    [Fact]
    public void The_model_keeps_codes_unique_per_project_and_status_and_deleted_as_concurrency_tokens()
    {
        var type = _db.Model.FindEntityType(typeof(ProjectDecision))!;
        type.GetIndexes().Should().ContainSingle(i => i.IsUnique
            && i.Properties.Select(p => p.Name).SequenceEqual(new[] { nameof(ProjectDecision.ProjectId), nameof(ProjectDecision.DecisionCode) }));
        type.FindProperty(nameof(ProjectDecision.Status))!.IsConcurrencyToken.Should().BeTrue();
        type.FindProperty(nameof(ProjectDecision.IsDeleted))!.IsConcurrencyToken.Should().BeTrue();
        type.GetForeignKeys().Should().OnlyContain(fk => fk.DeleteBehavior == DeleteBehavior.Restrict || fk.DeleteBehavior == DeleteBehavior.NoAction,
            "a decision never disappears with its project, milestone or people");
    }

    private static readonly AsyncLocal<string?> RequestFlow = new();

    [Fact]
    public async Task The_background_send_does_not_carry_the_requests_execution_context()
    {
        var seen = "not called";
        _notify.Setup(n => n.NotifyDecisionRaisedAsync(It.IsAny<Guid>(), It.IsAny<string>()))
            .Callback(() => seen = RequestFlow.Value ?? "<none>").Returns(Task.CompletedTask);
        RequestFlow.Value = "the request";
        try { await As(Lead, s => s.CreateAsync(ActivePub, Body(owner: Member), Lead)); }
        finally { RequestFlow.Value = null; }
        for (var i = 0; i < 100 && seen == "not called"; i++) await Task.Delay(20);

        seen.Should().Be("<none>", "the send is queued under ExecutionContext.SuppressFlow: the request's AsyncLocal state (its user) stays behind");
    }
}
