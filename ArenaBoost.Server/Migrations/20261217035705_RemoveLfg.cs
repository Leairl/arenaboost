using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class RemoveLfg : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // subscriptions and the price carry over: the LFG membership becomes the Matchmaking subscription
            migrationBuilder.RenameTable(name: "lfg_subscriptions", newName: "matchmaking_subscriptions");
            migrationBuilder.Sql("ALTER TABLE matchmaking_subscriptions RENAME CONSTRAINT \"PK_lfg_subscriptions\" TO \"PK_matchmaking_subscriptions\";");
            migrationBuilder.Sql("ALTER TABLE matchmaking_subscriptions RENAME CONSTRAINT \"FK_lfg_subscriptions_users_user_id\" TO \"FK_matchmaking_subscriptions_users_user_id\";");
            migrationBuilder.RenameIndex(name: "IX_lfg_subscriptions_stripe_subscription_id", table: "matchmaking_subscriptions",
                newName: "IX_matchmaking_subscriptions_stripe_subscription_id");
            migrationBuilder.RenameTable(name: "lfg_settings", newName: "matchmaking_settings");
            migrationBuilder.Sql("ALTER TABLE matchmaking_settings RENAME CONSTRAINT \"PK_lfg_settings\" TO \"PK_matchmaking_settings\";");
            migrationBuilder.RenameColumn(name: "paywall_enabled", table: "matchmaking_settings", newName: "on_sale");

            // requests name the character in words now; fill that in from the LFG character before it goes
            migrationBuilder.AddColumn<string>(
                name: "character",
                table: "matchmaking_requests",
                type: "character varying(120)",
                maxLength: 120,
                nullable: false,
                defaultValue: "");
            migrationBuilder.Sql("""
                UPDATE matchmaking_requests r
                SET "character" = left(c.name || '-' || c.realm_name || ' (' || c.region || '), ' || c.class_name, 120)
                FROM lfg_characters c WHERE c.id = r.character_id;
                """);
            migrationBuilder.DropColumn(
                name: "character_id",
                table: "matchmaking_requests");

            // permissions an admin granted to other roles by hand follow the rename too
            migrationBuilder.Sql("UPDATE role_claims SET claim_value = 'matchmaking.use' WHERE claim_value = 'lfg.use';");
            migrationBuilder.Sql("UPDATE role_claims SET claim_value = 'admin.matchmaking' WHERE claim_value = 'admin.lfg';");

            migrationBuilder.DropTable(
                name: "lfg_group_members");

            migrationBuilder.DropTable(
                name: "lfg_group_messages");

            migrationBuilder.DropTable(
                name: "profile_pictures");

            migrationBuilder.DropTable(
                name: "lfg_queue_entries");

            migrationBuilder.DropTable(
                name: "lfg_groups");

            migrationBuilder.DropTable(
                name: "lfg_postings");

            migrationBuilder.DropTable(
                name: "lfg_characters");

            migrationBuilder.DropColumn(
                name: "picture_updated_at",
                table: "users");

            migrationBuilder.UpdateData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 100,
                column: "claim_value",
                value: "matchmaking.use");

            migrationBuilder.UpdateData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 101,
                column: "claim_value",
                value: "matchmaking.use");

            migrationBuilder.UpdateData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 102,
                column: "claim_value",
                value: "matchmaking.use");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(name: "on_sale", table: "matchmaking_settings", newName: "paywall_enabled");
            migrationBuilder.Sql("ALTER TABLE matchmaking_settings RENAME CONSTRAINT \"PK_matchmaking_settings\" TO \"PK_lfg_settings\";");
            migrationBuilder.RenameTable(name: "matchmaking_settings", newName: "lfg_settings");
            migrationBuilder.RenameIndex(name: "IX_matchmaking_subscriptions_stripe_subscription_id", table: "matchmaking_subscriptions",
                newName: "IX_lfg_subscriptions_stripe_subscription_id");
            migrationBuilder.Sql("ALTER TABLE matchmaking_subscriptions RENAME CONSTRAINT \"FK_matchmaking_subscriptions_users_user_id\" TO \"FK_lfg_subscriptions_users_user_id\";");
            migrationBuilder.Sql("ALTER TABLE matchmaking_subscriptions RENAME CONSTRAINT \"PK_matchmaking_subscriptions\" TO \"PK_lfg_subscriptions\";");
            migrationBuilder.RenameTable(name: "matchmaking_subscriptions", newName: "lfg_subscriptions");
            migrationBuilder.Sql("UPDATE role_claims SET claim_value = 'lfg.use' WHERE claim_value = 'matchmaking.use';");
            migrationBuilder.Sql("UPDATE role_claims SET claim_value = 'admin.lfg' WHERE claim_value = 'admin.matchmaking';");

            migrationBuilder.DropColumn(
                name: "character",
                table: "matchmaking_requests");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "picture_updated_at",
                table: "users",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "character_id",
                table: "matchmaking_requests",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "lfg_characters",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    active = table.Column<bool>(type: "boolean", nullable: false),
                    battle_tag = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    best2v2 = table.Column<int>(type: "integer", nullable: false),
                    best3v3 = table.Column<int>(type: "integer", nullable: false),
                    class_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    rating2v2 = table.Column<int>(type: "integer", nullable: false),
                    rating3v3 = table.Column<int>(type: "integer", nullable: false),
                    ratings_updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    realm_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    realm_slug = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false)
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
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    comp = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    discord_invite_url = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    discord_ready_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    discord_ready_by = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    formed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_lfg_groups", x => x.id);
                });
            migrationBuilder.CreateTable(
                name: "profile_pictures",
                columns: table => new
                {
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    content_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    data = table.Column<byte[]>(type: "bytea", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_profile_pictures", x => x.user_id);
                    table.ForeignKey(
                        name: "FK_profile_pictures_users_user_id",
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
                    bracket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    character_id = table.Column<long>(type: "bigint", nullable: false),
                    comps = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    spec = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false)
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
                    author_id = table.Column<long>(type: "bigint", nullable: true),
                    author_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    author_role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    body = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    group_id = table.Column<long>(type: "bigint", nullable: false)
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
                    bracket = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    comps = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    group_id = table.Column<long>(type: "bigint", nullable: true),
                    posting_id = table.Column<long>(type: "bigint", nullable: false),
                    queued_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    rating_range = table.Column<int>(type: "integer", nullable: false),
                    region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    spec_key = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false)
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
                    accepted = table.Column<bool>(type: "boolean", nullable: true),
                    character_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    class_name = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    entry_id = table.Column<long>(type: "bigint", nullable: false),
                    group_id = table.Column<long>(type: "bigint", nullable: false),
                    rating = table.Column<int>(type: "integer", nullable: false),
                    realm_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    responded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    spec = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    user_id = table.Column<long>(type: "bigint", nullable: false)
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

            migrationBuilder.UpdateData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 100,
                column: "claim_value",
                value: "lfg.use");

            migrationBuilder.UpdateData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 101,
                column: "claim_value",
                value: "lfg.use");

            migrationBuilder.UpdateData(
                table: "role_claims",
                keyColumn: "id",
                keyValue: 102,
                column: "claim_value",
                value: "lfg.use");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_characters_user_id_region_realm_slug_name",
                table: "lfg_characters",
                columns: new[] { "user_id", "region", "realm_slug", "name" },
                unique: true);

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

        }
    }
}
