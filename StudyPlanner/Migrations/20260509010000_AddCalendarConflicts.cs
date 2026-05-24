using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudyPlanner.Migrations
{
    /// <inheritdoc />
    public partial class AddCalendarConflicts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoRescheduleEnabled",
                table: "GoogleCalendarTokens",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTime>(
                name: "LastConflictCheckAt",
                table: "GoogleCalendarTokens",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CalendarConflicts",
                columns: table => new
                {
                    CalendarConflictId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    UserId = table.Column<int>(type: "int", nullable: false),
                    TaskItemId = table.Column<int>(type: "int", nullable: true),
                    ReminderId = table.Column<int>(type: "int", nullable: true),
                    ConflictingEventTitle = table.Column<string>(type: "longtext", nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ConflictStart = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ConflictEnd = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    IsResolved = table.Column<bool>(type: "tinyint(1)", nullable: false, defaultValue: false),
                    DetectedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CalendarConflicts", x => x.CalendarConflictId);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_CalendarConflicts_UserId",
                table: "CalendarConflicts",
                column: "UserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "CalendarConflicts");

            migrationBuilder.DropColumn(
                name: "AutoRescheduleEnabled",
                table: "GoogleCalendarTokens");

            migrationBuilder.DropColumn(
                name: "LastConflictCheckAt",
                table: "GoogleCalendarTokens");
        }
    }
}
