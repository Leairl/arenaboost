using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class PilotServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "fixed_price",
                table: "services",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "account_sharing_accepted_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "is_pilot",
                table: "orders",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 1L,
                column: "fixed_price",
                value: 0m);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 2L,
                column: "fixed_price",
                value: 0m);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 3L,
                column: "fixed_price",
                value: 0m);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 4L,
                column: "fixed_price",
                value: 0m);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 5L,
                column: "fixed_price",
                value: 0m);

            migrationBuilder.InsertData(
                table: "services",
                columns: new[] { "id", "created_at", "description", "fixed_price", "game", "is_active", "kind", "max_rating", "min_rating", "name", "price_per_hour", "price_per_point" },
                values: new object[,]
                {
                    { 6L, new DateTimeOffset(new DateTime(2026, 12, 6, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "A coach plays on your account until you earn the Gladiator title this season. This is account sharing: our coaches connect through VPN services to keep your account as safe as possible.", 0m, "World of Warcraft", false, "Pilot", 0, 0, "Gladiator pilot", 0m, 0m },
                    { 7L, new DateTimeOffset(new DateTime(2026, 12, 6, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "A coach plays on your account until you earn a Rank 1 title, the top of the season's ladder. This is account sharing: our coaches connect through VPN services to keep your account as safe as possible.", 0m, "World of Warcraft", false, "Pilot", 0, 0, "Rank 1 pilot", 0m, 0m }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "services",
                keyColumn: "id",
                keyValue: 6L);

            migrationBuilder.DeleteData(
                table: "services",
                keyColumn: "id",
                keyValue: 7L);

            migrationBuilder.DropColumn(
                name: "fixed_price",
                table: "services");

            migrationBuilder.DropColumn(
                name: "account_sharing_accepted_at",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "is_pilot",
                table: "orders");
        }
    }
}
