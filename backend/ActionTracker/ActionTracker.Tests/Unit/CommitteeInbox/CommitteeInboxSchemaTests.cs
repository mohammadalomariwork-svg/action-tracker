using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Data.Configurations;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace ActionTracker.Tests.Unit.CommitteeInbox;

/// <summary>
/// WO-2026-15 CM-1 — the committees system's table is mapped for reading and three UPDATEs only:
/// excluded from migrations, so no migration of ours creates, alters or drops it, and the model has
/// no pending change (no migration is needed for CM-1). No connection is opened.
/// </summary>
public class CommitteeInboxSchemaTests
{
    private static AppDbContext SqlServerModel() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=none;Database=none").Options);

    [Fact]
    public void The_table_is_theirs_mapped_as_it_is_and_excluded_from_migrations()
    {
        using var db = SqlServerModel();
        var entity = db.Model.FindEntityType(typeof(CommitteeInboxRow))!;

        entity.GetTableName().Should().Be("CMT_ActionsInbox");
        entity.GetSchema().Should().Be("dbo");
        db.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(CommitteeInboxRow))!
            .IsTableExcludedFromMigrations().Should().BeTrue();
        entity.FindPrimaryKey()!.Properties.Select(p => p.Name).Should().Equal(nameof(CommitteeInboxRow.InboxId));
        entity.FindProperty(nameof(CommitteeInboxRow.MeetingDate))!.GetColumnType().Should().Be("date");
        entity.FindProperty(nameof(CommitteeInboxRow.ReadDate))!.GetColumnType().Should().Be("datetime2");
        entity.GetForeignKeys().Should().BeEmpty();
        entity.GetReferencingForeignKeys().Should().BeEmpty();
        CommitteeInboxRowConfiguration.Table.Should().Be("CMT_ActionsInbox");
    }

    [Fact]
    public void No_migration_is_needed_and_none_mentions_their_table()
    {
        using var db = SqlServerModel();

        db.Database.HasPendingModelChanges().Should().BeFalse();
        db.Database.GenerateCreateScript().Should().NotContain("CMT_ActionsInbox");
        db.GetService<IMigrator>().GenerateScript().Should().NotContain("CMT_ActionsInbox");
    }
}
