using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class LfgCompositionPicks : Migration
    {
        // partner specs become compositions: the players a poster wants beside them, joined with + within a
        // composition and | between them. 2v2 partner lists turn into one composition per spec; 3v3 lists become
        // the open compositions (any healer with any DPS for a DPS, two of any DPS for a healer).
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "lfg_postings", "lfg_queue_entries" })
            {
                migrationBuilder.RenameColumn(name: "partners", table: table, newName: "comps");
                migrationBuilder.AlterColumn<string>(
                    name: "comps", table: table, type: "character varying(4000)", maxLength: 4000, nullable: false,
                    oldClrType: typeof(string), oldType: "character varying(2000)", oldMaxLength: 2000);
                migrationBuilder.Sql($"""
                    UPDATE {table} SET comps = CASE
                        WHEN bracket = 'TwoVsTwo' THEN replace(comps, ',', '|')
                        WHEN role = 'Healer' THEN 'any-dps+any-dps'
                        ELSE 'any-healer+any-dps' END;
                    """);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var table in new[] { "lfg_postings", "lfg_queue_entries" })
            {
                migrationBuilder.Sql($"""
                    UPDATE {table} SET comps = CASE
                        WHEN bracket = 'TwoVsTwo' THEN left(replace(comps, '|', ','), 2000)
                        ELSE '' END;
                    """);
                migrationBuilder.AlterColumn<string>(
                    name: "comps", table: table, type: "character varying(2000)", maxLength: 2000, nullable: false,
                    oldClrType: typeof(string), oldType: "character varying(4000)", oldMaxLength: 4000);
                migrationBuilder.RenameColumn(name: "comps", table: table, newName: "partners");
            }
        }
    }
}
