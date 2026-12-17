using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class Lfg : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "battle_net_links",
                columns: table => new
                {
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    battle_net_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    battle_tag = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_battle_net_links", x => x.user_id);
                    table.ForeignKey(
                        name: "FK_battle_net_links_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lfg_characters",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    blizzard_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    realm_slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    realm_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    class_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    active_spec = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    level = table.Column<int>(type: "integer", nullable: false),
                    faction = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    rating2v2 = table.Column<int>(type: "integer", nullable: false),
                    rating3v3 = table.Column<int>(type: "integer", nullable: false),
                    shuffle_ratings = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    best2v2 = table.Column<int>(type: "integer", nullable: false),
                    best3v3 = table.Column<int>(type: "integer", nullable: false),
                    gladiator_count = table.Column<int>(type: "integer", nullable: false),
                    rank_one_titles = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    pvp_checked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    on_account = table.Column<bool>(type: "boolean", nullable: false),
                    linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lfg_characters", x => x.id);
                    table.ForeignKey(
                        name: "FK_lfg_characters_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lfg_groups",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    bracket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    comp = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    discord_invite_url = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    discord_ready_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    discord_ready_by = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    formed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lfg_groups", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lfg_settings",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false),
                    paywall_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    monthly_price = table.Column<decimal>(type: "numeric(10,2)", precision: 10, scale: 2, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lfg_settings", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "lfg_subscriptions",
                columns: table => new
                {
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    stripe_customer_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    stripe_subscription_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    current_period_end = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancel_at_period_end = table.Column<bool>(type: "boolean", nullable: false),
                    last_checkout_session_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lfg_subscriptions", x => x.user_id);
                    table.ForeignKey(
                        name: "FK_lfg_subscriptions_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "lfg_postings",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    character_id = table.Column<long>(type: "bigint", nullable: false),
                    bracket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    spec = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    comps = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lfg_postings", x => x.id);
                    table.ForeignKey(
                        name: "FK_lfg_postings_lfg_characters_character_id",
                        column: x => x.character_id,
                        principalTable: "lfg_characters",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_lfg_postings_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lfg_group_messages",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    group_id = table.Column<long>(type: "bigint", nullable: false),
                    author_id = table.Column<long>(type: "bigint", nullable: true),
                    author_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    author_role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lfg_group_messages", x => x.id);
                    table.ForeignKey(
                        name: "FK_lfg_group_messages_lfg_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "lfg_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_lfg_group_messages_users_author_id",
                        column: x => x.author_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "lfg_queue_entries",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    posting_id = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    bracket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    comps = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    group_id = table.Column<long>(type: "bigint", nullable: true),
                    queued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lfg_queue_entries", x => x.id);
                    table.ForeignKey(
                        name: "FK_lfg_queue_entries_lfg_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "lfg_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_lfg_queue_entries_lfg_postings_posting_id",
                        column: x => x.posting_id,
                        principalTable: "lfg_postings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_lfg_queue_entries_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "lfg_group_members",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    group_id = table.Column<long>(type: "bigint", nullable: false),
                    entry_id = table.Column<long>(type: "bigint", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    character_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    realm_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    class_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    spec = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    accepted = table.Column<bool>(type: "boolean", nullable: true),
                    responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lfg_group_members", x => x.id);
                    table.ForeignKey(
                        name: "FK_lfg_group_members_lfg_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "lfg_groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_lfg_group_members_lfg_queue_entries_entry_id",
                        column: x => x.entry_id,
                        principalTable: "lfg_queue_entries",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_lfg_group_members_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.InsertData(
                table: "lfg_settings",
                columns: new[] { "id", "monthly_price", "paywall_enabled", "updated_at" },
                values: new object[] { 1, 9.99m, true, new DateTimeOffset(new DateTime(2026, 12, 16, 0, 0, 0, 0, DateTimeKind.Unspecified), new TimeSpan(0, 0, 0, 0, 0)) });

            migrationBuilder.InsertData(
                table: "role_claims",
                columns: new[] { "id", "claim_type", "claim_value", "role_id" },
                values: new object[,]
                {
                    { 100, "permission", "lfg.use", 2L },
                    { 101, "permission", "lfg.use", 3L },
                    { 102, "permission", "lfg.use", 4L }
                });

            migrationBuilder.CreateIndex(
                name: "IX_battle_net_links_battle_net_id",
                table: "battle_net_links",
                column: "battle_net_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lfg_characters_region_blizzard_id",
                table: "lfg_characters",
                columns: new[] { "region", "blizzard_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_lfg_characters_user_id",
                table: "lfg_characters",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_group_members_entry_id",
                table: "lfg_group_members",
                column: "entry_id");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_group_members_group_id",
                table: "lfg_group_members",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_group_members_user_id",
                table: "lfg_group_members",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_group_messages_author_id",
                table: "lfg_group_messages",
                column: "author_id");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_group_messages_group_id_created_at",
                table: "lfg_group_messages",
                columns: new[] { "group_id", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_lfg_groups_status_created_at",
                table: "lfg_groups",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_lfg_postings_character_id",
                table: "lfg_postings",
                column: "character_id");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_postings_status_created_at",
                table: "lfg_postings",
                columns: new[] { "status", "created_at" });

            migrationBuilder.CreateIndex(
                name: "IX_lfg_postings_user_id",
                table: "lfg_postings",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_queue_entries_group_id",
                table: "lfg_queue_entries",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_queue_entries_posting_id",
                table: "lfg_queue_entries",
                column: "posting_id");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_queue_entries_status_bracket_region_queued_at",
                table: "lfg_queue_entries",
                columns: new[] { "status", "bracket", "region", "queued_at" });

            migrationBuilder.CreateIndex(
                name: "IX_lfg_queue_entries_user_id",
                table: "lfg_queue_entries",
                column: "user_id");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_subscriptions_stripe_subscription_id",
                table: "lfg_subscriptions",
                column: "stripe_subscription_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "battle_net_links");

            migrationBuilder.DropTable(
                name: "lfg_group_members");

            migrationBuilder.DropTable(
                name: "lfg_group_messages");

            migrationBuilder.DropTable(
                name: "lfg_settings");

            migrationBuilder.DropTable(
                name: "lfg_subscriptions");

            migrationBuilder.DropTable(
                name: "lfg_queue_entries");

            migrationBuilder.DropTable(
                name: "lfg_groups");

            migrationBuilder.DropTable(
                name: "lfg_postings");

            migrationBuilder.DropTable(
                name: "lfg_characters");

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 100);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 101);

            migrationBuilder.DeleteData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 102);
        }
    }
}
