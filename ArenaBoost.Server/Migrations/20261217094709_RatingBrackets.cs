using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class RatingBrackets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "rating_brackets",
                table: "services",
                type: "jsonb",
                nullable: false,
                defaultValue: "[]");

            // services added in the admin area keep their price as one bracket over their whole range;
            // the seeded ones get their brackets just below
            migrationBuilder.Sql("""
                UPDATE services
                SET rating_brackets = jsonb_build_array(jsonb_build_object(
                    'From', min_rating, 'To', max_rating, 'PricePerPoint', price_per_point))
                WHERE kind = 'GuaranteedRating' AND max_rating > min_rating AND price_per_point > 0;
                """);

            migrationBuilder.DropColumn(
                name: "price_per_point",
                table: "services");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 1L,
                columns: new[] { "max_rating", "rating_brackets" },
                values: new object[] { 2300, "[{\"From\":0,\"To\":1400,\"PricePerPoint\":0.016},{\"From\":1400,\"To\":1600,\"PricePerPoint\":0.09},{\"From\":1600,\"To\":1800,\"PricePerPoint\":0.12},{\"From\":1800,\"To\":2000,\"PricePerPoint\":0.19},{\"From\":2000,\"To\":2100,\"PricePerPoint\":0.28},{\"From\":2100,\"To\":2200,\"PricePerPoint\":0.38},{\"From\":2200,\"To\":2300,\"PricePerPoint\":0.52}]" });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 2L,
                columns: new[] { "max_rating", "rating_brackets" },
                values: new object[] { 2300, "[{\"From\":0,\"To\":1400,\"PricePerPoint\":0.02},{\"From\":1400,\"To\":1600,\"PricePerPoint\":0.10},{\"From\":1600,\"To\":1800,\"PricePerPoint\":0.19},{\"From\":1800,\"To\":2000,\"PricePerPoint\":0.33},{\"From\":2000,\"To\":2100,\"PricePerPoint\":0.37},{\"From\":2100,\"To\":2200,\"PricePerPoint\":0.55},{\"From\":2200,\"To\":2300,\"PricePerPoint\":0.75}]" });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 3L,
                column: "rating_brackets",
                value: "[{\"From\":0,\"To\":2100,\"PricePerPoint\":0.15}]");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 4L,
                column: "rating_brackets",
                value: "[]");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 5L,
                column: "rating_brackets",
                value: "[]");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 6L,
                column: "rating_brackets",
                value: "[]");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 7L,
                column: "rating_brackets",
                value: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "rating_brackets",
                table: "services");

            migrationBuilder.AddColumn<decimal>(
                name: "price_per_point",
                table: "services",
                type: "numeric(10,4)",
                precision: 10,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 1L,
                columns: new[] { "max_rating", "price_per_point" },
                values: new object[] { 2100, 0.10m });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 2L,
                columns: new[] { "max_rating", "price_per_point" },
                values: new object[] { 2100, 0.12m });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 3L,
                column: "price_per_point",
                value: 0.15m);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 4L,
                column: "price_per_point",
                value: 0m);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 5L,
                column: "price_per_point",
                value: 0m);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 6L,
                column: "price_per_point",
                value: 0m);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 7L,
                column: "price_per_point",
                value: 0m);
        }
    }
}
