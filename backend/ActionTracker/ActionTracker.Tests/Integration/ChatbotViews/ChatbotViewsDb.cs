using System.Text.RegularExpressions;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Infrastructure.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ActionTracker.Tests.Integration.ChatbotViews;

/// <summary>
/// WO-2026-15 RV-1 — throwaway LocalDB databases for the chatbot views. Each test database is created at
/// compatibility level 130 (SQL Server 2016, as ActionsCenter), built from the migrations and dropped
/// afterwards. Never the configured connection string. Needs SQL Server Express LocalDB
/// (<c>MSSQLLocalDB</c>) on the machine running the tests.
/// </summary>
internal static class ChatbotViewsDb
{
    /// <summary>The migration before RV-1's (WO-2026-15 ST-1).</summary>
    public const string Previous = "20261210065032_Add_WorkspaceStrategicPlans";
    public const string Migration = "20261210091716_Add_ChatbotViews";

    /// <summary>Every view of the schema, in the order the migration creates them.</summary>
    public static readonly string[] Views =
    {
        "vw_CodeNames", "vw_Users", "vw_Projects", "vw_ProjectPeople", "vw_Milestones",
        "vw_ActionItems", "vw_ActionItemAssignees", "vw_ActionItemSubItems", "vw_WorkspaceStrategies",
    };

    private sealed class NoUser : ICurrentUserService { public string? UserId => null; }

    /// <summary>Seconds a command may take: the tests share LocalDB with whatever else runs on the machine.</summary>
    private const int Timeout = 180;

    private static string Cs(string database) =>
        $@"Server=(localdb)\MSSQLLocalDB;Database={database};Trusted_Connection=True;TrustServerCertificate=True";

    public static AppDbContext Context(string cs) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(cs, o => o.CommandTimeout(Timeout)).Options, new NoUser());

    public static async Task<string> CreateAsync(string label)
    {
        var name = $"AT_RV1_{label}_{Guid.NewGuid():N}"[..40];
        await using var master = new SqlConnection(Cs("master"));
        await master.OpenAsync();
        await ExecAsync(master, $"CREATE DATABASE [{name}] COLLATE SQL_Latin1_General_CP1_CI_AS");
        await ExecAsync(master, $"ALTER DATABASE [{name}] SET COMPATIBILITY_LEVEL = 130");
        // LocalDB creates databases with AUTO_CLOSE ON: one closed pool would restart the database.
        await ExecAsync(master, $"ALTER DATABASE [{name}] SET AUTO_CLOSE OFF");
        return Cs(name);
    }

    public static async Task DropAsync(string cs)
    {
        SqlConnection.ClearAllPools();
        await using var db = Context(cs);
        await db.Database.EnsureDeletedAsync();
    }

    /// <summary>Applies the migrations up to <paramref name="target"/> (all when null), as the connecting user (dbo on LocalDB).</summary>
    public static async Task MigrateAsync(string cs, string? target = null)
    {
        await using var db = Context(cs);
        if (target is null) await db.Database.MigrateAsync();
        else await db.GetService<IMigrator>().MigrateAsync(target);
    }

    /// <summary>The SQL script EF writes to go from one migration to another (a revert when <paramref name="from"/> is later).</summary>
    public static string Script(string cs, string from, string to,
        MigrationsSqlGenerationOptions options = MigrationsSqlGenerationOptions.Default)
    {
        using var db = Context(cs);
        return db.GetService<IMigrator>().GenerateScript(from, to, options);
    }

    /// <summary>
    /// Runs an EF script batch by batch on one connection while impersonating <paramref name="user"/> —
    /// how the migration behaves when run by a db_owner member that is not dbo (ActionsCenter's case).
    /// </summary>
    public static async Task RunScriptAsAsync(string cs, string script, string user)
    {
        await using var c = await OpenAsync(cs);
        await ExecAsync(c, $"EXECUTE AS USER = N'{user}';");
        try
        {
            foreach (var batch in Regex.Split(script, @"^\s*GO\s*$", RegexOptions.Multiline))
                if (!string.IsNullOrWhiteSpace(batch)) await ExecAsync(c, batch);
        }
        finally
        {
            await ExecAsync(c, "REVERT;");
        }
    }

    /// <summary>
    /// A stand-in for <c>dbo.ku_employee_info</c> (the HR mirror, kept out of the migrations): only the
    /// columns the views read, with ActionsCenter's types.
    /// </summary>
    public static Task CreateHrMirrorAsync(SqlConnection c) => ExecAsync(c, @"
CREATE TABLE dbo.ku_employee_info (
    EmpNo nvarchar(255) NULL,
    EmployeeName nvarchar(4000) NULL,
    Position nvarchar(960) NULL,
    Department nvarchar(960) NULL,
    EmailAddress nvarchar(255) NULL,
    TerminationDate datetime2 NULL,
    EffectiveEndDate datetime2 NOT NULL);");

    public static async Task<SqlConnection> OpenAsync(string cs)
    {
        var c = new SqlConnection(cs);
        await c.OpenAsync();
        return c;
    }

    public static async Task ExecAsync(SqlConnection c, string sql)
    {
        await using var cmd = new SqlCommand(sql, c) { CommandTimeout = Timeout };
        await cmd.ExecuteNonQueryAsync();
    }

    public static async Task<object?> ScalarAsync(SqlConnection c, string sql)
    {
        await using var cmd = new SqlCommand(sql, c) { CommandTimeout = Timeout };
        var value = await cmd.ExecuteScalarAsync();
        return value is DBNull ? null : value;
    }

    /// <summary>Every row of a query, column name → value (DBNull read as null).</summary>
    public static async Task<List<Dictionary<string, object?>>> RowsAsync(SqlConnection c, string sql)
    {
        var rows = new List<Dictionary<string, object?>>();
        await using var cmd = new SqlCommand(sql, c) { CommandTimeout = Timeout };
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var row = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (var i = 0; i < r.FieldCount; i++) row[r.GetName(i)] = r.IsDBNull(i) ? null : r.GetValue(i);
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>A view's columns in order: name, type, max length, precision, scale.</summary>
    public static async Task<List<string>> ColumnsAsync(SqlConnection c, string view) =>
        (await RowsAsync(c,
            "SELECT c.name + ':' + TYPE_NAME(c.user_type_id) + ':' + CAST(c.max_length AS varchar(10)) + ':' + " +
            "CAST(c.precision AS varchar(10)) + ':' + CAST(c.scale AS varchar(10)) AS d " +
            $"FROM sys.columns c WHERE c.object_id = OBJECT_ID(N'chatbot.{view}') ORDER BY c.column_id"))
        .Select(r => (string)r["d"]!).ToList();

    /// <summary>
    /// Inserts a row naming <paramref name="values"/> (parameters) and filling every other NOT NULL column
    /// without a default, so the seed keeps working when a later migration adds such a column.
    /// </summary>
    public static async Task InsertAsync(SqlConnection c, string table, Dictionary<string, object?> values)
    {
        var fill = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using (var cmd = new SqlCommand(
            "SELECT c.name, TYPE_NAME(c.system_type_id) FROM sys.columns c WHERE c.object_id = OBJECT_ID(@t) " +
            "AND c.is_nullable = 0 AND c.default_object_id = 0 AND c.is_identity = 0 AND c.is_computed = 0", c) { CommandTimeout = Timeout })
        {
            cmd.Parameters.AddWithValue("@t", "dbo." + table);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                if (values.ContainsKey(r.GetString(0))) continue;
                fill[r.GetString(0)] = r.GetString(1) switch
                {
                    "nvarchar" or "varchar" or "nchar" or "char" => "N'x'",
                    "datetime2" or "datetime" or "date" => "SYSUTCDATETIME()",
                    "uniqueidentifier" => "NEWID()",
                    "time" => "'08:00'",
                    _ => "0",
                };
            }
        }

        var names = values.Keys.Concat(fill.Keys).Select(k => "[" + k + "]");
        var args = values.Keys.Select((_, i) => "@p" + i).Concat(fill.Values);
        await using var insert = new SqlCommand(
            $"INSERT INTO dbo.[{table}] ({string.Join(", ", names)}) VALUES ({string.Join(", ", args)})", c) { CommandTimeout = Timeout };
        var n = 0;
        foreach (var value in values.Values)
        {
            // datetime2 for every date: AddWithValue sends datetime, which cannot hold 0001-01-01.
            var parameter = insert.Parameters.AddWithValue("@p" + n++, value ?? DBNull.Value);
            if (value is DateTime) parameter.SqlDbType = System.Data.SqlDbType.DateTime2;
        }
        await insert.ExecuteNonQueryAsync();
    }
}
