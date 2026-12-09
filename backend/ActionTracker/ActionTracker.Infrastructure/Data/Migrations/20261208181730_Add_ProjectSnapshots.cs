using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_ProjectSnapshots : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProjectSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SnapshotDate = table.Column<DateOnly>(type: "date", nullable: false),
                    PercentComplete = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: false),
                    PlannedPercent = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: true),
                    Rag = table.Column<string>(type: "nvarchar(5)", maxLength: 5, nullable: true),
                    PlannedEndDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    VarianceWorkingDays = table.Column<int>(type: "int", nullable: true),
                    OpenActions = table.Column<int>(type: "int", nullable: false),
                    OverdueActions = table.Column<int>(type: "int", nullable: false),
                    ActiveHighRisks = table.Column<int>(type: "int", nullable: false),
                    PendingDecisions = table.Column<int>(type: "int", nullable: false),
                    MilestonesTotal = table.Column<int>(type: "int", nullable: false),
                    MilestonesDone = table.Column<int>(type: "int", nullable: false),
                    MilestonesLate = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectSnapshots_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectSnapshots_ProjectId_SnapshotDate",
                table: "ProjectSnapshots",
                columns: new[] { "ProjectId", "SnapshotDate" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProjectSnapshots");
        }
    }
}
