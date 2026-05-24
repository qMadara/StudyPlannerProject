using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudyPlanner.Migrations
{
    /// <inheritdoc />
    public partial class AddAutoConflictCheck : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "AutoConflictCheckEnabled",
                table: "GoogleCalendarTokens",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: true);

            migrationBuilder.AddColumn<bool>(
                name: "NeedsRescheduling",
                table: "Tasks",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AutoConflictCheckEnabled",
                table: "GoogleCalendarTokens");

            migrationBuilder.DropColumn(
                name: "NeedsRescheduling",
                table: "Tasks");
        }
    }
}
