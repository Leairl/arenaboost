using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class OneScreenshotAndRemovedTickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "game_screenshot_url",
                table: "ticket_sessions");

            migrationBuilder.RenameColumn(
                name: "call_screenshot_url",
                table: "ticket_sessions",
                newName: "screenshot_url");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "removed_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "removed_at",
                table: "orders");

            migrationBuilder.RenameColumn(
                name: "screenshot_url",
                table: "ticket_sessions",
                newName: "call_screenshot_url");

            migrationBuilder.AddColumn<string>(
                name: "game_screenshot_url",
                table: "ticket_sessions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }
    }
}
