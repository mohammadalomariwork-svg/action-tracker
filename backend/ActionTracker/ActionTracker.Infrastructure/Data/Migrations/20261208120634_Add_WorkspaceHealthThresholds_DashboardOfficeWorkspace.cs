using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_WorkspaceHealthThresholds_DashboardOfficeWorkspace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "HealthAmberFromWorkingDays",
                table: "Workspaces",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "HealthRedAboveWorkingDays",
                table: "Workspaces",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "OfficeWorkspaceId",
                table: "Dashboards",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "WorkspaceOfficeStaff",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WorkspaceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    UserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    AddedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    AddedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WorkspaceOfficeStaff", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WorkspaceOfficeStaff_Workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "Workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Dashboards_OfficeWorkspaceId",
                table: "Dashboards",
                column: "OfficeWorkspaceId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkspaceOfficeStaff_UserId",
                table: "WorkspaceOfficeStaff",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_WorkspaceOfficeStaff_WorkspaceId_UserId",
                table: "WorkspaceOfficeStaff",
                columns: new[] { "WorkspaceId", "UserId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Dashboards_Workspaces_OfficeWorkspaceId",
                table: "Dashboards",
                column: "OfficeWorkspaceId",
                principalTable: "Workspaces",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Dashboards_Workspaces_OfficeWorkspaceId",
                table: "Dashboards");

            migrationBuilder.DropTable(
                name: "WorkspaceOfficeStaff");

            migrationBuilder.DropIndex(
                name: "IX_Dashboards_OfficeWorkspaceId",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "HealthAmberFromWorkingDays",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "HealthRedAboveWorkingDays",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "OfficeWorkspaceId",
                table: "Dashboards");
        }
    }
}
