using FluentAssertions;
using Microsoft.Data.SqlClient;
using Xunit;
using static ActionTracker.Tests.Integration.ChatbotViews.ChatbotViewsDb;

namespace ActionTracker.Tests.Integration.ChatbotViews;

/// <summary>
/// WO-2026-15 RV-1 — the migration <c>Add_ChatbotViews</c> on SQL Server (LocalDB, compatibility level 130).
/// LocalDB connects as dbo, which would hide a schema-owner mistake, so the main test runs the migration's
/// script as a db_owner member that is not dbo — as in ActionsCenter — and reads the views as a user that
/// holds only <c>SELECT ON SCHEMA::chatbot</c>. Both users exist in the throwaway database only; the
/// migration itself creates no login or user and grants nothing.
/// </summary>
public class ChatbotViewsMigrationTests
{
    private const string Migrator = "rv1_migrator", Reader = "rv1_reader";

    /// <summary>Objects, schemas with their owners, principals, role members and permissions — what Up and Down may change.</summary>
    private static async Task<List<string>> StateAsync(SqlConnection c)
    {
        var state = new List<string>();
        async Task Add(string sql) =>
            state.AddRange((await RowsAsync(c, sql)).Select(r => string.Join(" ", r.Values.Select(v => v?.ToString()?.Trim() ?? "-"))));
        // Every column named: a row is read by column name.
        await Add("SELECT 'object' k, s.name a, o.name b, o.type c, USER_NAME(o.principal_id) d FROM sys.objects o " +
                  "JOIN sys.schemas s ON s.schema_id = o.schema_id WHERE o.is_ms_shipped = 0");
        await Add("SELECT 'schema' k, name a, USER_NAME(principal_id) b FROM sys.schemas");
        await Add("SELECT 'permission' k, class_desc a, major_id b, USER_NAME(grantee_principal_id) c, permission_name d, state_desc e " +
                  "FROM sys.database_permissions");
        await Add("SELECT 'principal' k, name a, type_desc b FROM sys.database_principals");
        await Add("SELECT 'member' k, USER_NAME(role_principal_id) a, USER_NAME(member_principal_id) b FROM sys.database_role_members");
        return state.OrderBy(d => d, StringComparer.Ordinal).ToList();
    }

    private static async Task<int> CountAsAsync(string cs, string user, string from)
    {
        await using var c = await OpenAsync(cs);
        await ExecAsync(c, $"EXECUTE AS USER = N'{user}';");
        try { return (int)(await ScalarAsync(c, $"SELECT COUNT(*) FROM {from}"))!; }
        finally { await ExecAsync(c, "REVERT;"); }
    }

    [Fact]
    public async Task Run_by_a_db_owner_that_is_not_dbo_the_schema_belongs_to_dbo_a_schema_reader_reads_every_view_and_Down_restores_the_database()
    {
        var cs = await CreateAsync("Owner");
        try
        {
            await using (var c = await OpenAsync(cs)) await CreateHrMirrorAsync(c);
            await MigrateAsync(cs, Previous);
            await using (var c = await OpenAsync(cs))
            {
                await ChatbotViewsSeed.SeedAsync(c, DateTime.UtcNow.Date);
                await ExecAsync(c, $"CREATE USER [{Migrator}] WITHOUT LOGIN; ALTER ROLE db_owner ADD MEMBER [{Migrator}];");
                await ExecAsync(c, $"CREATE USER [{Reader}] WITHOUT LOGIN;");
            }

            List<string> before;
            await using (var c = await OpenAsync(cs)) before = await StateAsync(c);

            await RunScriptAsAsync(cs, Script(cs, Previous, Migration), Migrator);

            await using (var c = await OpenAsync(cs))
            {
                (await ScalarAsync(c, "SELECT USER_NAME(principal_id) FROM sys.schemas WHERE name = N'chatbot'"))
                    .Should().Be("dbo", "the views must reach the dbo tables through an unbroken ownership chain");
                (await ScalarAsync(c, "SELECT COUNT(*) FROM sys.objects WHERE schema_id = SCHEMA_ID(N'chatbot') AND principal_id IS NOT NULL"))
                    .Should().Be(0, "no view has an owner of its own");
                (await ScalarAsync(c, "SELECT COUNT(*) FROM sys.views WHERE schema_id = SCHEMA_ID(N'chatbot')")).Should().Be(Views.Length);
                (await ScalarAsync(c, $"SELECT COUNT(*) FROM __EFMigrationsHistory WHERE MigrationId = N'{Migration}'")).Should().Be(1);

                // Up changed nothing but the schema and its views: no login, user, role, member or permission.
                (await StateAsync(c)).Except(before).Should().BeEquivalentTo(
                    new[] { "schema chatbot dbo" }.Concat(Views.Select(v => $"object chatbot {v} V -")));
                before.Except(await StateAsync(c)).Should().BeEmpty();

                // The DBA's single grant (not the application's: done here by the test).
                await ExecAsync(c, $"GRANT SELECT ON SCHEMA::chatbot TO [{Reader}];");
            }

            foreach (var view in Views)
                (await CountAsAsync(cs, Reader, $"chatbot.{view}")).Should().BePositive($"{view} reads for a schema reader");

            foreach (var table in new[] { "dbo.Projects", "dbo.ActionItems", "dbo.AspNetUsers", "dbo.ku_employee_info" })
            {
                var refused = async () => await CountAsAsync(cs, Reader, table);
                (await refused.Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(229, $"{table} is not granted");
            }

            await RunScriptAsAsync(cs, Script(cs, Migration, Previous), Migrator);

            await using (var c = await OpenAsync(cs))
            {
                (await StateAsync(c)).Should().Equal(before, "Down removes the views, the schema and the grant on it — nothing else");
                (await ScalarAsync(c, $"SELECT COUNT(*) FROM __EFMigrationsHistory WHERE MigrationId = N'{Migration}'")).Should().Be(0);
                (await ScalarAsync(c, "SELECT COUNT(*) FROM dbo.Projects")).Should().Be(6, "the data is untouched");
            }
        }
        finally
        {
            await DropAsync(cs);
        }
    }

    [Fact]
    public async Task The_idempotent_script_a_DBA_might_run_applies_once_and_runs_again_without_change()
    {
        var cs = await CreateAsync("Idem");
        try
        {
            await using (var c = await OpenAsync(cs)) await CreateHrMirrorAsync(c);
            await MigrateAsync(cs, Previous);
            await using (var c = await OpenAsync(cs)) await ExecAsync(c, $"CREATE USER [{Migrator}] WITHOUT LOGIN; ALTER ROLE db_owner ADD MEMBER [{Migrator}];");

            var script = Script(cs, Previous, Migration, Microsoft.EntityFrameworkCore.Migrations.MigrationsSqlGenerationOptions.Idempotent);
            await RunScriptAsAsync(cs, script, Migrator);
            await RunScriptAsAsync(cs, script, Migrator);

            await using var check = await OpenAsync(cs);
            (await ScalarAsync(check, "SELECT USER_NAME(principal_id) FROM sys.schemas WHERE name = N'chatbot'")).Should().Be("dbo");
            (await ScalarAsync(check, "SELECT COUNT(*) FROM sys.views WHERE schema_id = SCHEMA_ID(N'chatbot')")).Should().Be(Views.Length);
            (await ScalarAsync(check, $"SELECT COUNT(*) FROM __EFMigrationsHistory WHERE MigrationId = N'{Migration}'")).Should().Be(1);
        }
        finally
        {
            await DropAsync(cs);
        }
    }

    [Fact]
    public async Task Without_the_HR_mirror_vw_Users_has_the_same_columns_and_Down_keeps_a_schema_that_holds_something_else()
    {
        var cs = await CreateAsync("NoHr");
        try
        {
            await MigrateAsync(cs);
            await using (var c = await OpenAsync(cs))
            {
                (await ColumnsAsync(c, "vw_Users")).Should().Equal(ChatbotViewsTests.UserColumnTypes,
                    "the chatbot reads the same columns whether or not the HR mirror exists");
                await InsertAsync(c, "AspNetUsers", new()
                {
                    ["Id"] = "rv1-nohr", ["UserName"] = "rv1-nohr@ku.test", ["Email"] = "rv1-nohr@ku.test",
                    ["FirstName"] = "No", ["LastName"] = "Hr", ["IsActive"] = true, ["LoginProvider"] = "AzureAD",
                });
                var row = (await RowsAsync(c, "SELECT * FROM chatbot.vw_Users")).Single();
                row["DisplayName"].Should().Be("No Hr");
                row["EmployeeNumber"].Should().BeNull();
                row["HrMatchCount"].Should().Be(0);
                foreach (var view in Views)
                    await RowsAsync(c, $"SELECT * FROM chatbot.{view}");
            }

            await MigrateAsync(cs, Previous);
            await using (var c = await OpenAsync(cs))
                (await ScalarAsync(c, "SELECT SCHEMA_ID(N'chatbot')")).Should().BeNull("Down drops the empty schema");

            // A schema left by an earlier Down, or created by the DBA: Up uses it; Down never drops what it holds.
            await using (var c = await OpenAsync(cs)) await ExecAsync(c, "EXEC(N'CREATE SCHEMA [chatbot] AUTHORIZATION [dbo]');");
            await MigrateAsync(cs);
            await using (var c = await OpenAsync(cs))
            {
                (await ScalarAsync(c, "SELECT COUNT(*) FROM sys.views WHERE schema_id = SCHEMA_ID(N'chatbot')")).Should().Be(Views.Length);
                await ExecAsync(c, "CREATE TABLE chatbot.DbaNote (Id int NOT NULL);");
            }

            await MigrateAsync(cs, Previous);
            await using (var c = await OpenAsync(cs))
            {
                (await ScalarAsync(c, "SELECT COUNT(*) FROM sys.views WHERE schema_id = SCHEMA_ID(N'chatbot')")).Should().Be(0);
                (await ScalarAsync(c, "SELECT OBJECT_ID(N'chatbot.DbaNote')")).Should().NotBeNull("Down keeps an object it did not create");
            }
        }
        finally
        {
            await DropAsync(cs);
        }
    }
}
