using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class RoleApplications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "requested_role",
                table: "users");

            migrationBuilder.CreateTable(
                name: "role_applications",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    rank1_titles = table.Column<int>(type: "integer", nullable: false),
                    peak_rating = table.Column<int>(type: "integer", nullable: true),
                    characters = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    experience = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    rules_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    rules_accepted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by_id = table.Column<long>(type: "bigint", nullable: true),
                    decision_note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    discord_onboarded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    discord_onboarded_by_id = table.Column<long>(type: "bigint", nullable: true),
                    contract_version = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                    contract_signed_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    contract_signed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    identity_verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    identity_verified_by_id = table.Column<long>(type: "bigint", nullable: true),
                    identity_note = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    onboarded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_role_applications", x => x.id);
                    table.ForeignKey(
                        name: "FK_role_applications_users_decided_by_id",
                        column: x => x.decided_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_role_applications_users_discord_onboarded_by_id",
                        column: x => x.discord_onboarded_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_role_applications_users_identity_verified_by_id",
                        column: x => x.identity_verified_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_role_applications_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "skill_tests",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<long>(type: "bigint", nullable: false),
                    tested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    passed = table.Column<bool>(type: "boolean", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    tested_by_id = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_skill_tests", x => x.id);
                    table.ForeignKey(
                        name: "FK_skill_tests_users_tested_by_id",
                        column: x => x.tested_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_skill_tests_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_role_applications_decided_by_id",
                table: "role_applications",
                column: "decided_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_role_applications_discord_onboarded_by_id",
                table: "role_applications",
                column: "discord_onboarded_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_role_applications_identity_verified_by_id",
                table: "role_applications",
                column: "identity_verified_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_role_applications_status_submitted_at",
                table: "role_applications",
                columns: new[] { "status", "submitted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_role_applications_user_id_submitted_at",
                table: "role_applications",
                columns: new[] { "user_id", "submitted_at" });

            migrationBuilder.CreateIndex(
                name: "IX_skill_tests_tested_by_id",
                table: "skill_tests",
                column: "tested_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_skill_tests_user_id_tested_at",
                table: "skill_tests",
                columns: new[] { "user_id", "tested_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "role_applications");

            migrationBuilder.DropTable(
                name: "skill_tests");

            migrationBuilder.AddColumn<string>(
                name: "requested_role",
                table: "users",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);
        }
    }
}
