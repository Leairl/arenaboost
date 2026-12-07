using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class GuaranteedRatingTo2100 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 1L,
                column: "max_rating",
                value: 2100);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 2L,
                column: "max_rating",
                value: 2100);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 3L,
                column: "max_rating",
                value: 2100);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 1L,
                column: "max_rating",
                value: 2400);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 2L,
                column: "max_rating",
                value: 2700);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 3L,
                column: "max_rating",
                value: 2400);
        }
    }
}
