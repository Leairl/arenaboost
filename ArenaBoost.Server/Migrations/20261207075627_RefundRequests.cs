using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class RefundRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "refund_request_decided_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "refund_request_reason",
                table: "orders",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "refund_request_reply",
                table: "orders",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "refund_request_status",
                table: "orders",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "refund_requested_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_orders_refund_request_status",
                table: "orders",
                column: "refund_request_status");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_orders_refund_request_status",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "refund_request_decided_at",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "refund_request_reason",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "refund_request_reply",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "refund_request_status",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "refund_requested_at",
                table: "orders");
        }
    }
}
