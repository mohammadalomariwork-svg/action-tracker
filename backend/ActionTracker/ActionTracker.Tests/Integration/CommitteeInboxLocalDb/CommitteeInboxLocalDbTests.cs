using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.CommitteeInbox;
using ActionTracker.Application.Features.CommitteeInbox.Interfaces;
using ActionTracker.Application.Features.CommitteeInbox.Services;
using ActionTracker.Application.Features.CreateTargets.Interfaces;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static ActionTracker.Tests.Integration.ChatbotViews.ChatbotViewsDb;
using static ActionTracker.Tests.Integration.CommitteeInboxLocalDb.CommitteeInboxDb;

namespace ActionTracker.Tests.Integration.CommitteeInboxLocalDb;

/// <summary>
/// WO-2026-15 HK-2 — CM-1's committee inbox on SQL Server (LocalDB at compatibility level 130), the three checks the
/// InMemory host cannot make and that ran only in CM-1's scratch run until now:
/// <list type="number">
/// <item><b>The claim's answer</b> — of the conditional UPDATE: a row that is no longer open is refused (409) and
/// nothing is created; two converts of one row at once create one item.</item>
/// <item><b>The transaction</b> — the claim, the create and the notes line commit together; a refused create rolls
/// the claim (and the create's own write) back and leaves their row exactly as it was.</item>
/// <item><b>The table check</b> — <see cref="CommitteeInboxSchemaState"/> on SQL Server: their table with every mapped
/// column is available, a missing table or column is not, re-checked once a minute.</item>
/// </list>
/// Also the writer's three statements as they run on the server: <c>ReadDate</c> = <c>SYSDATETIME()</c>, the line
/// after CRLF, earlier notes and their other columns untouched.
/// </summary>
public class CommitteeInboxLocalDbTests : IClassFixture<CommitteeInboxLocalDbWorld>
{
    private const string Me = "u-hk2";
    private readonly CommitteeInboxLocalDbWorld _world;

    public CommitteeInboxLocalDbTests(CommitteeInboxLocalDbWorld world) => _world = world;

    // ── Plumbing ─────────────────────────────────────────────────────────────

    /// <summary>
    /// A stand-in for <see cref="IActionItemService.CreateAsync"/>: writes its "item" through the same context — so it
    /// takes part in the conversion's transaction exactly as the real create's SaveChanges does — and then answers, or
    /// refuses like the web route (an <see cref="ArgumentException"/> is its 400).
    /// </summary>
    private sealed class FakeCreate
    {
        private readonly AppDbContext _db;
        private readonly int _inboxId;
        public int Calls;
        public bool Refuse;
        public Func<Task>? Before;

        public FakeCreate(AppDbContext db, int inboxId) { _db = db; _inboxId = inboxId; }

        public async Task<ActionItemResponseDto> CreateAsync(CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            if (Before is not null) await Before();
            var id = Guid.NewGuid();
            await _db.Database.ExecuteSqlRawAsync(
                "INSERT INTO dbo.Hk2CreatedItems (Id, InboxId) VALUES ({0}, {1})", new object[] { id, _inboxId }, ct);
            if (Refuse) throw new ArgumentException("Planned end must be a working day.");
            return new ActionItemResponseDto { Id = id, ActionId = "ACT-901" };
        }
    }

    private static (CommitteeInboxService Service, FakeCreate Create) Service(AppDbContext db, int inboxId)
    {
        var create = new FakeCreate(db, inboxId);
        var items = new Mock<IActionItemService>(MockBehavior.Strict);
        items.Setup(s => s.CreateAsync(It.IsAny<ActionItemCreateDto>(), Me, It.IsAny<CancellationToken>()))
            .Returns((ActionItemCreateDto _, string _, CancellationToken ct) => create.CreateAsync(ct));
        var service = new CommitteeInboxService(
            db,
            Mock.Of<ICreateTargetsService>(MockBehavior.Strict),
            items.Object,
            Mock.Of<IWorkCalendarService>(MockBehavior.Strict),
            new CommitteeInboxWriter(db),
            Mock.Of<ICommitteeInboxSchemaState>(MockBehavior.Strict),
            NullLogger<CommitteeInboxService>.Instance);
        return (service, create);
    }

    private static ActionItemCreateDto Body() => new() { Title = "Review the plan", DueDate = new DateTime(2026, 12, 21) };

    private async Task<int> CreatedItemsAsync(SqlConnection c, int inboxId) =>
        (int)(await ScalarAsync(c, $"SELECT COUNT(*) FROM dbo.Hk2CreatedItems WHERE InboxId = {inboxId}"))!;

    // ── 1 + 2: the claim, the create and the notes line in one transaction ──────────────────────────────────

    [Fact]
    public async Task Converting_an_open_row_commits_the_claim_the_item_and_the_line_together()
    {
        await using var c = await OpenAsync(_world.Cs);
        var id = await InsertRowAsync(c, notes: "Sent by the secretary.");
        var before = await RowAsync(c, id);
        var serverBefore = await ServerNowAsync(c);

        await using var db = Context(_world.Cs, Me);
        var (service, create) = Service(db, id);
        var result = await service.ConvertAsync(id, Body(), CancellationToken.None);

        var serverAfter = await ServerNowAsync(c);
        var after = await RowAsync(c, id);
        create.Calls.Should().Be(1);
        (await CreatedItemsAsync(c, id)).Should().Be(1, "the create's own write is committed with the claim");
        after["IsRead"].Should().Be(true);
        ((DateTime)after["ReadDate"]!).Should().BeOnOrAfter(serverBefore).And.BeOnOrBefore(serverAfter,
            "ReadDate is SYSDATETIME() — the server's clock, like their SentDate");
        var notes = (string)after["Notes"]!;
        notes.Should().StartWith("Sent by the secretary.\r\n" + CommitteeInboxRules.OriginMarker(result.ActionItem.Id) + "CODE=ACT-901;BY=" + Me + ";AT=");
        notes.Split("\r\n").Should().HaveCount(2, "one line appended after CRLF, their note kept");
        TheirColumns(after).Should().Equal(TheirColumns(before), "nothing but IsRead, ReadDate and Notes is written");
    }

    [Fact]
    public async Task A_refused_create_rolls_the_claim_back_and_leaves_their_row_exactly_as_it_was()
    {
        await using var c = await OpenAsync(_world.Cs);
        var id = await InsertRowAsync(c, notes: "Sent by the secretary.");
        var before = await RowAsync(c, id);

        await using (var db = Context(_world.Cs, Me))
        {
            var (service, create) = Service(db, id);
            create.Refuse = true;
            await FluentActions.Awaiting(() => service.ConvertAsync(id, Body(), CancellationToken.None))
                .Should().ThrowAsync<ArgumentException>().WithMessage("Planned end must be a working day.");
            create.Calls.Should().Be(1, "the claim succeeded, then the create refused");
        }

        (await RowAsync(c, id)).Should().Equal(before, "the claim is rolled back: unread, no ReadDate, the notes as they were");
        (await CreatedItemsAsync(c, id)).Should().Be(0, "the create's own write is rolled back with it");

        // Still open, so it can be converted after the refusal.
        await using var again = Context(_world.Cs, Me);
        var (retry, retried) = Service(again, id);
        await retry.ConvertAsync(id, Body(), CancellationToken.None);
        retried.Calls.Should().Be(1);
        (await CreatedItemsAsync(c, id)).Should().Be(1);
        (await RowAsync(c, id))["IsRead"].Should().Be(true);
    }

    // ── 1: the claim's answer ────────────────────────────────────────────────

    public static TheoryData<string, string?, bool> NotOpen => new()
    {
        { "read by the committees system", null, true },
        { "converted (read flag reset by their side)", "KUMMAND_ACTION_ID=00000000-0000-0000-0000-000000000001;CODE=ACT-1;BY=u;AT=2026-12-09T08:00:00Z", false },
        { "dismissed (read flag reset by their side)", "Earlier note.\r\nKUMMAND_DISMISSED;BY=u;AT=2026-12-09T08:00:00Z;REASON=", false },
    };

    [Theory]
    [MemberData(nameof(NotOpen))]
    public async Task A_row_that_is_not_open_is_refused_and_nothing_is_created(string what, string? notes, bool isRead)
    {
        await using var c = await OpenAsync(_world.Cs);
        var id = await InsertRowAsync(c, notes, isRead);
        var before = await RowAsync(c, id);

        await using var db = Context(_world.Cs, Me);
        var (service, create) = Service(db, id);
        await FluentActions.Awaiting(() => service.ConvertAsync(id, Body(), CancellationToken.None))
            .Should().ThrowAsync<CommitteeInboxHandledException>(what).WithMessage(CommitteeInboxRules.AlreadyHandled);

        create.Calls.Should().Be(0, $"a row {what} is not claimed, so no item is created");
        (await CreatedItemsAsync(c, id)).Should().Be(0);
        (await RowAsync(c, id)).Should().Equal(before);
    }

    [Fact]
    public async Task Converting_the_same_row_twice_creates_one_item()
    {
        await using var c = await OpenAsync(_world.Cs);
        var id = await InsertRowAsync(c);

        await using (var db = Context(_world.Cs, Me))
            await Service(db, id).Service.ConvertAsync(id, Body(), CancellationToken.None);
        var afterFirst = await RowAsync(c, id);

        await using var db2 = Context(_world.Cs, Me);
        var (second, create) = Service(db2, id);
        await FluentActions.Awaiting(() => second.ConvertAsync(id, Body(), CancellationToken.None))
            .Should().ThrowAsync<CommitteeInboxHandledException>();
        create.Calls.Should().Be(0);
        (await CreatedItemsAsync(c, id)).Should().Be(1);
        (await RowAsync(c, id)).Should().Equal(afterFirst, "the second convert writes nothing");
    }

    [Fact]
    public async Task Two_converts_of_one_row_at_once_create_one_item_the_second_waits_for_the_first_and_gets_409()
    {
        await using var c = await OpenAsync(_world.Cs);
        var id = await InsertRowAsync(c);

        await using var dbA = Context(_world.Cs, Me);
        await using var dbB = Context(_world.Cs, Me);
        var (a, createA) = Service(dbA, id);
        var (b, createB) = Service(dbB, id);

        var inCreate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        createA.Before = async () => { inCreate.SetResult(); await release.Task; };

        var first = Task.Run(() => a.ConvertAsync(id, Body(), CancellationToken.None));
        await inCreate.Task.WaitAsync(TimeSpan.FromSeconds(60));   // A has claimed the row and holds its lock

        var second = Task.Run(() => b.ConvertAsync(id, Body(), CancellationToken.None));
        (await BlockedRequestSeenAsync(c, TimeSpan.FromSeconds(30)))
            .Should().BeTrue("the second claim waits on the first one's row lock");
        second.IsCompleted.Should().BeFalse();

        release.SetResult();
        var converted = await first;
        await FluentActions.Awaiting(() => second).Should().ThrowAsync<CommitteeInboxHandledException>()
            .WithMessage(CommitteeInboxRules.AlreadyHandled);

        createA.Calls.Should().Be(1);
        createB.Calls.Should().Be(0, "the second claim found the row read once the first committed");
        (await CreatedItemsAsync(c, id)).Should().Be(1);
        var notes = (string)(await RowAsync(c, id))["Notes"]!;
        notes.Should().Be(notes.Split("\r\n").Single()).And.StartWith(CommitteeInboxRules.OriginMarker(converted.ActionItem.Id));
    }

    /// <summary>True once a request in this database waits on another session (the row lock of the first claim).</summary>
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

    // ── The writer's statements on the server ────────────────────────────────

    [Fact]
    public async Task The_writer_claims_once_dismisses_once_and_keeps_earlier_notes()
    {
        await using var c = await OpenAsync(_world.Cs);
        var claimed = await InsertRowAsync(c);
        var dismissed = await InsertRowAsync(c, notes: "Line one.\r\nLine two.");
        var emptyNotes = await InsertRowAsync(c, notes: "");
        var beforeDismiss = await RowAsync(c, dismissed);

        await using var db = Context(_world.Cs, Me);
        var writer = new CommitteeInboxWriter(db);

        (await writer.TryClaimAsync(claimed, CancellationToken.None)).Should().BeTrue();
        (await writer.TryClaimAsync(claimed, CancellationToken.None)).Should().BeFalse("a claimed row is read");
        (await writer.TryClaimAsync(-1, CancellationToken.None)).Should().BeFalse("no such row");
        (await RowAsync(c, claimed))["Notes"].Should().BeNull("the claim writes no line; the conversion appends it");

        var serverBefore = await ServerNowAsync(c);
        (await writer.TryDismissAsync(dismissed, "KUMMAND_DISMISSED;BY=u-hk2;AT=2026-12-10T18:00:00Z;REASON=Done", CancellationToken.None))
            .Should().BeTrue();
        (await writer.TryDismissAsync(dismissed, "KUMMAND_DISMISSED;BY=u-hk2;AT=2026-12-10T18:00:01Z;REASON=", CancellationToken.None))
            .Should().BeFalse("a dismissed row is not open");
        var row = await RowAsync(c, dismissed);
        row["IsRead"].Should().Be(true);
        ((DateTime)row["ReadDate"]!).Should().BeOnOrAfter(serverBefore);
        row["Notes"].Should().Be("Line one.\r\nLine two.\r\nKUMMAND_DISMISSED;BY=u-hk2;AT=2026-12-10T18:00:00Z;REASON=Done");
        TheirColumns(row).Should().Equal(TheirColumns(beforeDismiss));

        (await writer.TryDismissAsync(emptyNotes, "KUMMAND_DISMISSED;BY=u-hk2;AT=2026-12-10T18:00:02Z;REASON=", CancellationToken.None))
            .Should().BeTrue();
        (await RowAsync(c, emptyNotes))["Notes"].Should().Be("KUMMAND_DISMISSED;BY=u-hk2;AT=2026-12-10T18:00:02Z;REASON=",
            "empty notes get the line alone, no leading line break");

        var unclaimed = await InsertRowAsync(c);
        await FluentActions.Awaiting(() => writer.CompleteConversionAsync(unclaimed, "KUMMAND_ACTION_ID=x;", CancellationToken.None))
            .Should().ThrowAsync<InvalidOperationException>("the converted line is written only on a claimed row");
    }

    // ── 3: the table check on SQL Server ─────────────────────────────────────

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public async Task The_table_check_finds_their_table_and_every_mapped_column_and_rechecks_once_a_minute()
    {
        var cs = await CommitteeInboxDb.CreateAsync("Schema");
        try
        {
            await using var provider = new ServiceCollection()
                .AddSingleton<ICurrentUserService>(new User(null))
                .AddDbContext<AppDbContext>(o => o.UseSqlServer(cs))
                .BuildServiceProvider();
            var clock = new ManualClock();
            var state = new CommitteeInboxSchemaState(
                provider.GetRequiredService<IServiceScopeFactory>(), NullLogger<CommitteeInboxSchemaState>.Instance, clock);
            await using var c = await OpenAsync(cs);

            (await state.IsAvailableAsync()).Should().BeFalse("no table");

            await ExecAsync(c, TheirTable);
            (await state.IsAvailableAsync()).Should().BeFalse("the answer is kept for a minute");
            clock.Now += CommitteeInboxSchemaState.RecheckInterval;
            (await state.IsAvailableAsync()).Should().BeTrue("their table with every mapped column — and six of their own");

            await ExecAsync(c, "ALTER TABLE dbo.CMT_ActionsInbox DROP COLUMN Priority");
            (await state.IsAvailableAsync()).Should().BeTrue("still within the minute");
            clock.Now += CommitteeInboxSchemaState.RecheckInterval;
            (await state.IsAvailableAsync()).Should().BeFalse("a mapped column is missing");

            await ExecAsync(c, "ALTER TABLE dbo.CMT_ActionsInbox ADD Priority nvarchar(50) NULL");
            clock.Now += CommitteeInboxSchemaState.RecheckInterval;
            (await state.IsAvailableAsync()).Should().BeTrue("the column is back");

            await ExecAsync(c, "DROP TABLE dbo.CMT_ActionsInbox");
            clock.Now += CommitteeInboxSchemaState.RecheckInterval;
            (await state.IsAvailableAsync()).Should().BeFalse("their table went away");
        }
        finally
        {
            await DropAsync(cs);
        }
    }
}
