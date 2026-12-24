using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class HourlyPriceByRating : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "high_rating",
                table: "services",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "high_rating_price_per_hour",
                table: "services",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 1L,
                columns: new[] { "high_rating", "high_rating_price_per_hour" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 2L,
                columns: new[] { "high_rating", "high_rating_price_per_hour" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 3L,
                columns: new[] { "high_rating", "high_rating_price_per_hour" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 4L,
                columns: new[] { "high_rating", "high_rating_price_per_hour", "max_rating", "min_rating", "price_per_hour" },
                values: new object[] { 2300, 30m, 2700, 0, 25m });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 5L,
                columns: new[] { "high_rating", "high_rating_price_per_hour", "min_rating", "price_per_hour" },
                values: new object[] { 2300, 60m, 0, 50m });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 6L,
                columns: new[] { "high_rating", "high_rating_price_per_hour" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 7L,
                columns: new[] { "high_rating", "high_rating_price_per_hour" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 8L,
                columns: new[] { "high_rating", "high_rating_price_per_hour" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 9L,
                columns: new[] { "high_rating", "high_rating_price_per_hour" },
                values: new object[] { null, null });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 10L,
                columns: new[] { "high_rating", "high_rating_price_per_hour" },
                values: new object[] { null, null });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "high_rating",
                table: "services");

            migrationBuilder.DropColumn(
                name: "high_rating_price_per_hour",
                table: "services");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 4L,
                columns: new[] { "max_rating", "min_rating", "price_per_hour" },
                values: new object[] { 2400, 1400, 20m });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 5L,
                columns: new[] { "min_rating", "price_per_hour" },
                values: new object[] { 1400, 25m });
        }
    }
}
