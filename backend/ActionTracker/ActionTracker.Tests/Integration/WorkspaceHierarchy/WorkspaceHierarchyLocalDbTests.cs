using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Workspaces;
using ActionTracker.Application.Features.Workspaces.Services;
using ActionTracker.Application.Helpers;
using ActionTracker.Application.RoleManagement.Services;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Services;
using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;
using static ActionTracker.Tests.Integration.ChatbotViews.ChatbotViewsDb;

namespace ActionTracker.Tests.Integration.WorkspaceHierarchy;

/// <summary>
/// WO-2026-16 SW-1 on SQL Server (throwaway LocalDB databases at level 130, as ActionsCenter; never the configured
/// connection string): the migration up and down keeps every workspace as it was, and two changes at the same time
/// cannot make a third level.
/// </summary>
public class WorkspaceHierarchyLocalDbTests
{
    private const string Previous = "20261210173833_Add_ProjectMeetings";
    private const string Migration = "20261229092035_Add_Workspace_Parent";

    private const string SchemaSql = @"
SELECT 'column ' + t.name + '.' + c.name + ' ' + ty.name + ' ' + CAST(c.max_length AS varchar(9)) + ' ' + CAST(c.is_nullable AS varchar(1)) AS o
FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id JOIN sys.types ty ON ty.user_type_id = c.user_type_id
UNION ALL SELECT 'index ' + t.name + '.' + i.name + ' ' + CAST(i.is_unique AS varchar(1)) FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id WHERE i.name IS NOT NULL
UNION ALL SELECT 'fk ' + f.name + ' ' + f.delete_referential_action_desc COLLATE DATABASE_DEFAULT FROM sys.foreign_keys f";

    private static async Task<List<string>> SchemaAsync(SqlConnection c) =>
        (await RowsAsync(c, SchemaSql)).Select(r => (string)r["o"]!).Order(StringComparer.Ordinal).ToList();

    private static async Task<List<string>> WorkspacesAsync(SqlConnection c) =>
        (await RowsAsync(c, "SELECT * FROM dbo.Workspaces ORDER BY Id"))
        .Select(r => string.Join("|", r.Where(p => p.Key != "ParentWorkspaceId").Select(p => $"{p.Key}={p.Value}"))).ToList();

    [Fact]
    public async Task The_migration_adds_and_removes_only_the_link_and_keeps_the_data()
    {
        var cs = await CreateAsync("SW1Mig");
        try
        {
            await MigrateAsync(cs, Previous);
            await using var c = await OpenAsync(cs);
            await ExecAsync(c, @"
INSERT INTO dbo.Workspaces (Id, Title, OrganizationUnit, IsActive, CreatedAt, IsPrivate)
VALUES (NEWID(), N'One', N'Unit', 1, SYSUTCDATETIME(), 0), (NEWID(), N'Two', N'Unit', 0, SYSUTCDATETIME(), 1);");
            var (schema, rows) = (await SchemaAsync(c), await WorkspacesAsync(c));
            rows.Should().HaveCount(2);

            await MigrateAsync(cs, Migration);
            (await SchemaAsync(c)).Except(schema).Should().BeEquivalentTo(
                "column Workspaces.ParentWorkspaceId uniqueidentifier 16 1",
                "index Workspaces.IX_Workspaces_ParentWorkspaceId 0",
                "fk FK_Workspaces_Workspaces_ParentWorkspaceId NO_ACTION");
            schema.Except(await SchemaAsync(c)).Should().BeEmpty();
            (await WorkspacesAsync(c)).Should().Equal(rows);
            (await ScalarAsync(c, "SELECT COUNT(*) FROM dbo.Workspaces WHERE ParentWorkspaceId IS NOT NULL")).Should().Be(0, "nothing is linked by the migration");

            // The database itself refuses to remove a parent, and a parent that does not exist.
            await ExecAsync(c, "UPDATE dbo.Workspaces SET ParentWorkspaceId = (SELECT Id FROM dbo.Workspaces WHERE Title = N'One') WHERE Title = N'Two'");
            (await FluentActions.Awaiting(() => ExecAsync(c, "DELETE FROM dbo.Workspaces WHERE Title = N'One'")).Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(547);
            (await FluentActions.Awaiting(() => ExecAsync(c, "UPDATE dbo.Workspaces SET ParentWorkspaceId = NEWID() WHERE Title = N'Two'")).Should().ThrowAsync<SqlException>()).Which.Number.Should().Be(547);

            await MigrateAsync(cs, Previous);
            (await SchemaAsync(c)).Should().Equal(schema);
            (await WorkspacesAsync(c)).Should().Equal(rows);

            // The script handed to a DBA does the same, and does nothing the second time.
            var script = Script(cs, Previous, Migration, MigrationsSqlGenerationOptions.Idempotent);
            await RunScriptAsAsync(cs, script, "dbo");
            await RunScriptAsAsync(cs, script, "dbo");
            (await WorkspacesAsync(c)).Should().Equal(rows);
            (await ScalarAsync(c, $"SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId = N'{Migration}'")).Should().Be(1);
        }
        finally { await DropAsync(cs); }
    }

    [Fact]
    public async Task Two_changes_at_once_cannot_make_a_third_level()
    {
        var cs = await CreateAsync("SW1Race");
        try
        {
            await MigrateAsync(cs);
            Guid unit = Guid.NewGuid(), top = Guid.NewGuid(), middle = Guid.NewGuid(), bottom = Guid.NewGuid();
            await using (var db = Context(cs))
            {
                db.OrgUnits.Add(new OrgUnit { Id = unit, Name = "SW-1", Level = 2, CreatedAt = DateTime.UtcNow });
                foreach (var (id, title) in new[] { (top, "Top"), (middle, "Middle"), (bottom, "Bottom") })
                    db.Workspaces.Add(new Workspace { Id = id, Title = title, OrganizationUnit = "SW-1", OrgUnitId = unit, IsActive = true, CreatedAt = DateTime.UtcNow });
                await db.SaveChangesAsync();
            }

            // A first change holds the lock with Middle put under Top, not yet committed …
            await using var first = Context(cs);
            await using var claim = await new WorkspaceHierarchyWriteLock(first).AcquireAsync();
            (await first.Workspaces.SingleAsync(w => w.Id == middle)).ParentWorkspaceId = top;
            await first.SaveChangesAsync();

            // … so the second (Bottom under Middle) waits for it and then sees it.
            await using var second = Context(cs);
            var place = Task.Run(() => Service(second).SetParentAsync(bottom, middle));
            await using (var watch = await OpenAsync(cs))
            {
                var waiting = false;
                for (var i = 0; i < 100 && !waiting && !place.IsCompleted; i++)
                {
                    waiting = (int)(await ScalarAsync(watch, "SELECT COUNT(*) FROM sys.dm_tran_locks WHERE resource_type = 'APPLICATION' AND request_status = 'WAIT' AND resource_database_id = DB_ID()"))! > 0;
                    if (!waiting) await Task.Delay(100);
                }
                waiting.Should().BeTrue("the second change waits for the first one's lock");
            }
            await claim.CommitAsync();

            (await FluentActions.Awaiting(() => place).Should().ThrowAsync<WorkspaceHierarchyConflictException>())
                .Which.Message.Should().Be("\"Middle\" is itself a sub-workspace and cannot have sub-workspaces. Choose a top-level workspace.");
            await using var check = Context(cs);
            var parents = await check.Workspaces.AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.ParentWorkspaceId);
            parents.Should().BeEquivalentTo(new Dictionary<Guid, Guid?> { [top] = null, [middle] = top, [bottom] = null });

            // And a change that is allowed commits.
            await using var third = Context(cs);
            (await Service(third).SetParentAsync(bottom, top))!.ParentWorkspaceId.Should().Be(top);
            (await check.Workspaces.AsNoTracking().SingleAsync(w => w.Id == bottom)).ParentWorkspaceId.Should().Be(top);
        }
        finally { await DropAsync(cs); }
    }

    private static WorkspaceService Service(AppDbContext db) => new(
        db, NullLogger<WorkspaceService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
        Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" }), Mock.Of<IServiceScopeFactory>(),
        Mock.Of<IRoleManagementService>(), Mock.Of<IWorkspaceAccessResolver>(), new WorkspaceHierarchyWriteLock(db));
}
