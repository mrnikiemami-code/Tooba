using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>تثبیت شرایط و عضویت‌ها در تراکنش تأیید کمپین.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261227090000_CampaignEligibilitySnapshots")]
public sealed class CampaignEligibilitySnapshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            CREATE TABLE promotion.eligibility_headers (
                revision_id uuid NOT NULL,
                terms_fingerprint text NOT NULL,
                audience jsonb NOT NULL,
                rule_count integer NOT NULL,
                CONSTRAINT pk_eligibility_headers PRIMARY KEY (revision_id),
                CONSTRAINT fk_eligibility_headers_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions(revision_id) ON DELETE CASCADE
            );
            CREATE TABLE promotion.eligibility_rules (
                revision_id uuid NOT NULL,
                promotion_id uuid NOT NULL,
                promotion_version_id uuid NOT NULL,
                version_number integer NOT NULL,
                payload jsonb NOT NULL,
                CONSTRAINT pk_eligibility_rules PRIMARY KEY (revision_id, promotion_id),
                CONSTRAINT fk_eligibility_rules_revision FOREIGN KEY (revision_id) REFERENCES promotion.eligibility_headers(revision_id) ON DELETE CASCADE
            );
            CREATE TABLE promotion.eligibility_members (
                revision_id uuid NOT NULL,
                selection_set_id uuid NOT NULL,
                reference_id uuid NOT NULL,
                kind text NOT NULL,
                CONSTRAINT pk_eligibility_members PRIMARY KEY (revision_id, kind, selection_set_id, reference_id),
                CONSTRAINT fk_eligibility_members_revision FOREIGN KEY (revision_id) REFERENCES promotion.eligibility_headers(revision_id) ON DELETE CASCADE
            );
            CREATE INDEX ix_eligibility_members_lookup ON promotion.eligibility_members
                (kind, reference_id, revision_id, selection_set_id);
            """);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            DROP TABLE promotion.eligibility_members;
            DROP TABLE promotion.eligibility_rules;
            DROP TABLE promotion.eligibility_headers;
            """);
}
