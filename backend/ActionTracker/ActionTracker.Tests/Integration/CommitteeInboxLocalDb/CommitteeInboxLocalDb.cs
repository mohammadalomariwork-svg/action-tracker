using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;
using static ActionTracker.Tests.Integration.ChatbotViews.ChatbotViewsDb;

namespace ActionTracker.Tests.Integration.CommitteeInboxLocalDb;

/// <summary>
/// WO-2026-15 HK-2 — throwaway LocalDB databases for CM-1's committee inbox on SQL Server, as RV-1's chatbot view
/// tests do (<see cref="ChatbotViews.ChatbotViewsDb"/>: compatibility level 130 as ActionsCenter, AUTO_CLOSE off,
/// dropped afterwards; never the configured connection string). Needs SQL Server Express LocalDB
/// (<c>MSSQLLocalDB</c>) on the machine running the tests.
/// </summary>
internal static class CommitteeInboxDb
{
    /// <summary>Seconds a command may take: the tests share LocalDB with whatever else runs on the machine.</summary>
    private const int Timeout = 180;

    public sealed class User(string? id) : ICurrentUserService { public string? UserId { get; } = id; }

    private static string Cs(string database) =>
        $@"Server=(localdb)\MSSQLLocalDB;Database={database};Trusted_Connection=True;TrustServerCertificate=True";

    public static AppDbContext Context(string cs, string? userId = "u-hk2") =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(cs, o => o.CommandTimeout(Timeout)).Options, new User(userId));

    public static async Task<string> CreateAsync(string label)
    {
        var name = $"AT_CM1_{label}_{Guid.NewGuid():N}"[..40];
        await using var master = new SqlConnection(Cs("master"));
        await master.OpenAsync();
        await ExecAsync(master, $"CREATE DATABASE [{name}] COLLATE SQL_Latin1_General_CP1_CI_AS");
        await ExecAsync(master, $"ALTER DATABASE [{name}] SET COMPATIBILITY_LEVEL = 130");
        // LocalDB creates databases with AUTO_CLOSE ON: one closed pool would restart the database.
        await ExecAsync(master, $"ALTER DATABASE [{name}] SET AUTO_CLOSE OFF");
        return Cs(name);
    }

    /// <summary>
    /// The committees system's table as it stands in ActionsCenter (read from INFORMATION_SCHEMA and sys.indexes on
    /// 2026-12-10): all 24 columns with their types, nullability, identity and defaults, the primary key, the unique
    /// <c>ActionId</c> and their index. No foreign keys, check constraints or triggers there either. CM-1 maps 18 of
    /// the columns; <c>EmployeeNumber</c>, <c>CommitteeId</c>, <c>MeetingId</c>, <c>StatusCode</c>,
    /// <c>RelatedDiscussionItem</c> and <c>ActionCreatedDate</c> are theirs alone.
    /// </summary>
    public const string TheirTable = @"
CREATE TABLE dbo.CMT_ActionsInbox (
    InboxId int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CMT_ActionsInbox PRIMARY KEY,
    ActionId int NOT NULL,
    UserEmail nvarchar(256) NOT NULL,
    EmpNo nvarchar(50) NULL,
    EmployeeNumber nvarchar(50) NULL,
    CommitteeId int NOT NULL,
    CommitteeCode nvarchar(50) NOT NULL,
    CommitteeName nvarchar(256) NOT NULL,
    MeetingId int NOT NULL,
    MeetingNumber nvarchar(50) NULL,
    MeetingDate date NOT NULL,
    ActionNumber nvarchar(50) NULL,
    ActionDescription nvarchar(max) NOT NULL,
    ActionOwner nvarchar(256) NULL,
    DueDate date NULL,
    StatusCode int NULL,
    StatusName nvarchar(50) NULL,
    Priority nvarchar(50) NULL,
    RelatedDiscussionItem nvarchar(50) NULL,
    Notes nvarchar(max) NULL,
    ActionCreatedDate datetime2 NULL,
    SentDate datetime2 NOT NULL CONSTRAINT DF_CMT_ActionsInbox_SentDate DEFAULT (sysdatetime()),
    IsRead bit NOT NULL CONSTRAINT DF_CMT_ActionsInbox_IsRead DEFAULT ((0)),
    ReadDate datetime2 NULL,
    CONSTRAINT UQ_CMT_ActionsInbox_KubeeActionId UNIQUE (ActionId));
CREATE INDEX IX_CMT_ActionsInbox_UserEmail_IsRead ON dbo.CMT_ActionsInbox (UserEmail, IsRead);";

    /// <summary>
    /// A table of the tests' own: the stand-in "action item" a fake create writes through the same context, so a
    /// test sees whether the create's write and the inbox row's claim are committed or rolled back together.
    /// </summary>
    public const string CreatedItemsTable =
        "CREATE TABLE dbo.Hk2CreatedItems (Id uniqueidentifier NOT NULL PRIMARY KEY, InboxId int NOT NULL);";

    private static int _nextActionId = 15_100;

    /// <summary>Inserts one row as the committees system pushes it (their defaults for SentDate and IsRead); returns its InboxId.</summary>
    public static async Task<int> InsertRowAsync(SqlConnection c, string? notes = null, bool isRead = false)
    {
        await using var cmd = new SqlCommand(@"
INSERT INTO dbo.CMT_ActionsInbox
    (ActionId, UserEmail, EmpNo, EmployeeNumber, CommitteeId, CommitteeCode, CommitteeName, MeetingId, MeetingNumber,
     MeetingDate, ActionNumber, ActionDescription, ActionOwner, DueDate, StatusCode, StatusName, Priority,
     RelatedDiscussionItem, Notes, ActionCreatedDate, IsRead)
OUTPUT INSERTED.InboxId
VALUES (@actionId, N'checker@example.test', N'100001', N'KU000001', -15000, N'TEST-CM', N'TEST committee', -15000, N'T1',
        '2026-12-07', N'1', N'Review the plan' + NCHAR(13) + NCHAR(10) + N'and report back.', N'Checker', '2026-12-20', 1,
        N'Open', N'High', N'Item 4', @notes, '2026-12-07T10:00:00', @isRead);", c) { CommandTimeout = Timeout };
        cmd.Parameters.AddWithValue("@actionId", Interlocked.Increment(ref _nextActionId));
        cmd.Parameters.Add(new SqlParameter("@notes", System.Data.SqlDbType.NVarChar, -1) { Value = (object?)notes ?? DBNull.Value });
        cmd.Parameters.AddWithValue("@isRead", isRead);
        return (int)(await cmd.ExecuteScalarAsync())!;
    }

    /// <summary>Every column of one row, name → value.</summary>
    public static async Task<Dictionary<string, object?>> RowAsync(SqlConnection c, int inboxId) =>
        (await RowsAsync(c, $"SELECT * FROM dbo.CMT_ActionsInbox WHERE InboxId = {inboxId}")).Single();

    /// <summary>The row without the three columns KUMMAND Center may write.</summary>
    public static Dictionary<string, object?> TheirColumns(Dictionary<string, object?> row) =>
        row.Where(kv => kv.Key is not ("IsRead" or "ReadDate" or "Notes")).ToDictionary(kv => kv.Key, kv => kv.Value);

    public static async Task<DateTime> ServerNowAsync(SqlConnection c) => (DateTime)(await ScalarAsync(c, "SELECT SYSDATETIME()"))!;
}

/// <summary>One LocalDB database for <see cref="CommitteeInboxLocalDbTests"/>: their table and the tests' created-items table.</summary>
public sealed class CommitteeInboxLocalDbWorld : IAsyncLifetime
{
    public string Cs { get; private set; } = "";

    public async Task InitializeAsync()
    {
        Cs = await CommitteeInboxDb.CreateAsync("Inbox");
        await using var c = await OpenAsync(Cs);
        await ExecAsync(c, CommitteeInboxDb.TheirTable);
        await ExecAsync(c, CommitteeInboxDb.CreatedItemsTable);
    }

    public Task DisposeAsync() => DropAsync(Cs);
}
