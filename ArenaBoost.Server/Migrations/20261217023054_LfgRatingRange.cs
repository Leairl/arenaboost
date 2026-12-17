using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class LfgRatingRange : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // entries already in the queue keep the ±300 they were matched with before ranges existed
            migrationBuilder.AddColumn<int>(
                name: "rating_range",
                table: "lfg_queue_entries",
                type: "integer",
                nullable: false,
                defaultValue: 300);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "rating_range",
                table: "lfg_queue_entries");
        }
    }
}
