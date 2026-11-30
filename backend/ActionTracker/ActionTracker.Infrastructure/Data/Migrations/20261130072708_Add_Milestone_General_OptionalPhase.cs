using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <summary>
    /// WO-2026-11 P-4. (1) Milestones.Phase becomes nullable — a phase is optional
    /// (AM-1); the default 1 stays for older code that leaves the column out of an
    /// INSERT, no value changes. (2) Milestones.IsGeneral marks the project's General
    /// milestone (AM-2), 0 on every existing row. (3) A filtered unique index keeps at
    /// most one live General milestone per project; IX_Milestones_ProjectId stays.
    /// No backfill, no existing value or date changed.
    /// </summary>
    public partial class Add_Milestone_General_OptionalPhase : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "Phase",
                table: "Milestones",
                type: "int",
                nullable: true,
                defaultValue: 1,
                oldClrType: typeof(int),
                oldType: "int",
                oldDefaultValue: 1);

            migrationBuilder.AddColumn<bool>(
                name: "IsGeneral",
                table: "Milestones",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Milestones_ProjectId_General",
                table: "Milestones",
                column: "ProjectId",
                unique: true,
                filter: "[IsGeneral] = 1 AND [IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Milestones_ProjectId_General",
                table: "Milestones");

            migrationBuilder.DropColumn(
                name: "IsGeneral",
                table: "Milestones");

            // Rolling back turns "no phase" into Initiation (the value older code would
            // have stored); NOT NULL cannot be restored while NULLs exist.
            migrationBuilder.Sql("UPDATE [Milestones] SET [Phase] = 1 WHERE [Phase] IS NULL;");

            migrationBuilder.AlterColumn<int>(
                name: "Phase",
                table: "Milestones",
                type: "int",
                nullable: false,
                defaultValue: 1,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true,
                oldDefaultValue: 1);
        }
    }
}
