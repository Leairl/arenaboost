using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class CustomTicketsAndSessionProof : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "discord_log",
                table: "ticket_sessions",
                type: "character varying(8000)",
                maxLength: 8000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "discord_url",
                table: "ticket_sessions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "vod_url",
                table: "ticket_sessions",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "custom_description",
                table: "orders",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "custom_title",
                table: "orders",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "policy_accepted_at",
                table: "matchmaking_subscriptions",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "policy_accepted_ip",
                table: "matchmaking_subscriptions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "policy_version",
                table: "matchmaking_subscriptions",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 1L,
                column: "is_active",
                value: false);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 2L,
                column: "is_active",
                value: false);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 4L,
                column: "description",
                value: "Live 2v2 coaching by the hour. You play your own character with your coach in the group, and get instruction as you play. You pay for coaching time; no rating is promised.");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 5L,
                column: "description",
                value: "Live 3v3 coaching by the hour. You play your own character with your coaches in the group, and get instruction as you play. You pay for coaching time; no rating is promised.");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 8L,
                column: "is_active",
                value: false);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 9L,
                column: "description",
                value: "A one-on-one call where a coach goes through recordings of your games with you and explains what to work on. Paid by the hour; no rating is promised.");

            migrationBuilder.InsertData(
                table: "services",
                columns: new[] { "id", "created_at", "description", "fixed_price", "game", "is_active", "kind", "max_rating", "min_rating", "name", "price_per_hour", "rating_brackets" },
                values: new object[] { 10L, new DateTimeOffset(new DateTime(2026, 12, 6, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "", 0m, "World of Warcraft", true, "Custom", 0, 0, "Custom service", 0m, "[]" });
        
            // guaranteed-rating, pilot and title services are no longer sold, including any that admins added or put on sale
            migrationBuilder.Sql("UPDATE services SET is_active = false WHERE kind IN ('GuaranteedRating', 'Pilot', 'Title');");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "services",
                keyColumn: "id",
                keyValue: 10L);

            migrationBuilder.DropColumn(
                name: "discord_log",
                table: "ticket_sessions");

            migrationBuilder.DropColumn(
                name: "discord_url",
                table: "ticket_sessions");

            migrationBuilder.DropColumn(
                name: "vod_url",
                table: "ticket_sessions");

            migrationBuilder.DropColumn(
                name: "custom_description",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "custom_title",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "policy_accepted_at",
                table: "matchmaking_subscriptions");

            migrationBuilder.DropColumn(
                name: "policy_accepted_ip",
                table: "matchmaking_subscriptions");

            migrationBuilder.DropColumn(
                name: "policy_version",
                table: "matchmaking_subscriptions");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 1L,
                column: "is_active",
                value: true);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 2L,
                column: "is_active",
                value: true);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 4L,
                column: "description",
                value: "Play 2v2 with a coach, paid by the hour.");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 5L,
                column: "description",
                value: "Play 3v3 with coaches, paid by the hour.");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 8L,
                column: "is_active",
                value: true);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 9L,
                column: "description",
                value: "Get in a call with a pro and go through your games together, one on one.");
        }
    }
}
