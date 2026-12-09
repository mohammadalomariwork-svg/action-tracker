using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_DashboardContextSettings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "DepartmentDashboardId",
                table: "Dashboards",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FilterDepartments",
                table: "Dashboards",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "FilterPeriod",
                table: "Dashboards",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "FilterProjectType",
                table: "Dashboards",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "FilterRag",
                table: "Dashboards",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PrintPaperSize",
                table: "Dashboards",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "ProjectDashboardId",
                table: "Dashboards",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "RequiredParameter",
                table: "Dashboards",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "RoadmapDashboardId",
                table: "Dashboards",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TrackerDashboardId",
                table: "Dashboards",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Dashboards_DepartmentDashboardId",
                table: "Dashboards",
                column: "DepartmentDashboardId");

            migrationBuilder.CreateIndex(
                name: "IX_Dashboards_ProjectDashboardId",
                table: "Dashboards",
                column: "ProjectDashboardId");

            migrationBuilder.CreateIndex(
                name: "IX_Dashboards_RoadmapDashboardId",
                table: "Dashboards",
                column: "RoadmapDashboardId");

            migrationBuilder.CreateIndex(
                name: "IX_Dashboards_TrackerDashboardId",
                table: "Dashboards",
                column: "TrackerDashboardId");

            migrationBuilder.AddForeignKey(
                name: "FK_Dashboards_Dashboards_DepartmentDashboardId",
                table: "Dashboards",
                column: "DepartmentDashboardId",
                principalTable: "Dashboards",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Dashboards_Dashboards_ProjectDashboardId",
                table: "Dashboards",
                column: "ProjectDashboardId",
                principalTable: "Dashboards",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Dashboards_Dashboards_RoadmapDashboardId",
                table: "Dashboards",
                column: "RoadmapDashboardId",
                principalTable: "Dashboards",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Dashboards_Dashboards_TrackerDashboardId",
                table: "Dashboards",
                column: "TrackerDashboardId",
                principalTable: "Dashboards",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Dashboards_Dashboards_DepartmentDashboardId",
                table: "Dashboards");

            migrationBuilder.DropForeignKey(
                name: "FK_Dashboards_Dashboards_ProjectDashboardId",
                table: "Dashboards");

            migrationBuilder.DropForeignKey(
                name: "FK_Dashboards_Dashboards_RoadmapDashboardId",
                table: "Dashboards");

            migrationBuilder.DropForeignKey(
                name: "FK_Dashboards_Dashboards_TrackerDashboardId",
                table: "Dashboards");

            migrationBuilder.DropIndex(
                name: "IX_Dashboards_DepartmentDashboardId",
                table: "Dashboards");

            migrationBuilder.DropIndex(
                name: "IX_Dashboards_ProjectDashboardId",
                table: "Dashboards");

            migrationBuilder.DropIndex(
                name: "IX_Dashboards_RoadmapDashboardId",
                table: "Dashboards");

            migrationBuilder.DropIndex(
                name: "IX_Dashboards_TrackerDashboardId",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "DepartmentDashboardId",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "FilterDepartments",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "FilterPeriod",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "FilterProjectType",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "FilterRag",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "PrintPaperSize",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "ProjectDashboardId",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "RequiredParameter",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "RoadmapDashboardId",
                table: "Dashboards");

            migrationBuilder.DropColumn(
                name: "TrackerDashboardId",
                table: "Dashboards");
        }
    }
}
