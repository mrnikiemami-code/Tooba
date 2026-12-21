using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Party.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Party.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// S11 R06: DB-enforced active partner-code uniqueness, reviewed repair of duplicate/empty legacy
    /// partner codes (valid unique codes are untouched), partial active capability uniqueness enabling
    /// reactivation as a new row, and the append-only capability history table with an immutability trigger.
    /// </summary>
    [DbContext(typeof(PartyDbContext))]
    [Migration("20261222000000_PartnerCodeUniquenessAndHistory")]
    public partial class PartnerCodeUniquenessAndHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Reviewed repair: only empty/NULL codes and codes shared by more than one row are replaced
            // with the full deterministic PTR-<32 hex party id> code. Unique non-empty codes stay unchanged.
            migrationBuilder.Sql(
                "UPDATE party.party_capabilities AS pc " +
                "SET partner_code = 'PTR-' || upper(replace(pc.party_id::text, '-', '')) " +
                "WHERE pc.capability_code = 'partner' AND (" +
                "pc.partner_code IS NULL OR pc.partner_code = '' OR EXISTS (" +
                "SELECT 1 FROM party.party_capabilities AS other " +
                "WHERE other.capability_code = 'partner' " +
                "AND other.partner_code = pc.partner_code AND other.id <> pc.id));");

            migrationBuilder.Sql(
                "DROP INDEX IF EXISTS party.ix_party_capabilities_party_id_capability_code;");
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ix_party_capabilities_party_id_capability_code " +
                "ON party.party_capabilities (party_id, capability_code) " +
                "WHERE deactivated_at IS NULL;");
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ux_party_capabilities_active_partner_code " +
                "ON party.party_capabilities (partner_code) " +
                "WHERE capability_code = 'partner' AND deactivated_at IS NULL AND partner_code IS NOT NULL;");

            migrationBuilder.Sql(
                "CREATE TABLE party.partner_capability_history (" +
                "history_id uuid NOT NULL CONSTRAINT pk_partner_capability_history PRIMARY KEY, " +
                "party_id uuid NOT NULL, " +
                "capability_id uuid NOT NULL, " +
                "capability_code character varying(64) NOT NULL, " +
                "partner_code character varying(64) NULL, " +
                "action character varying(32) NOT NULL, " +
                "occurred_at timestamp with time zone NOT NULL);");
            migrationBuilder.Sql(
                "CREATE INDEX ix_partner_capability_history_party_id_occurred_at " +
                "ON party.partner_capability_history (party_id, occurred_at);");
            migrationBuilder.Sql(
                "CREATE OR REPLACE FUNCTION party.reject_partner_capability_history_mutation() " +
                "RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN " +
                "RAISE EXCEPTION 'party.partner_capability_history is append-only'; END; $$;");
            migrationBuilder.Sql(
                "CREATE TRIGGER trg_partner_capability_history_immutable " +
                "BEFORE UPDATE OR DELETE ON party.partner_capability_history " +
                "FOR EACH ROW EXECUTE FUNCTION party.reject_partner_capability_history_mutation();");
            migrationBuilder.Sql(
                "INSERT INTO party.partner_capability_history " +
                "(history_id, party_id, capability_id, capability_code, partner_code, action, occurred_at) " +
                "SELECT gen_random_uuid(), party_id, id, capability_code, partner_code, 'granted', created_at " +
                "FROM party.party_capabilities WHERE capability_code = 'partner';");
            migrationBuilder.Sql(
                "INSERT INTO party.partner_capability_history " +
                "(history_id, party_id, capability_id, capability_code, partner_code, action, occurred_at) " +
                "SELECT gen_random_uuid(), party_id, id, capability_code, partner_code, 'revoked', deactivated_at " +
                "FROM party.party_capabilities " +
                "WHERE capability_code = 'partner' AND deactivated_at IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_partner_capability_history_immutable ON party.partner_capability_history;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS party.reject_partner_capability_history_mutation();");
            migrationBuilder.Sql("DROP TABLE IF EXISTS party.partner_capability_history;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS party.ux_party_capabilities_active_partner_code;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS party.ix_party_capabilities_party_id_capability_code;");
            migrationBuilder.Sql(
                "CREATE UNIQUE INDEX ix_party_capabilities_party_id_capability_code " +
                "ON party.party_capabilities (party_id, capability_code);");
        }
    }
}
