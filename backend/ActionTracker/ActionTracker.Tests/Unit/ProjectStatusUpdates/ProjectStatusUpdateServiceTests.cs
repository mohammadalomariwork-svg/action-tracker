using System.Text.RegularExpressions;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Notifications.DTOs;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.ProjectStatusUpdates;
using ActionTracker.Application.Features.ProjectStatusUpdates.DTOs;
using ActionTracker.Application.Features.ProjectStatusUpdates.Services;
using ActionTracker.Application.Features.ProjectStatusUpdates.Validators;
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

namespace ActionTracker.Tests.Unit.ProjectStatusUpdates;

/// <summary>
/// WO-2026-12 F-2 on the EF model (InMemory): a draft is its author's only; a submitted
/// update is 409 for every role, Admin included; one draft per author and project; the field
/// rules; writes need the manage right; a project-only viewer of a private workspace reads the
/// updates and a non-member gets 404; "Request status update" (Q8 rights, Active / On Hold only,
/// once per project in 24 hours — the second request records and sends nothing —, nobody to ask);
/// the recipients of both notifications (request: the active PMs but the requester; submit: the
/// active sponsors and the requesters since the previous submitted update who still see the
/// project, never the author — owner's change 2) and the e-mail placeholders.
/// </summary>
public class ProjectStatusUpdateServiceTests : IDisposable
{
    private const string Lead = "su-lead", AddPm = "su-addpm", InactivePm = "su-inactivepm", Sponsor = "su-sponsor",
        InactiveSponsor = "su-inactivesponsor", Viewer = "su-viewer", Team = "su-team", WsAdmin = "su-wsadmin",
        Member = "su-member", Outsider = "su-outsider", AdminUser = "su-admin", PmoHead = "su-pmohead",
        PmoAnalyst = "su-pmoanalyst", PrivLead = "su-privlead", PrivViewer = "su-privviewer", PrivAdmin = "su-privadmin";

    private static readonly string[] Everyone =
    {
        Lead, AddPm, InactivePm, Sponsor, InactiveSponsor, Viewer, Team, WsAdmin, Member, Outsider, AdminUser,
        PmoHead, PmoAnalyst, PrivLead, PrivViewer, PrivAdmin,
    };

    private static readonly Guid Pub = Guid.NewGuid(), Priv = Guid.NewGuid(),
        ActivePub = Guid.NewGuid(), OnHoldPub = Guid.NewGuid(), DraftPub = Guid.NewGuid(), CompletedPub = Guid.NewGuid(),
        PendingPub = Guid.NewGuid(), CancelledPub = Guid.NewGuid(), SoloPub = Guid.NewGuid(), ActivePriv = Guid.NewGuid();

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly AppDbContext _db;
    private string? _user = Lead;
    private readonly ManualClock _clock = new() { Now = new DateTimeOffset(DateTime.UtcNow.Date.AddHours(6), TimeSpan.Zero) };
    private readonly Mock<IWorkflowNotificationHelper> _notify = new();

    private static DateTime Today => DateTime.UtcNow.Date;

    public ProjectStatusUpdateServiceTests()
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.UserId).Returns(() => _user);
        _db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
            currentUser.Object);
        Seed();
    }

    public void Dispose() => _db.Dispose();

    // ── World ─────────────────────────────────────────────────────────────────

    private void Seed()
    {
        foreach (var id in Everyone)
            _db.Users.Add(new ApplicationUser
            {
                Id = id, UserName = id, Email = id + "@test.invalid", FirstName = "First-" + id[3..], LastName = "Last",
                IsActive = id is not (InactivePm or InactiveSponsor), CreatedAt = DateTime.UtcNow,
            });
        TestRoles.Grant(_db, AdminUser, AppRoles.Admin);
        TestRoles.Grant(_db, PmoHead, AppRoles.PmoHead);
        TestRoles.Grant(_db, PmoAnalyst, AppRoles.PmoAnalyst);

        var pub = new Workspace { Id = Pub, Title = "Public", OrganizationUnit = "x", CreatedAt = DateTime.UtcNow };
        pub.Admins.Add(new WorkspaceAdmin { WorkspaceId = Pub, AdminUserId = WsAdmin, AdminUserName = WsAdmin });
        pub.Members.Add(new WorkspaceMember { WorkspaceId = Pub, UserId = Member, UserName = Member });
        var priv = new Workspace { Id = Priv, Title = "Private", OrganizationUnit = "x", IsPrivate = true, CreatedAt = DateTime.UtcNow };
        priv.Admins.Add(new WorkspaceAdmin { WorkspaceId = Priv, AdminUserId = PrivAdmin, AdminUserName = PrivAdmin });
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
            p.Sponsors.Add(new ProjectSponsor { ProjectId = id, UserId = InactiveSponsor });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = AddPm, Role = ProjectMemberRole.ProjectManager });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = InactivePm, Role = ProjectMemberRole.ProjectManager });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = Viewer, Role = ProjectMemberRole.Viewer });
            p.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = id, UserId = Team, Role = ProjectMemberRole.TeamMember });
            _db.Projects.Add(p);
        }

        // Only the lead and an inactive additional PM: the lead has nobody to ask.
        var solo = Project(SoloPub, Pub, Lead, ProjectStatus.Active);
        solo.Sponsors.Add(new ProjectSponsor { ProjectId = SoloPub, UserId = Sponsor });
        solo.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = SoloPub, UserId = InactivePm, Role = ProjectMemberRole.ProjectManager });
        _db.Projects.Add(solo);

        var privProject = Project(ActivePriv, Priv, PrivLead, ProjectStatus.Active);
        privProject.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = ActivePriv, UserId = PrivViewer, Role = ProjectMemberRole.Viewer });
        _db.Projects.Add(privProject);

        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    private static Project Project(Guid id, Guid ws, string lead, ProjectStatus status) => new()
    {
        Id = id, ProjectCode = "PRJ-" + id.ToString("N")[..6], Name = "P <" + id.ToString("N")[..4] + ">", WorkspaceId = ws,
        ProjectType = ProjectType.Operational, Status = status, Priority = ActionPriority.Medium, ProjectManagerUserId = lead,
        PlannedStartDate = new DateTime(2026, 6, 1), PlannedEndDate = new DateTime(2027, 6, 30), CreatedAt = DateTime.UtcNow.AddDays(-60),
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

    private ProjectStatusUpdateService Service() => new(
        _db, Mock.Of<IWorkCalendarService>(), new StatusUpdateRequestRecorder(_db), ScopeFactory(),
        NullLogger<ProjectStatusUpdateService>.Instance, Options.Create(new PortfolioOptions()), _clock);

    /// <summary>Runs <paramref name="act"/> as <paramref name="userId"/> on a clean change tracker.</summary>
    private async Task<T> As<T>(string? userId, Func<ProjectStatusUpdateService, Task<T>> act)
    {
        var previous = _user;
        _user = userId;
        _db.ChangeTracker.Clear();
        try { return await act(Service()); }
        finally { _user = previous; _db.ChangeTracker.Clear(); }
    }

    private Task As(string? userId, Func<ProjectStatusUpdateService, Task> act) =>
        As<object?>(userId, async s => { await act(s); return null; });

    /// <summary>The exception <paramref name="act"/> throws, or null.</summary>
    private async Task<Exception?> Refusal(string userId, Func<ProjectStatusUpdateService, Task> act)
    {
        try { await As(userId, act); return null; }
        catch (Exception ex) { return ex; }
    }

    private static CreateProjectStatusUpdateDto Body(bool submit = false, string done = "Did things") => new()
    {
        ReportDate = Today, Done = done, Next = "Next things", Blockers = null, HeadlineIssue = "Headline", AskOfSponsor = null,
        Submit = submit,
    };

    private static EditProjectStatusUpdateDto EditBody(string done = "Edited") => new()
    {
        ReportDate = Today, Done = done, Next = "N", Blockers = "B", HeadlineIssue = null, AskOfSponsor = "Ask",
    };

    private ProjectStatusUpdate Row(Guid id) =>
        _db.ProjectStatusUpdates.IgnoreQueryFilters().AsNoTracking().First(u => u.Id == id);

    private async Task WaitForNotificationAsync(int count = 1)
    {
        for (var i = 0; i < 100 && _notify.Invocations.Count < count; i++)
            await Task.Delay(20);
    }

    // ── Drafts are their author's only (acceptance 1) ─────────────────────────

    [Fact]
    public async Task Another_user_never_sees_a_draft()
    {
        var draft = await As(Lead, s => s.CreateAsync(ActivePub, Body(), Lead));
        draft.Status.Should().Be(ProjectStatusUpdateStatus.Draft);
        draft.CanEdit.Should().BeTrue();
        draft.AuthorName.Should().Be("First-lead Last");

        var mine = await As(Lead, s => s.GetAsync(ActivePub));
        mine.Items.Should().ContainSingle(i => i.Id == draft.Id && i.CanEdit);
        mine.DraftCount.Should().Be(1);

        foreach (var other in new[] { AddPm, Sponsor, Viewer, WsAdmin, AdminUser, PmoHead, Member })
        {
            var list = await As(other, s => s.GetAsync(ActivePub));
            list.Items.Should().BeEmpty(other);
            list.DraftCount.Should().Be(0, other);
            (await As(other, s => s.GetLatestAsync(ActivePub))).Latest.Should().BeNull(other);

            // Every write on it answers as if it did not exist (404), Admin included.
            (await Refusal(other, s => s.EditAsync(ActivePub, draft.Id, EditBody(), other))).Should().BeOfType<KeyNotFoundException>(other);
            (await Refusal(other, s => s.SubmitAsync(ActivePub, draft.Id, other))).Should().BeOfType<KeyNotFoundException>(other);
            (await Refusal(other, s => s.DeleteAsync(ActivePub, draft.Id, other))).Should().BeOfType<KeyNotFoundException>(other);
        }

        Row(draft.Id).Done.Should().Be("Did things");
        Row(draft.Id).Status.Should().Be(ProjectStatusUpdateStatus.Draft);
        _notify.Invocations.Should().BeEmpty("a draft never notifies");
    }

    [Fact]
    public async Task The_draft_query_filter_hides_drafts_from_everyone_but_the_author_and_the_system()
    {
        var draft = await As(Lead, s => s.CreateAsync(ActivePub, Body(), Lead));
        _user = AddPm;
        _db.ProjectStatusUpdates.AsNoTracking().Any(u => u.Id == draft.Id).Should().BeFalse();
        _user = Lead;
        _db.ProjectStatusUpdates.AsNoTracking().Any(u => u.Id == draft.Id).Should().BeTrue();
        _user = null;   // system context (background notifications)
        _db.ProjectStatusUpdates.AsNoTracking().Any(u => u.Id == draft.Id).Should().BeTrue();
    }

    // ── Submitted updates are final (acceptance 2) ────────────────────────────

    [Fact]
    public async Task A_submitted_update_cannot_be_changed_or_deleted_by_anyone_Admin_included()
    {
        var submitted = await As(Lead, s => s.CreateAsync(ActivePub, Body(submit: true), Lead));
        submitted.Status.Should().Be(ProjectStatusUpdateStatus.Submitted);
        submitted.SubmittedAt.Should().Be(_clock.Now.UtcDateTime);
        submitted.CanEdit.Should().BeFalse();

        foreach (var who in new[] { Lead, AddPm, AdminUser, PmoHead, WsAdmin })
        {
            (await Refusal(who, s => s.EditAsync(ActivePub, submitted.Id, EditBody(), who)))
                .Should().BeOfType<ProjectStatusUpdateLockedException>(who);
            (await Refusal(who, s => s.SubmitAsync(ActivePub, submitted.Id, who)))
                .Should().BeOfType<ProjectStatusUpdateLockedException>(who);
            (await Refusal(who, s => s.DeleteAsync(ActivePub, submitted.Id, who)))
                .Should().BeOfType<ProjectStatusUpdateLockedException>(who);
        }

        var row = Row(submitted.Id);
        row.Done.Should().Be("Did things");
        row.IsDeleted.Should().BeFalse();
        row.UpdatedAt.Should().BeNull();
        new ProjectStatusUpdateLockedException().Should().BeAssignableTo<ProjectRuleConflictException>("409");
    }

    // ── Drafts ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task One_draft_per_author_and_project()
    {
        var first = await As(Lead, s => s.CreateAsync(ActivePub, Body(), Lead));
        var second = await Refusal(Lead, s => s.CreateAsync(ActivePub, Body(), Lead));
        second.Should().BeOfType<ProjectStatusUpdateConflictException>()
            .Which.Message.Should().Be(ProjectStatusUpdateConflictException.OneDraft);

        // Another author, another project, and a direct submit are not drafts of the same pair.
        await As(AddPm, s => s.CreateAsync(ActivePub, Body(), AddPm));
        await As(Lead, s => s.CreateAsync(OnHoldPub, Body(), Lead));
        await As(Lead, s => s.CreateAsync(ActivePub, Body(submit: true), Lead));

        // Once submitted or deleted, a new draft may start.
        await As(Lead, s => s.SubmitAsync(ActivePub, first.Id, Lead));
        var next = await As(Lead, s => s.CreateAsync(ActivePub, Body(), Lead));
        await As(Lead, s => s.DeleteAsync(ActivePub, next.Id, Lead));
        await As(Lead, s => s.CreateAsync(ActivePub, Body(), Lead));
    }

    [Fact]
    public async Task Edit_replaces_every_field_and_submit_stamps_the_time_and_notifies_once()
    {
        var draft = await As(Lead, s => s.CreateAsync(ActivePub, Body(), Lead));
        _clock.Now = _clock.Now.AddMinutes(5);
        var edited = await As(Lead, s => s.EditAsync(ActivePub, draft.Id, EditBody("  Edited  "), Lead));
        edited.Done.Should().Be("Edited");
        edited.Blockers.Should().Be("B");
        edited.HeadlineIssue.Should().BeNull("every field is replaced");
        edited.AskOfSponsor.Should().Be("Ask");
        edited.UpdatedAt.Should().Be(_clock.Now.UtcDateTime);
        _notify.Invocations.Should().BeEmpty();

        _clock.Now = _clock.Now.AddMinutes(5);
        var submitted = await As(Lead, s => s.SubmitAsync(ActivePub, draft.Id, Lead));
        submitted.Status.Should().Be(ProjectStatusUpdateStatus.Submitted);
        submitted.SubmittedAt.Should().Be(_clock.Now.UtcDateTime);

        await WaitForNotificationAsync();
        _notify.Verify(n => n.NotifyStatusUpdateSubmittedAsync(draft.Id), Times.Once);
        _notify.VerifyNoOtherCalls();

        var everyone = await As(Sponsor, s => s.GetAsync(ActivePub));
        everyone.Items.Should().ContainSingle(i => i.Id == draft.Id && !i.CanEdit);
        (await As(Sponsor, s => s.GetLatestAsync(ActivePub))).Latest!.Id.Should().Be(draft.Id);
    }

    [Fact]
    public async Task Create_with_submit_notifies_once_and_a_deleted_draft_is_kept_soft_deleted()
    {
        var submitted = await As(Lead, s => s.CreateAsync(ActivePub, Body(submit: true), Lead));
        await WaitForNotificationAsync();
        _notify.Verify(n => n.NotifyStatusUpdateSubmittedAsync(submitted.Id), Times.Once);

        var draft = await As(AddPm, s => s.CreateAsync(ActivePub, Body(), AddPm));
        await As(AddPm, s => s.DeleteAsync(ActivePub, draft.Id, AddPm));
        Row(draft.Id).IsDeleted.Should().BeTrue();
        (await As(AddPm, s => s.GetAsync(ActivePub))).Items.Should().NotContain(i => i.Id == draft.Id);
        _notify.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task The_list_shows_my_draft_first_then_the_submitted_updates_newest_first()
    {
        var older = await As(Lead, s => s.CreateAsync(ActivePub, Body(submit: true, done: "older"), Lead));
        _clock.Now = _clock.Now.AddHours(1);
        var newer = await As(AddPm, s => s.CreateAsync(ActivePub, Body(submit: true, done: "newer"), AddPm));
        _clock.Now = _clock.Now.AddHours(1);
        var draft = await As(Lead, s => s.CreateAsync(ActivePub, Body(done: "draft"), Lead));

        var list = await As(Lead, s => s.GetAsync(ActivePub));
        list.Items.Select(i => i.Id).Should().Equal(draft.Id, newer.Id, older.Id);
        list.SubmittedCount.Should().Be(2);
        list.DraftCount.Should().Be(1);
        list.LastStatusUpdateAt.Should().Be(newer.SubmittedAt);
        list.DaysSinceStatusUpdate.Should().Be(0);
        list.IsStale.Should().BeFalse();
        list.StaleAfterDays.Should().Be(14);
        list.CanWrite.Should().BeTrue();
    }

    [Fact]
    public async Task Every_update_carries_the_number_of_its_own_files()
    {
        // 2026-12-08: files on status updates. The count is of the update's own files only.
        var submitted = await As(Lead, s => s.CreateAsync(ActivePub, Body(submit: true, done: "with files"), Lead));
        _clock.Now = _clock.Now.AddHours(1);
        var draft = await As(Lead, s => s.CreateAsync(ActivePub, Body(done: "draft"), Lead));
        foreach (var (type, id, n) in new[] { ("ProjectStatusUpdate", submitted.Id, 2), ("ProjectStatusUpdate", draft.Id, 1), ("ProjectDecision", draft.Id, 3) })
            for (var i = 0; i < n; i++)
                _db.Documents.Add(new Document { Id = Guid.NewGuid(), Name = "f", FileName = "f.pdf", ContentType = "application/pdf", RelatedEntityType = type, RelatedEntityId = id, UploadedByUserId = Lead });
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        var list = await As(Lead, s => s.GetAsync(ActivePub));
        list.Items.Single(i => i.Id == submitted.Id).DocumentCount.Should().Be(2);
        list.Items.Single(i => i.Id == draft.Id).DocumentCount.Should().Be(1, "a decision's files with the same id are not the update's");
        (await As(Lead, s => s.GetLatestAsync(ActivePub))).Latest!.DocumentCount.Should().Be(2);
        (await As(Lead, s => s.EditAsync(ActivePub, draft.Id, EditBody(), Lead)))
            .DocumentCount.Should().Be(1);
        (await As(Lead, s => s.SubmitAsync(ActivePub, draft.Id, Lead))).DocumentCount.Should().Be(1);
    }

    // ── Field rules (400) ─────────────────────────────────────────────────────

    [Fact]
    public async Task The_field_rules_hold_on_create_and_edit()
    {
        async Task<Exception?> Create(CreateProjectStatusUpdateDto dto) => await Refusal(Lead, s => s.CreateAsync(ActivePub, dto, Lead));

        (await Create(new() { ReportDate = Today })).Should().BeOfType<ProjectRuleViolationException>()
            .Which.Message.Should().Be(ProjectStatusUpdateFieldRules.EmptyMessage);
        (await Create(new() { ReportDate = Today, Done = "  ", Next = "\t", HeadlineIssue = " " })).Should().BeOfType<ProjectRuleViolationException>();
        (await Create(new() { ReportDate = Today, Done = new string('a', 4001) })).Should().BeOfType<ProjectRuleViolationException>();
        (await Create(new() { ReportDate = Today, HeadlineIssue = new string('a', 201) })).Should().BeOfType<ProjectRuleViolationException>();
        (await Create(new() { ReportDate = Today, AskOfSponsor = new string('a', 201) })).Should().BeOfType<ProjectRuleViolationException>();
        (await Create(new() { ReportDate = Today.AddDays(2), Done = "x" })).Should().BeOfType<ProjectRuleViolationException>()
            .Which.Message.Should().StartWith("The report date cannot be after today");

        // Limits apply after trimming; empty fields are stored as missing; the date loses its time.
        var ok = await As(Lead, s => s.CreateAsync(ActivePub, new()
        {
            ReportDate = Today.AddHours(15), Done = new string('a', 4000) + "   ", HeadlineIssue = "  " + new string('h', 200) + "  ",
            Next = "   ", Blockers = "",
        }, Lead));
        ok.Done!.Length.Should().Be(4000);
        ok.HeadlineIssue!.Length.Should().Be(200);
        ok.Next.Should().BeNull();
        ok.Blockers.Should().BeNull();
        ok.ReportDate.Should().Be(Today);
        ok.ReportDate.Kind.Should().Be(DateTimeKind.Utc);

        (await Refusal(Lead, s => s.EditAsync(ActivePub, ok.Id, new() { ReportDate = Today }, Lead)))
            .Should().BeOfType<ProjectRuleViolationException>();
        (await Refusal(Lead, s => s.EditAsync(ActivePub, ok.Id, new() { ReportDate = Today.AddDays(2), Done = "x" }, Lead)))
            .Should().BeOfType<ProjectRuleViolationException>();
        Row(ok.Id).Done!.Length.Should().Be(4000, "a refused edit changes nothing");
    }

    [Theory]
    [InlineData(null, null, null, null, null, false)]
    [InlineData(" ", null, null, null, null, false)]
    [InlineData("d", null, null, null, null, true)]
    [InlineData(null, null, null, null, "ask", true)]
    public void The_validators_need_at_least_one_text(string? done, string? next, string? blockers, string? headline, string? ask, bool valid)
    {
        new CreateProjectStatusUpdateValidator().Validate(new CreateProjectStatusUpdateDto
        {
            ReportDate = Today, Done = done, Next = next, Blockers = blockers, HeadlineIssue = headline, AskOfSponsor = ask,
        }).IsValid.Should().Be(valid);
        new EditProjectStatusUpdateValidator().Validate(new EditProjectStatusUpdateDto
        {
            ReportDate = Today, Done = done, Next = next, Blockers = blockers, HeadlineIssue = headline, AskOfSponsor = ask,
        }).IsValid.Should().Be(valid);
    }

    [Fact]
    public void The_validators_apply_the_lengths_after_trimming_and_need_a_report_date()
    {
        var v = new CreateProjectStatusUpdateValidator();
        v.Validate(new CreateProjectStatusUpdateDto { ReportDate = Today, Done = new string('a', 4000) + "  " }).IsValid.Should().BeTrue();
        v.Validate(new CreateProjectStatusUpdateDto { ReportDate = Today, Done = new string('a', 4001) }).IsValid.Should().BeFalse();
        v.Validate(new CreateProjectStatusUpdateDto { ReportDate = Today, HeadlineIssue = new string('a', 201) }).IsValid.Should().BeFalse();
        v.Validate(new CreateProjectStatusUpdateDto { Done = "x" }).IsValid.Should().BeFalse("the report date is required");
    }

    // ── Who writes (403) ──────────────────────────────────────────────────────

    [Fact]
    public async Task Writing_needs_the_right_to_manage_the_project()
    {
        foreach (var who in new[] { Lead, AddPm, WsAdmin, AdminUser, PmoHead })
            (await Refusal(who, s => s.CreateAsync(ActivePub, Body(), who))).Should().BeNull(who);

        foreach (var who in new[] { Sponsor, Viewer, Team, Member, PmoAnalyst, Outsider })
            (await Refusal(who, s => s.CreateAsync(ActivePub, Body(), who))).Should().BeOfType<ProjectAccessDeniedException>(who);

        // An author who no longer manages the project keeps the draft but cannot change it.
        var draft = await As(AddPm, s => s.CreateAsync(OnHoldPub, Body(), AddPm));
        var link = _db.ProjectMembers.First(m => m.ProjectId == OnHoldPub && m.UserId == AddPm);
        _db.ProjectMembers.Remove(link);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        (await Refusal(AddPm, s => s.SubmitAsync(OnHoldPub, draft.Id, AddPm))).Should().BeOfType<ProjectAccessDeniedException>();
    }

    [Fact]
    public async Task Updates_may_be_written_in_every_project_status()
    {
        // The open-project rule of P-4 is for milestones and items; reporting continues.
        foreach (var project in new[] { DraftPub, PendingPub, CompletedPub, CancelledPub, OnHoldPub })
            (await Refusal(Lead, s => s.CreateAsync(project, Body(submit: true), Lead))).Should().BeNull();
    }

    // ── Private workspace (acceptance 3) ──────────────────────────────────────

    [Fact]
    public async Task A_project_only_viewer_reads_the_updates_of_a_private_workspace_and_a_non_member_gets_404()
    {
        var submitted = await As(PrivLead, s => s.CreateAsync(ActivePriv, Body(submit: true), PrivLead));
        var draft = await As(PrivLead, s => s.CreateAsync(ActivePriv, Body(), PrivLead));

        var seen = await As(PrivViewer, s => s.GetAsync(ActivePriv));
        seen.Items.Select(i => i.Id).Should().Equal(submitted.Id);
        seen.CanWrite.Should().BeFalse();
        seen.CanRequestStatusUpdate.Should().BeTrue();
        (await As(PrivViewer, s => s.GetLatestAsync(ActivePriv))).Latest!.Id.Should().Be(submitted.Id);
        (await As(PrivAdmin, s => s.GetAsync(ActivePriv))).Items.Should().ContainSingle(i => i.Id == submitted.Id);

        foreach (var outsider in new[] { AdminUser, PmoHead, PmoAnalyst, Outsider, Lead, WsAdmin })
        {
            (await Refusal(outsider, s => s.GetAsync(ActivePriv))).Should().BeOfType<KeyNotFoundException>(outsider);
            (await Refusal(outsider, s => s.GetLatestAsync(ActivePriv))).Should().BeOfType<KeyNotFoundException>(outsider);
            (await Refusal(outsider, s => s.CreateAsync(ActivePriv, Body(), outsider))).Should().BeOfType<KeyNotFoundException>(outsider);
            (await Refusal(outsider, s => s.RequestAsync(ActivePriv, outsider))).Should().BeOfType<KeyNotFoundException>(outsider);
            (await Refusal(outsider, s => s.EditAsync(ActivePriv, draft.Id, EditBody(), outsider))).Should().BeOfType<KeyNotFoundException>(outsider);
            (await Refusal(outsider, s => s.SubmitAsync(ActivePriv, submitted.Id, outsider))).Should().BeOfType<KeyNotFoundException>(outsider);
        }

        // The query filters themselves: nothing of the hidden project reaches a non-member —
        // neither its updates nor its requests (who asked, and when).
        await As(PrivViewer, s => s.RequestAsync(ActivePriv, PrivViewer));
        _user = AdminUser;
        _db.ProjectStatusUpdates.AsNoTracking().Any(u => u.ProjectId == ActivePriv).Should().BeFalse();
        _db.ProjectStatusUpdateRequests.AsNoTracking().Any(r => r.ProjectId == ActivePriv).Should().BeFalse();
        _user = PrivViewer;
        _db.ProjectStatusUpdateRequests.AsNoTracking().Any(r => r.ProjectId == ActivePriv).Should().BeTrue();
    }

    [Fact]
    public async Task A_deleted_project_is_not_found()
    {
        await As(Lead, s => s.CreateAsync(ActivePub, Body(submit: true), Lead));
        var p = _db.Projects.First(x => x.Id == ActivePub);
        p.IsDeleted = true;
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        (await Refusal(Lead, s => s.GetAsync(ActivePub))).Should().BeOfType<KeyNotFoundException>();
        (await Refusal(Sponsor, s => s.RequestAsync(ActivePub, Sponsor))).Should().BeOfType<KeyNotFoundException>();
        _user = Lead;
        _db.ProjectStatusUpdates.AsNoTracking().Any(u => u.ProjectId == ActivePub).Should().BeFalse();
    }

    // ── Request status update (acceptance 4) ──────────────────────────────────

    [Fact]
    public async Task Request_rights_follow_Q8_on_active_and_on_hold_projects()
    {
        var allowed = new[] { Lead, AddPm, Sponsor, Viewer, WsAdmin, AdminUser, PmoHead };
        var refused = new[] { Team, Member, PmoAnalyst, Outsider };

        foreach (var project in new[] { ActivePub, OnHoldPub })
        {
            foreach (var who in allowed)
            {
                _db.ProjectStatusUpdateRequests.RemoveRange(_db.ProjectStatusUpdateRequests.IgnoreQueryFilters());
                await _db.SaveChangesAsync();
                var state = await As(who, s => s.RequestAsync(project, who));
                state.LastRequest!.RequestedByUserId.Should().Be(who);
                state.CanRequestStatusUpdate.Should().BeTrue(who);
            }
            foreach (var who in refused)
            {
                _db.ProjectStatusUpdateRequests.RemoveRange(_db.ProjectStatusUpdateRequests.IgnoreQueryFilters());
                await _db.SaveChangesAsync();
                (await Refusal(who, s => s.RequestAsync(project, who))).Should().BeOfType<ProjectAccessDeniedException>(who)
                    .Which.Message.Should().Be(ProjectAccessDeniedException.StatusUpdateRequestOnly);
                _db.ProjectStatusUpdateRequests.IgnoreQueryFilters().Should().BeEmpty(who);
            }
        }
    }

    [Theory]
    [InlineData("draft")]
    [InlineData("pending")]
    [InlineData("completed")]
    [InlineData("cancelled")]
    public async Task Requests_are_refused_on_projects_that_are_not_active_or_on_hold(string which)
    {
        var project = which switch
        {
            "draft" => DraftPub, "pending" => PendingPub, "completed" => CompletedPub, _ => CancelledPub,
        };
        var refusal = await Refusal(Sponsor, s => s.RequestAsync(project, Sponsor));
        refusal.Should().BeOfType<ProjectStatusUpdateConflictException>();
        refusal!.Message.Should().StartWith("A status update can be requested only for an active or on-hold project. This project is ");
        _db.ProjectStatusUpdateRequests.IgnoreQueryFilters().Should().BeEmpty();
        _notify.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task The_second_request_within_24_hours_records_and_sends_nothing()
    {
        var first = await As(Sponsor, s => s.RequestAsync(ActivePub, Sponsor));
        var firstAt = _clock.Now.UtcDateTime;
        first.LastRequest!.RequestedAt.Should().Be(firstAt);
        first.LastRequest.RequestedByName.Should().Be("First-sponsor Last");
        first.NextRequestAllowedAt.Should().Be(firstAt.AddHours(24));
        await WaitForNotificationAsync();
        var requestId = _db.ProjectStatusUpdateRequests.Single().Id;
        _notify.Verify(n => n.NotifyStatusUpdateRequestedAsync(requestId), Times.Once);

        // A minute later, by someone else, and just before the 24 hours are up: refused, nothing written or sent.
        foreach (var (who, after) in new[] { (Viewer, TimeSpan.FromMinutes(1)), (Lead, TimeSpan.FromHours(24) - TimeSpan.FromTicks(1)) })
        {
            _clock.Now = new DateTimeOffset(firstAt + after, TimeSpan.Zero);
            var refusal = await Refusal(who, s => s.RequestAsync(ActivePub, who));
            refusal.Should().BeOfType<ProjectStatusUpdateConflictException>(who);
            refusal!.Message.Should().Contain($"{firstAt:yyyy-MM-dd HH:mm} UTC").And.Contain($"{firstAt.AddHours(24):yyyy-MM-dd HH:mm} UTC");
        }
        await Task.Delay(100);
        _db.ProjectStatusUpdateRequests.Count().Should().Be(1);
        _notify.Invocations.Should().HaveCount(1);

        // Exactly 24 hours later: allowed again.
        _clock.Now = new DateTimeOffset(firstAt.AddHours(24), TimeSpan.Zero);
        var again = await As(Viewer, s => s.RequestAsync(ActivePub, Viewer));
        again.LastRequest!.RequestedByUserId.Should().Be(Viewer);
        _db.ProjectStatusUpdateRequests.Count().Should().Be(2);
        await WaitForNotificationAsync(2);
        _notify.Invocations.Should().HaveCount(2);

        // The window is per project.
        (await Refusal(Viewer, s => s.RequestAsync(OnHoldPub, Viewer))).Should().BeNull();
    }

    [Fact]
    public async Task The_state_names_the_last_request_until_the_window_has_passed()
    {
        await As(Viewer, s => s.RequestAsync(ActivePub, Viewer));
        var at = _clock.Now.UtcDateTime;

        var state = await As(Sponsor, s => s.GetLatestAsync(ActivePub));
        state.LastRequest!.RequestedByUserId.Should().Be(Viewer);
        state.NextRequestAllowedAt.Should().Be(at.AddHours(24));

        _clock.Now = _clock.Now.AddHours(24);
        state = await As(Sponsor, s => s.GetLatestAsync(ActivePub));
        state.LastRequest!.RequestedByUserId.Should().Be(Viewer, "the last request stays on show");
        state.NextRequestAllowedAt.Should().BeNull();
    }

    [Fact]
    public async Task There_must_be_an_active_project_manager_other_than_the_requester()
    {
        // The lead's only other PM is inactive.
        (await Refusal(Lead, s => s.RequestAsync(SoloPub, Lead))).Should().BeOfType<ProjectStatusUpdateConflictException>()
            .Which.Message.Should().Be(ProjectStatusUpdateConflictException.NobodyToAsk);
        _db.ProjectStatusUpdateRequests.IgnoreQueryFilters().Should().BeEmpty();

        // A sponsor asks the lead.
        (await Refusal(Sponsor, s => s.RequestAsync(SoloPub, Sponsor))).Should().BeNull();

        (await StatusUpdateRecipients.ForRequestAsync(_db, ActivePub, Sponsor)).Should().BeEquivalentTo(new[] { Lead, AddPm });
        (await StatusUpdateRecipients.ForRequestAsync(_db, ActivePub, AddPm)).Should().BeEquivalentTo(new[] { Lead });
        (await StatusUpdateRecipients.ForRequestAsync(_db, ActivePub, Lead)).Should().BeEquivalentTo(new[] { AddPm });
    }

    // ── Submit notifications: who is told (owner's change 2) ──────────────────

    private async Task<Guid> SubmitAtAsync(string author, Guid project, DateTime at)
    {
        _clock.Now = new DateTimeOffset(at, TimeSpan.Zero);
        return (await As(author, s => s.CreateAsync(project, Body(submit: true), author))).Id;
    }

    private void AddRequest(Guid project, string by, DateTime at)
    {
        _db.ProjectStatusUpdateRequests.Add(new ProjectStatusUpdateRequest
        {
            Id = Guid.NewGuid(), ProjectId = project, RequestedByUserId = by, RequestedAt = at,
        });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    private async Task<List<string>> SubmitRecipientsAsync(Guid updateId)
    {
        _user = null;   // the background notification runs in the system context
        _db.ChangeTracker.Clear();
        return await StatusUpdateRecipients.ForSubmitAsync(_db, updateId);
    }

    [Fact]
    public async Task On_submit_the_active_sponsors_and_the_requesters_since_the_previous_submitted_update_are_told_never_the_author()
    {
        var t0 = DateTime.UtcNow.Date.AddDays(-5).AddHours(8);

        // A request before the first update.
        AddRequest(ActivePub, Viewer, t0);
        var u1 = await SubmitAtAsync(Lead, ActivePub, t0.AddHours(1));
        (await SubmitRecipientsAsync(u1)).Should().BeEquivalentTo(new[] { Sponsor, Viewer },
            "the active sponsor and the requester; not the inactive sponsor, not the author");

        // Requests after u1 — including one by the next author and one by an inactive PM.
        AddRequest(ActivePub, WsAdmin, t0.AddHours(2));
        AddRequest(ActivePub, AddPm, t0.AddHours(3));
        AddRequest(ActivePub, InactivePm, t0.AddHours(3));
        AddRequest(ActivePub, Lead, t0.AddHours(3));
        var u2 = await SubmitAtAsync(AddPm, ActivePub, t0.AddHours(4));
        (await SubmitRecipientsAsync(u2)).Should().BeEquivalentTo(new[] { Sponsor, WsAdmin, Lead },
            "the Viewer asked before the previous update; the author and inactive users are never told");

        // No request since u2: the sponsors only.
        var u3 = await SubmitAtAsync(Lead, ActivePub, t0.AddHours(5));
        (await SubmitRecipientsAsync(u3)).Should().BeEquivalentTo(new[] { Sponsor });

        // A request after u3 is not counted for u3 (it came later).
        AddRequest(ActivePub, Viewer, t0.AddHours(6));
        (await SubmitRecipientsAsync(u3)).Should().BeEquivalentTo(new[] { Sponsor });

        // The author is never told, even as a sponsor.
        var sponsorAuthored = await SubmitAtAsync(AdminUser, ActivePub, t0.AddHours(7));
        (await SubmitRecipientsAsync(sponsorAuthored)).Should().BeEquivalentTo(new[] { Sponsor, Viewer });
        _db.ProjectSponsors.Add(new ProjectSponsor { ProjectId = ActivePub, UserId = AdminUser });
        _db.SaveChanges();
        var byAdminSponsor = await SubmitAtAsync(AdminUser, ActivePub, t0.AddHours(8));
        (await SubmitRecipientsAsync(byAdminSponsor)).Should().BeEquivalentTo(new[] { Sponsor });
    }

    [Fact]
    public async Task A_requester_who_no_longer_sees_a_private_project_is_not_told_and_drafts_tell_nobody()
    {
        var t0 = DateTime.UtcNow.Date.AddDays(-3).AddHours(8);
        AddRequest(ActivePriv, PrivViewer, t0);
        AddRequest(ActivePriv, PrivAdmin, t0.AddMinutes(1));
        var link = _db.ProjectMembers.First(m => m.ProjectId == ActivePriv && m.UserId == PrivViewer);
        _db.ProjectMembers.Remove(link);
        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        var u = await SubmitAtAsync(PrivLead, ActivePriv, t0.AddHours(1));
        (await SubmitRecipientsAsync(u)).Should().BeEquivalentTo(new[] { PrivAdmin });

        var draft = (await As(PrivLead, s => s.CreateAsync(ActivePriv, Body(), PrivLead))).Id;
        (await SubmitRecipientsAsync(draft)).Should().BeEmpty();
        (await SubmitRecipientsAsync(Guid.NewGuid())).Should().BeEmpty();
    }

    // ── The notification helper: in-app only on submit, in-app + e-mail on request ──

    private WorkflowNotificationHelper Helper(Mock<INotificationService> notifications, Mock<IEmailSender> email)
    {
        _user = null;
        _db.ChangeTracker.Clear();
        return new WorkflowNotificationHelper(_db, notifications.Object, email.Object,
            Options.Create(new AppSettings { FrontendBaseUrl = "https://localhost:4200" }), NullLogger<WorkflowNotificationHelper>.Instance);
    }

    [Fact]
    public async Task The_submit_notification_is_in_app_only_and_goes_to_the_recipients()
    {
        AddRequest(ActivePub, Viewer, DateTime.UtcNow.AddHours(-3));
        var u = await SubmitAtAsync(Lead, ActivePub, DateTime.UtcNow.AddHours(-1));
        var notifications = new Mock<INotificationService>();
        var email = new Mock<IEmailSender>();

        await Helper(notifications, email).NotifyStatusUpdateSubmittedAsync(u);

        notifications.Invocations.Select(i => ((CreateNotificationDto)i.Arguments[0]).UserId)
            .Should().BeEquivalentTo(new[] { Sponsor, Viewer });
        notifications.Invocations.Select(i => (CreateNotificationDto)i.Arguments[0]).Should().OnlyContain(d =>
            d.ActionType == "StatusUpdateSubmitted" && d.Type == "Project" && d.RelatedEntityId == ActivePub
            && d.Url == $"/projects/{ActivePub}?view=updates" && d.CreatedByUserId == Lead
            && d.Message.StartsWith("First-lead Last submitted a status update for "));
        email.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task The_request_notification_goes_in_app_and_by_e_mail_to_the_active_PMs_but_the_requester()
    {
        await As(Sponsor, s => s.RequestAsync(ActivePub, Sponsor));
        var requestId = _db.ProjectStatusUpdateRequests.Single().Id;
        var notifications = new Mock<INotificationService>();
        var email = new Mock<IEmailSender>();

        await Helper(notifications, email).NotifyStatusUpdateRequestedAsync(requestId);

        notifications.Invocations.Select(i => ((CreateNotificationDto)i.Arguments[0]).UserId)
            .Should().BeEquivalentTo(new[] { Lead, AddPm });
        notifications.Invocations.Select(i => (CreateNotificationDto)i.Arguments[0]).Should().OnlyContain(d =>
            d.ActionType == "StatusUpdateRequested" && d.Url == $"/projects/{ActivePub}?view=updates" && d.CreatedByUserId == Sponsor);
        email.Verify(e => e.SendEmailAsync(WorkflowNotificationHelper.ProjectStatusUpdateRequestedTemplateKey,
            It.Is<Dictionary<string, string>>(p => p["RequesterName"] == "First-sponsor Last"
                && p["ProjectName"].Contains("&lt;") && p["LastUpdateText"].StartsWith("No status update")
                && p["ProjectUrl"] == $"https://localhost:4200/projects/{ActivePub}?view=updates"),
            It.Is<List<string>>(r => r.Count == 1), "Project", ActivePub, Sponsor), Times.Exactly(2));
        email.VerifyNoOtherCalls();
    }

    private static readonly Regex Placeholder = new(@"\{\{([^}]+)\}\}");

    [Fact]
    public void The_request_template_is_seeded_and_gets_every_placeholder_it_uses_html_encoded()
    {
        var template = EmailTemplateSeeder.SeedTemplates().Single(t => t.TemplateKey == WorkflowNotificationHelper.ProjectStatusUpdateRequestedTemplateKey);
        var used = Placeholder.Matches(template.Subject + template.HtmlBody).Select(m => m.Groups[1].Value).ToHashSet();

        var supplied = WorkflowNotificationHelper.BuildStatusUpdateRequestedPlaceholders(
            "Plan <b>&</b>", "PRJ-1", "R&D <Lab>", "Dana <D>", "Rae", "Last: <none>", "http://x/projects/1?view=updates");
        used.Should().BeSubsetOf(supplied.Keys.ToHashSet());
        supplied["ProjectName"].Should().Be("Plan &lt;b&gt;&amp;&lt;/b&gt;");
        supplied["WorkspaceName"].Should().Be("R&amp;D &lt;Lab&gt;");
        supplied["RequesterName"].Should().Be("Dana &lt;D&gt;");
        supplied["LastUpdateText"].Should().Be("Last: &lt;none&gt;");
        EmailSender.ResolveSubject(template.Subject, supplied).Should().Be("Status update requested: Plan <b>&</b> (PRJ-1)");
    }
}
