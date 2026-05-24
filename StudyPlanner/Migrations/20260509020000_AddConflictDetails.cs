using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudyPlanner.Migrations
{
    /// <inheritdoc />
    public partial class AddConflictDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StudyPlannerItemType",
                table: "CalendarConflicts",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Unknown");

            migrationBuilder.AddColumn<string>(
                name: "StudyPlannerTitle",
                table: "CalendarConflicts",
                type: "varchar(500)",
                maxLength: 500,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "GoogleCalendarEventId",
                table: "CalendarConflicts",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SuggestedNewStart",
                table: "CalendarConflicts",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SuggestedNewEnd",
                table: "CalendarConflicts",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Status",
                table: "CalendarConflicts",
                type: "varchar(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Active");

            // Back-fill Status from IsResolved for any existing rows
            migrationBuilder.Sql(
                "UPDATE `CalendarConflicts` SET `Status` = CASE WHEN `IsResolved` = 1 THEN 'Resolved' ELSE 'Active' END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "StudyPlannerItemType", table: "CalendarConflicts");
            migrationBuilder.DropColumn(name: "StudyPlannerTitle",    table: "CalendarConflicts");
            migrationBuilder.DropColumn(name: "GoogleCalendarEventId", table: "CalendarConflicts");
            migrationBuilder.DropColumn(name: "SuggestedNewStart",    table: "CalendarConflicts");
            migrationBuilder.DropColumn(name: "SuggestedNewEnd",      table: "CalendarConflicts");
            migrationBuilder.DropColumn(name: "Status",               table: "CalendarConflicts");
        }
    }
}
