using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class RenameBoosterToCoach : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // pending sign-up requests for the old role name
            migrationBuilder.Sql("UPDATE users SET requested_role = 'Coach' WHERE requested_role = 'Booster';");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: 3L,
                columns: new[] { "concurrency_stamp", "name", "normalized_name" },
                values: new object[] { "seed-coach", "Coach", "COACH" });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 3L,
                column: "description",
                value: "Rating coaching in Solo Shuffle.");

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
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE users SET requested_role = 'Booster' WHERE requested_role = 'Coach';");

            migrationBuilder.UpdateData(
                table: "roles",
                keyColumn: "id",
                keyValue: 3L,
                columns: new[] { "concurrency_stamp", "name", "normalized_name" },
                values: new object[] { "seed-booster", "Booster", "BOOSTER" });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 3L,
                column: "description",
                value: "Rating boost in Solo Shuffle.");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 4L,
                column: "description",
                value: "Play 2v2 with a booster, paid by the hour.");

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 5L,
                column: "description",
                value: "Play 3v3 with boosters, paid by the hour.");
        }
    }
}
