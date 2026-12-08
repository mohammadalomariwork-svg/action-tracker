using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_ProjectDependencies_PlanningPeriods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PlanningPeriods",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    Name = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Kind = table.Column<int>(type: "int", nullable: false),
                    WorkCalendarId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    CreatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UpdatedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlanningPeriods", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlanningPeriods_WorkCalendars_WorkCalendarId",
                        column: x => x.WorkCalendarId,
                        principalTable: "WorkCalendars",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProjectDependencies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    PredecessorProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PredecessorMilestoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SuccessorProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SuccessorMilestoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectDependencies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectDependencies_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectDependencies_Milestones_PredecessorMilestoneId",
                        column: x => x.PredecessorMilestoneId,
                        principalTable: "Milestones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectDependencies_Milestones_SuccessorMilestoneId",
                        column: x => x.SuccessorMilestoneId,
                        principalTable: "Milestones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectDependencies_Projects_PredecessorProjectId",
                        column: x => x.PredecessorProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectDependencies_Projects_SuccessorProjectId",
                        column: x => x.SuccessorProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlanningPeriods_StartDate_EndDate",
                table: "PlanningPeriods",
                columns: new[] { "StartDate", "EndDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PlanningPeriods_WorkCalendarId",
                table: "PlanningPeriods",
                column: "WorkCalendarId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectDependencies_CreatedByUserId",
                table: "ProjectDependencies",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectDependencies_Ends_Live",
                table: "ProjectDependencies",
                columns: new[] { "PredecessorProjectId", "PredecessorMilestoneId", "SuccessorProjectId", "SuccessorMilestoneId" },
                unique: true,
                filter: "[IsDeleted] = 0");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectDependencies_PredecessorMilestoneId",
                table: "ProjectDependencies",
                column: "PredecessorMilestoneId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectDependencies_PredecessorProjectId",
                table: "ProjectDependencies",
                column: "PredecessorProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectDependencies_SuccessorMilestoneId",
                table: "ProjectDependencies",
                column: "SuccessorMilestoneId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectDependencies_SuccessorProjectId",
                table: "ProjectDependencies",
                column: "SuccessorProjectId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PlanningPeriods");

            migrationBuilder.DropTable(
                name: "ProjectDependencies");
        }
    }
}
