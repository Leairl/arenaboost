using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class LfgPaywallOff : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "lfg_settings",
                keyColumn: "id",
                keyValue: 1,
                column: "paywall_enabled",
                value: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "lfg_settings",
                keyColumn: "id",
                keyValue: 1,
                column: "paywall_enabled",
                value: true);
        }
    }
}
