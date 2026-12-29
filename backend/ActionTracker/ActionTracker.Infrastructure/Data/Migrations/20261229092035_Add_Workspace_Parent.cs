using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_Workspace_Parent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ParentWorkspaceId",
                table: "Workspaces",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Workspaces_ParentWorkspaceId",
                table: "Workspaces",
                column: "ParentWorkspaceId");

            migrationBuilder.AddForeignKey(
                name: "FK_Workspaces_Workspaces_ParentWorkspaceId",
                table: "Workspaces",
                column: "ParentWorkspaceId",
                principalTable: "Workspaces",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Workspaces_Workspaces_ParentWorkspaceId",
                table: "Workspaces");

            migrationBuilder.DropIndex(
                name: "IX_Workspaces_ParentWorkspaceId",
                table: "Workspaces");

            migrationBuilder.DropColumn(
                name: "ParentWorkspaceId",
                table: "Workspaces");
        }
    }
}
