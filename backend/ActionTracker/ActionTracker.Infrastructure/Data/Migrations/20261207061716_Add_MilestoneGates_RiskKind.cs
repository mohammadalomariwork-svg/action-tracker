using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <summary>
    /// WO-2026-12 F-1: Milestones.IsGate and Milestones.IsKeyMilestone (bit, default 0) and
    /// ProjectRisks.Kind (int, default 0 = Risk). Additive only, no backfill beyond the defaults.
    /// While it is pending, the F-1 code fails on every query that loads a whole Milestone
    /// (milestone lists and pages, the project page, every action-item list or save that
    /// includes the milestone) and on the whole risk register (SQL 207). Older code ignores the
    /// new columns and its INSERTs get the defaults — so: migrate first, then start the F-1 code.
    /// </summary>
    public partial class Add_MilestoneGates_RiskKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "ProjectRisks",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "IsGate",
                table: "Milestones",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsKeyMilestone",
                table: "Milestones",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kind",
                table: "ProjectRisks");

            migrationBuilder.DropColumn(
                name: "IsGate",
                table: "Milestones");

            migrationBuilder.DropColumn(
                name: "IsKeyMilestone",
                table: "Milestones");
        }
    }
}
