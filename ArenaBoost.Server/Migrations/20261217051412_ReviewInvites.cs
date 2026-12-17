using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class ReviewInvites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<long>(
                name: "order_id",
                table: "reviews",
                type: "bigint",
                nullable: true,
                oldClrType: typeof(long),
                oldType: "bigint");

            migrationBuilder.AddColumn<long>(
                name: "invite_id",
                table: "reviews",
                type: "bigint",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "review_invites",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    customer_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    service_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    coach_name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: true),
                    created_by_id = table.Column<long>(type: "bigint", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_review_invites", x => x.id);
                    table.ForeignKey(
                        name: "FK_review_invites_users_created_by_id",
                        column: x => x.created_by_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_reviews_invite_id",
                table: "reviews",
                column: "invite_id",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_reviews_source",
                table: "reviews",
                sql: "order_id IS NOT NULL OR invite_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_review_invites_created_at",
                table: "review_invites",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "IX_review_invites_created_by_id",
                table: "review_invites",
                column: "created_by_id");

            migrationBuilder.CreateIndex(
                name: "IX_review_invites_token_hash",
                table: "review_invites",
                column: "token_hash",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_reviews_review_invites_invite_id",
                table: "reviews",
                column: "invite_id",
                principalTable: "review_invites",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // a review from an invite has no ticket, and order_id becomes required again
            migrationBuilder.Sql("DELETE FROM reviews WHERE order_id IS NULL;");

            migrationBuilder.DropForeignKey(
                name: "FK_reviews_review_invites_invite_id",
                table: "reviews");

            migrationBuilder.DropTable(
                name: "review_invites");

            migrationBuilder.DropIndex(
                name: "IX_reviews_invite_id",
                table: "reviews");

            migrationBuilder.DropCheckConstraint(
                name: "ck_reviews_source",
                table: "reviews");

            migrationBuilder.DropColumn(
                name: "invite_id",
                table: "reviews");

            migrationBuilder.AlterColumn<long>(
                name: "order_id",
                table: "reviews",
                type: "bigint",
                nullable: false,
                defaultValue: 0L,
                oldClrType: typeof(long),
                oldType: "bigint",
                oldNullable: true);
        }
    }
}
