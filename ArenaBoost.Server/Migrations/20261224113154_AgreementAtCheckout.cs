using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class AgreementAtCheckout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "confirmed_at",
                table: "ticket_agreements",
                type: "timestamp with time zone",
                nullable: true);

            // everything signed so far was signed after paying, with a matching name
            migrationBuilder.Sql("UPDATE ticket_agreements SET confirmed_at = signed_at;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "confirmed_at",
                table: "ticket_agreements");
        }
    }
}
