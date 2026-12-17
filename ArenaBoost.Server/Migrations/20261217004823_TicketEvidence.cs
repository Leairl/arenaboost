using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class TicketEvidence : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "billing_email",
                table: "orders",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "billing_name",
                table: "orders",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "card_brand",
                table: "orders",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "card_country",
                table: "orders",
                type: "character varying(2)",
                maxLength: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "dispute_amount",
                table: "orders",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "dispute_evidence_due_by",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "dispute_id",
                table: "orders",
                type: "character varying(255)",
                maxLength: 255,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "dispute_reason",
                table: "orders",
                type: "character varying(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "dispute_status",
                table: "orders",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "disputed_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payment_last4",
                table: "orders",
                type: "character varying(4)",
                maxLength: 4,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "payment_method_type",
                table: "orders",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "payment_processing_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "three_d_secure_result",
                table: "orders",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ticket_agreements",
                columns: table => new
                {
                    order_id = table.Column<long>(type: "bigint", nullable: false),
                    version = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    text = table.Column<string>(type: "character varying(10000)", maxLength: 10000, nullable: false),
                    text_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    signed_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    billing_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    signed_by_user_id = table.Column<long>(type: "bigint", nullable: true),
                    ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_agreements", x => x.order_id);
                    table.ForeignKey(
                        name: "FK_ticket_agreements_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ticket_agreements_users_signed_by_user_id",
                        column: x => x.signed_by_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ticket_events",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    order_id = table.Column<long>(type: "bigint", nullable: false),
                    kind = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    detail = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    actor_role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    actor_user_id = table.Column<long>(type: "bigint", nullable: true),
                    ip = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    user_agent = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_events", x => x.id);
                    table.ForeignKey(
                        name: "FK_ticket_events_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ticket_events_users_actor_user_id",
                        column: x => x.actor_user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ticket_sessions",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    order_id = table.Column<long>(type: "bigint", nullable: false),
                    coach_id = table.Column<long>(type: "bigint", nullable: false),
                    held_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    minutes = table.Column<int>(type: "integer", nullable: false),
                    summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    questioned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    question_note = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_sessions", x => x.id);
                    table.ForeignKey(
                        name: "FK_ticket_sessions_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ticket_sessions_users_coach_id",
                        column: x => x.coach_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_orders_stripe_payment_intent_id",
                table: "orders",
                column: "stripe_payment_intent_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_agreements_signed_by_user_id",
                table: "ticket_agreements",
                column: "signed_by_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_events_actor_user_id",
                table: "ticket_events",
                column: "actor_user_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_events_order_id_at",
                table: "ticket_events",
                columns: new[] { "order_id", "at" });

            migrationBuilder.CreateIndex(
                name: "IX_ticket_sessions_coach_id",
                table: "ticket_sessions",
                column: "coach_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_sessions_order_id_held_at",
                table: "ticket_sessions",
                columns: new[] { "order_id", "held_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ticket_agreements");

            migrationBuilder.DropTable(
                name: "ticket_events");

            migrationBuilder.DropTable(
                name: "ticket_sessions");

            migrationBuilder.DropIndex(
                name: "IX_orders_stripe_payment_intent_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "billing_email",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "billing_name",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "card_brand",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "card_country",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "dispute_amount",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "dispute_evidence_due_by",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "dispute_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "dispute_reason",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "dispute_status",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "disputed_at",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "payment_last4",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "payment_method_type",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "payment_processing_at",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "three_d_secure_result",
                table: "orders");
        }
    }
}
