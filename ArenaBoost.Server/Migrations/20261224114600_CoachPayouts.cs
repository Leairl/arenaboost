using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class CoachPayouts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "stripe_account_id",
                table: "users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "stripe_details_submitted",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "stripe_payouts_enabled",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "stripe_transfers_active",
                table: "users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "completed_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "gross_cents",
                table: "orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "net_cents",
                table: "orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "payout_refunded_cents",
                table: "orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stripe_charge_id",
                table: "orders",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "stripe_fee_cents",
                table: "orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "stripe_transfer_group",
                table: "orders",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ticket_payouts",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    order_id = table.Column<long>(type: "bigint", nullable: false),
                    recipient_id = table.Column<long>(type: "bigint", nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    slot = table.Column<int>(type: "integer", nullable: false),
                    transfer_amount_cents = table.Column<long>(type: "bigint", nullable: false),
                    payout_status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    stripe_transfer_id = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    key_version = table.Column<int>(type: "integer", nullable: false),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    claimed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    paid_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    settled_by_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_payouts", x => x.id);
                    table.ForeignKey(
                        name: "FK_ticket_payouts_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ticket_payouts_users_recipient_id",
                        column: x => x.recipient_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_users_stripe_account_id",
                table: "users",
                column: "stripe_account_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_payouts_order_id_recipient_id_role_slot",
                table: "ticket_payouts",
                columns: new[] { "order_id", "recipient_id", "role", "slot" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_payouts_payout_status_recipient_id",
                table: "ticket_payouts",
                columns: new[] { "payout_status", "recipient_id" });

            migrationBuilder.CreateIndex(
                name: "IX_ticket_payouts_recipient_id",
                table: "ticket_payouts",
                column: "recipient_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_payouts_stripe_transfer_id",
                table: "ticket_payouts",
                column: "stripe_transfer_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ticket_payouts");

            migrationBuilder.DropIndex(
                name: "IX_users_stripe_account_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "stripe_account_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "stripe_details_submitted",
                table: "users");

            migrationBuilder.DropColumn(
                name: "stripe_payouts_enabled",
                table: "users");

            migrationBuilder.DropColumn(
                name: "stripe_transfers_active",
                table: "users");

            migrationBuilder.DropColumn(
                name: "completed_at",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "gross_cents",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "net_cents",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "payout_refunded_cents",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "stripe_charge_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "stripe_fee_cents",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "stripe_transfer_group",
                table: "orders");
        }
    }
}
