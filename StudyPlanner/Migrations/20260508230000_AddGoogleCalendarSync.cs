using System;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudyPlanner.Migrations
{
    /// <inheritdoc />
    public partial class AddGoogleCalendarSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "GoogleCalendarEventId",
                table: "Tasks",
                type: "longtext",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "GoogleCalendarEventId",
                table: "Reminders",
                type: "longtext",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "GoogleCalendarTokens",
                columns: table => new
                {
                    GoogleCalendarTokenId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("MySql:ValueGenerationStrategy", MySqlValueGenerationStrategy.IdentityColumn),
                    UserId        = table.Column<int>(type: "int", nullable: false),
                    AccessToken   = table.Column<string>(type: "longtext", nullable: false),
                    RefreshToken  = table.Column<string>(type: "longtext", nullable: false),
                    ExpiresAt     = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt     = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    LastSyncedAt  = table.Column<DateTime>(type: "datetime(6)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GoogleCalendarTokens", x => x.GoogleCalendarTokenId);
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "GoogleCalendarTokens");

            migrationBuilder.DropColumn(name: "GoogleCalendarEventId", table: "Tasks");
            migrationBuilder.DropColumn(name: "GoogleCalendarEventId", table: "Reminders");
        }
    }
}
