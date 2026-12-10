using System.Text.RegularExpressions;
using ActionTracker.Infrastructure.Data.Migrations;
using FluentAssertions;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace ActionTracker.Tests.Integration.ChatbotViews;

/// <summary>
/// WO-2026-15 RV-1 — what <c>Add_ChatbotViews</c> may contain, read from its operations (no database):
/// views in the <c>chatbot</c> schema owned by dbo and nothing else — no table, data, login, user, role or
/// grant — and only what SQL Server 2016 (ActionsCenter) runs.
/// </summary>
public class ChatbotViewsMigrationTextTests
{
    private static readonly Add_ChatbotViews Migration = new();

    private static List<string> Sql(IReadOnlyList<MigrationOperation> operations)
    {
        operations.Should().AllBeOfType<SqlOperation>("the migration is raw SQL only: views and the schema");
        return operations.Cast<SqlOperation>().Select(o => o.Sql).ToList();
    }

    /// <summary>The SQL without comments, so a word in a comment neither hides nor fakes a statement.</summary>
    private static string Code(string sql) =>
        Regex.Replace(Regex.Replace(sql, @"/\*.*?\*/", " ", RegexOptions.Singleline), @"--[^\r\n]*", " ");

    [Fact]
    public void Up_first_creates_the_schema_owned_by_dbo_then_each_view_once_in_order()
    {
        var up = Sql(Migration.UpOperations);
        up[0].Should().Be("IF SCHEMA_ID(N'chatbot') IS NULL EXEC(N'CREATE SCHEMA [chatbot] AUTHORIZATION [dbo]');");

        var created = up.Skip(1)
            .SelectMany(s => Regex.Matches(Code(s), @"CREATE\s+OR\s+ALTER\s+VIEW\s+\[chatbot\]\.\[(\w+)\]").Select(m => m.Groups[1].Value))
            .ToList();
        // vw_Users twice: with and without the HR mirror (one of them runs).
        created.Should().Equal(ChatbotViewsDb.Views.SelectMany(v => v == "vw_Users" ? new[] { v, v } : new[] { v }));
        up.Should().HaveCount(ChatbotViewsDb.Views.Length + 1);

        // Each view through EXEC: CREATE VIEW must start a batch, and EF's script has no GO between operations.
        up.Skip(1).Should().OnlyContain(s => s.StartsWith("EXEC(N'-- chatbot.vw_") || s.StartsWith("IF OBJECT_ID(N'dbo.ku_employee_info', N'U') IS NOT NULL"));
        Regex.Matches(string.Join("\n", up), @"EXEC\(N'(--[^\r\n]*\s+)*CREATE OR ALTER VIEW").Should().HaveCount(ChatbotViewsDb.Views.Length + 1);
    }

    [Fact]
    public void Up_creates_no_table_writes_no_data_and_creates_or_grants_no_login_user_or_role()
    {
        var code = string.Join("\n", Sql(Migration.UpOperations).Select(Code));
        foreach (var forbidden in new[]
                 {
                     @"\bGRANT\b", @"\bREVOKE\b", @"\bDENY\b", @"\b(CREATE|ALTER|DROP)\s+LOGIN\b", @"\b(CREATE|ALTER|DROP)\s+USER\b",
                     @"\b(CREATE|ALTER|DROP)\s+(APPLICATION\s+)?ROLE\b", @"\bsp_add\w*", @"\bALTER\s+AUTHORIZATION\b",
                     @"\bEXECUTE\s+AS\b", @"\b(CREATE|ALTER|DROP)\s+TABLE\b", @"\bCREATE\s+(UNIQUE\s+)?(\w+\s+)?INDEX\b",
                     @"\bINSERT\b", @"\bUPDATE\b", @"\bDELETE\b", @"\bMERGE\b", @"\bTRUNCATE\b", @"\bSELECT\b[^;]*\bINTO\b",
                     @"\bWITH\s+SCHEMABINDING\b", @"\bDROP\b",
                 })
            Regex.IsMatch(code, forbidden, RegexOptions.IgnoreCase).Should().BeFalse($"Up must not contain {forbidden}");
    }

    [Fact]
    public void Up_uses_nothing_newer_than_SQL_Server_2016_and_names_every_column()
    {
        var code = string.Join("\n", Sql(Migration.UpOperations).Select(Code));
        foreach (var newer in new[]
                 {
                     @"\bSTRING_AGG\s*\(", @"\bCONCAT_WS\s*\(", @"\bTRANSLATE\s*\(", @"\bTRIM\s*\(", @"\bGREATEST\s*\(",
                     @"\bLEAST\s*\(", @"\bDATETRUNC\s*\(", @"\bDATE_BUCKET\s*\(", @"\bGENERATE_SERIES\s*\(",
                     @"\bJSON_OBJECT\s*\(", @"\bJSON_ARRAY\s*\(", @"\bIS\s+(NOT\s+)?DISTINCT\s+FROM\b", @"\bWINDOW\s+\w+\s+AS\b",
                     @"\bAPPROX_\w+\s*\(", @"\bLEFT_SHIFT\s*\(", @"\bBIT_COUNT\s*\(",
                 })
            Regex.IsMatch(code, newer, RegexOptions.IgnoreCase).Should().BeFalse($"SQL Server 2016 has no {newer}");

        Regex.IsMatch(code, @"\.(value|query|nodes|exist|modify)\s*\(", RegexOptions.IgnoreCase).Should().BeFalse(
            "an XML method needs QUOTED_IDENTIFIER ON in the reading session; sqlcmd without -I reads with it OFF");

        Regex.IsMatch(code, @"\bSELECT\s+(TOP\s*\(\s*\d+\s*\)\s*)?(DISTINCT\s+)?\*", RegexOptions.IgnoreCase)
            .Should().BeFalse("a view names its columns: a later column must not reach the chatbot by itself");
        Regex.IsMatch(code, @"\b\w+\.\*").Should().BeFalse("no alias.* either");
    }

    [Fact]
    public void Down_drops_the_views_in_reverse_order_then_the_schema_only_while_it_is_empty()
    {
        var down = Sql(Migration.DownOperations);
        down.Should().HaveCount(ChatbotViewsDb.Views.Length + 1);
        down.Take(ChatbotViewsDb.Views.Length).Should().Equal(
            Enumerable.Reverse(ChatbotViewsDb.Views).Select(v => $"DROP VIEW IF EXISTS [chatbot].[{v}];"));

        var last = Code(down[^1]);
        last.Should().Contain("EXEC(N'DROP SCHEMA [chatbot]')");
        foreach (var guard in new[] { "sys.objects", "sys.types", "sys.xml_schema_collections" })
            last.Should().Contain($"NOT EXISTS (SELECT 1 FROM {guard} WHERE schema_id = SCHEMA_ID(N'chatbot'))");
        Regex.Matches(string.Join("\n", down.Select(Code)), @"\bDROP\b").Should().HaveCount(ChatbotViewsDb.Views.Length + 1,
            "Down drops nothing but the views and the schema");
    }
}
