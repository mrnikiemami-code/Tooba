using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Party.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Party.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// S11: stable partner code and soft-deactivation history on party capabilities. Existing
    /// partner capabilities receive the deterministic code derived from their Party identity.
    /// </summary>
    [DbContext(typeof(PartyDbContext))]
    [Migration("20261221123000_PartnerRegistryCodeHistory")]
    public partial class PartnerRegistryCodeHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "partner_code",
                schema: "party",
                table: "party_capabilities",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "deactivated_at",
                schema: "party",
                table: "party_capabilities",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.Sql(
                "UPDATE party.party_capabilities " +
                "SET partner_code = 'PTR-' || upper(substr(replace(party_id::text, '-', ''), 1, 12)) " +
                "WHERE capability_code = 'partner' AND partner_code IS NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "partner_code", schema: "party", table: "party_capabilities");
            migrationBuilder.DropColumn(name: "deactivated_at", schema: "party", table: "party_capabilities");
        }
    }
}
