using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Promotion.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Additive S11 contract persistence: 17 tables, 3 immutability/lifecycle guard functions and
    /// triggers in schema promotion. Mirrors the frozen reference SQL of the same id; no existing
    /// table, row, constraint, index or function is changed.
    /// </summary>
    [DbContext(typeof(PromotionDbContext))]
    [Migration("20261221010000_PromotionS11ContractFreeze")]
    public partial class PromotionS11ContractFreeze : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE promotion.campaign_contract_revisions (
                    revision_id uuid NOT NULL,
                    campaign_id uuid NOT NULL,
                    revision_number bigint NOT NULL,
                    contract_version smallint NOT NULL DEFAULT 1,
                    lifecycle character varying(16) NOT NULL,
                    name character varying(256) NOT NULL,
                    seller_party_id uuid NULL,
                    market character varying(16) NULL,
                    currency character varying(3) NOT NULL,
                    effective_from timestamp with time zone NOT NULL,
                    effective_to timestamp with time zone NULL,
                    participation_deadline timestamp with time zone NULL,
                    terms_fingerprint character varying(128) NOT NULL,
                    confirmed_at timestamp with time zone NULL,
                    published_at timestamp with time zone NULL,
                    activated_at timestamp with time zone NULL,
                    ended_at timestamp with time zone NULL,
                    superseded_at timestamp with time zone NULL,
                    withdrawn_at timestamp with time zone NULL,
                    created_at timestamp with time zone NOT NULL,
                    updated_at timestamp with time zone NOT NULL,
                    CONSTRAINT pk_campaign_contract_revisions PRIMARY KEY (revision_id),
                    CONSTRAINT ck_ccr_version CHECK (contract_version = 1),
                    CONSTRAINT ck_ccr_number CHECK (revision_number >= 1),
                    CONSTRAINT ck_ccr_lifecycle CHECK (lifecycle IN ('draft','confirmed','published','active','expired','withdrawn','superseded')),
                    CONSTRAINT ck_ccr_name CHECK (char_length(btrim(name)) BETWEEN 1 AND 256),
                    CONSTRAINT ck_ccr_owner CHECK (seller_party_id IS NULL OR seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid),
                    CONSTRAINT ck_ccr_market CHECK (market IS NULL OR (char_length(market) BETWEEN 1 AND 16 AND market = btrim(market))),
                    CONSTRAINT ck_ccr_currency CHECK (currency ~ '^[A-Z]{3}$'),
                    CONSTRAINT ck_ccr_window CHECK (effective_to IS NULL OR effective_to > effective_from),
                    CONSTRAINT ck_ccr_deadline CHECK (participation_deadline IS NULL OR participation_deadline < effective_from),
                    CONSTRAINT ck_ccr_fingerprint CHECK (terms_fingerprint ~ '^[0-9a-f]{64}$'),
                    CONSTRAINT ck_ccr_timestamps CHECK (updated_at >= created_at),
                    CONSTRAINT fk_ccr_campaigns FOREIGN KEY (campaign_id) REFERENCES promotion.commercial_campaigns (campaign_id) ON DELETE RESTRICT
                );
                CREATE UNIQUE INDEX ux_campaign_contract_revisions_number ON promotion.campaign_contract_revisions (campaign_id, revision_number);
                CREATE UNIQUE INDEX ux_campaign_contract_revisions_draft ON promotion.campaign_contract_revisions (campaign_id) WHERE lifecycle = 'draft';
                CREATE INDEX ix_campaign_contract_revisions_lifecycle ON promotion.campaign_contract_revisions (lifecycle, effective_from);
                CREATE INDEX ix_campaign_contract_revisions_campaign ON promotion.campaign_contract_revisions (campaign_id, lifecycle);

                CREATE TABLE promotion.campaign_benefits (
                    benefit_id uuid NOT NULL,
                    revision_id uuid NOT NULL,
                    benefit_order integer NOT NULL,
                    form character varying(16) NOT NULL,
                    family character varying(24) NULL,
                    tier_basis character varying(16) NULL,
                    tier_mode character varying(16) NULL,
                    quantity_precision smallint NULL,
                    receipt_mode character varying(16) NULL,
                    repeat_step numeric(18,4) NULL,
                    repeat_cap integer NULL,
                    percentage_bps integer NULL,
                    amount_minor bigint NULL,
                    fixed_mode character varying(24) NULL,
                    set_price_variant character varying(16) NULL,
                    bundle_id uuid NULL,
                    bundle_revision bigint NULL,
                    bundle_composition_mode character varying(16) NULL,
                    choose_n_count integer NULL,
                    bundle_price_minor bigint NULL,
                    choose_count integer NULL,
                    shipping_discount_kind character varying(16) NULL,
                    shipping_method_scope character varying(16) NULL,
                    shipping_percentage_bps integer NULL,
                    shipping_amount_minor bigint NULL,
                    credit_version smallint NULL,
                    credit_kind character varying(16) NULL,
                    credit_percentage_bps integer NULL,
                    credit_amount_minor bigint NULL,
                    credit_expiry_kind character varying(8) NULL,
                    credit_expiry_days integer NULL,
                    loyalty_version smallint NULL,
                    loyalty_award_mode character varying(24) NULL,
                    loyalty_fixed_points integer NULL,
                    loyalty_increment_minor bigint NULL,
                    loyalty_points_per_increment integer NULL,
                    created_at timestamp with time zone NOT NULL,
                    updated_at timestamp with time zone NOT NULL,
                    CONSTRAINT pk_campaign_benefits PRIMARY KEY (benefit_id),
                    CONSTRAINT ux_campaign_benefits_revision_benefit UNIQUE (revision_id, benefit_id),
                    CONSTRAINT ux_campaign_benefits_tier_basis UNIQUE (benefit_id, tier_basis),
                    CONSTRAINT ux_campaign_benefits_revision_order UNIQUE (revision_id, benefit_order),
                    CONSTRAINT ux_campaign_benefit_order CHECK (benefit_order >= 0)
                );
                CREATE INDEX ix_campaign_benefits_revision ON promotion.campaign_benefits (revision_id, benefit_order);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TABLE IF EXISTS promotion.campaign_contract_transitions;
                DROP TABLE IF EXISTS promotion.campaign_funder_limits;
                DROP TABLE IF EXISTS promotion.campaign_tier_caps;
                DROP TABLE IF EXISTS promotion.campaign_benefit_caps;
                DROP TABLE IF EXISTS promotion.campaign_limits;
                DROP TABLE IF EXISTS promotion.campaign_gift_valuations;
                DROP TABLE IF EXISTS promotion.campaign_funding_allocations;
                DROP TABLE IF EXISTS promotion.campaign_funding_plans;
                DROP TABLE IF EXISTS promotion.campaign_benefit_tier_gifts;
                DROP TABLE IF EXISTS promotion.campaign_benefit_tier_components;
                DROP TABLE IF EXISTS promotion.campaign_benefit_tiers;
                DROP TABLE IF EXISTS promotion.campaign_benefit_shipping_methods;
                DROP TABLE IF EXISTS promotion.campaign_benefit_combination_items;
                DROP TABLE IF EXISTS promotion.campaign_benefit_set_price_targets;
                DROP TABLE IF EXISTS promotion.campaign_benefit_gift_items;
                DROP TABLE IF EXISTS promotion.campaign_benefits;
                DROP TABLE IF EXISTS promotion.campaign_contract_revisions;
                DROP FUNCTION IF EXISTS promotion.fn_contract_transition_guard();
                DROP FUNCTION IF EXISTS promotion.fn_contract_child_guard();
                DROP FUNCTION IF EXISTS promotion.fn_contract_revision_guard();
                """);
        }
    }
}
