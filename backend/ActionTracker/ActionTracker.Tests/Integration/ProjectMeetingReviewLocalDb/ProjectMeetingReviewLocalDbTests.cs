using ActionTracker.API.Controllers;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.ProjectMeetings;
using ActionTracker.Application.Features.ProjectMeetings.DTOs;
using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using ActionTracker.Application.Features.ProjectMeetings.Services;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Tags;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static ActionTracker.Tests.Integration.ChatbotViews.ChatbotViewsDb;

namespace ActionTracker.Tests.Integration.ProjectMeetingReviewLocalDb;

/// <summary>
/// One LocalDB database (compatibility level 130 as ActionsCenter, AUTO_CLOSE off, every migration applied,
/// dropped afterwards; never the configured connection string) for <see cref="ProjectMeetingReviewLocalDbTests"/>:
/// two users, a public workspace and a Draft project led by the first, a stand-in for the HR copy
/// <c>ku_employee_info</c> (kept out of the migrations) and the tests' own created-items table. Needs SQL Server
/// Express LocalDB (<c>MSSQLLocalDB</c>).
/// </summary>
public sealed class ProjectMeetingReviewLocalDbWorld : IAsyncLifetime
{
    public const string Me = "u-mm3-me";
    public const string Other = "u-mm3-other";
    public const string OtherEmail = "mm3.other@example.test";
    public string Cs { get; private set; } = "";
    public Guid WorkspaceId { get; } = Guid.NewGuid();
    public Guid ProjectId { get; } = Guid.NewGuid();

    private static string Server(string database) =>
        $@"Server=(localdb)\MSSQLLocalDB;Database={database};Trusted_Connection=True;TrustServerCertificate=True";

    public async Task InitializeAsync()
    {
        var name = $"AT_MM3_{Guid.NewGuid():N}"[..36];
        await using (var master = new SqlConnection(Server("master")))
        {
            await master.OpenAsync();
            await ExecAsync(master, $"CREATE DATABASE [{name}] COLLATE SQL_Latin1_General_CP1_CI_AS");
            await ExecAsync(master, $"ALTER DATABASE [{name}] SET COMPATIBILITY_LEVEL = 130");
            await ExecAsync(master, $"ALTER DATABASE [{name}] SET AUTO_CLOSE OFF");
        }
        Cs = Server(name);
        await MigrateAsync(Cs);

        await using (var c = await OpenAsync(Cs))
        {
            await ExecAsync(c, @"
CREATE TABLE dbo.ku_employee_info (
    EmpNo nvarchar(255) NULL, EmployeeName nvarchar(4000) NULL, EmployeeArabicName nvarchar(4000) NULL,
    FirstName nvarchar(255) NULL, LastName nvarchar(255) NULL, EmailAddress nvarchar(255) NULL);
INSERT INTO dbo.ku_employee_info (EmpNo, EmployeeName, EmployeeArabicName, FirstName, LastName, EmailAddress)
VALUES (N'7001', N'Khalid Rashid Al Mazrouei', N'خالد راشد المزروعي', N'Khalid', N'Al Mazrouei', N' MM3.Other@Example.test ');
CREATE TABLE dbo.Mm3CreatedItems (Id uniqueidentifier NOT NULL PRIMARY KEY, RowId uniqueidentifier NOT NULL);");
        }

        await using var db = Context(Cs);
        foreach (var (id, email, first) in new[] { (Me, "mm3.me@example.test", "Ahmed"), (Other, OtherEmail, "Khalid") })
            db.Users.Add(new ApplicationUser
            {
                Id = id, UserName = email, NormalizedUserName = email.ToUpperInvariant(), Email = email,
                NormalizedEmail = email.ToUpperInvariant(), FirstName = first, LastName = "Test", IsActive = true,
                LoginProvider = "Local", CreatedAt = DateTime.UtcNow, CreatedBy = "mm3-localdb", SecurityStamp = Guid.NewGuid().ToString(),
            });
        db.Workspaces.Add(new Workspace { Id = WorkspaceId, Title = "MM-3 LocalDB", OrganizationUnit = "Test", CreatedAt = DateTime.UtcNow });
        db.Projects.Add(new Project
        {
            Id = ProjectId, ProjectCode = "PRJ-MM3-1", Name = "MM-3 LocalDB", WorkspaceId = WorkspaceId,
            ProjectType = ProjectType.Operational, Status = ProjectStatus.Draft, Priority = ActionPriority.Medium,
            ProjectManagerUserId = Me, PlannedStartDate = new DateTime(2030, 6, 3), PlannedEndDate = new DateTime(2030, 6, 28),
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => DropAsync(Cs);

    /// <summary>A context of the signed-in <paramref name="userId"/>.</summary>
    public AppDbContext As(string? userId = Me) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(Cs, o => o.CommandTimeout(180)).Options, new User(userId));

    private sealed class User(string? id) : ICurrentUserService { public string? UserId { get; } = id; }
}

/// <summary>
/// WO-2026-14 MM-3 on SQL Server — what the InMemory host cannot show:
/// <list type="number">
/// <item><b>One transaction per row</b> — the row's claim (its state, a concurrency token), the create's own writes
/// and the row link commit together; a refused create rolls the claim and the create's writes back, and the row
/// keeps its reason.</item>
/// <item><b>Twice at once</b> — two converts of one row create one item: the second waits on the first's row lock and
/// then finds the row created (read committed), or its claim finds nothing to update (read committed snapshot).</item>
/// <item><b>The HR names</b> — the owner matcher reads the HR copy's English and Arabic names by e-mail; without the
/// HR copy the review still answers.</item>
/// </list>
/// </summary>
public class ProjectMeetingReviewLocalDbTests : IClassFixture<ProjectMeetingReviewLocalDbWorld>
{
    private readonly ProjectMeetingReviewLocalDbWorld _world;

    public ProjectMeetingReviewLocalDbTests(ProjectMeetingReviewLocalDbWorld world) => _world = world;

    // ── Plumbing ─────────────────────────────────────────────────────────────

    /// <summary>
    /// A stand-in for <see cref="IActionItemService.CreateAsync"/>: writes its "item" through the same context — so it
    /// takes part in the row's transaction exactly as the real create's SaveChanges does — then answers or refuses.
    /// </summary>
    private sealed class FakeCreate(AppDbContext db, Guid rowId)
    {
        public int Calls;
        public bool Refuse;
        public Exception? Throw;
        public Func<Task>? Before;

        public async Task<ActionItemResponseDto> CreateAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            if (Before is not null) await Before();
            var id = Guid.NewGuid();
            await db.Database.ExecuteSqlRawAsync("INSERT INTO dbo.Mm3CreatedItems (Id, RowId) VALUES ({0}, {1})", new object[] { id, rowId }, ct);
            if (Refuse) throw new ArgumentException("Planned end 2030-06-08 is not a working day.");
            if (Throw is not null) throw Throw;
            return new ActionItemResponseDto { Id = id, ActionId = "ACT-901" };
        }
    }

    private (ProjectMeetingReviewService Service, FakeCreate Create) Service(AppDbContext db, Guid rowId)
    {
        var create = new FakeCreate(db, rowId);
        var items = new Mock<IActionItemService>(MockBehavior.Strict);
        items.Setup(s => s.CreateAsync(It.IsAny<ActionItemCreateDto>(), ProjectMeetingReviewLocalDbWorld.Me, It.IsAny<CancellationToken>()))
            .Returns((ActionItemCreateDto _, string _, CancellationToken ct) => create.CreateAsync(ct));
        var people = new Mock<IProjectPeopleService>();
        people.Setup(p => p.GetAssignableUsersAsync(_world.ProjectId)).ReturnsAsync(() => new List<AssignableUserDto>
        {
            new() { UserId = ProjectMeetingReviewLocalDbWorld.Me, UserName = "Ahmed Test", Email = "mm3.me@example.test" },
            new() { UserId = ProjectMeetingReviewLocalDbWorld.Other, UserName = "Khalid Test", Email = ProjectMeetingReviewLocalDbWorld.OtherEmail },
        });
        var service = new ProjectMeetingReviewService(
            db, items.Object, Mock.Of<IWorkCalendarService>(), people.Object, NullLogger<ProjectMeetingReviewService>.Instance);
        return (service, create);
    }

    private static readonly MeetingConvertHooks Hooks = new(
        Validate: _ => null,
        RefusalOf: ex => new MeetingConvertRefusal(400, ex.Message),
        HoldsActionItemsCreate: true);

    private async Task<(Guid Meeting, Guid Row)> MeetingAsync(string? owner = null, string? extraRowOwner = null)
    {
        await using var db = _world.As(null);
        var meeting = new ProjectMeeting
        {
            Id = Guid.NewGuid(), ProjectId = _world.ProjectId, Title = "Steering committee", MeetingNumber = "7/2026",
            MeetingDate = new DateOnly(2025, 11, 24), Status = ProjectMeetingStatus.ReadyForReview, FileSha256 = Guid.NewGuid().ToString("N"),
            PromptVersion = "committee-sample-2026-12", UploadedByUserId = ProjectMeetingReviewLocalDbWorld.Me, ReadyAt = DateTime.UtcNow,
        };
        var row = new ProjectMeetingAction
        {
            Id = Guid.NewGuid(), MeetingId = meeting.Id, SortOrder = 1, ExtractedDescription = "Review the plan", ExtractedOwner = owner,
            Title = "Review the plan", Description = "Review the plan", PlannedEnd = new DateOnly(2030, 6, 28),
            AssigneeIdsJson = $"[\"{ProjectMeetingReviewLocalDbWorld.Other}\"]",
        };
        meeting.Actions.Add(row);
        if (extraRowOwner is not null)
            meeting.Actions.Add(new ProjectMeetingAction { Id = Guid.NewGuid(), MeetingId = meeting.Id, SortOrder = 2, Title = "x", ExtractedOwner = extraRowOwner });
        db.ProjectMeetings.Add(meeting);
        await db.SaveChangesAsync();
        return (meeting.Id, row.Id);
    }

    private async Task<Dictionary<string, object?>> RowAsync(SqlConnection c, Guid rowId) =>
        (await RowsAsync(c, $"SELECT State, CreatedActionItemId, CreatedItemAt, LastError FROM dbo.ProjectMeetingActions WHERE Id = '{rowId}'")).Single();

    private static async Task<int> CreatedItemsAsync(SqlConnection c, Guid rowId) =>
        (int)(await ScalarAsync(c, $"SELECT COUNT(*) FROM dbo.Mm3CreatedItems WHERE RowId = '{rowId}'"))!;

    // ── 1: one transaction per row ───────────────────────────────────────────

    [Fact]
    public async Task Converting_a_row_commits_its_claim_the_create_s_writes_and_the_link_together()
    {
        var (meeting, rowId) = await MeetingAsync();
        await using var db = _world.As();
        var (service, create) = Service(db, rowId);

        var result = await service.ConvertAsync(_world.ProjectId, meeting, new MeetingConvertRequestDto { ActionIds = new() { rowId } }, Hooks);

        await using var c = await OpenAsync(_world.Cs);
        var created = result.Results.Single();
        (created.Outcome, created.AlreadyCreated).Should().Be(("created", false));
        create.Calls.Should().Be(1);
        (await CreatedItemsAsync(c, rowId)).Should().Be(1);
        var row = await RowAsync(c, rowId);
        ((int)row["State"]!, (Guid?)row["CreatedActionItemId"], row["LastError"]).Should().Be(((int)ProjectMeetingActionState.Created, created.ActionItemId, null));
        row["CreatedItemAt"].Should().NotBeNull();
        ((int)(await ScalarAsync(c, $"SELECT Status FROM dbo.ProjectMeetings WHERE Id = '{meeting}'"))!).Should().Be((int)ProjectMeetingStatus.Completed);
    }

    [Fact]
    public async Task A_refused_create_rolls_back_the_claim_and_the_create_s_writes_and_the_row_keeps_the_reason()
    {
        var (meeting, rowId) = await MeetingAsync();
        await using var db = _world.As();
        var (service, create) = Service(db, rowId);
        create.Refuse = true;

        var result = await service.ConvertAsync(_world.ProjectId, meeting, new MeetingConvertRequestDto { ActionIds = new() { rowId } }, Hooks);

        await using var c = await OpenAsync(_world.Cs);
        var refused = result.Results.Single();
        (refused.Outcome, refused.Status, refused.Message).Should().Be(("refused", 400, "Planned end 2030-06-08 is not a working day."));
        create.Calls.Should().Be(1);
        (await CreatedItemsAsync(c, rowId)).Should().Be(0, "the create's own write is rolled back with the claim");
        var row = await RowAsync(c, rowId);
        ((int)row["State"]!, row["CreatedActionItemId"], row["CreatedItemAt"], row["LastError"])
            .Should().Be(((int)ProjectMeetingActionState.Proposed, null, null, "Planned end 2030-06-08 is not a working day."));
        ((int)(await ScalarAsync(c, $"SELECT Status FROM dbo.ProjectMeetings WHERE Id = '{meeting}'"))!).Should().Be((int)ProjectMeetingStatus.ReadyForReview);

        // The row can be created later, once.
        create.Refuse = false;
        (await service.ConvertAsync(_world.ProjectId, meeting, new MeetingConvertRequestDto { ActionIds = new() { rowId } }, Hooks))
            .Results.Single().Outcome.Should().Be("created");
        (await CreatedItemsAsync(c, rowId)).Should().Be(1);
        (await RowAsync(c, rowId))["LastError"].Should().BeNull();
    }

    /// <summary>
    /// Whatever the create throws, the row's refusal is what the web create route answers for it — through the
    /// controller's own mapping (<see cref="ActionItemCreateRefusals.Of"/>, Production): its status, and its message
    /// only where the web route shows one (a user-facing refusal), else the middleware's title.
    /// </summary>
    [Theory]
    [InlineData("denied", 403, "Only the project's managers can add items to it.")]
    [InlineData("closed", 409, "This project is Completed: its items cannot be changed.")]
    [InlineData("invalid", 422, "Unprocessable Entity")]
    [InlineData("tags", 503, TagsUnavailableException.DefaultMessage)]
    [InlineData("unexpected", 500, "Internal Server Error")]
    public async Task A_create_failure_is_refused_with_the_web_route_s_status_and_message(string failure, int status, string message)
    {
        var (meeting, rowId) = await MeetingAsync();
        await using var db = _world.As();
        var (service, create) = Service(db, rowId);
        create.Throw = failure switch
        {
            "denied"  => new ProjectAccessDeniedException("Only the project's managers can add items to it."),
            "closed"  => new ProjectClosedForChangesException("This project is Completed: its items cannot be changed."),
            "invalid" => new InvalidOperationException("internal detail that stays on the server"),
            "tags"    => new TagsUnavailableException(),
            _         => new Exception("internal detail that stays on the server"),
        };
        var webHooks = new MeetingConvertHooks(
            Validate: _ => null, RefusalOf: ex => ActionItemCreateRefusals.Of(ex, isProduction: true), HoldsActionItemsCreate: true);

        var result = await service.ConvertAsync(_world.ProjectId, meeting, new MeetingConvertRequestDto { ActionIds = new() { rowId } }, webHooks);

        var refused = result.Results.Single();
        (refused.Outcome, refused.Status, refused.Message).Should().Be(("refused", status, message));
        await using var c = await OpenAsync(_world.Cs);
        (await CreatedItemsAsync(c, rowId)).Should().Be(0);
        var row = await RowAsync(c, rowId);
        ((int)row["State"]!, row["CreatedActionItemId"], row["LastError"]).Should().Be(((int)ProjectMeetingActionState.Proposed, null, message));
    }

    // ── 2: twice at once ─────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Two_converts_of_one_row_at_once_create_one_item(bool readCommittedSnapshot)
    {
        if (readCommittedSnapshot) await SnapshotAsync(true);
        try
        {
            var (meeting, rowId) = await MeetingAsync();
            await using var dbA = _world.As();
            await using var dbB = _world.As();
            var (a, createA) = Service(dbA, rowId);
            var (b, createB) = Service(dbB, rowId);

            var inCreate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            createA.Before = async () => { inCreate.SetResult(); await release.Task; };
            var body = new MeetingConvertRequestDto { ActionIds = new() { rowId } };

            var first = Task.Run(() => a.ConvertAsync(_world.ProjectId, meeting, body, Hooks));
            await inCreate.Task.WaitAsync(TimeSpan.FromSeconds(60));          // A has claimed the row and holds its lock

            var second = Task.Run(() => b.ConvertAsync(_world.ProjectId, meeting, body, Hooks));
            await using var c = await OpenAsync(_world.Cs);
            (await BlockedRequestSeenAsync(c, TimeSpan.FromSeconds(30))).Should().BeTrue("the second waits on the first one's row lock");
            second.IsCompleted.Should().BeFalse();

            release.SetResult();
            var one = (await first).Results.Single();
            var two = (await second).Results.Single();

            (one.Outcome, one.AlreadyCreated).Should().Be(("created", false));
            (two.Outcome, two.AlreadyCreated, two.ActionItemId).Should().Be(("created", true, one.ActionItemId));
            (createA.Calls, createB.Calls).Should().Be((1, 0));
            (await CreatedItemsAsync(c, rowId)).Should().Be(1);
            ((Guid?)(await RowAsync(c, rowId))["CreatedActionItemId"]).Should().Be(one.ActionItemId);
        }
        finally
        {
            if (readCommittedSnapshot) await SnapshotAsync(false);
        }
    }

    private async Task SnapshotAsync(bool on)
    {
        SqlConnection.ClearAllPools();
        var name = new SqlConnectionStringBuilder(_world.Cs).InitialCatalog;
        var master = new SqlConnectionStringBuilder(_world.Cs) { InitialCatalog = "master" }.ConnectionString;
        await using var c = await OpenAsync(master);
        await ExecAsync(c, $"ALTER DATABASE [{name}] SET READ_COMMITTED_SNAPSHOT {(on ? "ON" : "OFF")} WITH ROLLBACK IMMEDIATE");
        SqlConnection.ClearAllPools();
        await using var check = await OpenAsync(_world.Cs);
        ((bool)(await ScalarAsync(check, "SELECT is_read_committed_snapshot_on FROM sys.databases WHERE database_id = DB_ID()"))!).Should().Be(on);
    }

    /// <summary>True once a request in this database waits on another session (the first claim's row lock).</summary>
    private static async Task<bool> BlockedRequestSeenAsync(SqlConnection c, TimeSpan within)
    {
        var until = DateTime.UtcNow + within;
        while (DateTime.UtcNow < until)
        {
            var blocked = (int)(await ScalarAsync(c,
                "SELECT COUNT(*) FROM sys.dm_exec_requests WHERE blocking_session_id <> 0 AND database_id = DB_ID()"))!;
            if (blocked > 0) return true;
            await Task.Delay(100);
        }
        return false;
    }

    // ── 3: the HR names ──────────────────────────────────────────────────────

    [Fact]
    public async Task The_owner_matcher_reads_the_HR_copy_s_English_and_Arabic_names_and_the_review_answers_without_it()
    {
        var (meeting, _) = await MeetingAsync(owner: "د. خالد راشد المزروعي", extraRowOwner: "Eng. Khalid Rashid Al-Mazrouei");
        await using (var db = _world.As())
        {
            var review = await Service(db, Guid.Empty).Service.GetReviewAsync(_world.ProjectId, meeting, holdsActionItemsCreate: true);
            foreach (var action in review.Actions)
            {
                action.OwnerSuggestions.Single().Kind.Should().Be("match", action.ExtractedOwner);
                action.SuggestedAssigneeIds.Should().Equal(ProjectMeetingReviewLocalDbWorld.Other);
            }
        }

        await using var c = await OpenAsync(_world.Cs);
        await ExecAsync(c, "EXEC sp_rename N'dbo.ku_employee_info', N'ku_employee_info_off'");
        try
        {
            await using var db = _world.As();
            var review = await Service(db, Guid.Empty).Service.GetReviewAsync(_world.ProjectId, meeting, holdsActionItemsCreate: true);
            review.Actions.Should().HaveCount(2);
            review.Actions.Should().OnlyContain(a => a.OwnerSuggestions.Single().Kind == "none", "the account's names are all there is");
        }
        finally
        {
            await ExecAsync(c, "EXEC sp_rename N'dbo.ku_employee_info_off', N'ku_employee_info'");
        }
    }
}
