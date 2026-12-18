using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class TimeGuaranteesTitleAndVod : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "guaranteed_hours",
                table: "orders",
                type: "numeric(5,1)",
                precision: 5,
                scale: 1,
                nullable: true);

            // 3v3 time guarantees. Written as SQL, not the generated UpdateData, which would put back the seeded prices
            // over the ones set in Admin → Services: this only adds the hours to each bracket.
            migrationBuilder.Sql("""
                UPDATE services
                SET rating_brackets = (
                    SELECT jsonb_agg(
                        CASE b->>'To'
                            WHEN '1600' THEN b || '{"GuaranteedHours": 3}'
                            WHEN '1800' THEN b || '{"GuaranteedHours": 5}'
                            WHEN '2100' THEN b || '{"GuaranteedHours": 7}'
                            WHEN '2300' THEN b || '{"GuaranteedHours": 9}'
                            ELSE b
                        END ORDER BY n)
                    FROM jsonb_array_elements(rating_brackets) WITH ORDINALITY AS t(b, n))
                WHERE id = 2 AND kind = 'GuaranteedRating' AND jsonb_array_length(rating_brackets) > 0;
                """);

            migrationBuilder.InsertData(
                table: "services",
                columns: new[] { "id", "created_at", "description", "fixed_price", "game", "is_active", "kind", "max_rating", "min_rating", "name", "price_per_hour", "rating_brackets" },
                values: new object[,]
                {
                    { 8L, new DateTimeOffset(new DateTime(2026, 12, 6, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Earn Gladiator on your own account. You play 3v3 alongside our coaches: first to 2300 rating, then the 50 wins that finish it.", 575.73m, "World of Warcraft", true, "Title", 0, 0, "Road to Gladiator", 0m, "[]" },
                    { 9L, new DateTimeOffset(new DateTime(2026, 12, 6, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Get in a call with a pro and go through your games together, one on one.", 0m, "World of Warcraft", true, "VodReview", 0, 0, "VOD review", 30m, "[]" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "services",
                keyColumn: "id",
                keyValue: 8L);

            migrationBuilder.DeleteData(
                table: "services",
                keyColumn: "id",
                keyValue: 9L);

            migrationBuilder.DropColumn(
                name: "guaranteed_hours",
                table: "orders");

            migrationBuilder.Sql("""
                UPDATE services
                SET rating_brackets = (
                    SELECT jsonb_agg(b - 'GuaranteedHours' ORDER BY n)
                    FROM jsonb_array_elements(rating_brackets) WITH ORDINALITY AS t(b, n))
                WHERE kind = 'GuaranteedRating' AND jsonb_array_length(rating_brackets) > 0;
                """);
        }
    }
}
