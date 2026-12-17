using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ArenaBoost.Server.Migrations
{
    /// <inheritdoc />
    public partial class LfgPartnerSpecs : Migration
    {
        /// <inheritdoc />
        // compositions become partner specs. Existing postings and queue entries keep matching anyone they can
        // now group with: a healer takes every DPS spec; a DPS every healer spec, and in 3v3 every DPS spec too.
        // The lists are written out as they were at this migration, so later catalog changes don't alter it.
        private const string Healers = "Druid:Restoration,Evoker:Preservation,Monk:Mistweaver,Paladin:Holy,Priest:Discipline,Priest:Holy,Shaman:Restoration";
        private const string Dps = "Death Knight:Blood,Death Knight:Frost,Death Knight:Unholy,Demon Hunter:Havoc,Demon Hunter:Vengeance,Demon Hunter:Devourer,Druid:Balance,Druid:Feral,Druid:Guardian,Evoker:Devastation,Evoker:Augmentation,Hunter:Beast Mastery,Hunter:Marksmanship,Hunter:Survival,Mage:Arcane,Mage:Fire,Mage:Frost,Monk:Brewmaster,Monk:Windwalker,Paladin:Protection,Paladin:Retribution,Priest:Shadow,Rogue:Assassination,Rogue:Outlaw,Rogue:Subtlety,Shaman:Elemental,Shaman:Enhancement,Warlock:Affliction,Warlock:Demonology,Warlock:Destruction,Warrior:Arms,Warrior:Fury,Warrior:Protection";
        private const string Everyone = "Death Knight:Blood,Death Knight:Frost,Death Knight:Unholy,Demon Hunter:Havoc,Demon Hunter:Vengeance,Demon Hunter:Devourer,Druid:Balance,Druid:Feral,Druid:Guardian,Druid:Restoration,Evoker:Devastation,Evoker:Preservation,Evoker:Augmentation,Hunter:Beast Mastery,Hunter:Marksmanship,Hunter:Survival,Mage:Arcane,Mage:Fire,Mage:Frost,Monk:Brewmaster,Monk:Mistweaver,Monk:Windwalker,Paladin:Holy,Paladin:Protection,Paladin:Retribution,Priest:Discipline,Priest:Holy,Priest:Shadow,Rogue:Assassination,Rogue:Outlaw,Rogue:Subtlety,Shaman:Elemental,Shaman:Enhancement,Shaman:Restoration,Warlock:Affliction,Warlock:Demonology,Warlock:Destruction,Warrior:Arms,Warrior:Fury,Warrior:Protection";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "partners",
                table: "lfg_postings",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "partners",
                table: "lfg_queue_entries",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "spec_key",
                table: "lfg_queue_entries",
                type: "character varying(80)",
                maxLength: 80,
                nullable: false,
                defaultValue: "");

            foreach (var table in new[] { "lfg_postings", "lfg_queue_entries" })
                migrationBuilder.Sql($"""
                    UPDATE {table} SET partners = CASE
                        WHEN role = 'Healer' THEN '{Dps}'
                        WHEN bracket = 'TwoVsTwo' THEN '{Healers}'
                        ELSE '{Everyone}' END;
                    """);
            migrationBuilder.Sql("""
                UPDATE lfg_queue_entries e SET spec_key = c.class_name || ':' || p.spec
                FROM lfg_postings p JOIN lfg_characters c ON c.id = p.character_id
                WHERE p.id = e.posting_id;
                """);

            migrationBuilder.DropColumn(
                name: "comps",
                table: "lfg_queue_entries");

            migrationBuilder.DropColumn(
                name: "comps",
                table: "lfg_postings");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "partners",
                table: "lfg_queue_entries");

            migrationBuilder.DropColumn(
                name: "spec_key",
                table: "lfg_queue_entries");

            migrationBuilder.DropColumn(
                name: "partners",
                table: "lfg_postings");

            migrationBuilder.AddColumn<string>(
                name: "comps",
                table: "lfg_queue_entries",
                type: "character varying(400)",
                maxLength: 400,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "comps",
                table: "lfg_postings",
                type: "character varying(400)",
                maxLength: 400,
                nullable: false,
                defaultValue: "");
        }
    }
}
