using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class TwoCoaches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "other_coach_id",
                table: "ticket_sessions",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "coach_count",
                table: "orders",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.AddColumn<long>(
                name: "second_coach_id",
                table: "orders",
                type: "bigint",
                nullable: true);

            // 3v3 hourly tickets no coach has yet take two from now on; ones already under way stay as they were
            migrationBuilder.Sql("""
                UPDATE orders SET coach_count = 2 FROM services s
                WHERE s.id = orders.service_id AND s.kind = 'Hourly' AND s.name ILIKE '%3v3%' AND orders.custom_title IS NULL
                  AND orders.booster_id IS NULL AND orders.status IN ('AwaitingPayment', 'Open');
                """);

            migrationBuilder.CreateTable(
                name: "ticket_coach_payouts",
                columns: table => new
                {
                    order_id = table.Column<long>(type: "bigint", nullable: false),
                    coach_id = table.Column<long>(type: "bigint", nullable: false),
                    slot = table.Column<int>(type: "integer", nullable: false),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    removed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_coach_payouts", x => new { x.order_id, x.coach_id });
                    table.ForeignKey(
                        name: "FK_ticket_coach_payouts_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ticket_coach_payouts_users_coach_id",
                        column: x => x.coach_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ticket_sessions_other_coach_id",
                table: "ticket_sessions",
                column: "other_coach_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_second_coach_id",
                table: "orders",
                column: "second_coach_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_coach_payouts_coach_id",
                table: "ticket_coach_payouts",
                column: "coach_id");

            migrationBuilder.AddForeignKey(
                name: "FK_orders_users_second_coach_id",
                table: "orders",
                column: "second_coach_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_ticket_sessions_users_other_coach_id",
                table: "ticket_sessions",
                column: "other_coach_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_orders_users_second_coach_id",
                table: "orders");

            migrationBuilder.DropForeignKey(
                name: "FK_ticket_sessions_users_other_coach_id",
                table: "ticket_sessions");

            migrationBuilder.DropTable(
                name: "ticket_coach_payouts");

            migrationBuilder.DropIndex(
                name: "IX_ticket_sessions_other_coach_id",
                table: "ticket_sessions");

            migrationBuilder.DropIndex(
                name: "IX_orders_second_coach_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "other_coach_id",
                table: "ticket_sessions");

            migrationBuilder.DropColumn(
                name: "coach_count",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "second_coach_id",
                table: "orders");
        }
    }
}
