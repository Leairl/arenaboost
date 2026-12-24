using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class SignedOnlyAtCheckout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // paid tickets whose signature was waiting for the cardholder to sign again: it counts as it is
            migrationBuilder.Sql("""
                UPDATE ticket_agreements a SET confirmed_at = o.paid_at, billing_name = o.billing_name
                FROM orders o WHERE o.id = a.order_id AND o.paid_at IS NOT NULL AND a.confirmed_at IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
