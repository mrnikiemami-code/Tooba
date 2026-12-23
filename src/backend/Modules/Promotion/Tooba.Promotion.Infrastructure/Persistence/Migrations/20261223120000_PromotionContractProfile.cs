using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>Additive S11 campaign profile persistence (localized names, description, combinable flag).</summary>
    [DbContext(typeof(PromotionDbContext))]
    [Migration("20261223120000_PromotionContractProfile")]
    public partial class PromotionContractProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "localized_names_json",
                schema: "promotion",
                table: "campaign_contract_revisions",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "description",
                schema: "promotion",
                table: "campaign_contract_revisions",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "combinable_with_campaigns",
                schema: "promotion",
                table: "campaign_contract_revisions",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddCheckConstraint(
                name: "ck_ccr_profile",
                schema: "promotion",
                table: "campaign_contract_revisions",
                sql: "localized_names_json IS NULL OR jsonb_typeof(localized_names_json) = 'object'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_ccr_description",
                schema: "promotion",
                table: "campaign_contract_revisions",
                sql: "description IS NULL OR char_length(description) <= 2000");

            // The frozen guard now also protects the new material profile columns after draft.
            migrationBuilder.Sql(
"""
CREATE OR REPLACE FUNCTION promotion.fn_contract_revision_guard() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.lifecycle <> 'draft' THEN
            RAISE EXCEPTION 'campaign contract revision must be created as draft';
        END IF;
        RETURN NEW;
    END IF;
    IF TG_OP = 'DELETE' THEN
        IF OLD.lifecycle <> 'draft' THEN
            RAISE EXCEPTION 'campaign contract revision % is immutable after draft', OLD.revision_id USING ERRCODE = '23514';
        END IF;
        RETURN OLD;
    END IF;
    IF OLD.lifecycle <> 'draft' THEN
        IF NEW.campaign_id IS DISTINCT FROM OLD.campaign_id
           OR NEW.revision_number IS DISTINCT FROM OLD.revision_number
           OR NEW.contract_version IS DISTINCT FROM OLD.contract_version
           OR NEW.name IS DISTINCT FROM OLD.name
           OR NEW.seller_party_id IS DISTINCT FROM OLD.seller_party_id
           OR NEW.market IS DISTINCT FROM OLD.market
           OR NEW.currency IS DISTINCT FROM OLD.currency
           OR NEW.effective_from IS DISTINCT FROM OLD.effective_from
           OR NEW.effective_to IS DISTINCT FROM OLD.effective_to
           OR NEW.participation_deadline IS DISTINCT FROM OLD.participation_deadline
           OR NEW.terms_fingerprint IS DISTINCT FROM OLD.terms_fingerprint
           OR NEW.localized_names_json IS DISTINCT FROM OLD.localized_names_json
           OR NEW.description IS DISTINCT FROM OLD.description
           OR NEW.combinable_with_campaigns IS DISTINCT FROM OLD.combinable_with_campaigns THEN
            RAISE EXCEPTION 'campaign contract revision % material terms are immutable after draft', OLD.revision_id USING ERRCODE = '23514';
        END IF;
    END IF;
    IF OLD.lifecycle IS DISTINCT FROM NEW.lifecycle THEN
        IF NOT (
            (OLD.lifecycle = 'draft' AND NEW.lifecycle IN ('confirmed','withdrawn'))
            OR (OLD.lifecycle = 'confirmed' AND NEW.lifecycle IN ('published','superseded','withdrawn'))
            OR (OLD.lifecycle = 'published' AND NEW.lifecycle IN ('active','expired','withdrawn','superseded'))
            OR (OLD.lifecycle = 'active' AND NEW.lifecycle IN ('expired','withdrawn','superseded'))
        ) THEN
            RAISE EXCEPTION 'campaign contract revision % lifecycle transition % -> % is not allowed', OLD.revision_id, OLD.lifecycle, NEW.lifecycle USING ERRCODE = '23514';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
"""
CREATE OR REPLACE FUNCTION promotion.fn_contract_revision_guard() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP = 'INSERT' THEN
        IF NEW.lifecycle <> 'draft' THEN
            RAISE EXCEPTION 'campaign contract revision must be created as draft';
        END IF;
        RETURN NEW;
    END IF;
    IF TG_OP = 'DELETE' THEN
        IF OLD.lifecycle <> 'draft' THEN
            RAISE EXCEPTION 'campaign contract revision % is immutable after draft', OLD.revision_id USING ERRCODE = '23514';
        END IF;
        RETURN OLD;
    END IF;
    IF OLD.lifecycle <> 'draft' THEN
        IF NEW.campaign_id IS DISTINCT FROM OLD.campaign_id
           OR NEW.revision_number IS DISTINCT FROM OLD.revision_number
           OR NEW.contract_version IS DISTINCT FROM OLD.contract_version
           OR NEW.name IS DISTINCT FROM OLD.name
           OR NEW.seller_party_id IS DISTINCT FROM OLD.seller_party_id
           OR NEW.market IS DISTINCT FROM OLD.market
           OR NEW.currency IS DISTINCT FROM OLD.currency
           OR NEW.effective_from IS DISTINCT FROM OLD.effective_from
           OR NEW.effective_to IS DISTINCT FROM OLD.effective_to
           OR NEW.participation_deadline IS DISTINCT FROM OLD.participation_deadline
           OR NEW.terms_fingerprint IS DISTINCT FROM OLD.terms_fingerprint THEN
            RAISE EXCEPTION 'campaign contract revision % material terms are immutable after draft', OLD.revision_id USING ERRCODE = '23514';
        END IF;
    END IF;
    IF OLD.lifecycle IS DISTINCT FROM NEW.lifecycle THEN
        IF NOT (
            (OLD.lifecycle = 'draft' AND NEW.lifecycle IN ('confirmed','withdrawn'))
            OR (OLD.lifecycle = 'confirmed' AND NEW.lifecycle IN ('published','superseded','withdrawn'))
            OR (OLD.lifecycle = 'published' AND NEW.lifecycle IN ('active','expired','withdrawn','superseded'))
            OR (OLD.lifecycle = 'active' AND NEW.lifecycle IN ('expired','withdrawn','superseded'))
        ) THEN
            RAISE EXCEPTION 'campaign contract revision % lifecycle transition % -> % is not allowed', OLD.revision_id, OLD.lifecycle, NEW.lifecycle USING ERRCODE = '23514';
        END IF;
    END IF;
    RETURN NEW;
END;
$$;
""");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ccr_description",
                schema: "promotion",
                table: "campaign_contract_revisions");

            migrationBuilder.DropCheckConstraint(
                name: "ck_ccr_profile",
                schema: "promotion",
                table: "campaign_contract_revisions");

            migrationBuilder.DropColumn(
                name: "combinable_with_campaigns",
                schema: "promotion",
                table: "campaign_contract_revisions");

            migrationBuilder.DropColumn(
                name: "description",
                schema: "promotion",
                table: "campaign_contract_revisions");

            migrationBuilder.DropColumn(
                name: "localized_names_json",
                schema: "promotion",
                table: "campaign_contract_revisions");
        }
    }
}
