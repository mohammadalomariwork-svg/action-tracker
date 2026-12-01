using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_ScheduleBaseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BaselinePlannedEndDate",
                table: "Projects",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BaselinePlannedStartDate",
                table: "Projects",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BaselineDueDate",
                table: "ActionItems",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "BaselineStartDate",
                table: "ActionItems",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProjectScheduleChanges",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordType = table.Column<int>(type: "int", nullable: false),
                    RecordId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RecordCode = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    RecordName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    OldStartDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    OldEndDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    NewStartDate = table.Column<DateTime>(type: "datetime2", nullable: true),
                    NewEndDate = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ChangedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    ChangedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    Reason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Cause = table.Column<int>(type: "int", nullable: false),
                    WorkflowRequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectScheduleChanges", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectScheduleChanges_AspNetUsers_ChangedByUserId",
                        column: x => x.ChangedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectScheduleChanges_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectScheduleChanges_ChangedByUserId",
                table: "ProjectScheduleChanges",
                column: "ChangedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectScheduleChanges_ProjectId_ChangedAt",
                table: "ProjectScheduleChanges",
                columns: new[] { "ProjectId", "ChangedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectScheduleChanges_RecordType_RecordId",
                table: "ProjectScheduleChanges",
                columns: new[] { "RecordType", "RecordId" });

            // ── Backfill (WO-2026-11 P-4b, rule 9; decision D5) ─────────────────
            // Projects that are Active (2), On Hold (3), Completed (4) or Cancelled (5) —
            // soft-deleted ones included — get their current planned dates as the
            // baseline, and so do their milestones and action items. Only empty values are
            // filled; a value that is already there is kept. Pending Approval projects get
            // theirs on approval. UpdatedAt is not touched.
            migrationBuilder.Sql(BackfillProjectsSql);
            migrationBuilder.Sql(BackfillIsBaselinedSql);
            migrationBuilder.Sql(BackfillMilestonesSql);
            migrationBuilder.Sql(BackfillActionItemsSql);
        }

        /// <summary>Projects: baseline = current planned dates where it is empty.</summary>
        public const string BackfillProjectsSql = @"
UPDATE dbo.Projects
SET    BaselinePlannedStartDate = PlannedStartDate,
       BaselinePlannedEndDate   = PlannedEndDate
WHERE  Status IN (2, 3, 4, 5)
  AND  BaselinePlannedStartDate IS NULL
  AND  BaselinePlannedEndDate IS NULL;";

        /// <summary>
        /// D5: the one existing value this migration changes — IsBaselined becomes 1 on the
        /// projects that now have a baseline, so the flag and the dates agree.
        /// </summary>
        public const string BackfillIsBaselinedSql = @"
UPDATE dbo.Projects
SET    IsBaselined = 1
WHERE  Status IN (2, 3, 4, 5)
  AND  IsBaselined = 0
  AND  BaselinePlannedEndDate IS NOT NULL;";

        /// <summary>Milestones of those projects: each empty baseline column from its planned date.</summary>
        public const string BackfillMilestonesSql = @"
UPDATE m
SET    BaselinePlannedStartDate = COALESCE(m.BaselinePlannedStartDate, m.PlannedStartDate),
       BaselinePlannedDueDate   = COALESCE(m.BaselinePlannedDueDate, m.PlannedDueDate)
FROM   dbo.Milestones m
JOIN   dbo.Projects p ON p.Id = m.ProjectId
WHERE  p.Status IN (2, 3, 4, 5)
  AND  (m.BaselinePlannedStartDate IS NULL OR m.BaselinePlannedDueDate IS NULL);";

        /// <summary>Action items of those projects: baseline = planned where it is empty.</summary>
        public const string BackfillActionItemsSql = @"
UPDATE a
SET    BaselineStartDate = a.StartDate,
       BaselineDueDate   = a.DueDate
FROM   dbo.ActionItems a
JOIN   dbo.Projects p ON p.Id = a.ProjectId
WHERE  p.Status IN (2, 3, 4, 5)
  AND  a.BaselineStartDate IS NULL
  AND  a.BaselineDueDate IS NULL;";

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // IsBaselined set by the backfill stays 1 (older code only uses it as a label and
            // for the workspace "baselined projects" count); everything else added here is removed.
            migrationBuilder.DropTable(
                name: "ProjectScheduleChanges");

            migrationBuilder.DropColumn(
                name: "BaselinePlannedEndDate",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "BaselinePlannedStartDate",
                table: "Projects");

            migrationBuilder.DropColumn(
                name: "BaselineDueDate",
                table: "ActionItems");

            migrationBuilder.DropColumn(
                name: "BaselineStartDate",
                table: "ActionItems");
        }
    }
}
