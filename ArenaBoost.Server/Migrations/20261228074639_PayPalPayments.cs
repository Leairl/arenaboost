using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class PayPalPayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "paypal_capture_id",
                table: "orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "paypal_claimed_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "paypal_order_id",
                table: "orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_orders_paypal_capture_id",
                table: "orders",
                column: "paypal_capture_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_orders_paypal_capture_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "paypal_capture_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "paypal_claimed_at",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "paypal_order_id",
                table: "orders");
        }
    }
}
