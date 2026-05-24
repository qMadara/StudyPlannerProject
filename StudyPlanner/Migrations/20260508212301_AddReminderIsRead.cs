using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudyPlanner.Migrations
{
    /// <inheritdoc />
    public partial class AddReminderIsRead : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsRead",
                table: "Reminders",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_Reminders_TaskId",
                table: "Reminders",
                column: "TaskId");

            migrationBuilder.AddForeignKey(
                name: "FK_Reminders_Tasks_TaskId",
                table: "Reminders",
                column: "TaskId",
                principalTable: "Tasks",
                principalColumn: "TaskItemId",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Reminders_Tasks_TaskId",
                table: "Reminders");

            migrationBuilder.DropIndex(
                name: "IX_Reminders_TaskId",
                table: "Reminders");

            migrationBuilder.DropColumn(
                name: "IsRead",
                table: "Reminders");
        }
    }
}
