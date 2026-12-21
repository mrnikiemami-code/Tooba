using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Party.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Party.Infrastructure.Persistence.Migrations;

/// <summary>Keep the S11 reactivation exception exclusive to partner capability rows.
/// Other capability codes retain the established all-history uniqueness invariant.</summary>
[DbContext(typeof(PartyDbContext))]
[Migration("20261222010000_RestoreNonPartnerCapabilityUniqueness")]
public partial class RestoreNonPartnerCapabilityUniqueness : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // A duplicate non-partner history is unexpected; fail transactionally, never delete or rewrite rows.
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (
                    SELECT 1 FROM party.party_capabilities
                    WHERE capability_code <> 'partner'
                    GROUP BY party_id, capability_code
                    HAVING count(*) > 1
                ) THEN
                    RAISE EXCEPTION 'Non-partner capability uniqueness cannot be restored: duplicate history exists';
                END IF;
            END;
            $$;
            """);

        migrationBuilder.DropIndex(
            name: "ix_party_capabilities_party_id_capability_code",
            schema: "party",
            table: "party_capabilities");
        migrationBuilder.CreateIndex(
            name: "ix_party_capabilities_party_id_capability_code",
            schema: "party",
            table: "party_capabilities",
            columns: new[] { "party_id", "capability_code" },
            unique: true,
            filter: "capability_code <> 'partner' OR deactivated_at IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_party_capabilities_party_id_capability_code",
            schema: "party",
            table: "party_capabilities");
        migrationBuilder.CreateIndex(
            name: "ix_party_capabilities_party_id_capability_code",
            schema: "party",
            table: "party_capabilities",
            columns: new[] { "party_id", "capability_code" },
            unique: true,
            filter: "deactivated_at IS NULL");
    }
}
