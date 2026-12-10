using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ActionTracker.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class Add_ProjectMeetings : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProjectMeetings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    ProjectId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    UploadTitle = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    MeetingNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    MeetingDate = table.Column<DateOnly>(type: "date", nullable: true),
                    MeetingTime = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    Location = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    Duration = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    NextMeetingDate = table.Column<DateOnly>(type: "date", nullable: true),
                    Summary = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    IsConfidentialInDocument = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    FailureKind = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                    FailureMessage = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    FileSha256 = table.Column<string>(type: "char(64)", unicode: false, fixedLength: true, maxLength: 64, nullable: false),
                    ConverterJobId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    PagesDone = table.Column<int>(type: "int", nullable: true),
                    PagesTotal = table.Column<int>(type: "int", nullable: true),
                    Warning = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
                    Model = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    InputTokens = table.Column<long>(type: "bigint", nullable: true),
                    OutputTokens = table.Column<long>(type: "bigint", nullable: true),
                    Cost = table.Column<decimal>(type: "decimal(18,6)", precision: 18, scale: 6, nullable: true),
                    DurationMs = table.Column<long>(type: "bigint", nullable: true),
                    PromptVersion = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ExtractionJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    UploadedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false, defaultValueSql: "GETUTCDATE()"),
                    ReadyAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    AttemptCount = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    AttemptStartedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    FileSentAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsDeleted = table.Column<bool>(type: "bit", nullable: false, defaultValue: false),
                    DeletedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DeletedByUserId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectMeetings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectMeetings_AspNetUsers_UploadedByUserId",
                        column: x => x.UploadedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ProjectMeetings_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ProjectMeetingActions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false, defaultValueSql: "NEWID()"),
                    MeetingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    ExtractedNumber = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                    ExtractedDescription = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    ExtractedOwner = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    ExtractedDueDate = table.Column<DateOnly>(type: "date", nullable: true),
                    ExtractedStatus = table.Column<int>(type: "int", nullable: false, defaultValue: 1),
                    ExtractedPriority = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: true),
                    ExtractedNotes = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true),
                    RelatedDiscussionItem = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Title = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(max)", maxLength: 5000, nullable: true),
                    AssigneeIdsJson = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: false, defaultValue: "[]"),
                    PlannedStart = table.Column<DateOnly>(type: "date", nullable: true),
                    PlannedEnd = table.Column<DateOnly>(type: "date", nullable: true),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    MilestoneId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    State = table.Column<int>(type: "int", nullable: false),
                    CreatedActionItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedItemAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectMeetingActions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectMeetingActions_ProjectMeetings_MeetingId",
                        column: x => x.MeetingId,
                        principalTable: "ProjectMeetings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMeetingActions_CreatedActionItemId",
                table: "ProjectMeetingActions",
                column: "CreatedActionItemId",
                filter: "[CreatedActionItemId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMeetingActions_MeetingId_SortOrder",
                table: "ProjectMeetingActions",
                columns: new[] { "MeetingId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMeetings_ProjectId_FileSha256",
                table: "ProjectMeetings",
                columns: new[] { "ProjectId", "FileSha256" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMeetings_ProjectId_Status",
                table: "ProjectMeetings",
                columns: new[] { "ProjectId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectMeetings_UploadedByUserId_AttemptStartedAt",
                table: "ProjectMeetings",
                columns: new[] { "UploadedByUserId", "AttemptStartedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProjectMeetingActions");

            migrationBuilder.DropTable(
                name: "ProjectMeetings");
        }
    }
}
