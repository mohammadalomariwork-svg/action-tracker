using System.Reflection;
using ActionTracker.API.Controllers;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Authorization;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Data.Migrations;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectStructure;

/// <summary>
/// WO-2026-11 P-4 — what the InMemory provider cannot show: the SQL Server model of the
/// optional phase and the General flag (no connection is opened), and the migration's
/// exact operations (no drop, rename, backfill or data change).
/// </summary>
public class MilestoneSchemaTests
{
    private static AppDbContext SqlServerModel() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=none;Database=none").Options);

    [Fact]
    public void The_phase_is_nullable_always_written_and_keeps_its_default_for_older_code()
    {
        using var db = SqlServerModel();
        var phase = db.Model.FindEntityType(typeof(Milestone))!.FindProperty(nameof(Milestone.Phase))!;

        phase.IsNullable.Should().BeTrue();
        // Without ValueGeneratedNever a null phase is the sentinel: EF would leave the column
        // out of the INSERT and SQL Server would store the default 1 (Initiation).
        phase.ValueGenerated.Should().Be(ValueGenerated.Never);
        Convert.ToInt32(phase.GetDefaultValue()).Should().Be(1);
    }

    [Fact]
    public void Both_ProjectId_indexes_exist_and_the_model_matches_the_migrations()
    {
        using var db = SqlServerModel();
        var script = db.Database.GenerateCreateScript();

        script.Should().Contain("CREATE INDEX [IX_Milestones_ProjectId] ON [Milestones] ([ProjectId]);");
        script.Should().Contain(
            "CREATE UNIQUE INDEX [IX_Milestones_ProjectId_General] ON [Milestones] ([ProjectId]) WHERE [IsGeneral] = 1 AND [IsDeleted] = 0;");
        script.Should().Contain("[Phase] int NULL DEFAULT 1");
        script.Should().Contain("[IsGeneral] bit NOT NULL DEFAULT CAST(0 AS bit)");

        // EF 9 MigrateAsync refuses to run with pending model changes (startup would fail).
        db.Database.HasPendingModelChanges().Should().BeFalse();
    }

    [Fact]
    public void The_migration_only_adds_the_flag_and_index_and_makes_the_phase_nullable()
    {
        var up = new Add_Milestone_General_OptionalPhase().UpOperations;

        up.Should().HaveCount(3);
        var alter = up.OfType<AlterColumnOperation>().Single();
        (alter.Table, alter.Name, alter.IsNullable, alter.DefaultValue).Should().Be(("Milestones", "Phase", true, (object)1));
        alter.OldColumn.IsNullable.Should().BeFalse();
        var add = up.OfType<AddColumnOperation>().Single();
        (add.Table, add.Name, add.IsNullable, add.DefaultValue).Should().Be(("Milestones", "IsGeneral", false, (object)false));
        var index = up.OfType<CreateIndexOperation>().Single();
        (index.Name, index.IsUnique, index.Filter).Should().Be(("IX_Milestones_ProjectId_General", true, "[IsGeneral] = 1 AND [IsDeleted] = 0"));
        index.Columns.Should().Equal("ProjectId");

        up.Should().NotContain(o => o is SqlOperation || o is DropColumnOperation || o is DropTableOperation
                                    || o is DropIndexOperation || o is RenameColumnOperation || o is RenameTableOperation,
            "no backfill, nothing dropped or renamed");

        // Down sets "no phase" back to Initiation before NOT NULL is restored.
        var down = new Add_Milestone_General_OptionalPhase().DownOperations.ToList();
        var sqlAt = down.FindIndex(o => o is SqlOperation);
        var alterAt = down.FindIndex(o => o is AlterColumnOperation);
        sqlAt.Should().BeGreaterThanOrEqualTo(0).And.BeLessThan(alterAt);
        ((SqlOperation)down[sqlAt]).Sql.Should().Be("UPDATE [Milestones] SET [Phase] = 1 WHERE [Phase] IS NULL;");
    }

    [Fact]
    public void The_date_conflicts_report_needs_Projects_View()
    {
        var action = typeof(ProjectsController).GetMethod(nameof(ProjectsController.GetDateConflicts))!;
        action.GetCustomAttributes<AuthorizeAttribute>().Select(a => a.Policy).Should().Equal(PermissionPolicies.ProjectsView);
        action.GetCustomAttributes<Microsoft.AspNetCore.Mvc.HttpGetAttribute>().Single().Template.Should().Be("{id:guid}/date-conflicts");
    }
}
