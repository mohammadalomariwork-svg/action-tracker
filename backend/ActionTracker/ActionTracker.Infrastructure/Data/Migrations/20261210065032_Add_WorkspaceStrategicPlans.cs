using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_WorkspaceStrategicPlans : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "WorkspaceStrategicPlans",
                columns: table => new
                {
                    WorkspaceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StrategicPlanId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LinkedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    LinkedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkspaceStrategicPlans", x => new { x.WorkspaceId, x.StrategicPlanId });
                    table.ForeignKey(
                        name: "FK_WorkspaceStrategicPlans_StrategicPlans_StrategicPlanId",
                        column: x => x.StrategicPlanId,
                        principalTable: "StrategicPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_WorkspaceStrategicPlans_Workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "Workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_WorkspaceStrategicPlans_StrategicPlanId",
                table: "WorkspaceStrategicPlans",
                column: "StrategicPlanId");

            // WO-2026-15 ST-1: copy every workspace's single link into the table, whatever the
            // plan's status or soft-delete flag. Only ids whose plan row exists can be copied (the
            // foreign key); a revision working copy (IsDraft = 1) is hidden from every read and is
            // hard-deleted on cancel, so it is not copied either. Nothing is lost: the old column
            // Workspaces.StrategicPlanId is not changed by this migration (no longer read or
            // written by the application). LinkedAt = the migration's time (the real one is not
            // known); LinkedByUserId = NULL marks a copied link.
            migrationBuilder.Sql(@"
INSERT INTO [WorkspaceStrategicPlans] ([WorkspaceId], [StrategicPlanId], [LinkedAt], [LinkedByUserId])
SELECT w.[Id], w.[StrategicPlanId], GETUTCDATE(), NULL
FROM [Workspaces] w
WHERE w.[StrategicPlanId] IS NOT NULL
  AND EXISTS (SELECT 1 FROM [StrategicPlans] p
              WHERE p.[Id] = w.[StrategicPlanId] AND p.[IsDraft] = 0);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Drops the table only (owner, 2026-12-10). Workspaces.StrategicPlanId was never
            // written in between, so older code sees each workspace's plan as it was before Up;
            // links added or removed meanwhile are lost.
            migrationBuilder.DropTable(
                name: "WorkspaceStrategicPlans");
        }
    }
}
