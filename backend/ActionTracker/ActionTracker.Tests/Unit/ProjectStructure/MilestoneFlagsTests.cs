using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Milestones;
using ActionTracker.Application.Features.Milestones.DTOs;
using ActionTracker.Application.Features.Milestones.Services;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Data.Seeders;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectStructure;

/// <summary>
/// WO-2026-12 F-1 — the gate and key-milestone flags on the EF model (InMemory) with real
/// people: set on create, kept when a save leaves them out, never on the General milestone;
/// set only by whoever manages the project (403 with the reason for everyone else, 404 for
/// someone who does not see it) on a Draft, Active or On Hold project (409 otherwise);
/// outside the baseline and the schedule-change history.
/// Project 2030-06-03 (Mon) – 2030-06-28 (Fri); milestone M 06-03 – 06-21; the General milestone G.
/// </summary>
public class MilestoneFlagsTests : IDisposable
{
    private const string Lead = "f1-lead", AddPm = "f1-addpm", WsAdmin = "f1-wsadmin", Admin = "f1-admin", Pmo = "f1-pmo",
        Sponsor = "f1-sponsor", Viewer = "f1-viewer", Team = "f1-team", Member = "f1-member", Outsider = "f1-outsider";

    private static readonly string[] People = { Lead, AddPm, WsAdmin, Admin, Pmo, Sponsor, Viewer, Team, Member, Outsider };

    private static DateTime Utc(int y, int m, int d) => new(y, m, d, 0, 0, 0, DateTimeKind.Utc);

    private static readonly DateTime Start = Utc(2030, 6, 3), End = Utc(2030, 6, 28), MsDue = Utc(2030, 6, 21);

    private string? _user;
    private readonly AppDbContext _db;
    private readonly WorkCalendarService _calendars;
    private Guid _project, _milestone, _general;

    public MilestoneFlagsTests()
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
        TestRoles.Grant(_db, Admin, AppRoles.Admin);
        TestRoles.Grant(_db, Pmo, AppRoles.PmoHead);
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    private async Task SeedAsync(ProjectStatus status = ProjectStatus.Draft, bool baseline = false, bool isPrivate = false)
    {
        _user = null;
        var ws = new Workspace { Id = Guid.NewGuid(), Title = "WS", OrganizationUnit = "Org", IsPrivate = isPrivate };
        ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = ws.Id, AdminUserId = WsAdmin, AdminUserName = WsAdmin });
        ws.Members.Add(new WorkspaceMember { WorkspaceId = ws.Id, UserId = Member, UserName = Member });
        _db.Workspaces.Add(ws);

        var p = new Project
        {
            Id = Guid.NewGuid(), ProjectCode = "PRJ-F1-" + Guid.NewGuid().ToString("N")[..5], Name = "Flags project",
            WorkspaceId = ws.Id, ProjectType = ProjectType.Operational, Status = status, Priority = ActionPriority.Medium,
            ProjectManagerUserId = Lead, PlannedStartDate = Start, PlannedEndDate = End, CreatedAt = DateTime.UtcNow,
        };
        p.Sponsors.Add(new ProjectSponsor { ProjectId = p.Id, UserId = Sponsor });
        p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = p.Id, UserId = AddPm, Role = ProjectMemberRole.ProjectManager });
        p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = p.Id, UserId = Viewer, Role = ProjectMemberRole.Viewer });
        p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = p.Id, UserId = Team, Role = ProjectMemberRole.TeamMember });
        _db.Projects.Add(p);

        var m = new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = "MS-F1-" + Guid.NewGuid().ToString("N")[..5], Name = "M", ProjectId = p.Id,
            SequenceOrder = 1, Phase = ProjectPhase.Planning, PlannedStartDate = Start, PlannedDueDate = MsDue, CreatedAt = DateTime.UtcNow,
        };
        var g = new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = "MS-F1-" + Guid.NewGuid().ToString("N")[..5], Name = "General", ProjectId = p.Id,
            SequenceOrder = 2, IsGeneral = true, PlannedStartDate = Start, PlannedDueDate = End, CreatedAt = DateTime.UtcNow,
        };
        _db.Milestones.AddRange(m, g);
        await _db.SaveChangesAsync();
        (_project, _milestone, _general) = (p.Id, m.Id, g.Id);

        if (baseline)
        {
            var tracked = await _db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == p.Id);
            (await ProjectBaseline.CaptureAsync(_db, tracked)).Should().BeTrue();
            await _db.SaveChangesAsync();
        }
        _db.ChangeTracker.Clear();
    }

    private MilestoneFlagsTests As(string? user)
    {
        _user = user;
        _db.ChangeTracker.Clear();
        return this;
    }

    private MilestoneService Milestones()
    {
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(Mock.Of<IServiceProvider>());
        var factory = new Mock<IServiceScopeFactory>();
        factory.Setup(f => f.CreateScope()).Returns(scope.Object);
        return new MilestoneService(_db, NullLogger<MilestoneService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
            Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" }), factory.Object, _calendars);
    }

    /// <summary>A full PUT of the stored values, as a form sends it, with the flags set as given (null = left out).</summary>
    private async Task<MilestoneUpdateDto> PutAsync(Guid id, bool? isGate, bool? isKey)
    {
        var m = await _db.Milestones.AsNoTracking().FirstAsync(x => x.Id == id);
        return new MilestoneUpdateDto
        {
            Name = m.Name, Description = m.Description, SequenceOrder = m.SequenceOrder, Phase = m.Phase,
            PlannedStartDate = m.PlannedStartDate, PlannedDueDate = m.PlannedDueDate, ActualCompletionDate = m.ActualCompletionDate,
            IsDeadlineFixed = m.IsDeadlineFixed, Status = m.Status, CompletionPercentage = m.CompletionPercentage,
            ApproverUserId = m.ApproverUserId, IsGate = isGate, IsKeyMilestone = isKey,
        };
    }

    private async Task<(bool Gate, bool Key)> StoredAsync(Guid id)
    {
        var u = _user;
        _user = null;
        var m = await _db.Milestones.AsNoTracking().IgnoreQueryFilters().FirstAsync(x => x.Id == id);
        _user = u;
        return (m.IsGate, m.IsKeyMilestone);
    }

    // ── The rule itself ──────────────────────────────────────────────────────

    [Theory]
    [InlineData(false, false, null, null, false, false)]
    [InlineData(true, true, null, null, true, true)]
    [InlineData(true, false, false, true, false, true)]
    [InlineData(false, true, true, null, true, true)]
    public void Resolve_keeps_a_missing_flag_and_takes_a_sent_one(bool storedGate, bool storedKey, bool? gate, bool? key, bool expGate, bool expKey) =>
        MilestoneFlagRules.Resolve(storedGate, storedKey, gate, key).Should().Be((expGate, expKey));

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, true, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, true, false)]
    public void Problem_only_for_a_flagged_General_milestone(bool isGeneral, bool gate, bool key, bool refused) =>
        (MilestoneFlagRules.Problem(isGeneral, gate, key) is not null).Should().Be(refused);

    // ── Create and update ────────────────────────────────────────────────────

    [Fact]
    public async Task Create_stores_the_flags_and_leaves_them_off_when_missing()
    {
        await SeedAsync();
        var dto = new MilestoneCreateDto { Name = "Gate 1", SequenceOrder = 3, PlannedStartDate = Start, PlannedDueDate = MsDue, IsGate = true, IsKeyMilestone = true };
        var flagged = await As(Lead).Milestones().CreateAsync(_project, dto, default);
        (flagged.IsGate, flagged.IsKeyMilestone).Should().Be((true, true));
        (await StoredAsync(flagged.Id)).Should().Be((true, true));

        var plain = await As(Lead).Milestones().CreateAsync(_project,
            new MilestoneCreateDto { Name = "Plain", SequenceOrder = 4, PlannedStartDate = Start, PlannedDueDate = MsDue }, default);
        (plain.IsGate, plain.IsKeyMilestone).Should().Be((false, false));
    }

    [Fact]
    public async Task Update_sets_keeps_when_missing_and_clears_when_false()
    {
        await SeedAsync();
        var set = await As(Lead).Milestones().UpdateAsync(_project, _milestone, await PutAsync(_milestone, true, true), default);
        (set.IsGate, set.IsKeyMilestone).Should().Be((true, true));

        // An edit screen that does not know the flags (the milestone page before F-1, an older client) keeps them.
        var put = await PutAsync(_milestone, null, null);
        put.Name = "Renamed";
        var kept = await As(Lead).Milestones().UpdateAsync(_project, _milestone, put, default);
        (kept.Name, kept.IsGate, kept.IsKeyMilestone).Should().Be(("Renamed", true, true));

        var cleared = await As(Lead).Milestones().UpdateAsync(_project, _milestone, await PutAsync(_milestone, false, null), default);
        (cleared.IsGate, cleared.IsKeyMilestone).Should().Be((false, true));
        (await StoredAsync(_milestone)).Should().Be((false, true));
    }

    [Theory]
    [InlineData(true, null)]
    [InlineData(null, true)]
    [InlineData(true, true)]
    public async Task The_General_milestone_cannot_be_flagged(bool? gate, bool? key)
    {
        await SeedAsync();
        var act = async () => await As(Lead).Milestones().UpdateAsync(_project, _general, await PutAsync(_general, gate, key), default);
        (await act.Should().ThrowAsync<ProjectRuleViolationException>()).WithMessage(MilestoneFlagRules.GeneralCannotBeFlagged);
        (await StoredAsync(_general)).Should().Be((false, false));
    }

    [Fact]
    public async Task The_General_milestone_saves_with_the_flags_off_or_left_out()
    {
        await SeedAsync();
        var put = await PutAsync(_general, false, false);
        put.Name = "General work";
        (await As(Lead).Milestones().UpdateAsync(_project, _general, put, default)).Name.Should().Be("General work");
        (await As(Lead).Milestones().UpdateAsync(_project, _general, await PutAsync(_general, null, null), default)).IsGeneral.Should().BeTrue();
    }

    // ── Who ──────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(Lead)]
    [InlineData(AddPm)]
    [InlineData(WsAdmin)]
    [InlineData(Admin)]
    [InlineData(Pmo)]
    public async Task Whoever_manages_the_project_sets_the_flags(string who)
    {
        await SeedAsync();
        var saved = await As(who).Milestones().UpdateAsync(_project, _milestone, await PutAsync(_milestone, true, false), default);
        saved.IsGate.Should().BeTrue();
    }

    [Theory]
    [InlineData(Sponsor)]
    [InlineData(Viewer)]
    [InlineData(Team)]
    [InlineData(Member)]
    public async Task Everyone_else_who_sees_the_project_gets_403_with_the_reason(string who)
    {
        await SeedAsync();
        var act = async () => await As(who).Milestones().UpdateAsync(_project, _milestone, await PutAsync(_milestone, true, true), default);
        var thrown = await act.Should().ThrowAsync<ProjectAccessDeniedException>();
        thrown.Which.Message.Should().BeOneOf(ProjectAccessDeniedException.ManagersOnly, ProjectAccessDeniedException.ReadOnly);
        (await StoredAsync(_milestone)).Should().Be((false, false));

        var create = async () => await As(who).Milestones().CreateAsync(_project,
            new MilestoneCreateDto { Name = "Sneaky gate", PlannedStartDate = Start, PlannedDueDate = MsDue, IsGate = true }, default);
        await create.Should().ThrowAsync<ProjectAccessDeniedException>();
    }

    [Fact]
    public async Task Someone_who_does_not_see_the_project_gets_404()
    {
        await SeedAsync(isPrivate: true);   // the outsider is neither in the private workspace nor in the project
        var put = await PutAsync(_milestone, true, true);
        var act = async () => await As(Outsider).Milestones().UpdateAsync(_project, _milestone, put, default);
        await act.Should().ThrowAsync<KeyNotFoundException>();
        (await StoredAsync(_milestone)).Should().Be((false, false));
    }

    // ── When ─────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ProjectStatus.Draft)]
    [InlineData(ProjectStatus.Active)]
    [InlineData(ProjectStatus.OnHold)]
    public async Task Open_projects_accept_the_flags(ProjectStatus status)
    {
        await SeedAsync(status);
        (await As(Lead).Milestones().UpdateAsync(_project, _milestone, await PutAsync(_milestone, null, true), default))
            .IsKeyMilestone.Should().BeTrue();
    }

    [Theory]
    [InlineData(ProjectStatus.PendingApproval)]
    [InlineData(ProjectStatus.Completed)]
    [InlineData(ProjectStatus.Cancelled)]
    public async Task Closed_projects_refuse_them_like_any_milestone_field(ProjectStatus status)
    {
        await SeedAsync(status);
        var act = async () => await As(Lead).Milestones().UpdateAsync(_project, _milestone, await PutAsync(_milestone, true, null), default);
        await act.Should().ThrowAsync<ProjectClosedForChangesException>();
        (await StoredAsync(_milestone)).Should().Be((false, false));
    }

    // ── Outside the baseline and the history ─────────────────────────────────

    [Fact]
    public async Task Flags_are_neither_baselined_nor_recorded()
    {
        await SeedAsync(ProjectStatus.Active, baseline: true);
        _user = null;
        var before = await _db.Milestones.AsNoTracking().FirstAsync(m => m.Id == _milestone);
        before.BaselinePlannedDueDate.Should().NotBeNull();

        await As(Lead).Milestones().UpdateAsync(_project, _milestone, await PutAsync(_milestone, true, true), default);

        _user = null;
        var after = await _db.Milestones.AsNoTracking().FirstAsync(m => m.Id == _milestone);
        (after.IsGate, after.IsKeyMilestone).Should().Be((true, true));
        (after.BaselinePlannedStartDate, after.BaselinePlannedDueDate, after.PlannedStartDate, after.PlannedDueDate)
            .Should().Be((before.BaselinePlannedStartDate, before.BaselinePlannedDueDate, before.PlannedStartDate, before.PlannedDueDate));
        (await _db.ProjectScheduleChanges.IgnoreQueryFilters().CountAsync(c => c.ProjectId == _project)).Should().Be(0);
    }
}
