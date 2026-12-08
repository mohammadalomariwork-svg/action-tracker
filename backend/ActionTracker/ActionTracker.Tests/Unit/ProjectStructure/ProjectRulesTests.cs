using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Services;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Milestones;
using ActionTracker.Application.Features.Milestones.DTOs;
using ActionTracker.Application.Features.Milestones.Services;
using ActionTracker.Application.Features.Notifications;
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
using ActionTracker.Tests.Unit.Tags;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectStructure;

/// <summary>
/// WO-2026-11 P-4 — project rules (AM-1 to AM-3, Q17) on the EF model (InMemory),
/// system context, so the rules are seen to apply to every caller (who may write is
/// the ownership tests' job — <c>OwnershipRuleTests</c>):
/// rule 1 submit without phases or a minimum; rule 2 optional phase; rule 3 the
/// open / closed project statuses and their two carve-outs; the planned-date freeze
/// unchanged; rule 4 the General milestone; rule 5 planned dates nest; rule 6 the
/// read-only conflicts report; D7 no delete of a milestone that holds items.
/// Calendar: the seeded "KU Standard" (Mon–Fri). Project 2030-06-03 (Mon) – 2030-06-28 (Fri).
/// </summary>
public class ProjectRulesTests : IDisposable
{
    private const string UserId = "p4-user", ApproverId = "p4-approver";

    private static readonly DateTime Start   = Utc(2030, 6, 3);   // Monday
    private static readonly DateTime MsEnd   = Utc(2030, 6, 14);  // Friday
    private static readonly DateTime Mid     = Utc(2030, 6, 10);  // Monday
    private static readonly DateTime Late    = Utc(2030, 6, 20);  // Thursday
    private static readonly DateTime End     = Utc(2030, 6, 28);  // Friday

    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly AppDbContext _db;
    private readonly WorkCalendarService _calendars;

    public ProjectRulesTests()
    {
        _db = new AppDbContext(Options());
        var access = new Mock<IWorkspaceAccessResolver>();
        access.Setup(r => r.GetVisibleWorkspaceIdsAsync(It.IsAny<string>())).ReturnsAsync((List<Guid>?)null);
        _calendars = new WorkCalendarService(_db, access.Object, new WorkCalendarCache(), NullLogger<WorkCalendarService>.Instance);
        WorkCalendarSeeder.SeedAsync(_db, NullLogger.Instance).GetAwaiter().GetResult();
        foreach (var id in new[] { UserId, ApproverId })
            _db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@t", FirstName = id, LastName = "x", IsActive = true });
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    // ── Helpers ───────────────────────────────────────────────────────────────

    private static DateTime Utc(int y, int m, int d) => new(y, m, d, 0, 0, 0, DateTimeKind.Utc);

    private DbContextOptions<AppDbContext> Options(params IInterceptor[] interceptors)
    {
        var b = new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_dbName);
        if (interceptors.Length > 0) b.AddInterceptors(interceptors);
        return b.Options;
    }

    private async Task<Guid> AddWorkspaceAsync()
    {
        var ws = new Workspace { Id = Guid.NewGuid(), Title = "WS " + Guid.NewGuid().ToString("N")[..4], OrganizationUnit = "Org", CreatedAt = DateTime.UtcNow };
        _db.Workspaces.Add(ws);
        await _db.SaveChangesAsync();
        return ws.Id;
    }

    private async Task<Project> AddProjectAsync(
        ProjectStatus status = ProjectStatus.Draft, DateTime? start = null, DateTime? end = null,
        ProjectType type = ProjectType.Operational, Guid? workspaceId = null)
    {
        var ws = workspaceId ?? await AddWorkspaceAsync();
        var project = new Project
        {
            Id = Guid.NewGuid(), ProjectCode = "PRJ-P4-" + Guid.NewGuid().ToString("N")[..6], Name = "Project",
            WorkspaceId = ws, ProjectType = type, Status = status, Priority = ActionPriority.Medium,
            ProjectManagerUserId = UserId, PlannedStartDate = start ?? Start, PlannedEndDate = end ?? End,
            Currency = "AED", CreatedBy = UserId, CreatedAt = DateTime.UtcNow,
        };
        project.Sponsors.Add(new ProjectSponsor { ProjectId = project.Id, UserId = UserId });
        _db.Projects.Add(project);
        await _db.SaveChangesAsync();
        return project;
    }

    private async Task<Milestone> AddMilestoneAsync(
        Guid projectId, DateTime start, DateTime due, string name = "M", bool isGeneral = false,
        ProjectPhase? phase = ProjectPhase.Planning, bool deleted = false)
    {
        var m = new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = "MS-P4-" + Guid.NewGuid().ToString("N")[..6], Name = name,
            ProjectId = projectId, SequenceOrder = 1, Phase = phase, IsGeneral = isGeneral,
            PlannedStartDate = start, PlannedDueDate = due, IsDeleted = deleted, CreatedAt = DateTime.UtcNow,
        };
        _db.Milestones.Add(m);
        await _db.SaveChangesAsync();
        return m;
    }

    private async Task<ActionItem> AddItemAsync(
        Project project, Guid? milestoneId, DateTime? start, DateTime due,
        ActionStatus status = ActionStatus.ToDo, bool deleted = false)
    {
        var item = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-P4-" + Guid.NewGuid().ToString("N")[..6], Title = "Item", Description = "",
            WorkspaceId = project.WorkspaceId, ProjectId = project.Id, MilestoneId = milestoneId, IsStandalone = false,
            Priority = ActionPriority.Medium, Status = status, StartDate = start, DueDate = due, Progress = status == ActionStatus.Done ? 100 : 0,
            CreatedByUserId = UserId, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, IsDeleted = deleted,
        };
        item.Assignees.Add(new ActionItemAssignee { ActionItemId = item.Id, UserId = UserId });
        _db.ActionItems.Add(item);
        await _db.SaveChangesAsync();
        return item;
    }

    private async Task<ActionItem> AddStandaloneAsync(Guid workspaceId)
    {
        var item = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-P4-" + Guid.NewGuid().ToString("N")[..6], Title = "Standalone", Description = "",
            WorkspaceId = workspaceId, IsStandalone = true, Priority = ActionPriority.Medium, Status = ActionStatus.ToDo,
            StartDate = Start, DueDate = MsEnd, CreatedByUserId = UserId, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
        };
        _db.ActionItems.Add(item);
        await _db.SaveChangesAsync();
        return item;
    }

    private static IOptions<AppSettings> Settings() => Microsoft.Extensions.Options.Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" });

    /// <summary>Background notifications resolve nothing and stop; the standalone path gets a workflow service.</summary>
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

    private ActionItemService Items(AppDbContext? db = null)
    {
        db ??= _db;
        return new(db, NullLogger<ActionItemService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
            Settings(), ScopeFactory(Workflow(db)), _calendars, TagTestHelpers.NewTagService(db), Mock.Of<IOfficeScopeService>());
    }

    private ActionItemWorkflowService Workflow(AppDbContext? db = null) =>
        new(db ?? _db, Mock.Of<INotificationService>(), Mock.Of<IEmailSender>(), Settings(),
            ScopeFactory(), NullLogger<ActionItemWorkflowService>.Instance, _calendars);

    private MilestoneService Milestones() =>
        new(_db, NullLogger<MilestoneService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
            Settings(), ScopeFactory(), _calendars);

    private ProjectService Projects() =>
        new(_db, NullLogger<ProjectService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
            Settings(), ScopeFactory(), _calendars,
            Mock.Of<ActionTracker.Application.Features.ProjectClassifications.Interfaces.IProjectClassificationService>(),
            ActionTracker.Tests.Unit.ProjectPeople.ProjectPeopleTestHelpers.NewPeopleService(_db));

    private ProjectWorkflowService Submit() =>
        new(_db, Mock.Of<INotificationService>(), Mock.Of<IEmailSender>(), Settings(), NullLogger<ProjectWorkflowService>.Instance);

    private static ActionItemCreateDto ItemDto(Project p, Guid? milestoneId, DateTime? start, DateTime due) => new()
    {
        Title = "New item", Description = "", WorkspaceId = p.WorkspaceId, ProjectId = p.Id, MilestoneId = milestoneId,
        AssigneeIds = new List<string> { UserId }, Priority = ActionPriority.Medium, Status = ActionStatus.ToDo,
        StartDate = start, DueDate = due,
    };

    private static MilestoneCreateDto MilestoneDto(DateTime start, DateTime due, ProjectPhase? phase = null) => new()
    {
        Name = "New milestone", SequenceOrder = 2, Phase = phase, PlannedStartDate = start, PlannedDueDate = due,
    };

    private static MilestoneUpdateDto MilestonePut(Milestone m, string? name = null, DateTime? start = null, DateTime? due = null, ProjectPhase? phase = null, bool keepPhase = true) => new()
    {
        Name = name ?? m.Name, SequenceOrder = m.SequenceOrder, Phase = keepPhase ? m.Phase : phase,
        PlannedStartDate = start ?? m.PlannedStartDate, PlannedDueDate = due ?? m.PlannedDueDate,
        Status = m.Status, CompletionPercentage = m.CompletionPercentage,
    };

    private static ProjectUpdateDto ProjectPut(Project p, ProjectStatus? status = null, DateTime? start = null, DateTime? end = null) => new()
    {
        Name = p.Name, ProjectType = p.ProjectType, Status = status ?? p.Status, Priority = p.Priority,
        ProjectManagerUserId = p.ProjectManagerUserId, SponsorUserIds = new List<string> { UserId },
        PlannedStartDate = start ?? p.PlannedStartDate, PlannedEndDate = end ?? p.PlannedEndDate, ActualStartDate = p.ActualStartDate,
    };

    private async Task<ActionItem> ReloadItemAsync(Guid id)
    {
        _db.ChangeTracker.Clear();
        return await _db.ActionItems.IgnoreQueryFilters().AsNoTracking().FirstAsync(a => a.Id == id);
    }

    private async Task<List<Milestone>> GeneralMilestonesAsync(Guid projectId)
    {
        _db.ChangeTracker.Clear();
        return await _db.Milestones.AsNoTracking().Where(m => m.ProjectId == projectId && m.IsGeneral).ToListAsync();
    }

    private static async Task<bool> Succeeds(Func<Task> act)
    {
        try { await act(); return true; }
        catch (ProjectClosedForChangesException) { return false; }
    }

    public static TheoryData<ProjectStatus, bool> Statuses => new()
    {
        { ProjectStatus.Draft, true },
        { ProjectStatus.Active, true },
        { ProjectStatus.OnHold, true },
        { ProjectStatus.PendingApproval, false },
        { ProjectStatus.Completed, false },
        { ProjectStatus.Cancelled, false },
    };

    // ── Rule 1: Submit (AM-1) ─────────────────────────────────────────────────

    [Theory]
    [InlineData("no milestones")]
    [InlineData("one phase")]
    [InlineData("no phase")]
    [InlineData("an empty milestone")]
    public async Task An_operational_project_is_submitted_with_any_number_of_milestones_and_phases(string shape)
    {
        var p = await AddProjectAsync();
        switch (shape)
        {
            case "one phase":
                var a = await AddMilestoneAsync(p.Id, Start, MsEnd, "A", phase: ProjectPhase.Execution);
                var b = await AddMilestoneAsync(p.Id, Mid, End, "B", phase: ProjectPhase.Execution);
                await AddItemAsync(p, a.Id, Start, MsEnd);
                await AddItemAsync(p, b.Id, Mid, End);
                break;
            case "no phase":
                var n = await AddMilestoneAsync(p.Id, Start, End, "N", phase: null);
                await AddItemAsync(p, n.Id, Start, End);
                break;
            case "an empty milestone":
                await AddMilestoneAsync(p.Id, Start, End, "Empty");
                break;
        }

        var validation = await Submit().ValidateSubmitForApprovalAsync(p.Id, UserId);
        validation.IsValid.Should().BeTrue(shape);
        validation.Errors.Should().BeEmpty();

        await Submit().SubmitForApprovalAsync(new SubmitProjectApprovalRequestDto { ProjectId = p.Id, Reason = "Go" }, UserId);
        _db.ChangeTracker.Clear();
        (await _db.Projects.AsNoTracking().FirstAsync(x => x.Id == p.Id)).Status.Should().Be(ProjectStatus.Active);
    }

    [Fact]
    public async Task A_strategic_project_with_no_milestones_is_submitted_to_the_first_approver()
    {
        var p = await AddProjectAsync(type: ProjectType.Strategic);
        _db.WorkspaceStrategicProjectApprovers.Add(new WorkspaceStrategicProjectApprover
            { WorkspaceId = p.WorkspaceId, UserId = ApproverId, UserName = ApproverId, Order = 1 });
        await _db.SaveChangesAsync();

        (await Submit().ValidateSubmitForApprovalAsync(p.Id, UserId)).IsValid.Should().BeTrue();
        var request = await Submit().SubmitForApprovalAsync(new SubmitProjectApprovalRequestDto { ProjectId = p.Id, Reason = "Go" }, UserId);

        request.AssignedReviewerUserId.Should().Be(ApproverId);
        _db.ChangeTracker.Clear();
        (await _db.Projects.AsNoTracking().FirstAsync(x => x.Id == p.Id)).Status.Should().Be(ProjectStatus.PendingApproval);
    }

    [Fact]
    public async Task The_kept_submit_checks_still_refuse()
    {
        var notDraft = await AddProjectAsync(ProjectStatus.Active);
        await Submit().Invoking(s => s.SubmitForApprovalAsync(new SubmitProjectApprovalRequestDto { ProjectId = notDraft.Id, Reason = "x" }, UserId))
            .Should().ThrowAsync<ArgumentException>().WithMessage("*only be submitted*Draft*");

        var noChain = await AddProjectAsync(type: ProjectType.Strategic);
        (await Submit().ValidateSubmitForApprovalAsync(noChain.Id, UserId)).Errors.Should().ContainSingle()
            .Which.Should().Contain("no Strategic Project Approvers");
        await Submit().Invoking(s => s.SubmitForApprovalAsync(new SubmitProjectApprovalRequestDto { ProjectId = noChain.Id, Reason = "x" }, UserId))
            .Should().ThrowAsync<InvalidOperationException>().WithMessage("*no Strategic Project Approvers*");

        var pending = await AddProjectAsync();
        _db.ProjectApprovalRequests.Add(new ProjectApprovalRequest
        {
            Id = Guid.NewGuid(), ProjectId = pending.Id, RequestedByUserId = UserId, RequestedByDisplayName = "x",
            AssignedReviewerUserId = ApproverId, AssignedReviewerDisplayName = "y", Status = ProjectApprovalStatus.Pending,
            Reason = "r", CreatedAt = DateTime.UtcNow, Level = 1, TotalLevels = 1,
        });
        await _db.SaveChangesAsync();
        await Submit().Invoking(s => s.SubmitForApprovalAsync(new SubmitProjectApprovalRequestDto { ProjectId = pending.Id, Reason = "x" }, UserId))
            .Should().ThrowAsync<ArgumentException>().WithMessage("*pending approval request already exists*");
    }

    [Fact]
    public async Task A_plain_edit_resumes_or_completes_a_project_without_a_phase_or_milestone_minimum()
    {
        var onHold = await AddProjectAsync(ProjectStatus.OnHold);
        (await Projects().UpdateAsync(onHold.Id, ProjectPut(onHold, ProjectStatus.Active), default)).Status.Should().Be(ProjectStatus.Active);

        var active = await AddProjectAsync(ProjectStatus.Active);
        await AddMilestoneAsync(active.Id, Start, End, "Empty", phase: null);
        (await Projects().UpdateAsync(active.Id, ProjectPut(active, ProjectStatus.Completed), default)).Status.Should().Be(ProjectStatus.Completed);

        // Kept: completing needs every action item Done or Cancelled.
        var open = await AddProjectAsync(ProjectStatus.Active);
        await AddItemAsync(open, (await AddMilestoneAsync(open.Id, Start, End)).Id, Start, End);
        await Projects().Invoking(s => s.UpdateAsync(open.Id, ProjectPut(open, ProjectStatus.Completed), default))
            .Should().ThrowAsync<ArgumentException>().WithMessage("Cannot complete the project*");
    }

    // ── Rule 2: optional phase (AM-1) ─────────────────────────────────────────

    [Fact]
    public async Task A_milestone_is_created_and_updated_without_a_phase_and_reads_No_phase()
    {
        var p = await AddProjectAsync();
        var created = await Milestones().CreateAsync(p.Id, MilestoneDto(Start, End, phase: null), default);
        created.Phase.Should().BeNull();
        created.PhaseLabel.Should().Be("No phase");

        _db.ChangeTracker.Clear();
        var stored = await _db.Milestones.AsNoTracking().FirstAsync(m => m.Id == created.Id);
        stored.Phase.Should().BeNull();

        var withPhase = await Milestones().UpdateAsync(p.Id, created.Id, MilestonePut(stored, keepPhase: false, phase: ProjectPhase.Closing), default);
        withPhase.Phase.Should().Be(ProjectPhase.Closing);
        withPhase.PhaseLabel.Should().Be("Closing");

        _db.ChangeTracker.Clear();
        stored = await _db.Milestones.AsNoTracking().FirstAsync(m => m.Id == created.Id);
        var cleared = await Milestones().UpdateAsync(p.Id, created.Id, MilestonePut(stored, keepPhase: false, phase: null), default);
        cleared.Phase.Should().BeNull("the update replaces every field: no phase sent = no phase");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public async Task An_unknown_phase_is_refused(int value)
    {
        var p = await AddProjectAsync();
        await Milestones().Invoking(s => s.CreateAsync(p.Id, MilestoneDto(Start, End, (ProjectPhase)value), default))
            .Should().ThrowAsync<ProjectRuleViolationException>().WithMessage("Unknown phase*");

        var m = await AddMilestoneAsync(p.Id, Start, End);
        await Milestones().Invoking(s => s.UpdateAsync(p.Id, m.Id, MilestonePut(m, keepPhase: false, phase: (ProjectPhase)value), default))
            .Should().ThrowAsync<ProjectRuleViolationException>();
    }

    // ── Rule 3: project status (AM-3, D1) ─────────────────────────────────────

    [Theory]
    [MemberData(nameof(Statuses))]
    public async Task Milestones_are_added_edited_and_deleted_only_while_the_project_is_open(ProjectStatus status, bool open)
    {
        var p = await AddProjectAsync(status);
        var existing = await AddMilestoneAsync(p.Id, Start, MsEnd);
        var empty = await AddMilestoneAsync(p.Id, Start, MsEnd, "Empty");

        (await Succeeds(() => Milestones().CreateAsync(p.Id, MilestoneDto(Start, MsEnd), default))).Should().Be(open, "create in " + status);
        (await Succeeds(() => Milestones().UpdateAsync(p.Id, existing.Id, MilestonePut(existing, name: "Renamed"), default))).Should().Be(open, "edit in " + status);
        (await Succeeds(() => Milestones().DeleteAsync(p.Id, empty.Id, default))).Should().Be(open, "delete in " + status);

        if (!open)
            await Milestones().Invoking(s => s.CreateAsync(p.Id, MilestoneDto(Start, MsEnd), default))
                .Should().ThrowAsync<ProjectClosedForChangesException>().WithMessage(ProjectContentRules.ClosedReason(status)!);
    }

    [Theory]
    [MemberData(nameof(Statuses))]
    public async Task Project_action_items_are_added_edited_deleted_and_restored_only_while_the_project_is_open(ProjectStatus status, bool open)
    {
        var p = await AddProjectAsync(status);
        var m = await AddMilestoneAsync(p.Id, Start, MsEnd);
        var edited = await AddItemAsync(p, m.Id, Start, MsEnd);
        var patched = await AddItemAsync(p, m.Id, Start, MsEnd);
        var deleted = await AddItemAsync(p, m.Id, Start, MsEnd);
        var restored = await AddItemAsync(p, m.Id, Start, MsEnd, deleted: true);

        (await Succeeds(() => Items().CreateAsync(ItemDto(p, m.Id, Start, MsEnd), UserId, default))).Should().Be(open, "create in " + status);
        (await Succeeds(() => Items().UpdateAsync(edited.Id, new ActionItemUpdateDto { Id = edited.Id, Title = "Edited" }, UserId, default))).Should().Be(open, "edit in " + status);
        (await Succeeds(() => Items().UpdateStatusAsync(patched.Id, ActionStatus.InProgress, default))).Should().Be(open, "status in " + status);
        (await Succeeds(() => Items().DeleteAsync(deleted.Id, default))).Should().Be(open, "delete in " + status);
        (await Succeeds(() => Items().RestoreAsync(restored.Id, default))).Should().Be(open, "restore in " + status);
    }

    [Fact]
    public async Task Carve_out_a_a_done_item_of_a_completed_project_still_takes_its_actual_dates()
    {
        var p = await AddProjectAsync(ProjectStatus.Completed);
        var m = await AddMilestoneAsync(p.Id, Start, MsEnd);
        var done = await AddItemAsync(p, m.Id, Start, MsEnd, ActionStatus.Done);
        _db.ChangeTracker.Clear();
        var stored = await _db.ActionItems.FirstAsync(a => a.Id == done.Id);
        stored.ActualEndDate = Utc(2026, 11, 2);
        await _db.SaveChangesAsync();

        var result = await Items().UpdateAsync(done.Id,
            new ActionItemUpdateDto { Id = done.Id, ActualStartDate = Utc(2026, 11, 1) }, UserId, default);

        result.ActualStartDate.Should().NotBeNull();
        await Items().Invoking(s => s.UpdateAsync(done.Id, new ActionItemUpdateDto { Id = done.Id, Title = "x" }, UserId, default))
            .Should().ThrowAsync<InvalidOperationException>("a Done item refuses every other change (A-1)");
    }

    [Fact]
    public async Task Carve_out_b_an_open_item_of_a_cancelled_project_can_only_be_closed()
    {
        var p = await AddProjectAsync(ProjectStatus.Cancelled);
        var m = await AddMilestoneAsync(p.Id, Start, MsEnd);
        var closeByPut = await AddItemAsync(p, m.Id, Start, MsEnd);
        var closeByPatch = await AddItemAsync(p, m.Id, Start, MsEnd);
        var other = await AddItemAsync(p, m.Id, Start, MsEnd);

        // The edit drawers send every field: unchanged ones do not count.
        var drawer = new ActionItemUpdateDto
        {
            Id = closeByPut.Id, Title = "Item", Description = "", AssigneeIds = new List<string> { UserId },
            Priority = ActionPriority.Medium, Status = ActionStatus.Cancelled, StartDate = Start, DueDate = MsEnd, Progress = 0,
        };
        (await Items().UpdateAsync(closeByPut.Id, drawer, UserId, default)).Status.Should().Be(ActionStatus.Cancelled);

        await Items().UpdateStatusAsync(closeByPatch.Id, ActionStatus.Done, default);
        (await ReloadItemAsync(closeByPatch.Id)).Status.Should().Be(ActionStatus.Done);

        await Items().Invoking(s => s.UpdateAsync(other.Id, new ActionItemUpdateDto { Id = other.Id, Title = "Renamed", Status = ActionStatus.Cancelled }, UserId, default))
            .Should().ThrowAsync<ProjectClosedForChangesException>().WithMessage("This project is cancelled*closed*");
        await Items().Invoking(s => s.UpdateStatusAsync(other.Id, ActionStatus.InProgress, default))
            .Should().ThrowAsync<ProjectClosedForChangesException>();
        await Workflow().Invoking(w => w.CreateDateChangeRequestAsync(
                new CreateDateChangeRequestDto { ActionItemId = other.Id, NewDueDate = Mid, Reason = "r" }, UserId))
            .Should().ThrowAsync<ProjectClosedForChangesException>();
        (await Workflow().CreateStatusChangeRequestAsync(
                new CreateStatusChangeRequestDto { ActionItemId = other.Id, NewStatus = ActionStatus.Deferred, Reason = "r" }, UserId))
            .Should().NotBeNull("a request that closes the item is allowed");
    }

    [Fact]
    public async Task Moves_into_or_out_of_a_closed_project_are_refused()
    {
        var open = await AddProjectAsync(ProjectStatus.Active);
        var closed = await AddProjectAsync(ProjectStatus.Completed, workspaceId: open.WorkspaceId);
        await AddMilestoneAsync(closed.Id, Start, End);
        var inOpen = await AddItemAsync(open, null, Start, MsEnd);
        var inClosed = await AddItemAsync(closed, null, Start, MsEnd);

        await Items().Invoking(s => s.UpdateAsync(inOpen.Id, new ActionItemUpdateDto { Id = inOpen.Id, ProjectId = closed.Id }, UserId, default))
            .Should().ThrowAsync<ProjectClosedForChangesException>().WithMessage("This project is completed*");
        await Items().Invoking(s => s.UpdateAsync(inClosed.Id, new ActionItemUpdateDto { Id = inClosed.Id, ProjectId = open.Id }, UserId, default))
            .Should().ThrowAsync<ProjectClosedForChangesException>();
        await Items().Invoking(s => s.UpdateAsync(inClosed.Id, new ActionItemUpdateDto { Id = inClosed.Id, ProjectId = Guid.Empty }, UserId, default))
            .Should().ThrowAsync<ProjectClosedForChangesException>("taking it out of the project is a removal");
    }

    [Fact]
    public async Task A_move_with_a_pending_request_or_a_standalone_move_that_also_redates_is_refused()
    {
        var p = await AddProjectAsync();
        var item = await AddItemAsync(p, null, Start, MsEnd);
        _db.ActionItemWorkflowRequests.Add(new ActionItemWorkflowRequest
        {
            Id = Guid.NewGuid(), ActionItemId = item.Id, RequestType = WorkflowRequestType.DateChangeRequest,
            Status = WorkflowRequestStatus.Pending, RequestedByUserId = UserId, RequestedByDisplayName = "x",
            CurrentDueDate = MsEnd, CurrentStatus = ActionStatus.ToDo, Reason = "r", CreatedAt = DateTime.UtcNow,
        });
        await _db.SaveChangesAsync();
        await Items().Invoking(s => s.UpdateAsync(item.Id, new ActionItemUpdateDto { Id = item.Id, ProjectId = Guid.Empty }, UserId, default))
            .Should().ThrowAsync<ProjectRuleConflictException>().WithMessage(ActionItemService.MoveWithPendingRequest);

        var standalone = await AddStandaloneAsync(p.WorkspaceId);
        await Items().Invoking(s => s.UpdateAsync(standalone.Id, new ActionItemUpdateDto { Id = standalone.Id, ProjectId = p.Id, DueDate = Mid }, UserId, default))
            .Should().ThrowAsync<ProjectRuleViolationException>().WithMessage(ActionItemService.MoveAndRedate);

        // Moved without new dates, it lands in the project's General milestone.
        var moved = await Items().UpdateAsync(standalone.Id, new ActionItemUpdateDto { Id = standalone.Id, ProjectId = p.Id }, UserId, default);
        moved.MilestoneId.Should().Be((await GeneralMilestonesAsync(p.Id)).Single().Id);
    }

    // ── Planned dates on an active project (WO-2026-11 P-4b replaced the freeze) ─
    // System context manages every project; who may change dates per person is
    // ScheduleBaselineTests' and OwnershipRuleTests' job.

    [Fact]
    public async Task On_an_active_project_a_manager_changes_an_item_date_directly_and_the_change_request_still_works()
    {
        var p = await AddProjectAsync(ProjectStatus.Active);
        var m = await AddMilestoneAsync(p.Id, Start, End);
        var item = await AddItemAsync(p, m.Id, Start, MsEnd);

        await Items().UpdateAsync(item.Id, new ActionItemUpdateDto { Id = item.Id, DueDate = Mid }, UserId, default);
        (await ReloadItemAsync(item.Id)).DueDate.Should().Be(Mid);

        var request = await Workflow().CreateDateChangeRequestAsync(
            new CreateDateChangeRequestDto { ActionItemId = item.Id, NewStartDate = Start, NewDueDate = Late, Reason = "More time" }, UserId);
        request.Status.Should().Be("Pending");

        // D1: reviewed by someone other than the requester.
        await Workflow().ReviewRequestAsync(request.Id, new ReviewWorkflowRequestDto { IsApproved = true }, ApproverId);
        (await ReloadItemAsync(item.Id)).DueDate.Should().Be(Late);
    }

    [Fact]
    public async Task On_an_active_project_a_manager_changes_the_planned_dates_of_the_project_and_of_milestones_and_items_added_after_Draft()
    {
        var p = await AddProjectAsync(ProjectStatus.Active);
        var milestone = await Milestones().CreateAsync(p.Id, MilestoneDto(Start, MsEnd), default);
        var item = await Items().CreateAsync(ItemDto(p, milestone.Id, Start, MsEnd), UserId, default);
        _db.ChangeTracker.Clear();
        var stored = await _db.Milestones.AsNoTracking().FirstAsync(x => x.Id == milestone.Id);

        (await Milestones().UpdateAsync(p.Id, milestone.Id, MilestonePut(stored, due: Late), default)).PlannedDueDate.Should().Be(Late);
        (await Items().UpdateAsync(item.Id, new ActionItemUpdateDto { Id = item.Id, DueDate = Mid }, UserId, default)).DueDate.Should().Be(Mid);
        _db.ChangeTracker.Clear();
        (await Projects().UpdateAsync(p.Id, ProjectPut(p, end: Utc(2030, 7, 5)), default)).PlannedEndDate.Should().Be(Utc(2030, 7, 5));
        _db.ProjectScheduleChanges.Should().BeEmpty("no baseline yet (none was taken for this test project): nothing is recorded");
    }

    // ── Rule 4: the General milestone (AM-2, D5, D6) ──────────────────────────

    [Fact]
    public async Task An_item_added_without_a_milestone_lands_in_the_General_milestone_created_once_and_reused_after_a_rename()
    {
        var p = await AddProjectAsync();

        var first = await Items().CreateAsync(ItemDto(p, null, Start, MsEnd), UserId, default);
        var general = (await GeneralMilestonesAsync(p.Id)).Should().ContainSingle().Subject;
        first.MilestoneId.Should().Be(general.Id);
        general.Name.Should().Be("General");
        general.Phase.Should().BeNull();
        general.Status.Should().Be(MilestoneStatus.NotStarted);
        (general.PlannedStartDate, general.PlannedDueDate).Should().Be((Start, End), "it starts as the project's planned dates");

        var second = await Items().CreateAsync(ItemDto(p, null, Mid, End), UserId, default);
        second.MilestoneId.Should().Be(general.Id);

        await Milestones().UpdateAsync(p.Id, general.Id, MilestonePut(general, name: "Odds and ends"), default);
        var third = await Items().CreateAsync(ItemDto(p, Guid.Empty, Start, End), UserId, default);
        third.MilestoneId.Should().Be(general.Id, "found by its flag, not by its name");
        (await GeneralMilestonesAsync(p.Id)).Should().ContainSingle().Which.Name.Should().Be("Odds and ends");
    }

    [Fact]
    public async Task A_deleted_General_milestone_is_created_again_for_the_next_item()
    {
        var p = await AddProjectAsync();
        var first = await Items().CreateAsync(ItemDto(p, null, Start, MsEnd), UserId, default);
        var oldGeneral = first.MilestoneId!.Value;
        await Items().DeleteAsync(first.Id, default);
        await Milestones().DeleteAsync(p.Id, oldGeneral, default);

        var next = await Items().CreateAsync(ItemDto(p, null, Start, MsEnd), UserId, default);
        next.MilestoneId.Should().NotBe(oldGeneral);
        (await GeneralMilestonesAsync(p.Id)).Should().ContainSingle().Which.Id.Should().Be(next.MilestoneId!.Value);
    }

    [Fact]
    public async Task The_General_milestone_takes_the_projects_dates_moved_inward_to_working_days()
    {
        var p = await AddProjectAsync(start: Utc(2030, 6, 1), end: Utc(2030, 6, 30));   // Saturday – Sunday (legacy)
        await Items().CreateAsync(ItemDto(p, null, Start, End), UserId, default);
        var general = (await GeneralMilestonesAsync(p.Id)).Single();
        (general.PlannedStartDate, general.PlannedDueDate).Should().Be((Start, End), "Monday 3 June and Friday 28 June");
    }

    [Fact]
    public async Task In_Draft_the_General_milestone_widens_but_never_narrows_within_the_project()
    {
        var p = await AddProjectAsync();
        var general = await AddMilestoneAsync(p.Id, Mid, MsEnd, "General", isGeneral: true, phase: null);

        await Items().CreateAsync(ItemDto(p, null, Start, Late), UserId, default);
        var widened = (await GeneralMilestonesAsync(p.Id)).Single();
        (widened.PlannedStartDate, widened.PlannedDueDate).Should().Be((Start, Late));

        await Items().CreateAsync(ItemDto(p, null, Mid, MsEnd), UserId, default);
        var unchanged = (await GeneralMilestonesAsync(p.Id)).Single();
        (unchanged.PlannedStartDate, unchanged.PlannedDueDate).Should().Be((Start, Late), "an item inside never narrows it");
        unchanged.Id.Should().Be(general.Id);
    }

    [Fact]
    public async Task On_an_active_project_the_General_milestone_widens_for_a_manager_within_the_project()
    {
        var p = await AddProjectAsync(ProjectStatus.Active);
        var general = await AddMilestoneAsync(p.Id, Mid, MsEnd, "General", isGeneral: true, phase: null);

        // P-4b (rule 5): before, it was refused once the project had left Draft.
        (await Items().CreateAsync(ItemDto(p, null, Start, Late), UserId, default)).MilestoneId.Should().Be(general.Id);
        var widened = (await GeneralMilestonesAsync(p.Id)).Single();
        (widened.PlannedStartDate, widened.PlannedDueDate).Should().Be((Start, Late));

        await Items().Invoking(s => s.CreateAsync(ItemDto(p, null, Start, Utc(2030, 7, 5)), UserId, default))
            .Should().ThrowAsync<PlannedDatesOutsideException>("never outside the project's dates");
    }

    [Fact]
    public async Task An_item_outside_the_project_is_refused_and_no_General_milestone_is_left_behind()
    {
        var p = await AddProjectAsync();
        await Items().Invoking(s => s.CreateAsync(ItemDto(p, null, Start, Utc(2030, 7, 5)), UserId, default))
            .Should().ThrowAsync<PlannedDatesOutsideException>().WithMessage("Planned end*after the project's planned end date*");
        (await GeneralMilestonesAsync(p.Id)).Should().BeEmpty();
    }

    [Fact]
    public async Task In_Draft_the_General_milestone_follows_the_projects_dates_unless_its_items_would_fall_outside()
    {
        var p = await AddProjectAsync();
        var item = await Items().CreateAsync(ItemDto(p, null, Mid, MsEnd), UserId, default);

        _db.ChangeTracker.Clear();
        var stored = await _db.Projects.AsNoTracking().FirstAsync(x => x.Id == p.Id);
        await Projects().UpdateAsync(p.Id, ProjectPut(stored, end: Utc(2030, 7, 5)), default);
        (await GeneralMilestonesAsync(p.Id)).Single().PlannedDueDate.Should().Be(Utc(2030, 7, 5));

        _db.ChangeTracker.Clear();
        stored = await _db.Projects.AsNoTracking().FirstAsync(x => x.Id == p.Id);
        await Projects().Invoking(s => s.UpdateAsync(p.Id, ProjectPut(stored, end: Utc(2030, 6, 12)), default))
            .Should().ThrowAsync<PlannedDatesOutsideException>()
            .WithMessage($"*1 action item outside the General milestone*{item.ActionId}*");
    }

    [Fact]
    public async Task Restoring_an_item_whose_milestone_was_deleted_puts_it_into_the_General_milestone()
    {
        var p = await AddProjectAsync();
        var m = await AddMilestoneAsync(p.Id, Start, MsEnd);
        var item = await AddItemAsync(p, m.Id, Start, MsEnd, deleted: true);
        await Milestones().DeleteAsync(p.Id, m.Id, default);   // holds no live item

        await Items().RestoreAsync(item.Id, default);

        (await ReloadItemAsync(item.Id)).MilestoneId.Should().Be((await GeneralMilestonesAsync(p.Id)).Single().Id);
    }

    [Fact]
    public async Task When_another_request_creates_the_General_milestone_at_the_same_moment_the_item_joins_it()
    {
        var p = await AddProjectAsync();
        Guid competitor = Guid.Empty;
        var interceptor = new CompetingGeneral(async () =>
        {
            await using var other = new AppDbContext(Options());
            var m = new Milestone
            {
                Id = Guid.NewGuid(), MilestoneCode = "MS-OTHER", Name = "General", ProjectId = p.Id, IsGeneral = true,
                PlannedStartDate = Start, PlannedDueDate = End, CreatedAt = DateTime.UtcNow,
            };
            other.Milestones.Add(m);
            await other.SaveChangesAsync();
            competitor = m.Id;
        });
        await using var db = new AppDbContext(Options(interceptor));

        var created = await Items(db).CreateAsync(ItemDto(p, null, Start, MsEnd), UserId, default);

        interceptor.Fired.Should().BeTrue();
        created.MilestoneId.Should().Be(competitor);
        (await GeneralMilestonesAsync(p.Id)).Should().ContainSingle();
    }

    /// <summary>Simulates the filtered unique index refusing a second General milestone (InMemory enforces none).</summary>
    private sealed class CompetingGeneral(Func<Task> compete) : SaveChangesInterceptor
    {
        public bool Fired { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!Fired && eventData.Context!.ChangeTracker.Entries<Milestone>()
                    .Any(e => e.State == EntityState.Added && e.Entity.IsGeneral))
            {
                Fired = true;
                await compete();
                throw new DbUpdateException("Cannot insert duplicate key row (IX_Milestones_ProjectId_General) — simulated.");
            }
            return result;
        }
    }

    // ── Rule 5: planned dates nest (Q17) ──────────────────────────────────────

    [Theory]
    [InlineData("2030-06-03", "2030-06-14", true)]    // exactly the milestone
    [InlineData(null, "2030-06-10", true)]            // no start, end inside
    [InlineData("2030-05-31", "2030-06-10", false)]   // start before the milestone
    [InlineData("2030-06-04", "2030-06-17", false)]   // end after the milestone
    [InlineData(null, "2030-05-31", false)]           // no start, end before the milestone
    [InlineData("2030-06-17", "2030-06-18", false)]   // wholly after
    public async Task An_items_planned_dates_must_lie_within_its_milestone(string? start, string end, bool ok)
    {
        // Dates outside the milestone but inside a wider project, all working days.
        var p = await AddProjectAsync(start: Utc(2030, 5, 31), end: End);
        var m = await AddMilestoneAsync(p.Id, Start, MsEnd);
        var dto = ItemDto(p, m.Id, start is null ? null : DateTime.SpecifyKind(DateTime.Parse(start), DateTimeKind.Utc),
            DateTime.SpecifyKind(DateTime.Parse(end), DateTimeKind.Utc));

        var act = () => Items().CreateAsync(dto, UserId, default);
        if (ok)
            (await act()).MilestoneId.Should().Be(m.Id);
        else
            await act.Should().ThrowAsync<PlannedDatesOutsideException>()
                .WithMessage($"*milestone {m.MilestoneCode}*within its milestone's planned dates*");
    }

    [Fact]
    public async Task Dates_are_compared_by_calendar_day()
    {
        var p = await AddProjectAsync();
        var m = await AddMilestoneAsync(p.Id, Start, MsEnd);
        var created = await Items().CreateAsync(ItemDto(p, m.Id, Start.AddHours(9), MsEnd.AddHours(23).AddMinutes(30)), UserId, default);
        created.MilestoneId.Should().Be(m.Id);
    }

    [Fact]
    public async Task A_milestone_of_another_project_or_a_milestone_without_a_project_is_refused()
    {
        var p = await AddProjectAsync();
        var other = await AddProjectAsync(workspaceId: p.WorkspaceId);
        var foreign = await AddMilestoneAsync(other.Id, Start, End);

        await Items().Invoking(s => s.CreateAsync(ItemDto(p, foreign.Id, Start, MsEnd), UserId, default))
            .Should().ThrowAsync<ProjectRuleViolationException>().WithMessage(ActionItemService.MilestoneOfAnotherProject);

        var standalone = ItemDto(p, foreign.Id, Start, MsEnd);
        standalone.ProjectId = null;
        await Items().Invoking(s => s.CreateAsync(standalone, UserId, default))
            .Should().ThrowAsync<ProjectRuleViolationException>().WithMessage(ActionItemService.MilestoneWithoutProject);
    }

    [Fact]
    public async Task Changing_an_items_milestone_or_a_date_must_keep_it_inside_the_milestone()
    {
        var p = await AddProjectAsync();
        var early = await AddMilestoneAsync(p.Id, Start, MsEnd, "Early");
        var late = await AddMilestoneAsync(p.Id, Utc(2030, 6, 17), End, "Late");
        var item = await AddItemAsync(p, early.Id, Start, MsEnd);

        await Items().Invoking(s => s.UpdateAsync(item.Id, new ActionItemUpdateDto { Id = item.Id, MilestoneId = late.Id }, UserId, default))
            .Should().ThrowAsync<PlannedDatesOutsideException>().WithMessage($"*{late.MilestoneCode}*");
        await Items().Invoking(s => s.UpdateAsync(item.Id, new ActionItemUpdateDto { Id = item.Id, DueDate = Late }, UserId, default))
            .Should().ThrowAsync<PlannedDatesOutsideException>().WithMessage($"Planned end*{early.MilestoneCode}*");

        var moved = await Items().UpdateAsync(item.Id,
            new ActionItemUpdateDto { Id = item.Id, MilestoneId = late.Id, StartDate = Utc(2030, 6, 18), DueDate = Late }, UserId, default);
        moved.MilestoneId.Should().Be(late.Id);
    }

    [Fact]
    public async Task A_legacy_item_outside_its_milestone_stays_editable_and_keeps_its_dates()
    {
        var p = await AddProjectAsync(ProjectStatus.Active);
        var m = await AddMilestoneAsync(p.Id, Mid, MsEnd);
        var legacy = await AddItemAsync(p, m.Id, Start, Late);   // outside on both sides

        var edited = await Items().UpdateAsync(legacy.Id, new ActionItemUpdateDto { Id = legacy.Id, Title = "Still fine" }, UserId, default);

        edited.Title.Should().Be("Still fine");
        var stored = await ReloadItemAsync(legacy.Id);
        (stored.StartDate, stored.DueDate, stored.MilestoneId).Should().Be((Start, Late, m.Id));
    }

    [Fact]
    public async Task A_milestone_must_lie_within_the_project_and_a_legacy_one_stays_editable()
    {
        var p = await AddProjectAsync();
        await Milestones().Invoking(s => s.CreateAsync(p.Id, MilestoneDto(Start, Utc(2030, 7, 5)), default))
            .Should().ThrowAsync<PlannedDatesOutsideException>().WithMessage("Planned due date*after the project's planned end date*");

        var legacy = await AddMilestoneAsync(p.Id, Utc(2030, 5, 27), MsEnd, "Legacy");   // starts before the project
        (await Milestones().UpdateAsync(p.Id, legacy.Id, MilestonePut(legacy, name: "Renamed"), default)).Name.Should().Be("Renamed");
        (await Milestones().UpdateAsync(p.Id, legacy.Id, MilestonePut(legacy, due: Mid), default)).PlannedDueDate.Should().Be(Mid,
            "only a changed date is checked against the project");
        _db.ChangeTracker.Clear();
        var stored = await _db.Milestones.AsNoTracking().FirstAsync(x => x.Id == legacy.Id);
        await Milestones().Invoking(s => s.UpdateAsync(p.Id, legacy.Id, MilestonePut(stored, due: Utc(2030, 7, 5)), default))
            .Should().ThrowAsync<PlannedDatesOutsideException>();
    }

    [Fact]
    public async Task A_milestone_date_change_that_would_leave_items_outside_is_refused_naming_them()
    {
        var p = await AddProjectAsync();
        var m = await AddMilestoneAsync(p.Id, Start, End);
        var inside = await AddItemAsync(p, m.Id, Mid, MsEnd);
        var leftOut = await AddItemAsync(p, m.Id, Start, Late);

        await Milestones().Invoking(s => s.UpdateAsync(p.Id, m.Id, MilestonePut(m, start: Mid, due: MsEnd), default))
            .Should().ThrowAsync<PlannedDatesOutsideException>()
            .WithMessage($"These dates would leave 1 action item outside milestone {m.MilestoneCode}*{leftOut.ActionId}*");
        inside.Should().NotBeNull();
    }

    [Fact]
    public async Task A_project_date_change_that_would_leave_milestones_outside_is_refused_naming_them()
    {
        var p = await AddProjectAsync();
        var m = await AddMilestoneAsync(p.Id, Late, End, "Late");

        await Projects().Invoking(s => s.UpdateAsync(p.Id, ProjectPut(p, end: MsEnd), default))
            .Should().ThrowAsync<PlannedDatesOutsideException>()
            .WithMessage($"These dates would leave 1 milestone outside the project: {m.MilestoneCode}*");
    }

    [Fact]
    public async Task A_date_change_request_must_keep_the_item_inside_its_milestone()
    {
        var p = await AddProjectAsync(ProjectStatus.Active);
        var m = await AddMilestoneAsync(p.Id, Start, MsEnd);
        var item = await AddItemAsync(p, m.Id, Start, Mid);

        await Workflow().Invoking(w => w.CreateDateChangeRequestAsync(
                new CreateDateChangeRequestDto { ActionItemId = item.Id, NewStartDate = Start, NewDueDate = Late, Reason = "r" }, UserId))
            .Should().ThrowAsync<PlannedDatesOutsideException>().WithMessage($"Requested planned end*{m.MilestoneCode}*");
        (await Workflow().CreateDateChangeRequestAsync(
                new CreateDateChangeRequestDto { ActionItemId = item.Id, NewStartDate = Start, NewDueDate = MsEnd, Reason = "r" }, UserId))
            .Status.Should().Be("Pending");
    }

    // ── D7: a milestone that holds items ──────────────────────────────────────

    [Fact]
    public async Task A_milestone_that_still_holds_live_items_is_not_deleted_and_names_them()
    {
        var p = await AddProjectAsync(ProjectStatus.Active);
        var m = await AddMilestoneAsync(p.Id, Start, MsEnd);
        var item = await AddItemAsync(p, m.Id, Start, MsEnd);

        await Milestones().Invoking(s => s.DeleteAsync(p.Id, m.Id, default))
            .Should().ThrowAsync<MilestoneHasItemsException>().WithMessage($"*still holds 1 action item: {item.ActionId}*");
        (await Milestones().GetByProjectAsync(p.Id, default)).Single().CanDelete.Should().BeFalse();

        await Items().DeleteAsync(item.Id, default);
        (await Milestones().GetByProjectAsync(p.Id, default)).Single().CanDelete.Should().BeTrue();
        await Milestones().DeleteAsync(p.Id, m.Id, default);
    }

    // ── Rule 6: the conflicts report ──────────────────────────────────────────

    [Fact]
    public async Task The_date_conflicts_report_lists_legacy_conflicts_and_changes_nothing()
    {
        var p = await AddProjectAsync(ProjectStatus.Active);
        var outsideProject = await AddMilestoneAsync(p.Id, Utc(2030, 5, 27), MsEnd, "Too early");
        var m = await AddMilestoneAsync(p.Id, Mid, MsEnd, "Fine");
        var outsideMilestone = await AddItemAsync(p, m.Id, null, Late);
        var inside = await AddItemAsync(p, m.Id, Mid, MsEnd);
        var noMilestone = await AddItemAsync(p, null, Start, Mid);
        var before = await _db.ActionItems.AsNoTracking().Where(a => a.ProjectId == p.Id)
            .Select(a => new { a.Id, a.StartDate, a.DueDate, a.MilestoneId }).OrderBy(a => a.Id).ToListAsync();

        var report = (await Projects().GetDateConflictsAsync(p.Id, default))!;

        report.PlannedDatesFrozen.Should().BeFalse("P-4b: a manager of an open project can fix them");
        report.MilestonesOutsideProject.Should().ContainSingle().Which.MilestoneId.Should().Be(outsideProject.Id);
        report.MilestonesOutsideProject[0].StartsBeforeProject.Should().BeTrue();
        report.ItemsOutsideMilestone.Should().ContainSingle().Which.ActionItemId.Should().Be(outsideMilestone.Id);
        report.ItemsOutsideMilestone[0].EndAfterMilestone.Should().BeTrue();
        report.ItemsWithoutMilestone.Should().ContainSingle().Which.ActionItemId.Should().Be(noMilestone.Id);
        report.ConflictCount.Should().Be(2);
        inside.Should().NotBeNull();

        _db.ChangeTracker.Clear();
        var after = await _db.ActionItems.AsNoTracking().Where(a => a.ProjectId == p.Id)
            .Select(a => new { a.Id, a.StartDate, a.DueDate, a.MilestoneId }).OrderBy(a => a.Id).ToListAsync();
        after.Should().BeEquivalentTo(before, o => o.WithStrictOrdering());
        (await GeneralMilestonesAsync(p.Id)).Should().BeEmpty("the report creates nothing");
        (await Projects().GetDateConflictsAsync(Guid.NewGuid(), default)).Should().BeNull();
    }

    // ── Pure rules ────────────────────────────────────────────────────────────

    [Fact]
    public void The_open_statuses_and_the_carve_outs()
    {
        Enum.GetValues<ProjectStatus>().Where(ProjectContentRules.IsOpen)
            .Should().BeEquivalentTo(new[] { ProjectStatus.Draft, ProjectStatus.Active, ProjectStatus.OnHold });
        ProjectContentRules.ClosedReason(ProjectStatus.Active).Should().BeNull();
        ProjectContentRules.ClosedReason(ProjectStatus.PendingApproval).Should().Contain("waiting for approval");

        ProjectContentRules.AllowsClosing(ProjectStatus.Cancelled, ActionStatus.Overdue, ActionStatus.Deferred).Should().BeTrue();
        ProjectContentRules.AllowsClosing(ProjectStatus.Cancelled, ActionStatus.ToDo, ActionStatus.InProgress).Should().BeFalse();
        ProjectContentRules.AllowsClosing(ProjectStatus.Completed, ActionStatus.ToDo, ActionStatus.Done).Should().BeFalse();
        ProjectContentRules.AllowsItemEdit(ProjectStatus.Cancelled, ActionStatus.Done).Should().BeFalse();
        ProjectContentRules.PlannedDatesEditable(ProjectStatus.Draft, managesProject: false).Should().BeTrue();
        ProjectContentRules.PlannedDatesEditable(ProjectStatus.PendingApproval, managesProject: true).Should().BeFalse();
    }

    [Fact]
    public void An_unchanged_full_payload_changes_nothing_beyond_the_status()
    {
        var item = new ActionItem
        {
            Title = "Item ", Description = null!, WorkspaceId = Guid.NewGuid(), ProjectId = Guid.NewGuid(), MilestoneId = Guid.NewGuid(),
            Priority = ActionPriority.High, StartDate = Start, DueDate = MsEnd, Status = ActionStatus.ToDo,
        };
        var dto = new ActionItemUpdateDto
        {
            Title = "Item", Description = "", AssigneeIds = new List<string> { "A" }, Priority = ActionPriority.High,
            StartDate = Start.AddHours(4), DueDate = MsEnd, Status = ActionStatus.Done, Progress = 100,
        };
        ActionItemEditScope.ChangesBeyondStatus(item, new[] { "a" }, dto).Should().BeFalse();
        ActionItemEditScope.AllowedOnClosedProject(item, new[] { "a" }, dto, ProjectStatus.Cancelled).Should().BeTrue();
        ActionItemEditScope.AllowedOnClosedProject(item, new[] { "a" }, dto, ProjectStatus.Completed).Should().BeFalse();

        dto.Priority = ActionPriority.Low;
        ActionItemEditScope.ChangesBeyondStatus(item, new[] { "a" }, dto).Should().BeTrue();
    }

    [Fact]
    public void Widening_holds_the_item_and_never_narrows()
    {
        PlannedDateRules.WidenToHold(Mid, MsEnd, Start, Late).Should().Be((Start, Late));
        PlannedDateRules.WidenToHold(Start, Late, Mid, MsEnd).Should().BeNull();
        PlannedDateRules.WidenToHold(Mid, MsEnd, null, Late).Should().Be((Mid, Late));
    }
}
