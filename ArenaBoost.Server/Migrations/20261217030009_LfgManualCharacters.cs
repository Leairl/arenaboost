using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class LfgManualCharacters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // characters are entered by players now: Battle.net links go, and what only Blizzard reported (level,
            // faction, active spec, Solo Shuffle, Gladiator count, Rank 1 titles) goes with them. Ratings stay.
            migrationBuilder.DropTable(name: "battle_net_links");

            migrationBuilder.DropIndex(name: "IX_lfg_characters_region_blizzard_id", table: "lfg_characters");
            migrationBuilder.DropIndex(name: "IX_lfg_characters_user_id", table: "lfg_characters");

            migrationBuilder.RenameColumn(name: "on_account", table: "lfg_characters", newName: "active");
            migrationBuilder.RenameColumn(name: "linked_at", table: "lfg_characters", newName: "created_at");

            migrationBuilder.AddColumn<string>(
                name: "battle_tag",
                table: "lfg_characters",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ratings_updated_at",
                table: "lfg_characters",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()");
            // the ratings were last set when Blizzard was last read
            migrationBuilder.Sql("UPDATE lfg_characters SET ratings_updated_at = COALESCE(pvp_checked_at, created_at);");
            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "ratings_updated_at",
                table: "lfg_characters",
                type: "timestamp with time zone",
                nullable: false,
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldDefaultValueSql: "now()");

            foreach (var column in new[] { "active_spec", "blizzard_id", "faction", "gladiator_count", "level", "pvp_checked_at", "rank_one_titles", "shuffle_ratings" })
                migrationBuilder.DropColumn(name: column, table: "lfg_characters");

            migrationBuilder.CreateIndex(
                name: "IX_lfg_characters_user_id_region_realm_slug_name",
                table: "lfg_characters",
                columns: new[] { "user_id", "region", "realm_slug", "name" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(name: "IX_lfg_characters_user_id_region_realm_slug_name", table: "lfg_characters");

            migrationBuilder.AddColumn<string>(name: "active_spec", table: "lfg_characters", type: "character varying(40)", maxLength: 40, nullable: true);
            // there's no Blizzard id for a typed-in character; the row id keeps the old unique index satisfied
            migrationBuilder.AddColumn<long>(name: "blizzard_id", table: "lfg_characters", type: "bigint", nullable: false, defaultValue: 0L);
            migrationBuilder.Sql("UPDATE lfg_characters SET blizzard_id = id;");
            migrationBuilder.AddColumn<string>(name: "faction", table: "lfg_characters", type: "character varying(20)", maxLength: 20, nullable: true);
            migrationBuilder.AddColumn<int>(name: "gladiator_count", table: "lfg_characters", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "level", table: "lfg_characters", type: "integer", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<DateTimeOffset>(name: "pvp_checked_at", table: "lfg_characters", type: "timestamp with time zone", nullable: true);
            migrationBuilder.Sql("UPDATE lfg_characters SET pvp_checked_at = ratings_updated_at;");
            migrationBuilder.AddColumn<string>(name: "rank_one_titles", table: "lfg_characters", type: "character varying(1000)", maxLength: 1000, nullable: false, defaultValue: "");
            migrationBuilder.AddColumn<string>(name: "shuffle_ratings", table: "lfg_characters", type: "character varying(400)", maxLength: 400, nullable: false, defaultValue: "");

            migrationBuilder.DropColumn(name: "ratings_updated_at", table: "lfg_characters");
            migrationBuilder.DropColumn(name: "battle_tag", table: "lfg_characters");
            migrationBuilder.RenameColumn(name: "created_at", table: "lfg_characters", newName: "linked_at");
            migrationBuilder.RenameColumn(name: "active", table: "lfg_characters", newName: "on_account");

            migrationBuilder.CreateTable(
                name: "battle_net_links",
                columns: table => new
                {
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    battle_net_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    battle_tag = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    linked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    region = table.Column<string>(type: "character varying(4)", maxLength: 4, nullable: false)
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

            migrationBuilder.CreateIndex(name: "IX_lfg_characters_region_blizzard_id", table: "lfg_characters", columns: new[] { "region", "blizzard_id" }, unique: true);
            migrationBuilder.CreateIndex(name: "IX_lfg_characters_user_id", table: "lfg_characters", column: "user_id");
            migrationBuilder.CreateIndex(name: "IX_battle_net_links_battle_net_id", table: "battle_net_links", column: "battle_net_id", unique: true);
        }
    }
}
