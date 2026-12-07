using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class StripePayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "paid_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stripe_checkout_session_id",
                table: "orders",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stripe_payment_intent_id",
                table: "orders",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            // orders placed before payments existed were never charged online; treat them as open
            migrationBuilder.Sql("UPDATE orders SET status = 'Open' WHERE status = 'Pending';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE orders SET status = 'Pending' WHERE status IN ('Open', 'AwaitingPayment');");

            migrationBuilder.DropColumn(
                name: "paid_at",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "stripe_checkout_session_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "stripe_payment_intent_id",
                table: "orders");
        }
    }
}
