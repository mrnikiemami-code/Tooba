-- Migration: 20261221010000_PromotionS11ContractFreeze
-- Module: Promotion
-- Schema: promotion
-- Additive only: defines the typed S11 contract surface and immutable revision lifecycle.
-- No existing table, row, constraint, index, function, port or database is changed.
-- Shared migration: applicable to both existing DEV business databases (tooba_alpha, tooba_marketplace)
-- when applied by the canonical Tooba.MigrationRunner in the integration lane.

-- ============================== UP ==============================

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
    CONSTRAINT ck_cb_order CHECK (benefit_order >= 0),
    CONSTRAINT ck_cb_form CHECK (form IN ('single','tiered')),
    CONSTRAINT ck_cb_family CHECK ((form = 'single' AND family IN ('percentage_off','fixed_amount_off','set_price','gift_product','gift_bundle','gift_choice','shipping_discount','cashback','loyalty_points')) OR (form = 'tiered' AND family IS NULL)),
    CONSTRAINT ck_cb_tier_basis CHECK ((form = 'tiered' AND tier_basis IN ('quantity','spend')) OR (form = 'single' AND tier_basis IS NULL)),
    CONSTRAINT ck_cb_tier_mode CHECK ((form = 'tiered' AND tier_mode IN ('final','cumulative')) OR (form = 'single' AND tier_mode IS NULL)),
    CONSTRAINT ck_cb_quantity_precision CHECK (
        (form = 'tiered' AND tier_basis = 'quantity' AND quantity_precision IS NOT NULL AND quantity_precision BETWEEN 0 AND 9)
        OR (form = 'tiered' AND (tier_basis IS DISTINCT FROM 'quantity') AND quantity_precision IS NULL)
        OR (form = 'single' AND quantity_precision IS NULL)
    ),
    CONSTRAINT ck_cb_receipt_mode CHECK (receipt_mode IS NULL OR receipt_mode IN ('once','repeating')),
    CONSTRAINT ck_cb_repeat_step CHECK (repeat_step IS NULL OR repeat_step > 0),
    CONSTRAINT ck_cb_repeat_cap CHECK (repeat_cap IS NULL OR repeat_cap >= 1),
    CONSTRAINT ck_cb_percentage_bps CHECK (percentage_bps IS NULL OR percentage_bps BETWEEN 0 AND 10000),
    CONSTRAINT ck_cb_amount_minor CHECK (amount_minor IS NULL OR amount_minor > 0),
    CONSTRAINT ck_cb_fixed_mode CHECK (fixed_mode IS NULL OR fixed_mode IN ('total','per_unit','repeating_combination')),
    CONSTRAINT ck_cb_set_price_variant CHECK (set_price_variant IS NULL OR set_price_variant IN ('unit','bundle')),
    CONSTRAINT ck_cb_bundle_id CHECK (bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT ck_cb_bundle_revision CHECK (bundle_revision IS NULL OR bundle_revision >= 1),
    CONSTRAINT ck_cb_bundle_mode CHECK (bundle_composition_mode IS NULL OR bundle_composition_mode IN ('fixed_all_of','choose_n')),
    CONSTRAINT ck_cb_choose_n_count CHECK (choose_n_count IS NULL OR choose_n_count >= 1),
    CONSTRAINT ck_cb_choose_n_presence CHECK ((bundle_composition_mode = 'choose_n') = (choose_n_count IS NOT NULL)),
    CONSTRAINT ck_cb_bundle_price CHECK (bundle_price_minor IS NULL OR bundle_price_minor > 0),
    CONSTRAINT ck_cb_choose_count CHECK (choose_count IS NULL OR choose_count >= 1),
    CONSTRAINT ck_cb_shipping_kind CHECK (shipping_discount_kind IS NULL OR shipping_discount_kind IN ('free','percentage','fixed')),
    CONSTRAINT ck_cb_shipping_scope CHECK (shipping_method_scope IS NULL OR shipping_method_scope IN ('all_authorized','selected')),
    CONSTRAINT ck_cb_shipping_pct CHECK (shipping_percentage_bps IS NULL OR shipping_percentage_bps BETWEEN 1 AND 10000),
    CONSTRAINT ck_cb_shipping_amount CHECK (shipping_amount_minor IS NULL OR shipping_amount_minor > 0),
    CONSTRAINT ck_cb_credit_version CHECK (credit_version IS NULL OR credit_version = 2),
    CONSTRAINT ck_cb_credit_kind CHECK (credit_kind IS NULL OR credit_kind IN ('percentage','fixed')),
    CONSTRAINT ck_cb_credit_pct CHECK (credit_percentage_bps IS NULL OR credit_percentage_bps BETWEEN 1 AND 10000),
    CONSTRAINT ck_cb_credit_amount CHECK (credit_amount_minor IS NULL OR credit_amount_minor > 0),
    CONSTRAINT ck_cb_credit_expiry CHECK (credit_expiry_kind IS NULL OR credit_expiry_kind IN ('never','days')),
    CONSTRAINT ck_cb_credit_days CHECK (credit_expiry_days IS NULL OR credit_expiry_days >= 1),
    CONSTRAINT ck_cb_loyalty_version CHECK (loyalty_version IS NULL OR loyalty_version = 2),
    CONSTRAINT ck_cb_loyalty_mode CHECK (loyalty_award_mode IS NULL OR loyalty_award_mode IN ('fixed','per_spend_increment')),
    CONSTRAINT ck_cb_loyalty_points CHECK (loyalty_fixed_points IS NULL OR loyalty_fixed_points >= 1),
    CONSTRAINT ck_cb_loyalty_increment CHECK (loyalty_increment_minor IS NULL OR loyalty_increment_minor > 0),
    CONSTRAINT ck_cb_loyalty_per CHECK (loyalty_points_per_increment IS NULL OR loyalty_points_per_increment >= 1),
    CONSTRAINT ck_cb_family_required CHECK (
        (form = 'single' AND family = 'percentage_off' AND receipt_mode IS NOT NULL AND percentage_bps IS NOT NULL)
        OR (form = 'single' AND family = 'fixed_amount_off' AND receipt_mode IS NOT NULL AND amount_minor IS NOT NULL AND fixed_mode IS NOT NULL)
        OR (form = 'single' AND family = 'set_price' AND receipt_mode IS NOT NULL AND set_price_variant IS NOT NULL AND (
            (set_price_variant = 'unit' AND bundle_id IS NULL AND bundle_revision IS NULL AND bundle_composition_mode IS NULL AND bundle_price_minor IS NULL)
            OR (set_price_variant = 'bundle' AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_composition_mode IS NOT NULL AND bundle_price_minor IS NOT NULL)
        ))
        OR (form = 'single' AND family IN ('gift_product','gift_bundle') AND receipt_mode IS NOT NULL AND choose_count IS NULL)
        OR (form = 'single' AND family = 'gift_choice' AND receipt_mode IS NOT NULL AND choose_count = 1)
        OR (form = 'single' AND family = 'shipping_discount' AND receipt_mode IS NOT NULL AND shipping_discount_kind IS NOT NULL AND shipping_method_scope IS NOT NULL AND (
            (shipping_discount_kind = 'free' AND shipping_percentage_bps IS NULL AND shipping_amount_minor IS NULL)
            OR (shipping_discount_kind = 'percentage' AND shipping_percentage_bps IS NOT NULL AND shipping_amount_minor IS NULL)
            OR (shipping_discount_kind = 'fixed' AND shipping_percentage_bps IS NULL AND shipping_amount_minor IS NOT NULL)
        ))
        OR (form = 'single' AND family = 'cashback' AND receipt_mode IS NOT NULL AND credit_version = 2 AND credit_kind IS NOT NULL AND credit_expiry_kind IS NOT NULL AND (
            (credit_kind = 'percentage' AND credit_percentage_bps IS NOT NULL AND credit_amount_minor IS NULL)
            OR (credit_kind = 'fixed' AND credit_percentage_bps IS NULL AND credit_amount_minor IS NOT NULL)
        ) AND (
            (credit_expiry_kind = 'never' AND credit_expiry_days IS NULL)
            OR (credit_expiry_kind = 'days' AND credit_expiry_days IS NOT NULL)
        ))
        OR (form = 'single' AND family = 'loyalty_points' AND receipt_mode IS NOT NULL AND loyalty_version = 2 AND loyalty_award_mode IS NOT NULL AND (
            (loyalty_award_mode = 'fixed' AND loyalty_fixed_points IS NOT NULL AND loyalty_increment_minor IS NULL AND loyalty_points_per_increment IS NULL)
            OR (loyalty_award_mode = 'per_spend_increment' AND loyalty_fixed_points IS NULL AND loyalty_increment_minor IS NOT NULL AND loyalty_points_per_increment IS NOT NULL)
        ))
        OR (form = 'tiered' AND family IS NULL AND tier_basis IS NOT NULL AND tier_mode IS NOT NULL AND percentage_bps IS NULL AND amount_minor IS NULL AND fixed_mode IS NULL AND set_price_variant IS NULL AND bundle_id IS NULL AND bundle_revision IS NULL AND bundle_composition_mode IS NULL AND choose_n_count IS NULL AND bundle_price_minor IS NULL AND choose_count IS NULL AND shipping_discount_kind IS NULL AND shipping_method_scope IS NULL AND shipping_percentage_bps IS NULL AND shipping_amount_minor IS NULL AND credit_version IS NULL AND credit_kind IS NULL AND credit_percentage_bps IS NULL AND credit_amount_minor IS NULL AND credit_expiry_kind IS NULL AND credit_expiry_days IS NULL AND loyalty_version IS NULL AND loyalty_award_mode IS NULL AND loyalty_fixed_points IS NULL AND loyalty_increment_minor IS NULL AND loyalty_points_per_increment IS NULL)
    ),
    CONSTRAINT ck_cb_receipt_consistency CHECK (
        (form = 'single' AND (family IN ('percentage_off','gift_choice','shipping_discount','cashback','loyalty_points') OR (family = 'set_price' AND set_price_variant = 'unit') OR (family = 'fixed_amount_off' AND fixed_mode IN ('total','per_unit'))) AND receipt_mode = 'once' AND repeat_step IS NULL AND repeat_cap IS NULL)
        OR (form = 'single' AND family = 'set_price' AND set_price_variant = 'bundle' AND receipt_mode IN ('once','repeating') AND repeat_step IS NULL AND (receipt_mode = 'repeating' OR repeat_cap IS NULL))
        OR (form = 'single' AND family IN ('gift_product','gift_bundle') AND ((receipt_mode = 'once' AND repeat_step IS NULL AND repeat_cap IS NULL) OR (receipt_mode = 'repeating' AND repeat_step IS NOT NULL)))
        OR (form = 'single' AND family = 'fixed_amount_off' AND fixed_mode = 'repeating_combination' AND receipt_mode = 'repeating' AND repeat_step IS NULL)
        OR (form = 'tiered' AND receipt_mode IS NULL AND repeat_step IS NULL AND repeat_cap IS NULL)
    ),
    CONSTRAINT fk_cb_revisions FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE
);
CREATE INDEX ix_campaign_benefits_revision ON promotion.campaign_benefits (revision_id, benefit_order);

CREATE TABLE promotion.campaign_benefit_gift_items (
    gift_item_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    benefit_id uuid NOT NULL,
    row_order integer NOT NULL,
    row_kind character varying(8) NOT NULL,
    offer_id uuid NULL,
    bundle_id uuid NULL,
    bundle_revision bigint NULL,
    quantity numeric(18,4) NOT NULL,
    supplier_party_id uuid NULL,
    CONSTRAINT pk_campaign_benefit_gift_items PRIMARY KEY (gift_item_id),
    CONSTRAINT ux_gift_items_revision_item UNIQUE (revision_id, gift_item_id),
    CONSTRAINT ck_gift_items_order CHECK (row_order >= 0),
    CONSTRAINT ck_gift_items_kind CHECK (row_kind IN ('offer','bundle')),
    CONSTRAINT ck_gift_items_identity CHECK ((row_kind = 'offer' AND offer_id IS NOT NULL AND bundle_id IS NULL AND bundle_revision IS NULL) OR (row_kind = 'bundle' AND offer_id IS NULL AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)),
    CONSTRAINT ck_gift_items_quantity CHECK (quantity > 0),
    CONSTRAINT ck_gift_items_offer CHECK (offer_id IS NULL OR offer_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT ck_gift_items_bundle CHECK (bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT ck_gift_items_supplier CHECK (supplier_party_id IS NULL OR supplier_party_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT fk_gift_items_benefit FOREIGN KEY (revision_id, benefit_id) REFERENCES promotion.campaign_benefits (revision_id, benefit_id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX ux_gift_items_offer ON promotion.campaign_benefit_gift_items (benefit_id, offer_id) WHERE row_kind = 'offer';
CREATE UNIQUE INDEX ux_gift_items_bundle ON promotion.campaign_benefit_gift_items (benefit_id, bundle_id, bundle_revision) WHERE row_kind = 'bundle';
CREATE INDEX ix_gift_items_benefit ON promotion.campaign_benefit_gift_items (revision_id, benefit_id, row_order);

CREATE TABLE promotion.campaign_benefit_set_price_targets (
    target_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    benefit_id uuid NOT NULL,
    offer_id uuid NOT NULL,
    special_price_minor bigint NOT NULL,
    currency character varying(3) NOT NULL,
    target_order integer NOT NULL,
    CONSTRAINT pk_campaign_benefit_set_price_targets PRIMARY KEY (target_id),
    CONSTRAINT ux_sp_targets_benefit_offer UNIQUE (benefit_id, offer_id),
    CONSTRAINT ck_sp_targets_price CHECK (special_price_minor > 0),
    CONSTRAINT ck_sp_targets_currency CHECK (currency ~ '^[A-Z]{3}$'),
    CONSTRAINT ck_sp_targets_offer CHECK (offer_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT ck_sp_targets_order CHECK (target_order >= 0),
    CONSTRAINT fk_sp_targets_benefit FOREIGN KEY (revision_id, benefit_id) REFERENCES promotion.campaign_benefits (revision_id, benefit_id) ON DELETE CASCADE
);
CREATE INDEX ix_sp_targets_benefit ON promotion.campaign_benefit_set_price_targets (revision_id, benefit_id, target_order);

CREATE TABLE promotion.campaign_benefit_combination_items (
    combination_item_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    benefit_id uuid NOT NULL,
    product_id uuid NOT NULL,
    required_quantity integer NOT NULL,
    item_order integer NOT NULL,
    CONSTRAINT pk_campaign_benefit_combination_items PRIMARY KEY (combination_item_id),
    CONSTRAINT ux_combo_items_benefit_product UNIQUE (benefit_id, product_id),
    CONSTRAINT ck_combo_items_product CHECK (product_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT ck_combo_items_quantity CHECK (required_quantity >= 1),
    CONSTRAINT ck_combo_items_order CHECK (item_order >= 0),
    CONSTRAINT fk_combo_items_benefit FOREIGN KEY (revision_id, benefit_id) REFERENCES promotion.campaign_benefits (revision_id, benefit_id) ON DELETE CASCADE
);
CREATE INDEX ix_combo_items_benefit ON promotion.campaign_benefit_combination_items (revision_id, benefit_id, item_order);

CREATE TABLE promotion.campaign_benefit_shipping_methods (
    revision_id uuid NOT NULL,
    benefit_id uuid NOT NULL,
    method_code character varying(64) NOT NULL,
    method_order integer NOT NULL,
    CONSTRAINT pk_campaign_benefit_shipping_methods PRIMARY KEY (benefit_id, method_code),
    CONSTRAINT ck_shipping_methods_code CHECK (char_length(method_code) BETWEEN 1 AND 64 AND method_code = btrim(method_code)),
    CONSTRAINT ck_shipping_methods_order CHECK (method_order >= 0),
    CONSTRAINT fk_shipping_methods_benefit FOREIGN KEY (revision_id, benefit_id) REFERENCES promotion.campaign_benefits (revision_id, benefit_id) ON DELETE CASCADE
);
CREATE INDEX ix_shipping_methods_benefit ON promotion.campaign_benefit_shipping_methods (revision_id, benefit_id, method_order);

CREATE TABLE promotion.campaign_benefit_tiers (
    tier_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    benefit_id uuid NOT NULL,
    basis character varying(16) NOT NULL,
    tier_order integer NOT NULL,
    quantity_from numeric(18,4) NULL,
    quantity_to numeric(18,4) NULL,
    spend_from_minor bigint NULL,
    spend_to_minor bigint NULL,
    CONSTRAINT pk_campaign_benefit_tiers PRIMARY KEY (tier_id),
    CONSTRAINT ux_benefit_tiers_revision_tier UNIQUE (revision_id, tier_id),
    CONSTRAINT ux_benefit_tiers_benefit_order UNIQUE (benefit_id, tier_order),
    CONSTRAINT ck_tiers_basis CHECK (basis IN ('quantity','spend')),
    CONSTRAINT ck_tiers_order CHECK (tier_order >= 0),
    CONSTRAINT ck_tiers_bounds CHECK (
        (basis = 'quantity' AND quantity_from IS NOT NULL AND quantity_to IS NOT NULL AND quantity_from > 0 AND quantity_to >= quantity_from AND spend_from_minor IS NULL AND spend_to_minor IS NULL)
        OR (basis = 'spend' AND spend_from_minor IS NOT NULL AND spend_to_minor IS NOT NULL AND spend_from_minor > 0 AND spend_to_minor >= spend_from_minor AND quantity_from IS NULL AND quantity_to IS NULL)
    ),
    CONSTRAINT fk_tiers_benefit FOREIGN KEY (revision_id, benefit_id) REFERENCES promotion.campaign_benefits (revision_id, benefit_id) ON DELETE CASCADE,
    CONSTRAINT fk_tiers_basis FOREIGN KEY (benefit_id, basis) REFERENCES promotion.campaign_benefits (benefit_id, tier_basis) ON DELETE CASCADE
);
CREATE INDEX ix_benefit_tiers_benefit ON promotion.campaign_benefit_tiers (revision_id, benefit_id, tier_order);

CREATE TABLE promotion.campaign_benefit_tier_components (
    component_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    tier_id uuid NOT NULL,
    component_kind character varying(16) NOT NULL,
    percentage_bps integer NULL,
    amount_minor bigint NULL,
    component_order integer NOT NULL,
    CONSTRAINT pk_campaign_benefit_tier_components PRIMARY KEY (component_id),
    CONSTRAINT ux_tier_components_tier_kind UNIQUE (tier_id, component_kind),
    CONSTRAINT ux_tier_components_tier_component UNIQUE (tier_id, component_id),
    CONSTRAINT ck_tier_components_kind CHECK (component_kind IN ('percentage','fixed')),
    CONSTRAINT ck_tier_components_percentage CHECK (percentage_bps IS NULL OR percentage_bps BETWEEN 0 AND 10000),
    CONSTRAINT ck_tier_components_amount CHECK (amount_minor IS NULL OR amount_minor > 0),
    CONSTRAINT ck_tier_components_shape CHECK ((component_kind = 'percentage' AND percentage_bps IS NOT NULL AND amount_minor IS NULL) OR (component_kind = 'fixed' AND percentage_bps IS NULL AND amount_minor IS NOT NULL)),
    CONSTRAINT ck_tier_components_order CHECK (component_order >= 0),
    CONSTRAINT fk_tier_components_tier FOREIGN KEY (revision_id, tier_id) REFERENCES promotion.campaign_benefit_tiers (revision_id, tier_id) ON DELETE CASCADE
);
CREATE INDEX ix_tier_components_tier ON promotion.campaign_benefit_tier_components (revision_id, tier_id, component_order);

CREATE TABLE promotion.campaign_benefit_tier_gifts (
    tier_gift_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    tier_id uuid NOT NULL,
    gift_order integer NOT NULL,
    row_kind character varying(8) NOT NULL,
    offer_id uuid NULL,
    bundle_id uuid NULL,
    bundle_revision bigint NULL,
    quantity numeric(18,4) NOT NULL,
    CONSTRAINT pk_campaign_benefit_tier_gifts PRIMARY KEY (tier_gift_id),
    CONSTRAINT ux_tier_gifts_tier_gift UNIQUE (tier_id, tier_gift_id),
    CONSTRAINT ux_tier_gifts_revision_gift UNIQUE (revision_id, tier_gift_id),
    CONSTRAINT ck_tier_gifts_order CHECK (gift_order >= 0),
    CONSTRAINT ck_tier_gifts_kind CHECK (row_kind IN ('offer','bundle')),
    CONSTRAINT ck_tier_gifts_identity CHECK ((row_kind = 'offer' AND offer_id IS NOT NULL AND bundle_id IS NULL AND bundle_revision IS NULL) OR (row_kind = 'bundle' AND offer_id IS NULL AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)),
    CONSTRAINT ck_tier_gifts_quantity CHECK (quantity > 0),
    CONSTRAINT ck_tier_gifts_offer CHECK (offer_id IS NULL OR offer_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT ck_tier_gifts_bundle CHECK (bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT fk_tier_gifts_tier FOREIGN KEY (revision_id, tier_id) REFERENCES promotion.campaign_benefit_tiers (revision_id, tier_id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX ux_tier_gifts_offer ON promotion.campaign_benefit_tier_gifts (tier_id, offer_id) WHERE row_kind = 'offer';
CREATE UNIQUE INDEX ux_tier_gifts_bundle ON promotion.campaign_benefit_tier_gifts (tier_id, bundle_id, bundle_revision) WHERE row_kind = 'bundle';
CREATE INDEX ix_tier_gifts_tier ON promotion.campaign_benefit_tier_gifts (revision_id, tier_id, gift_order);

CREATE TABLE promotion.campaign_funding_plans (
    plan_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    plan_scope character varying(24) NOT NULL,
    benefit_id uuid NULL,
    mode character varying(16) NOT NULL,
    created_at timestamp with time zone NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    CONSTRAINT pk_campaign_funding_plans PRIMARY KEY (plan_id),
    CONSTRAINT ux_funding_plans_revision_plan UNIQUE (revision_id, plan_id),
    CONSTRAINT ck_funding_plans_scope CHECK (plan_scope IN ('campaign_default','benefit_override')),
    CONSTRAINT ck_funding_plans_mode CHECK (mode IN ('platform','seller','partner','shared')),
    CONSTRAINT ck_funding_plans_target CHECK ((plan_scope = 'campaign_default' AND benefit_id IS NULL) OR (plan_scope = 'benefit_override' AND benefit_id IS NOT NULL)),
    CONSTRAINT fk_funding_plans_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE,
    CONSTRAINT fk_funding_plans_benefit FOREIGN KEY (revision_id, benefit_id) REFERENCES promotion.campaign_benefits (revision_id, benefit_id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX ux_funding_plans_default ON promotion.campaign_funding_plans (revision_id) WHERE plan_scope = 'campaign_default';
CREATE UNIQUE INDEX ux_funding_plans_override ON promotion.campaign_funding_plans (revision_id, benefit_id) WHERE plan_scope = 'benefit_override';
CREATE INDEX ix_funding_plans_revision ON promotion.campaign_funding_plans (revision_id);

CREATE TABLE promotion.campaign_funding_allocations (
    allocation_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    plan_id uuid NOT NULL,
    allocation_order integer NOT NULL,
    party_type character varying(16) NOT NULL,
    party_id uuid NULL,
    share_bps integer NULL,
    CONSTRAINT pk_campaign_funding_allocations PRIMARY KEY (allocation_id),
    CONSTRAINT ck_funding_alloc_order CHECK (allocation_order >= 0),
    CONSTRAINT ck_funding_alloc_party_type CHECK (party_type IN ('platform','seller','partner')),
    CONSTRAINT ck_funding_alloc_party CHECK (party_id IS NULL OR party_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT ck_funding_alloc_share CHECK (share_bps IS NULL OR share_bps BETWEEN 0 AND 10000),
    CONSTRAINT fk_funding_alloc_plan FOREIGN KEY (revision_id, plan_id) REFERENCES promotion.campaign_funding_plans (revision_id, plan_id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX ux_funding_alloc_platform ON promotion.campaign_funding_allocations (plan_id) WHERE party_type = 'platform';
CREATE UNIQUE INDEX ux_funding_alloc_seller ON promotion.campaign_funding_allocations (plan_id) WHERE party_type = 'seller';
CREATE UNIQUE INDEX ux_funding_alloc_partner ON promotion.campaign_funding_allocations (plan_id, party_id) WHERE party_type = 'partner' AND party_id IS NOT NULL;
CREATE INDEX ix_funding_alloc_plan ON promotion.campaign_funding_allocations (revision_id, plan_id, allocation_order);

CREATE TABLE promotion.campaign_gift_valuations (
    valuation_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    benefit_id uuid NOT NULL,
    gift_item_id uuid NULL,
    tier_gift_id uuid NULL,
    status character varying(16) NOT NULL,
    authority character varying(16) NULL,
    authority_party_id uuid NULL,
    valuation_basis character varying(16) NULL,
    amount_minor bigint NULL,
    currency character varying(3) NULL,
    validity_days integer NULL,
    agreement_ref character varying(128) NULL,
    approved_at timestamp with time zone NULL,
    approved_by_party_id uuid NULL,
    created_at timestamp with time zone NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    CONSTRAINT pk_campaign_gift_valuations PRIMARY KEY (valuation_id),
    CONSTRAINT ck_gift_val_status CHECK (status IN ('pending_supplier','valued','blocked')),
    CONSTRAINT ck_gift_val_authority CHECK (authority IS NULL OR authority IN ('marketplace','supplier')),
    CONSTRAINT ck_gift_val_target CHECK ((gift_item_id IS NOT NULL AND tier_gift_id IS NULL) OR (gift_item_id IS NULL AND tier_gift_id IS NOT NULL)),
    CONSTRAINT ck_gift_val_basis CHECK (valuation_basis IS NULL OR valuation_basis IN ('per_unit','per_package')),
    CONSTRAINT ck_gift_val_amount CHECK (amount_minor IS NULL OR amount_minor > 0),
    CONSTRAINT ck_gift_val_currency CHECK (currency IS NULL OR currency ~ '^[A-Z]{3}$'),
    CONSTRAINT ck_gift_val_valued CHECK ((status = 'valued' AND authority IS NOT NULL AND valuation_basis IS NOT NULL AND amount_minor IS NOT NULL AND currency IS NOT NULL AND approved_at IS NOT NULL) OR (status <> 'valued' AND amount_minor IS NULL AND currency IS NULL)),
    CONSTRAINT ck_gift_val_party_refs CHECK ((authority_party_id IS NULL OR authority_party_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (approved_by_party_id IS NULL OR approved_by_party_id <> '00000000-0000-0000-0000-000000000000'::uuid)),
    CONSTRAINT ck_gift_val_validity CHECK (validity_days IS NULL OR validity_days >= 1),
    CONSTRAINT fk_gift_val_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE,
    CONSTRAINT fk_gift_val_benefit FOREIGN KEY (revision_id, benefit_id) REFERENCES promotion.campaign_benefits (revision_id, benefit_id) ON DELETE CASCADE,
    CONSTRAINT fk_gift_val_gift_item FOREIGN KEY (revision_id, gift_item_id) REFERENCES promotion.campaign_benefit_gift_items (revision_id, gift_item_id) ON DELETE CASCADE,
    CONSTRAINT fk_gift_val_tier_gift FOREIGN KEY (revision_id, tier_gift_id) REFERENCES promotion.campaign_benefit_tier_gifts (revision_id, tier_gift_id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX ux_gift_val_gift_item ON promotion.campaign_gift_valuations (gift_item_id) WHERE gift_item_id IS NOT NULL;
CREATE UNIQUE INDEX ux_gift_val_tier_gift ON promotion.campaign_gift_valuations (tier_gift_id) WHERE tier_gift_id IS NOT NULL;
CREATE INDEX ix_gift_val_revision ON promotion.campaign_gift_valuations (revision_id, benefit_id);

CREATE TABLE promotion.campaign_limits (
    revision_id uuid NOT NULL,
    limits_version smallint NOT NULL,
    budget_mode character varying(16) NOT NULL,
    budget_cap_minor bigint NULL,
    max_campaign_orders integer NULL,
    max_uses_per_customer integer NULL,
    per_customer_period character varying(16) NOT NULL,
    max_monetary_per_order_minor bigint NULL,
    claim_policy character varying(8) NOT NULL,
    coupon_code character varying(64) NULL,
    created_at timestamp with time zone NOT NULL,
    updated_at timestamp with time zone NOT NULL,
    CONSTRAINT pk_campaign_limits PRIMARY KEY (revision_id),
    CONSTRAINT ck_limits_version CHECK (limits_version = 2),
    CONSTRAINT ck_limits_budget_mode CHECK (budget_mode IN ('limited','unlimited')),
    CONSTRAINT ck_limits_budget_cap CHECK ((budget_mode = 'limited' AND (budget_cap_minor IS NULL OR budget_cap_minor >= 0)) OR (budget_mode = 'unlimited' AND budget_cap_minor IS NULL)),
    CONSTRAINT ck_limits_orders CHECK (max_campaign_orders IS NULL OR max_campaign_orders >= 0),
    CONSTRAINT ck_limits_uses CHECK (max_uses_per_customer IS NULL OR max_uses_per_customer >= 0),
    CONSTRAINT ck_limits_period CHECK (per_customer_period IN ('campaign','day','week','month')),
    CONSTRAINT ck_limits_money CHECK (max_monetary_per_order_minor IS NULL OR max_monetary_per_order_minor >= 0),
    CONSTRAINT ck_limits_claim CHECK (claim_policy IN ('auto','code')),
    CONSTRAINT ck_limits_coupon CHECK ((claim_policy = 'auto' AND coupon_code IS NULL) OR (claim_policy = 'code' AND coupon_code IS NOT NULL AND coupon_code = upper(coupon_code) AND coupon_code !~ '\s' AND char_length(coupon_code) BETWEEN 1 AND 64)),
    CONSTRAINT fk_limits_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE
);

CREATE TABLE promotion.campaign_benefit_caps (
    revision_id uuid NOT NULL,
    benefit_id uuid NOT NULL,
    unit character varying(8) NOT NULL,
    cap_amount bigint NULL,
    CONSTRAINT pk_campaign_benefit_caps PRIMARY KEY (benefit_id, unit),
    CONSTRAINT ux_benefit_caps_revision_benefit UNIQUE (revision_id, benefit_id, unit),
    CONSTRAINT ck_benefit_caps_unit CHECK (unit IN ('money','count','points')),
    CONSTRAINT ck_benefit_caps_amount CHECK (cap_amount IS NULL OR cap_amount >= 0),
    CONSTRAINT fk_benefit_caps_benefit FOREIGN KEY (revision_id, benefit_id) REFERENCES promotion.campaign_benefits (revision_id, benefit_id) ON DELETE CASCADE
);
CREATE INDEX ix_benefit_caps_revision ON promotion.campaign_benefit_caps (revision_id);

CREATE TABLE promotion.campaign_tier_caps (
    cap_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    tier_id uuid NOT NULL,
    target_kind character varying(16) NOT NULL,
    component_id uuid NULL,
    tier_gift_id uuid NULL,
    unit character varying(8) NOT NULL,
    cap_amount bigint NULL,
    CONSTRAINT pk_campaign_tier_caps PRIMARY KEY (cap_id),
    CONSTRAINT ck_tier_caps_kind CHECK (target_kind IN ('component','gift_row','aggregate')),
    CONSTRAINT ck_tier_caps_unit CHECK (unit IN ('money','count','points')),
    CONSTRAINT ck_tier_caps_amount CHECK (cap_amount IS NULL OR cap_amount >= 0),
    CONSTRAINT ck_tier_caps_target CHECK (
        (target_kind = 'component' AND component_id IS NOT NULL AND tier_gift_id IS NULL AND unit = 'money')
        OR (target_kind = 'gift_row' AND tier_gift_id IS NOT NULL AND component_id IS NULL AND unit = 'count')
        OR (target_kind = 'aggregate' AND component_id IS NULL AND tier_gift_id IS NULL AND unit = 'money')
    ),
    CONSTRAINT fk_tier_caps_tier FOREIGN KEY (revision_id, tier_id) REFERENCES promotion.campaign_benefit_tiers (revision_id, tier_id) ON DELETE CASCADE,
    CONSTRAINT fk_tier_caps_component FOREIGN KEY (tier_id, component_id) REFERENCES promotion.campaign_benefit_tier_components (tier_id, component_id) ON DELETE CASCADE,
    CONSTRAINT fk_tier_caps_gift FOREIGN KEY (tier_id, tier_gift_id) REFERENCES promotion.campaign_benefit_tier_gifts (tier_id, tier_gift_id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX ux_tier_caps_component ON promotion.campaign_tier_caps (tier_id, component_id) WHERE target_kind = 'component';
CREATE UNIQUE INDEX ux_tier_caps_gift ON promotion.campaign_tier_caps (tier_id, tier_gift_id) WHERE target_kind = 'gift_row';
CREATE UNIQUE INDEX ux_tier_caps_aggregate ON promotion.campaign_tier_caps (tier_id) WHERE target_kind = 'aggregate';
CREATE INDEX ix_tier_caps_revision ON promotion.campaign_tier_caps (revision_id, tier_id);

CREATE TABLE promotion.campaign_funder_limits (
    limit_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    funder_kind character varying(16) NOT NULL,
    party_id uuid NULL,
    cap_minor bigint NULL,
    CONSTRAINT pk_campaign_funder_limits PRIMARY KEY (limit_id),
    CONSTRAINT ck_funder_limits_kind CHECK (funder_kind IN ('platform','seller','partner')),
    CONSTRAINT ck_funder_limits_party CHECK (party_id IS NULL OR party_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT ck_funder_limits_shape CHECK ((funder_kind = 'platform' AND party_id IS NULL) OR (funder_kind = 'seller') OR (funder_kind = 'partner' AND party_id IS NOT NULL)),
    CONSTRAINT ck_funder_limits_cap CHECK (cap_minor IS NULL OR cap_minor >= 0),
    CONSTRAINT fk_funder_limits_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX ux_funder_limits_platform ON promotion.campaign_funder_limits (revision_id) WHERE funder_kind = 'platform';
CREATE UNIQUE INDEX ux_funder_limits_seller_default ON promotion.campaign_funder_limits (revision_id) WHERE funder_kind = 'seller' AND party_id IS NULL;
CREATE UNIQUE INDEX ux_funder_limits_seller_party ON promotion.campaign_funder_limits (revision_id, party_id) WHERE funder_kind = 'seller' AND party_id IS NOT NULL;
CREATE UNIQUE INDEX ux_funder_limits_partner ON promotion.campaign_funder_limits (revision_id, party_id) WHERE funder_kind = 'partner';
CREATE INDEX ix_funder_limits_revision ON promotion.campaign_funder_limits (revision_id, funder_kind);

CREATE TABLE promotion.campaign_contract_transitions (
    transition_id uuid NOT NULL,
    revision_id uuid NOT NULL,
    from_status character varying(16) NULL,
    to_status character varying(16) NOT NULL,
    actor_party_id uuid NULL,
    reason character varying(256) NULL,
    occurred_at timestamp with time zone NOT NULL,
    terms_fingerprint character varying(128) NULL,
    CONSTRAINT pk_campaign_contract_transitions PRIMARY KEY (transition_id),
    CONSTRAINT ck_contract_transitions_from CHECK (from_status IS NULL OR from_status IN ('draft','confirmed','published','active','expired','withdrawn','superseded')),
    CONSTRAINT ck_contract_transitions_to CHECK (to_status IN ('draft','confirmed','published','active','expired','withdrawn','superseded')),
    CONSTRAINT ck_contract_transitions_actor CHECK (actor_party_id IS NULL OR actor_party_id <> '00000000-0000-0000-0000-000000000000'::uuid),
    CONSTRAINT ck_contract_transitions_fp CHECK (terms_fingerprint IS NULL OR terms_fingerprint ~ '^[0-9a-f]{64}$'),
    CONSTRAINT fk_contract_transitions_revision FOREIGN KEY (revision_id) REFERENCES promotion.campaign_contract_revisions (revision_id) ON DELETE CASCADE
);
CREATE INDEX ix_contract_transitions_revision ON promotion.campaign_contract_transitions (revision_id, occurred_at);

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

CREATE OR REPLACE FUNCTION promotion.fn_contract_child_guard() RETURNS trigger
LANGUAGE plpgsql AS $$
DECLARE
    rev uuid;
    st text;
BEGIN
    IF TG_OP = 'DELETE' THEN
        rev := OLD.revision_id;
    ELSE
        rev := NEW.revision_id;
    END IF;
    IF TG_OP = 'UPDATE' AND OLD.revision_id IS DISTINCT FROM NEW.revision_id THEN
        RAISE EXCEPTION 'campaign contract child row cannot move to another revision';
    END IF;
    SELECT lifecycle INTO st FROM promotion.campaign_contract_revisions WHERE revision_id = rev;
    IF st IS DISTINCT FROM 'draft' THEN
        RAISE EXCEPTION 'campaign contract revision % is immutable after draft (lifecycle=%)', rev, st USING ERRCODE = '23514';
    END IF;
    IF TG_OP = 'DELETE' THEN
        RETURN OLD;
    END IF;
    RETURN NEW;
END;
$$;

CREATE OR REPLACE FUNCTION promotion.fn_contract_transition_guard() RETURNS trigger
LANGUAGE plpgsql AS $$
BEGIN
    IF TG_OP <> 'INSERT' THEN
        RAISE EXCEPTION 'campaign contract transitions are append-only';
    END IF;
    RETURN NEW;
END;
$$;

CREATE TRIGGER trg_campaign_contract_revisions_guard
    BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_contract_revisions
    FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_revision_guard();

CREATE TRIGGER trg_campaign_contract_transitions_append_only
    BEFORE UPDATE OR DELETE ON promotion.campaign_contract_transitions
    FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_transition_guard();

CREATE TRIGGER trg_contract_guard_campaign_benefits BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_benefits FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_benefit_gift_items BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_benefit_gift_items FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_benefit_set_price_targets BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_benefit_set_price_targets FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_benefit_combination_items BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_benefit_combination_items FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_benefit_shipping_methods BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_benefit_shipping_methods FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_benefit_tiers BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_benefit_tiers FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_benefit_tier_components BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_benefit_tier_components FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_benefit_tier_gifts BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_benefit_tier_gifts FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_funding_plans BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_funding_plans FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_funding_allocations BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_funding_allocations FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_gift_valuations BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_gift_valuations FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_limits BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_limits FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_benefit_caps BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_benefit_caps FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_tier_caps BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_tier_caps FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();
CREATE TRIGGER trg_contract_guard_campaign_funder_limits BEFORE INSERT OR UPDATE OR DELETE ON promotion.campaign_funder_limits FOR EACH ROW EXECUTE FUNCTION promotion.fn_contract_child_guard();

-- ============================== DOWN ==============================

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
