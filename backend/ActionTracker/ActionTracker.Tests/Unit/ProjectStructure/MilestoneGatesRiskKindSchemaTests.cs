using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Data.Migrations;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectStructure;

/// <summary>
/// WO-2026-12 F-1 — what the InMemory provider cannot show: the SQL Server model of the two
/// milestone flags and the risk kind (no connection is opened) and the migration's exact
/// operations: three additive columns with database defaults, nothing dropped, renamed or
/// re-typed, no backfill beyond the defaults.
/// </summary>
public class MilestoneGatesRiskKindSchemaTests
{
    private static AppDbContext SqlServerModel() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer("Server=none;Database=none").Options);

    [Fact]
    public void The_columns_are_not_null_with_defaults_and_the_model_matches_the_migrations()
    {
        using var db = SqlServerModel();
        var script = db.Database.GenerateCreateScript();

        script.Should().Contain("[IsGate] bit NOT NULL DEFAULT CAST(0 AS bit)");
        script.Should().Contain("[IsKeyMilestone] bit NOT NULL DEFAULT CAST(0 AS bit)");
        script.Should().Contain("[Kind] int NOT NULL DEFAULT 0");

        var milestone = db.Model.FindEntityType(typeof(Milestone))!;
        milestone.FindProperty(nameof(Milestone.IsGate))!.GetDefaultValue().Should().Be(false);
        milestone.FindProperty(nameof(Milestone.IsKeyMilestone))!.GetDefaultValue().Should().Be(false);
        Convert.ToInt32(db.Model.FindEntityType(typeof(ProjectRisk))!.FindProperty(nameof(ProjectRisk.Kind))!.GetDefaultValue()).Should().Be(0);

        // EF 9 MigrateAsync refuses to run with pending model changes (startup would fail).
        db.Database.HasPendingModelChanges().Should().BeFalse();
    }

    [Fact]
    public void The_migration_only_adds_three_columns_with_defaults()
    {
        var up = new Add_MilestoneGates_RiskKind().UpOperations;

        up.Should().HaveCount(3).And.AllBeOfType<AddColumnOperation>();
        up.Cast<AddColumnOperation>()
            .Select(a => (a.Table, a.Name, a.ColumnType, a.IsNullable, a.DefaultValue))
            .Should().BeEquivalentTo(new[]
            {
                ("Milestones", "IsGate", "bit", false, (object)false),
                ("Milestones", "IsKeyMilestone", "bit", false, (object)false),
                ("ProjectRisks", "Kind", "int", false, (object)0),
            });

        // Rollback removes exactly these three columns.
        new Add_MilestoneGates_RiskKind().DownOperations.Cast<DropColumnOperation>()
            .Select(d => (d.Table, d.Name))
            .Should().BeEquivalentTo(new[] { ("Milestones", "IsGate"), ("Milestones", "IsKeyMilestone"), ("ProjectRisks", "Kind") });
    }
}
