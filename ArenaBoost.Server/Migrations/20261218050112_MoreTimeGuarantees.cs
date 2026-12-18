using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class MoreTimeGuarantees : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 3v3 from 0 to 2000 and 2200. SQL, not UpdateData, so the prices set in Admin → Services stay.
            migrationBuilder.Sql("""
                UPDATE services
                SET rating_brackets = (
                    SELECT jsonb_agg(CASE b->>'To'
                            WHEN '2000' THEN b || '{"GuaranteedHours": 6}'
                            WHEN '2200' THEN b || '{"GuaranteedHours": 8}'
                            ELSE b
                        END ORDER BY n)
                    FROM jsonb_array_elements(rating_brackets) WITH ORDINALITY AS t(b, n))
                WHERE id = 2 AND kind = 'GuaranteedRating' AND jsonb_array_length(rating_brackets) > 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE services
                SET rating_brackets = (
                    SELECT jsonb_agg(CASE WHEN b->>'To' IN ('2000', '2200') THEN b - 'GuaranteedHours' ELSE b END ORDER BY n)
                    FROM jsonb_array_elements(rating_brackets) WITH ORDINALITY AS t(b, n))
                WHERE id = 2 AND kind = 'GuaranteedRating' AND jsonb_array_length(rating_brackets) > 0;
                """);
        }
    }
}
