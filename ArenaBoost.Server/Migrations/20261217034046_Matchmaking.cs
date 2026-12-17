using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class Matchmaking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "matchmaking_requests",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    bracket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    character_id = table.Column<long>(type: "bigint", nullable: true),
                    details = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    vod_url = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    staff_reply = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    handled_by_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_matchmaking_requests", x => x.id);
                    table.ForeignKey(
                        name: "FK_matchmaking_requests_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.UpdateData(
                table: "lfg_settings",
                keyColumn: "id",
                keyValue: 1,
                columns: new[] { "monthly_price", "paywall_enabled", "updated_at" },
                values: new object[] { 10m, true, new DateTimeOffset(new DateTime(2026, 12, 17, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });

            migrationBuilder.CreateIndex(
                name: "IX_matchmaking_requests_status_created_at",
                table: "matchmaking_requests",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_matchmaking_requests_user_id_created_at",
                table: "matchmaking_requests",
                columns: new[] { "user_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "matchmaking_requests");

            migrationBuilder.UpdateData(
                table: "lfg_settings",
                keyColumn: "id",
                keyValue: 1,
                columns: new[] { "monthly_price", "paywall_enabled", "updated_at" },
                values: new object[] { 9.99m, false, new DateTimeOffset(new DateTime(2026, 12, 16, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });
        }
    }
}
