using System.Text;
using ActionTracker.API.Extensions;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace ActionTracker.Tools.DemoData;

/// <summary>
/// Creating and dropping the demo database, and the two tables of other systems the API reads
/// but never migrates. Every statement names the database checked by
/// <see cref="DemoEnvironment.IsDemoDatabaseName"/> just before it runs.
/// </summary>
public static class DemoDatabase
{
    /// <summary>
    /// The committees management system's table, exactly as HK-2's LocalDB tests create it
    /// (<c>CommitteeInboxDb.TheirTable</c> — <c>DemoDatabaseTests</c> keeps the two equal).
    /// </summary>
    public const string CommitteeInboxTable = @"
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

    public static async Task<bool> ExistsAsync(DemoSettings settings)
    {
        Guard(settings.DatabaseName);
        await using var master = await OpenAsync(settings.MasterConnectionString);
        await using var cmd = new SqlCommand("SELECT COUNT(*) FROM sys.databases WHERE name = @name", master);
        cmd.Parameters.AddWithValue("@name", settings.DatabaseName);
        return (int)(await cmd.ExecuteScalarAsync())! > 0;
    }

    /// <summary>An empty database: SQL Server 2016's level (as production), never closed automatically.</summary>
    public static async Task CreateAsync(DemoSettings settings)
    {
        var name = Guard(settings.DatabaseName);
        await using var master = await OpenAsync(settings.MasterConnectionString);
        await ExecAsync(master, $"CREATE DATABASE {name} COLLATE SQL_Latin1_General_CP1_CI_AS;");
        await ExecAsync(master, $"ALTER DATABASE {name} SET COMPATIBILITY_LEVEL = 130;");
        await ExecAsync(master, $"ALTER DATABASE {name} SET AUTO_CLOSE OFF;");
    }

    public static async Task DropAsync(DemoSettings settings)
    {
        var name = Guard(settings.DatabaseName);
        await using var master = await OpenAsync(settings.MasterConnectionString);
        await ExecAsync(master,
            $"IF DB_ID(N'{settings.DatabaseName.Replace("'", "''")}') IS NOT NULL BEGIN " +
            $"ALTER DATABASE {name} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {name}; END");
        SqlConnection.ClearAllPools();
    }

    /// <summary>
    /// Creates the HR mirror <c>ku_employee_info</c> (empty, its columns read from the API's own
    /// model) and the committees system's <c>CMT_ActionsInbox</c>. Run before the first migration:
    /// the chatbot views join the HR table when it exists.
    /// </summary>
    public static async Task CreateOutsideTablesAsync(DemoSettings settings)
    {
        Guard(settings.DatabaseName);
        await using var db = await OpenAsync(settings.ConnectionString);
        await ExecAsync(db, EmployeeInfoTable());
        await ExecAsync(db, CommitteeInboxTable);
    }

    /// <summary>CREATE TABLE for <c>ku_employee_info</c>, from the EF model's mapping (names, store types, nullability).</summary>
    public static string EmployeeInfoTable()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=.;Database=x").Options;
        using var context = new AppDbContext(options);
        var model = context.GetService<IDesignTimeModel>().Model;
        var entity = model.FindEntityType(typeof(KuEmployeeInfo))!;
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());

        var sql = new StringBuilder($"CREATE TABLE dbo.{entity.GetTableName()} (");
        var first = true;
        foreach (var property in entity.GetProperties())
        {
            sql.Append(first ? "\n    " : ",\n    ");
            first = false;
            sql.Append('[').Append(property.GetColumnName(table)).Append("] ")
               .Append(property.GetColumnType())
               .Append(property.IsColumnNullable(table) ? " NULL" : " NOT NULL");
        }
        return sql.Append(");").ToString();
    }

    public static async Task<SqlConnection> OpenDemoAsync(DemoSettings settings)
    {
        Guard(settings.DatabaseName);
        return await OpenAsync(settings.ConnectionString);
    }

    private static string Guard(string databaseName)
    {
        if (!DemoEnvironment.IsDemoDatabaseName(databaseName))
            throw new DemoRefusedException($"Refused: \"{databaseName}\" is not a demo database.");
        return "[" + databaseName.Replace("]", "]]") + "]";
    }

    /// <summary>
    /// Opens the demo database or the master database of its server. The server was checked when the
    /// settings file was loaded (<see cref="DemoSettings.Load"/>); ActionsCenter is refused by name here too.
    /// </summary>
    private static async Task<SqlConnection> OpenAsync(string connectionString)
    {
        if (connectionString.Contains(DemoEnvironment.RefusedDatabase, StringComparison.OrdinalIgnoreCase))
            throw new DemoRefusedException($"Refused: the connection names {DemoEnvironment.RefusedDatabase}.");
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync();
        return connection;
    }

    public static async Task ExecAsync(SqlConnection connection, string sql, SqlTransaction? transaction = null)
    {
        await using var cmd = new SqlCommand(sql, connection, transaction) { CommandTimeout = 300 };
        await cmd.ExecuteNonQueryAsync();
    }
}
