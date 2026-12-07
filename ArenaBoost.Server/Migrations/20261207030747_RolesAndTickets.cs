using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class RolesAndTickets : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "contact",
                table: "orders",
                newName: "discord_id");

            migrationBuilder.AddColumn<string>(
                name: "discord_id",
                table: "users",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "referral_code",
                table: "users",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "referred_by_id",
                table: "users",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "requested_role",
                table: "users",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                table: "services",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<decimal>(
                name: "price_per_hour",
                table: "services",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AlterColumn<int>(
                name: "id",
                table: "role_claims",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer")
                .Annotation("Npgsql:IdentitySequenceOptions", "'1000', '1', '', '', 'False', '1'")
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn)
                .OldAnnotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            migrationBuilder.AddColumn<decimal>(
                name: "advertiser_earning",
                table: "orders",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<long>(
                name: "advertiser_id",
                table: "orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "booster_earning",
                table: "orders",
                type: "numeric(10,2)",
                precision: 10,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<long>(
                name: "booster_id",
                table: "orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "buyer_id",
                table: "orders",
                type: "bigint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "character_url",
                table: "orders",
                type: "character varying(300)",
                maxLength: 300,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "discord_group_ready_at",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "hours",
                table: "orders",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "reference",
                table: "orders",
                type: "character varying(12)",
                maxLength: 12,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "ticket_messages",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    order_id = table.Column<long>(type: "bigint", nullable: false),
                    author_id = table.Column<long>(type: "bigint", nullable: true),
                    author_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    author_role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_messages", x => x.id);
                    table.ForeignKey(
                        name: "FK_ticket_messages_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ticket_messages_users_author_id",
                        column: x => x.author_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "ticket_requests",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    order_id = table.Column<long>(type: "bigint", nullable: false),
                    booster_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decided_by_id = table.Column<long>(type: "bigint", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ticket_requests", x => x.id);
                    table.ForeignKey(
                        name: "FK_ticket_requests_orders_order_id",
                        column: x => x.order_id,
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ticket_requests_users_booster_id",
                        column: x => x.booster_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ticket_requests_users_decided_by_id",
                        column: x => x.decided_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.InsertData(
                table: "roles",
                columns: new[] { "id", "concurrency_stamp", "name", "normalized_name" },
                values: new object[,]
                {
                    { 2L, "seed-buyer", "Buyer", "BUYER" },
                    { 3L, "seed-booster", "Booster", "BOOSTER" },
                    { 4L, "seed-advertiser", "Advertiser", "ADVERTISER" }
                });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 1L,
                columns: new[] { "description", "kind", "name", "price_per_hour" },
                values: new object[] { "We get you to the target rating in the 2v2 bracket.", "GuaranteedRating", "2v2 Guaranteed rating", 0m });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 2L,
                columns: new[] { "description", "kind", "name", "price_per_hour" },
                values: new object[] { "We get you to the target rating in the 3v3 bracket.", "GuaranteedRating", "3v3 Guaranteed rating", 0m });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 3L,
                columns: new[] { "is_active", "kind", "price_per_hour" },
                values: new object[] { false, "GuaranteedRating", 0m });

            migrationBuilder.InsertData(
                table: "services",
                columns: new[] { "id", "created_at", "description", "game", "is_active", "kind", "max_rating", "min_rating", "name", "price_per_hour", "price_per_point" },
                values: new object[,]
                {
                    { 4L, new DateTimeOffset(new DateTime(2026, 12, 6, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Play 2v2 with a booster, paid by the hour.", "World of Warcraft", true, "Hourly", 2400, 1400, "2v2 Hourly", 20m, 0m },
                    { 5L, new DateTimeOffset(new DateTime(2026, 12, 6, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)), "Play 3v3 with boosters, paid by the hour.", "World of Warcraft", true, "Hourly", 2700, 1400, "3v3 Hourly", 25m, 0m }
                });

            migrationBuilder.InsertData(
                table: "role_claims",
                columns: new[] { "id", "claim_type", "claim_value", "role_id" },
                values: new object[,]
                {
                    { 1, "permission", "tickets.create", 2L },
                    { 2, "permission", "tickets.view_own", 2L },
                    { 3, "permission", "tickets.message", 2L },
                    { 4, "permission", "tickets.view_open", 3L },
                    { 5, "permission", "tickets.request", 3L },
                    { 6, "permission", "tickets.view_assigned", 3L },
                    { 7, "permission", "earnings.view", 3L },
                    { 8, "permission", "tickets.create_for_customer", 4L },
                    { 9, "permission", "tickets.view_referred", 4L },
                    { 10, "permission", "tickets.message", 4L },
                    { 11, "permission", "earnings.view", 4L }
                });

            // rows from before this migration
            migrationBuilder.Sql("UPDATE services SET kind = 'GuaranteedRating' WHERE kind = '';");
            migrationBuilder.Sql("UPDATE orders SET reference = upper(substr(md5(random()::text || id::text), 1, 8)) WHERE reference = '';");
            migrationBuilder.Sql("UPDATE orders SET booster_earning = quoted_price WHERE booster_earning = 0;");
            // accounts made before roles existed become Buyers
            migrationBuilder.Sql("""
                INSERT INTO user_roles (user_id, role_id)
                SELECT u.id, 2 FROM users u
                WHERE NOT EXISTS (SELECT 1 FROM user_roles ur WHERE ur.user_id = u.id);
                """);

            migrationBuilder.CreateIndex(
                name: "IX_users_referral_code",
                table: "users",
                column: "referral_code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_users_referred_by_id",
                table: "users",
                column: "referred_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_advertiser_id",
                table: "orders",
                column: "advertiser_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_booster_id",
                table: "orders",
                column: "booster_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_buyer_id",
                table: "orders",
                column: "buyer_id");

            migrationBuilder.CreateIndex(
                name: "IX_orders_reference",
                table: "orders",
                column: "reference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_messages_author_id",
                table: "ticket_messages",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_messages_order_id_created_at",
                table: "ticket_messages",
                columns: new[] { "order_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_ticket_requests_booster_id",
                table: "ticket_requests",
                column: "booster_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_requests_decided_by_id",
                table: "ticket_requests",
                column: "decided_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_ticket_requests_order_id_booster_id",
                table: "ticket_requests",
                columns: new[] { "order_id", "booster_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ticket_requests_status_created_at",
                table: "ticket_requests",
                columns: new[] { "status", "created_at" });

            migrationBuilder.AddForeignKey(
                name: "FK_orders_users_advertiser_id",
                table: "orders",
                column: "advertiser_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_orders_users_booster_id",
                table: "orders",
                column: "booster_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_orders_users_buyer_id",
                table: "orders",
                column: "buyer_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_users_users_referred_by_id",
                table: "users",
                column: "referred_by_id",
                principalTable: "users",
                principalColumn: "id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_orders_users_advertiser_id",
                table: "orders");

            migrationBuilder.DropForeignKey(
                name: "FK_orders_users_booster_id",
                table: "orders");

            migrationBuilder.DropForeignKey(
                name: "FK_orders_users_buyer_id",
                table: "orders");

            migrationBuilder.DropForeignKey(
                name: "FK_users_users_referred_by_id",
                table: "users");

            migrationBuilder.DropTable(
                name: "ticket_messages");

            migrationBuilder.DropTable(
                name: "ticket_requests");

            migrationBuilder.DropIndex(
                name: "IX_users_referral_code",
                table: "users");

            migrationBuilder.DropIndex(
                name: "IX_users_referred_by_id",
                table: "users");

            migrationBuilder.DropIndex(
                name: "IX_orders_advertiser_id",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "IX_orders_booster_id",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "IX_orders_buyer_id",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "IX_orders_reference",
                table: "orders");

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 1);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 2);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 3);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 4);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 5);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 6);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 7);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 8);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 9);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 10);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 11);

            migrationBuilder.DeleteData(
                table: "services",
                keyColumn: "id",
                keyValue: 4L);

            migrationBuilder.DeleteData(
                table: "services",
                keyColumn: "id",
                keyValue: 5L);

            migrationBuilder.DeleteData(
                table: "roles",
                keyColumn: "id",
                keyValue: 2L);

            migrationBuilder.DeleteData(
                table: "roles",
                keyColumn: "id",
                keyValue: 3L);

            migrationBuilder.DeleteData(
                table: "roles",
                keyColumn: "id",
                keyValue: 4L);

            migrationBuilder.DropColumn(
                name: "discord_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "referral_code",
                table: "users");

            migrationBuilder.DropColumn(
                name: "referred_by_id",
                table: "users");

            migrationBuilder.DropColumn(
                name: "requested_role",
                table: "users");

            migrationBuilder.DropColumn(
                name: "kind",
                table: "services");

            migrationBuilder.DropColumn(
                name: "price_per_hour",
                table: "services");

            migrationBuilder.DropColumn(
                name: "advertiser_earning",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "advertiser_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "booster_earning",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "booster_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "buyer_id",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "character_url",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "discord_group_ready_at",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "hours",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "reference",
                table: "orders");

            migrationBuilder.RenameColumn(
                name: "discord_id",
                table: "orders",
                newName: "contact");

            migrationBuilder.AlterColumn<int>(
                name: "id",
                table: "role_claims",
                type: "integer",
                nullable: false,
                oldClrType: typeof(int),
                oldType: "integer")
                .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn)
                .OldAnnotation("Npgsql:IdentitySequenceOptions", "'1000', '1', '', '', 'False', '1'")
                .OldAnnotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn);

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 1L,
                columns: new[] { "description", "name" },
                values: new object[] { "Rating boost in the 2v2 bracket.", "2v2 Arena" });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 2L,
                columns: new[] { "description", "name" },
                values: new object[] { "Rating boost in the 3v3 bracket.", "3v3 Arena" });

            migrationBuilder.UpdateData(
                table: "services",
                keyColumn: "id",
                keyValue: 3L,
                column: "is_active",
                value: true);
        }
    }
}
