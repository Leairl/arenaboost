using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class PayPalPayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "keep_in_business",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "pay_pal_send_to",
                table: "users",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "pay_pal_wallet",
                table: "users",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "paypal_batch_id",
                table: "ticket_payouts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "paypal_payout_id",
                table: "ticket_payouts",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "paypal_send_to",
                table: "ticket_payouts",
                type: "character varying(254)",
                maxLength: 254,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "paypal_tried_at",
                table: "ticket_payouts",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "paypal_wallet",
                table: "ticket_payouts",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "stopped",
                table: "ticket_payouts",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_payouts_paypal_batch_id",
                table: "ticket_payouts",
                column: "paypal_batch_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ticket_payouts_paypal_batch_id",
                table: "ticket_payouts");

            migrationBuilder.DropColumn(
                name: "keep_in_business",
                table: "users");

            migrationBuilder.DropColumn(
                name: "pay_pal_send_to",
                table: "users");

            migrationBuilder.DropColumn(
                name: "pay_pal_wallet",
                table: "users");

            migrationBuilder.DropColumn(
                name: "paypal_batch_id",
                table: "ticket_payouts");

            migrationBuilder.DropColumn(
                name: "paypal_payout_id",
                table: "ticket_payouts");

            migrationBuilder.DropColumn(
                name: "paypal_send_to",
                table: "ticket_payouts");

            migrationBuilder.DropColumn(
                name: "paypal_tried_at",
                table: "ticket_payouts");

            migrationBuilder.DropColumn(
                name: "paypal_wallet",
                table: "ticket_payouts");

            migrationBuilder.DropColumn(
                name: "stopped",
                table: "ticket_payouts");
        }
    }
}
