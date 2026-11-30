-- =====================================================================================================
-- 05A — Promotion engine: REFERENCE DDL ONLY
--
--   *** NOT APPLIED. NOT A MIGRATION. NOT A SCRIPT TO RUN. ***
--
-- Nothing in this file has been executed against any database. It exists so that
-- 05-DOMAIN-MODEL-AND-SCHEMA.md can be reviewed at column-and-constraint level without generating
-- EF Core migration classes (which this design task is not allowed to do).
--
-- When this design is approved, the equivalent objects are produced as ONE EF Core migration named
-- AddComposablePromotionEngine via the module's design-time factory:
--     TOOBA_DESIGN_TIME_CONNECTION=... dotnet ef migrations add AddComposablePromotionEngine \
--       --project src/backend/Modules/Promotion/Tooba.Promotion.Infrastructure \
--       --startup-project src/backend/Modules/Promotion/Tooba.Promotion.Infrastructure \
--       --output-dir Persistence/Migrations
-- House style for hand-written module DDL is the raw-SQL migration form used by
-- Migration 20261016140000_AddSettlementShippingGroupFees (IF NOT EXISTS, snake_case, numeric(19,4),
-- named pk_/fk_/ck_/ix_ objects, timestamptz).
--
-- Ground rules honoured here:
--   * schema "promotion" is owned by the Promotion module (PromotionDbContext.Schema)
--   * no FOREIGN KEY crosses a module schema
--   * no trigger, no function, no stored procedure, no RULE, no row-level security policy
--   * no floating-point column anywhere; money is numeric(19,4), rates numeric(19,8), shares numeric(9,8)
--   * no tenant_id column: tenant isolation is database/connection selection (05-DOMAIN §2)
--   * every statement is additive and re-runnable except the ALTER ... ADD CONSTRAINT forms, which are
--     one-shot per migration by design
-- =====================================================================================================

-- -------------------------------------------------------------------------------------------------–
-- 1. Promotion (EXISTING table: promotion.promotions) — additive columns only.
--
-- Existing rows must keep working byte-for-byte: every column added here is nullable or defaulted, no
-- existing column is retyped, narrowed or dropped, and rule_schema_version = 0 keeps a legacy row on
-- the legacy flat-field evaluator (default-open, 05-DOMAIN §11.3).
-- -------------------------------------------------------------------------------------------------–

ALTER TABLE promotion.promotions
    ADD COLUMN IF NOT EXISTS rule_schema_version        smallint     NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS row_version                integer      NOT NULL DEFAULT 0,
    ADD COLUMN IF NOT EXISTS published_at               timestamp with time zone NULL,
    ADD COLUMN IF NOT EXISTS archived_at                timestamp with time zone NULL,
    ADD COLUMN IF NOT EXISTS stacking_group_code        character varying(64) NULL,
    ADD COLUMN IF NOT EXISTS funding_platform_share     numeric(9,8) NULL,
    ADD COLUMN IF NOT EXISTS funding_seller_share       numeric(9,8) NULL,
    ADD COLUMN IF NOT EXISTS funding_partner_share      numeric(9,8) NULL,
    ADD COLUMN IF NOT EXISTS min_price_floor_amount     numeric(19,4) NULL,
    ADD COLUMN IF NOT EXISTS max_benefit_amount         numeric(19,4) NULL,
    ADD COLUMN IF NOT EXISTS max_order_discount_amount  numeric(19,4) NULL,
    ADD COLUMN IF NOT EXISTS guardrail_currency         character varying(3) NULL;

COMMENT ON COLUMN promotion.promotions.rule_schema_version IS
    '0 = legacy flat columns, legacy evaluator, default-open. 1 = versioned rule tree. Never NULL.';

-- NOTE ON CASING: promotion.promotions.status keeps the existing PascalCase values produced by
-- HasConversion<string>() on the C# enum (Draft | Active | Expired, plus the appended Scheduled |
-- Paused | Archived). State columns introduced by this design (version, coupon, redemption, budget,
-- reward) are lower_snake because they have no pre-existing persisted values. Do not "normalise" the
-- legacy column: its persisted values are permanent (06-CONTRACTS "enum members are never renumbered").
COMMENT ON COLUMN promotion.promotions.row_version IS
    'Optimistic concurrency token mapped with IsConcurrencyToken(), same device as Cart/Story.';
COMMENT ON COLUMN promotion.promotions.stacking_group_code IS
    'Exclusive-group / best-of partition key (§N). Ordering is still (priority desc, promotion_id asc).';

-- NOT NULL was added by the migration in the safe order:
--   ADD COLUMN nullable -> batched backfill to 0 -> SET DEFAULT -> CHECK ... NOT VALID -> VALIDATE
--   -> SET NOT NULL (catalog-only once a validated CHECK proves it).
ALTER TABLE promotion.promotions
    ADD CONSTRAINT ck_promotions_rule_schema_version
        CHECK (rule_schema_version IN (0, 1)),
    ADD CONSTRAINT ck_promotions_row_version
        CHECK (row_version >= 0),
    ADD CONSTRAINT ck_promotions_window
        CHECK (effective_to IS NULL OR effective_to > effective_from),
    ADD CONSTRAINT ck_promotions_guardrail_currency
        CHECK ((min_price_floor_amount IS NULL
                AND max_benefit_amount IS NULL
                AND max_order_discount_amount IS NULL)
               OR guardrail_currency IS NOT NULL),
    ADD CONSTRAINT ck_promotions_guardrail_non_negative
        CHECK (coalesce(min_price_floor_amount, 0) >= 0
               AND coalesce(max_benefit_amount, 0) >= 0
               AND coalesce(max_order_discount_amount, 0) >= 0),
    ADD CONSTRAINT ck_promotions_guardrail_currency_shape
        CHECK (guardrail_currency IS NULL OR guardrail_currency ~ '^[A-Z]{3}$'),
    ADD CONSTRAINT ck_promotions_funding_shares
        CHECK ((funding_platform_share IS NULL
                AND funding_seller_share IS NULL
                AND funding_partner_share IS NULL)
               OR (funding_platform_share IS NOT NULL
                   AND funding_seller_share IS NOT NULL
                   AND funding_partner_share IS NOT NULL
                   AND funding_platform_share >= 0
                   AND funding_seller_share   >= 0
                   AND funding_partner_share  >= 0
                   AND funding_platform_share + funding_seller_share + funding_partner_share = 1)),
    ADD CONSTRAINT ck_promotions_archived_at
        CHECK ((status = 'Archived') = (archived_at IS NOT NULL));

-- Serves the evaluation candidate query (§12.1 E1). Partial: only live promotions are in the index.
CREATE INDEX IF NOT EXISTS ix_promotions_active_window
    ON promotion.promotions (effective_from, effective_to)
    WHERE status = 'Active';

-- -------------------------------------------------------------------------------------------------–
-- 2. PromotionVersion — immutable published rule document.
-- -------------------------------------------------------------------------------------------------–

-- -------------------------------------------------------------------------------------------------–
-- 8b. CommercialCampaign — economic campaign owning 1..n rules (fix 3). A rule may also stand alone.
-- -------------------------------------------------------------------------------------------------–

CREATE TABLE IF NOT EXISTS promotion.commercial_campaigns
(
    campaign_id      uuid            NOT NULL,
    code             character varying(64) NOT NULL,
    owner_kind       character varying(8) NOT NULL,
    owner_party_id   uuid            NULL,
    purpose          character varying(32) NOT NULL,
    state            character varying(16) NOT NULL,
    valid_from       timestamp with time zone NOT NULL,
    valid_to         timestamp with time zone NULL,
    campaign_budget_id uuid          NULL,
    requires_approval boolean         NOT NULL DEFAULT false,
    created_at       timestamp with time zone NOT NULL,
    updated_at       timestamp with time zone NOT NULL,
    CONSTRAINT pk_commercial_campaigns PRIMARY KEY (campaign_id),
    CONSTRAINT fk_commercial_campaigns_campaign_budgets_campaign_budget_id
        FOREIGN KEY (campaign_budget_id) REFERENCES promotion.campaign_budgets (budget_id)
        ON DELETE RESTRICT,
    CONSTRAINT ck_commercial_campaigns_code_not_empty CHECK (length(code) > 0),
    CONSTRAINT ck_commercial_campaigns_owner_kind
        CHECK (owner_kind IN ('platform','seller','partner')),
    CONSTRAINT ck_commercial_campaigns_owner_shape
        CHECK ((owner_kind = 'platform' AND owner_party_id IS NULL)
            OR (owner_kind IN ('seller','partner') AND owner_party_id IS NOT NULL)),
    CONSTRAINT ck_commercial_campaigns_purpose
        CHECK (purpose IN ('economic','membership')),
    CONSTRAINT ck_commercial_campaigns_state
        CHECK (state IN ('draft','published','scheduled','paused','expired','archived')),
    CONSTRAINT ck_commercial_campaigns_window
        CHECK (valid_to IS NULL OR valid_to > valid_from)
);

CREATE UNIQUE INDEX IF NOT EXISTS ux_commercial_campaigns_code
    ON promotion.commercial_campaigns (code);

CREATE TABLE IF NOT EXISTS promotion.promotion_versions
(
    promotion_version_id       uuid            NOT NULL,
    promotion_id               uuid            NOT NULL,
    -- fix 3: the campaign a rule belongs to; NULL means the rule stands alone
    campaign_id                uuid            NULL,
    -- fix 4 / SEC-02: the seller whose scope this revision may touch; NULL = platform-wide
    scope_seller_party_id      uuid            NULL,
    version_number             integer         NOT NULL,
    state                      character varying(16) NOT NULL,
    is_current                 boolean         NOT NULL DEFAULT false,
    valid_from                 timestamp with time zone NOT NULL,
    valid_to                   timestamp with time zone NULL,
    stacking_policy            character varying(32) NOT NULL,
    stacking_group_code        character varying(64) NULL,
    priority                   integer         NOT NULL,
    condition_node_count       integer         NOT NULL,
    condition_max_depth        smallint        NOT NULL,
    reward_count               integer         NOT NULL,
    campaign_budget_id         uuid            NULL,
    max_total_redemptions      integer         NULL,
    max_per_customer           integer         NULL,
    max_per_organization       integer         NULL,
    max_per_coupon             integer         NULL,
    limit_reservation_minutes  integer         NOT NULL DEFAULT 30,
    max_benefit_amount         numeric(19,4)   NULL,
    max_order_discount_amount  numeric(19,4)   NULL,
    min_price_floor_amount     numeric(19,4)   NULL,
    guardrail_currency           character varying(3) NULL,
    funding_platform_share     numeric(9,8)    NULL,
    funding_seller_share       numeric(9,8)    NULL,
    funding_partner_share      numeric(9,8)    NULL,
    rule_schema_version        smallint        NOT NULL DEFAULT 1,
    payload_hash               character varying(64) NOT NULL,
    published_at               timestamp with time zone NULL,
    retired_at                 timestamp with time zone NULL,
    created_at                 timestamp with time zone NOT NULL,
    created_by_actor_id        uuid            NULL,
    CONSTRAINT pk_promotion_versions PRIMARY KEY (promotion_version_id),
    CONSTRAINT fk_promotion_versions_promotions_promotion_id
        FOREIGN KEY (promotion_id) REFERENCES promotion.promotions (promotion_id)
        ON DELETE RESTRICT,
    CONSTRAINT fk_promotion_versions_commercial_campaigns_campaign_id
        FOREIGN KEY (campaign_id) REFERENCES promotion.commercial_campaigns (campaign_id)
        ON DELETE RESTRICT,
    CONSTRAINT ck_promotion_versions_number
        CHECK (version_number >= 1),
    CONSTRAINT ck_promotion_versions_state
        CHECK (state IN ('draft', 'published', 'retired', 'abandoned')),
    CONSTRAINT ck_promotion_versions_window
        CHECK (valid_to IS NULL OR valid_to > valid_from),
    CONSTRAINT ck_promotion_versions_node_count
        CHECK (condition_node_count BETWEEN 1 AND 256),
    CONSTRAINT ck_promotion_versions_max_depth
        CHECK (condition_max_depth BETWEEN 1 AND 8),
    CONSTRAINT ck_promotion_versions_reward_count
        CHECK (reward_count BETWEEN 1 AND 32),
    CONSTRAINT ck_promotion_versions_published_at
        CHECK (state <> 'published' OR published_at IS NOT NULL),
    CONSTRAINT ck_promotion_versions_retired_at
        CHECK ((state = 'retired') = (retired_at IS NOT NULL)),
    CONSTRAINT ck_promotion_versions_current_published
        CHECK (NOT is_current OR state = 'published'),
    CONSTRAINT ck_promotion_versions_total_limit
        CHECK (max_total_redemptions IS NULL OR max_total_redemptions > 0),
    CONSTRAINT ck_promotion_versions_customer_limit
        CHECK (max_per_customer IS NULL OR max_per_customer > 0),
    CONSTRAINT ck_promotion_versions_organization_limit
        CHECK (max_per_organization IS NULL OR max_per_organization > 0),
    CONSTRAINT ck_promotion_versions_coupon_limit
        CHECK (max_per_coupon IS NULL OR max_per_coupon > 0),
    CONSTRAINT ck_promotion_versions_reservation_minutes
        CHECK (limit_reservation_minutes > 0),
    -- a money cap/floor is meaningless without a currency (§AU)
    CONSTRAINT ck_promotion_versions_money_currency
        CHECK ((max_benefit_amount IS NULL
                AND max_order_discount_amount IS NULL
                AND min_price_floor_amount IS NULL)
               OR guardrail_currency IS NOT NULL),
    CONSTRAINT ck_promotion_versions_money_non_negative
        CHECK (coalesce(max_benefit_amount, 0) >= 0
               AND coalesce(max_order_discount_amount, 0) >= 0
               AND coalesce(min_price_floor_amount, 0) >= 0),
    CONSTRAINT ck_promotion_versions_currency_shape
        CHECK (guardrail_currency IS NULL OR guardrail_currency ~ '^[A-Z]{3}$'),
    -- funding ratios: absent, or exactly three non-negative values summing to 1 exactly
    CONSTRAINT ck_promotion_versions_funding_shares
        CHECK ((funding_platform_share IS NULL
                AND funding_seller_share IS NULL
                AND funding_partner_share IS NULL)
               OR (funding_platform_share IS NOT NULL
                   AND funding_seller_share IS NOT NULL
                   AND funding_partner_share IS NOT NULL
                   AND funding_platform_share >= 0
                   AND funding_seller_share   >= 0
                   AND funding_partner_share  >= 0
                   AND funding_platform_share + funding_seller_share + funding_partner_share = 1)),
    CONSTRAINT ck_promotion_versions_rule_schema
        CHECK (rule_schema_version = 1),
    CONSTRAINT ck_promotion_versions_payload_hash_shape
        CHECK (payload_hash ~ '^[0-9a-f]{64}$')
);

COMMENT ON TABLE promotion.promotion_versions IS
    'Immutable published rule snapshot. Append-only: an economic change is a new row, never an UPDATE. '
    'Only state, published_at, retired_at and is_current may be updated after insert (05-DOMAIN §6).';

-- natural key: the number a human reads and an order cites
CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_versions_number
    ON promotion.promotion_versions (promotion_id, version_number);

-- exactly one working version per promotion
CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_versions_single_draft
    ON promotion.promotion_versions (promotion_id)
    WHERE state = 'draft';

-- exactly one version an evaluator may read (evaluation hot path §12.1 E2)
CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_versions_single_current
    ON promotion.promotion_versions (promotion_id)
    WHERE is_current;

-- duplicate-publish detection / audit of an exact document
CREATE INDEX IF NOT EXISTS ix_promotion_versions_payload_hash
    ON promotion.promotion_versions (payload_hash);

-- -------------------------------------------------------------------------------------------------–
-- 3. ConditionNodes — option (b): one table, closed-set discriminator, typed value columns.
--
-- Depth is enforced STRUCTURALLY (05-DOMAIN §7.4):
--   depth CHECK 1..8
--   UNIQUE (node_id, depth)                      -> composite FK target
--   FK (parent_node_id, parent_depth) -> (node_id, depth)
--   CHECK parent_depth = depth - 1
-- hence every edge increases depth by exactly one, a chain cannot exceed 8, and a cycle is impossible.
-- -------------------------------------------------------------------------------------------------–

CREATE TABLE IF NOT EXISTS promotion.promotion_condition_nodes
(
    node_id               uuid            NOT NULL,
    promotion_version_id  uuid            NOT NULL,
    parent_node_id        uuid            NULL,
    parent_depth          smallint        NULL,
    depth                 smallint        NOT NULL,
    sort_order            integer         NOT NULL,
    node_kind             character varying(16) NOT NULL,
    group_operator        character varying(8)  NULL,
    predicate_family      character varying(16) NULL,
    predicate_fact        character varying(32) NULL,
    comparison_operator   character varying(8)  NULL,
    value_uuid            uuid            NULL,
    value_text            character varying(128) NULL,
    value_int             integer         NULL,
    value_int_secondary   integer         NULL,
    value_amount          numeric(19,4)   NULL,
    value_currency        character varying(3) NULL,
    value_rate            numeric(19,8)   NULL,
    value_timestamp       timestamp with time zone NULL,
    value_window_days     integer         NULL,
    created_at            timestamp with time zone NOT NULL,
    CONSTRAINT pk_promotion_condition_nodes PRIMARY KEY (node_id),
    CONSTRAINT fk_promotion_condition_nodes_promotion_versions_promotion_version_id
        FOREIGN KEY (promotion_version_id) REFERENCES promotion.promotion_versions (promotion_version_id)
        ON DELETE RESTRICT,
    CONSTRAINT ck_promotion_condition_nodes_depth
        CHECK (depth BETWEEN 1 AND 8),
    CONSTRAINT ck_promotion_condition_nodes_sort_order
        CHECK (sort_order >= 0),
    CONSTRAINT ck_promotion_condition_nodes_root
        CHECK ((parent_node_id IS NULL AND depth = 1)
               OR (parent_node_id IS NOT NULL AND depth > 1)),
    CONSTRAINT ck_promotion_condition_nodes_parent_depth
        CHECK (parent_node_id IS NULL OR (parent_depth IS NOT NULL AND parent_depth = depth - 1)),
    CONSTRAINT ck_promotion_condition_nodes_kind
        CHECK (node_kind IN ('group', 'predicate')),
    -- group nodes carry an operator and nothing else; predicate nodes carry a family+fact and no operator
    CONSTRAINT ck_promotion_condition_nodes_kind_shape
        CHECK ((node_kind = 'group'
                AND group_operator IS NOT NULL
                AND predicate_family IS NULL
                AND predicate_fact IS NULL
                AND comparison_operator IS NULL)
               OR (node_kind = 'predicate'
                   AND group_operator IS NULL
                   AND predicate_family IS NOT NULL
                   AND predicate_fact IS NOT NULL)),
    CONSTRAINT ck_promotion_condition_nodes_group_operator
        CHECK (group_operator IS NULL OR group_operator IN ('all', 'any', 'not')),
    CONSTRAINT ck_promotion_condition_nodes_operator
        CHECK (comparison_operator IS NULL
               OR comparison_operator IN ('eq','neq','lt','lte','gt','gte','in','not_in','between','exists')),
    -- closed leaf families, each with its own closed fact set.
    -- NULL (group nodes) makes the whole expression NULL, which a CHECK accepts.
    CONSTRAINT ck_promotion_condition_nodes_family_fact
        CHECK ((predicate_family = 'target'
                AND predicate_fact IN ('offer','variant','category','brand','seller'))
            OR (predicate_family = 'context'
                AND predicate_fact IN ('market','sales_channel','currency','tenant'))
            OR (predicate_family = 'party'
                AND predicate_fact IN ('customer','organization','customer_segment','membership_tier'))
            OR (predicate_family = 'history'
                AND predicate_fact IN ('first_purchase','lifetime_order_count','lifetime_spend','prior_uses'))
            OR (predicate_family = 'money'
                AND predicate_fact IN ('line_subtotal','cart_subtotal','item_count','quantity'))
            OR (predicate_family = 'logistics'
                AND predicate_fact IN ('shipping_method','shipping_zone'))
            OR (predicate_family = 'payment'
                AND predicate_fact IN ('payment_method'))
            OR (predicate_family = 'time'
                AND predicate_fact IN ('valid_from','valid_to','day_of_week','time_of_day_window'))
            OR (predicate_family = 'trigger'
                AND predicate_fact IN ('coupon_present','coupon_binding'))),
    -- one typed operand per family (05-DOMAIN §7.2). Same NULL-passes-for-groups trick.
    CONSTRAINT ck_promotion_condition_nodes_family_value
        CHECK ((predicate_family <> 'target'
                OR (value_uuid IS NOT NULL
                    AND comparison_operator IN ('eq','in','not_in')))
           AND (predicate_family <> 'context'
                OR (value_text IS NOT NULL
                    AND comparison_operator IN ('eq','neq','in','not_in')))
           AND (predicate_family <> 'party'
                OR ((value_uuid IS NOT NULL OR value_text IS NOT NULL)
                    AND comparison_operator IN ('eq','neq','in','not_in')))
           AND (predicate_family <> 'history'
                OR (comparison_operator IS NOT NULL
                    AND ((predicate_fact = 'prior_uses'
                          AND value_uuid IS NOT NULL
                          AND value_window_days IS NOT NULL)
                         OR (predicate_fact <> 'prior_uses'
                             AND (value_int IS NOT NULL
                                  OR value_amount IS NOT NULL
                                  OR value_timestamp IS NOT NULL)))))
           AND (predicate_family <> 'money'
                OR (comparison_operator IN ('lt','lte','gt','gte','between')
                    AND ((predicate_fact IN ('line_subtotal','cart_subtotal')
                          AND value_amount IS NOT NULL
                          AND value_currency IS NOT NULL)
                         OR (predicate_fact IN ('item_count','quantity')
                             AND value_int IS NOT NULL))))
           AND (predicate_family <> 'logistics'
                OR (value_text IS NOT NULL
                    AND comparison_operator IN ('eq','neq','in','not_in')))
           AND (predicate_family <> 'payment'
                OR (value_text IS NOT NULL
                    AND comparison_operator IN ('eq','neq','in','not_in')))
           AND (predicate_family <> 'time'
                OR (predicate_fact IN ('valid_from','valid_to')
                    AND value_timestamp IS NOT NULL)
                OR (predicate_fact = 'day_of_week'
                    AND value_int BETWEEN 1 AND 7)
                OR (predicate_fact = 'time_of_day_window'
                    AND value_int BETWEEN 0 AND 1439
                    AND value_int_secondary BETWEEN 0 AND 1439))
           AND (predicate_family <> 'trigger'
                OR (value_int IN (0, 1)
                    AND comparison_operator = 'eq'))),
    CONSTRAINT ck_promotion_condition_nodes_value_currency_shape
        CHECK (value_currency IS NULL OR value_currency ~ '^[A-Z]{3}$'),
    CONSTRAINT ck_promotion_condition_nodes_value_rate
        CHECK (value_rate IS NULL OR (value_rate > 0 AND value_rate <= 1)),
    CONSTRAINT ck_promotion_condition_nodes_window_days
        CHECK (value_window_days IS NULL OR value_window_days > 0)
);

COMMENT ON TABLE promotion.promotion_condition_nodes IS
    'Typed boolean tree: group(all|any|not) over closed-set typed predicates. Data only - never an '
    'expression string, never executable. Bounds: depth <= 8 structural, <= 256 nodes declared+publish-checked.';

-- composite-FK target required by the depth chain (also used by nothing else)
CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_condition_nodes_node_depth
    ON promotion.promotion_condition_nodes (node_id, depth);

ALTER TABLE promotion.promotion_condition_nodes
    ADD CONSTRAINT fk_promotion_condition_nodes_parent
        FOREIGN KEY (parent_node_id, parent_depth)
        REFERENCES promotion.promotion_condition_nodes (node_id, depth)
        ON DELETE RESTRICT;

-- evaluation hot path (§12.1 E3): the composite order IS the in-memory assembly order
CREATE INDEX IF NOT EXISTS ix_promotion_condition_nodes_tree
    ON promotion.promotion_condition_nodes (promotion_version_id, parent_node_id, sort_order);

-- deterministic child order, so database row order can never decide an outcome (§N)
CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_condition_nodes_sibling
    ON promotion.promotion_condition_nodes (parent_node_id, sort_order)
    WHERE parent_node_id IS NOT NULL;

-- exactly one root per version
CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_condition_nodes_single_root
    ON promotion.promotion_condition_nodes (promotion_version_id)
    WHERE parent_node_id IS NULL;

-- admin filters: "which versions target category/offer/brand/seller X"
CREATE INDEX IF NOT EXISTS ix_promotion_condition_nodes_target
    ON promotion.promotion_condition_nodes (value_uuid)
    WHERE node_kind = 'predicate' AND predicate_family = 'target';

-- admin filters: market / sales channel / currency / tenant
CREATE INDEX IF NOT EXISTS ix_promotion_condition_nodes_context
    ON promotion.promotion_condition_nodes (value_text)
    WHERE node_kind = 'predicate' AND predicate_family = 'context';

-- admin filters: customer / organization
CREATE INDEX IF NOT EXISTS ix_promotion_condition_nodes_party
    ON promotion.promotion_condition_nodes (value_uuid)
    WHERE node_kind = 'predicate' AND predicate_family = 'party';

-- -------------------------------------------------------------------------------------------------–
-- 4. Rewards — 1..n typed variants, discriminator + shared typed columns (05-DOMAIN §8).
-- A new reward type is: one new reward_kind value + one new arm in ck_promotion_rewards_kind_shape.
-- -------------------------------------------------------------------------------------------------–

CREATE TABLE IF NOT EXISTS promotion.promotion_rewards
(
    reward_id            uuid            NOT NULL,
    promotion_version_id uuid            NOT NULL,
    sort_order           integer         NOT NULL,
    reward_kind          character varying(32) NOT NULL,
    recipient_role       character varying(16) NOT NULL DEFAULT 'customer',
    percentage_rate      numeric(19,8)   NULL,
    amount               numeric(19,4)   NULL,
    currency             character varying(3) NULL,
    cap_amount           numeric(19,4)   NULL,
    min_subtotal         numeric(19,4)   NULL,
    trigger_quantity     numeric(19,4)   NULL,
    gift_variant_id      uuid            NULL,
    gift_quantity        numeric(19,4)   NULL,
    nth_selector         character varying(16) NULL,
    bundle_completeness  character varying(16) NULL,
    bundle_choose_n      integer         NULL,
    credit_destination   character varying(16) NULL,
    loyalty_mode         character varying(16) NULL,
    points_multiplier    numeric(9,4)    NULL,
    points_fixed         integer         NULL,
    funding_platform_share numeric(9,8)  NULL,
    funding_seller_share   numeric(9,8)  NULL,
    funding_partner_share  numeric(9,8)  NULL,
    created_at           timestamp with time zone NOT NULL,
    CONSTRAINT pk_promotion_rewards PRIMARY KEY (reward_id),
    CONSTRAINT fk_promotion_rewards_promotion_versions_promotion_version_id
        FOREIGN KEY (promotion_version_id) REFERENCES promotion.promotion_versions (promotion_version_id)
        ON DELETE RESTRICT,
    CONSTRAINT ck_promotion_rewards_sort_order
        CHECK (sort_order >= 1),
    CONSTRAINT ck_promotion_rewards_kind
        CHECK (reward_kind IN ('line_percentage_off','line_fixed_amount_off','line_target_price',
                               'cart_fixed_amount_off','cart_percentage_off','quantity_tier','spend_tier',
                               'nth_item','gift_line','bundle_price','shipping_discount',
                               'deferred_credit','loyalty_points','referral_reward')),
    CONSTRAINT ck_promotion_rewards_recipient_role
        CHECK ((reward_kind = 'referral_reward' AND recipient_role IN ('referrer','referee'))
               OR (reward_kind <> 'referral_reward' AND recipient_role = 'customer')),
    CONSTRAINT ck_promotion_rewards_rate
        CHECK (percentage_rate IS NULL OR (percentage_rate > 0 AND percentage_rate <= 1)),
    CONSTRAINT ck_promotion_rewards_amount
        CHECK (amount IS NULL OR amount > 0),
    CONSTRAINT ck_promotion_rewards_cap
        CHECK (cap_amount IS NULL OR cap_amount > 0),
    CONSTRAINT ck_promotion_rewards_min_subtotal
        CHECK (min_subtotal IS NULL OR min_subtotal >= 0),
    CONSTRAINT ck_promotion_rewards_quantity
        CHECK (trigger_quantity IS NULL OR trigger_quantity > 0),
    CONSTRAINT ck_promotion_rewards_currency
        CHECK (currency IS NULL OR currency ~ '^[A-Z]{3}$'),
    CONSTRAINT ck_promotion_rewards_nth_selector
        CHECK (nth_selector IS NULL OR nth_selector IN ('cheapest','most_expensive')),
    CONSTRAINT ck_promotion_rewards_bundle_completeness
        CHECK (bundle_completeness IS NULL OR bundle_completeness IN ('all_of','choose_n')),
    CONSTRAINT ck_promotion_rewards_credit_destination
        CHECK (credit_destination IS NULL OR credit_destination IN ('wallet','gift_card')),
    CONSTRAINT ck_promotion_rewards_loyalty_mode
        CHECK (loyalty_mode IS NULL OR loyalty_mode IN ('multiplier','fixed_points')),
    -- each variant needs its own operands, and no money-bearing variant may exist without a currency
    CONSTRAINT ck_promotion_rewards_kind_shape
        CHECK ((reward_kind IN ('line_percentage_off','cart_percentage_off')
                AND percentage_rate IS NOT NULL)
            OR (reward_kind IN ('line_fixed_amount_off','line_target_price','cart_fixed_amount_off')
                AND amount IS NOT NULL AND currency IS NOT NULL)
            OR (reward_kind IN ('quantity_tier','spend_tier')
                AND percentage_rate IS NULL AND amount IS NULL)
            OR (reward_kind = 'nth_item'
                AND nth_selector IS NOT NULL AND trigger_quantity IS NOT NULL AND percentage_rate IS NOT NULL)
            OR (reward_kind = 'gift_line'
                AND gift_variant_id IS NOT NULL AND gift_quantity IS NOT NULL AND trigger_quantity IS NOT NULL)
            OR (reward_kind = 'bundle_price'
                AND bundle_completeness IS NOT NULL AND amount IS NOT NULL AND currency IS NOT NULL
                AND ((bundle_completeness = 'choose_n' AND bundle_choose_n > 0)
                     OR (bundle_completeness = 'all_of' AND bundle_choose_n IS NULL)))
            OR (reward_kind = 'shipping_discount'
                AND ((percentage_rate IS NOT NULL AND amount IS NULL)
                     OR (amount IS NOT NULL AND currency IS NOT NULL AND percentage_rate IS NULL)))
            OR (reward_kind = 'deferred_credit'
                AND credit_destination IS NOT NULL
                AND ((percentage_rate IS NOT NULL AND amount IS NULL)
                     OR (amount IS NOT NULL AND currency IS NOT NULL)))
            OR (reward_kind = 'loyalty_points'
                AND ((loyalty_mode = 'multiplier' AND points_multiplier IS NOT NULL)
                     OR (loyalty_mode = 'fixed_points' AND points_fixed > 0)))
            OR (reward_kind = 'referral_reward')),
    CONSTRAINT ck_promotion_rewards_funding_shares
        CHECK ((funding_platform_share IS NULL
                AND funding_seller_share IS NULL
                AND funding_partner_share IS NULL)
               OR (funding_platform_share IS NOT NULL
                   AND funding_seller_share IS NOT NULL
                   AND funding_partner_share IS NOT NULL
                   AND funding_platform_share >= 0
                   AND funding_seller_share   >= 0
                   AND funding_partner_share  >= 0
                   AND funding_platform_share + funding_seller_share + funding_partner_share = 1))
);

COMMENT ON TABLE promotion.promotion_rewards IS
    'Typed reward set, ordered. funding_*_share is configuration (ratios, sum = 1); actual per-reward '
    'funding amounts live on promotion_redemption_rewards.';

CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_rewards_order
    ON promotion.promotion_rewards (promotion_version_id, sort_order);

CREATE INDEX IF NOT EXISTS ix_promotion_rewards_kind
    ON promotion.promotion_rewards (reward_kind);

-- -------------------------------------------------------------------------------------------------–
-- 5. RewardTarget — the typed selector set (targetLines / bundleSet / targetMethods).
-- Same closed selector vocabulary as condition family 'target'. Exactly one of selector_id /
-- selector_code is populated, which is why uniqueness is expressed as two partial indexes.
-- -------------------------------------------------------------------------------------------------–

CREATE TABLE IF NOT EXISTS promotion.promotion_reward_targets
(
    reward_target_id uuid            NOT NULL,
    reward_id        uuid            NOT NULL,
    role             character varying(16) NOT NULL,
    selector_kind    character varying(16) NOT NULL,
    selector_id      uuid            NULL,
    selector_code    character varying(64) NULL,
    required_quantity numeric(19,4)  NULL,
    sort_order       integer         NOT NULL DEFAULT 0,
    CONSTRAINT pk_promotion_reward_targets PRIMARY KEY (reward_target_id),
    CONSTRAINT fk_promotion_reward_targets_promotion_rewards_reward_id
        FOREIGN KEY (reward_id) REFERENCES promotion.promotion_rewards (reward_id)
        ON DELETE CASCADE,
    CONSTRAINT ck_promotion_reward_targets_role
        CHECK (role IN ('target_line','bundle_member','shipping_target')),
    CONSTRAINT ck_promotion_reward_targets_selector_kind
        CHECK (selector_kind IN ('offer','variant','category','brand','seller','shipping_method')),
    CONSTRAINT ck_promotion_reward_targets_selector_presence
        CHECK ((selector_kind = 'shipping_method'
                AND selector_code IS NOT NULL AND selector_id IS NULL)
               OR (selector_kind <> 'shipping_method'
                   AND selector_id IS NOT NULL AND selector_code IS NULL)),
    CONSTRAINT ck_promotion_reward_targets_required_quantity
        CHECK (required_quantity IS NULL OR required_quantity > 0)
);

COMMENT ON TABLE promotion.promotion_reward_targets IS
    'Typed selector membership for a reward. No ad-hoc string matching: selector_kind is a closed set.';

CREATE INDEX IF NOT EXISTS ix_promotion_reward_targets_reward
    ON promotion.promotion_reward_targets (reward_id, role);

CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_reward_targets_unique_id
    ON promotion.promotion_reward_targets (reward_id, role, selector_kind, selector_id)
    WHERE selector_id IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_reward_targets_unique_code
    ON promotion.promotion_reward_targets (reward_id, role, selector_kind, selector_code)
    WHERE selector_code IS NOT NULL;

-- reverse lookup: "which rewards are scoped to category X"
CREATE INDEX IF NOT EXISTS ix_promotion_reward_targets_fact
    ON promotion.promotion_reward_targets (selector_kind, selector_id)
    WHERE selector_id IS NOT NULL;

-- -------------------------------------------------------------------------------------------------–
-- 6. RewardTier — QuantityTier / SpendTier rows. Duplicate thresholds impossible; monotonic
-- ordering is a domain invariant (a cross-row CHECK is not expressible without a trigger).
-- -------------------------------------------------------------------------------------------------–

CREATE TABLE IF NOT EXISTS promotion.promotion_reward_tiers
(
    tier_id          uuid            NOT NULL,
    reward_id        uuid            NOT NULL,
    sort_order       integer         NOT NULL,
    min_quantity     numeric(19,4)   NULL,
    min_subtotal     numeric(19,4)   NULL,
    benefit_kind     character varying(16) NOT NULL,
    percentage_rate  numeric(19,8)   NULL,
    amount           numeric(19,4)   NULL,
    currency         character varying(3) NULL,
    CONSTRAINT pk_promotion_reward_tiers PRIMARY KEY (tier_id),
    CONSTRAINT fk_promotion_reward_tiers_promotion_rewards_reward_id
        FOREIGN KEY (reward_id) REFERENCES promotion.promotion_rewards (reward_id)
        ON DELETE CASCADE,
    CONSTRAINT ck_promotion_reward_tiers_sort_order
        CHECK (sort_order >= 1),
    CONSTRAINT ck_promotion_reward_tiers_benefit_kind
        CHECK (benefit_kind IN ('percentage','fixed')),
    CONSTRAINT ck_promotion_reward_tiers_benefit
        CHECK ((benefit_kind = 'percentage'
                AND percentage_rate IS NOT NULL
                AND percentage_rate > 0 AND percentage_rate <= 1
                AND amount IS NULL)
               OR (benefit_kind = 'fixed'
                   AND amount IS NOT NULL AND amount > 0
                   AND currency IS NOT NULL
                   AND percentage_rate IS NULL)),
    CONSTRAINT ck_promotion_reward_tiers_currency_shape
        CHECK (currency IS NULL OR currency ~ '^[A-Z]{3}$'),
    -- a tier is keyed by exactly one threshold dimension
    CONSTRAINT ck_promotion_reward_tiers_threshold
        CHECK ((min_quantity IS NULL) <> (min_subtotal IS NULL)),
    CONSTRAINT ck_promotion_reward_tiers_positive_threshold
        CHECK (coalesce(min_quantity, 1) > 0 AND coalesce(min_subtotal, 1) >= 0)
);

CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_reward_tiers_order
    ON promotion.promotion_reward_tiers (reward_id, sort_order);

CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_reward_tiers_quantity
    ON promotion.promotion_reward_tiers (reward_id, min_quantity)
    WHERE min_quantity IS NOT NULL;

CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_reward_tiers_subtotal
    ON promotion.promotion_reward_tiers (reward_id, min_subtotal)
    WHERE min_subtotal IS NOT NULL;

-- -------------------------------------------------------------------------------------------------–
-- 7. Coupons — trigger identity only (§J). A coupon computes nothing.
-- Code is stored normalised (trim + uppercase) exactly as PromotionCouponNormalizer.Normalize
-- produces it; CHECK code = upper(code) stops the write path from drifting.
-- -------------------------------------------------------------------------------------------------–

CREATE TABLE IF NOT EXISTS promotion.coupons
(
    coupon_id             uuid            NOT NULL,
    promotion_id          uuid            NOT NULL,
    promotion_version_id  uuid            NULL,
    code                  character varying(64) NOT NULL,
    code_kind             character varying(16) NOT NULL,
    state                 character varying(16) NOT NULL,
    customer_party_id     uuid            NULL,
    organization_party_id uuid            NULL,
    seller_party_id       uuid            NULL,
    max_redemptions       integer         NULL,
    max_per_customer      integer         NULL,
    max_per_organization  integer         NULL,
    batch_reference       character varying(64) NULL,
    expires_at            timestamp with time zone NULL,
    revoked_at            timestamp with time zone NULL,
    created_at            timestamp with time zone NOT NULL,
    created_by_actor_id   uuid            NULL,
    CONSTRAINT pk_coupons PRIMARY KEY (coupon_id),
    CONSTRAINT fk_coupons_promotions_promotion_id
        FOREIGN KEY (promotion_id) REFERENCES promotion.promotions (promotion_id)
        ON DELETE RESTRICT,
    CONSTRAINT fk_coupons_promotion_versions_promotion_version_id
        FOREIGN KEY (promotion_version_id) REFERENCES promotion.promotion_versions (promotion_version_id)
        ON DELETE RESTRICT,
    CONSTRAINT ck_coupons_code_not_empty
        CHECK (length(code) > 0 AND code = upper(code)),
    CONSTRAINT ck_coupons_code_kind
        CHECK (code_kind IN ('shared','unique','customer_bound','organization_bound','seller_bound')),
    CONSTRAINT ck_coupons_state
        CHECK (state IN ('draft','active','revoked','expired')),
    -- binding completeness (§J): a bound code must name its bound party
    CONSTRAINT ck_coupons_binding
        CHECK ((code_kind <> 'customer_bound'     OR customer_party_id IS NOT NULL)
           AND (code_kind <> 'organization_bound' OR organization_party_id IS NOT NULL)
           AND (code_kind <> 'seller_bound'       OR seller_party_id IS NOT NULL)),
    CONSTRAINT ck_coupons_limits
        CHECK (coalesce(max_redemptions, 1) > 0
               AND coalesce(max_per_customer, 1) > 0
               AND coalesce(max_per_organization, 1) > 0),
    CONSTRAINT ck_coupons_revoked_at
        CHECK ((state = 'revoked') = (revoked_at IS NOT NULL))
);

COMMENT ON TABLE promotion.coupons IS
    'Coupon = trigger/claim, not a price calculator. Code uniqueness is per database, which is per '
    'tenant (05-DOMAIN §2). Full codes must never reach logs or event payloads (§K).';

CREATE UNIQUE INDEX IF NOT EXISTS ix_coupons_code
    ON promotion.coupons (code);

CREATE INDEX IF NOT EXISTS ix_coupons_promotion
    ON promotion.coupons (promotion_id);

CREATE INDEX IF NOT EXISTS ix_coupons_active_expiry
    ON promotion.coupons (state, expires_at)
    WHERE state = 'active';

CREATE INDEX IF NOT EXISTS ix_coupons_customer
    ON promotion.coupons (customer_party_id)
    WHERE customer_party_id IS NOT NULL;

-- -------------------------------------------------------------------------------------------------–
-- 8. Redemption — the claim / usage authority. redemption_id IS PromotionClaim.ClaimId.
-- State vocabulary matches ClaimState in 06-CONTRACTS §C2 (kernel "consume" == 'committed').
-- Idempotency key is generated by the CALLER and unique per promotion version.
-- -------------------------------------------------------------------------------------------------–

CREATE TABLE IF NOT EXISTS promotion.promotion_redemptions
(
    redemption_id       uuid            NOT NULL,
    promotion_version_id uuid           NOT NULL,
    -- fix 4 / SEC-02: which seller's line this redemption was claimed against.
    -- NULL means the claim was platform-wide (no seller dimension on the line).
    seller_party_id     uuid            NULL,
    coupon_id           uuid            NULL,
    state               character varying(16) NOT NULL,
    idempotency_key     character varying(160) NOT NULL,
    customer_party_id   uuid            NULL,
    organization_party_id uuid          NULL,
    cart_id             uuid            NULL,
    checkout_session_id uuid            NULL,
    order_id            uuid            NULL,
    benefit_amount      numeric(19,4)   NOT NULL,
    currency            character varying(3) NOT NULL,
    funding_platform_amount numeric(19,4) NOT NULL DEFAULT 0,
    funding_seller_amount   numeric(19,4) NOT NULL DEFAULT 0,
    funding_partner_amount  numeric(19,4) NOT NULL DEFAULT 0,
    applied_rank        integer         NULL,
    resolution_code     character varying(64) NULL,
    reserved_at         timestamp with time zone NOT NULL,
    expires_at          timestamp with time zone NOT NULL,
    committed_at        timestamp with time zone NULL,
    released_at         timestamp with time zone NULL,
    release_reason      character varying(24) NULL,
    CONSTRAINT pk_promotion_redemptions PRIMARY KEY (redemption_id),
    CONSTRAINT fk_promotion_redemptions_promotion_versions_promotion_version_id
        FOREIGN KEY (promotion_version_id) REFERENCES promotion.promotion_versions (promotion_version_id)
        ON DELETE RESTRICT,
    CONSTRAINT fk_promotion_redemptions_coupons_coupon_id
        FOREIGN KEY (coupon_id) REFERENCES promotion.coupons (coupon_id)
        ON DELETE RESTRICT,
    CONSTRAINT ck_promotion_redemptions_state
        CHECK (state IN ('reserved','committed','released','expired')),
    CONSTRAINT ck_promotion_redemptions_idempotency_key
        CHECK (length(idempotency_key) BETWEEN 1 AND 160),
    CONSTRAINT ck_promotion_redemptions_benefit
        CHECK (benefit_amount >= 0),
    CONSTRAINT ck_promotion_redemptions_currency_shape
        CHECK (currency ~ '^[A-Z]{3}$'),
    CONSTRAINT ck_promotion_redemptions_funding_non_negative
        CHECK (funding_platform_amount >= 0
               AND funding_seller_amount >= 0
               AND funding_partner_amount >= 0),
    -- the financial invariant: funding attribution equals the customer benefit, exactly
    CONSTRAINT ck_promotion_redemptions_funding_sum
        CHECK (funding_platform_amount + funding_seller_amount + funding_partner_amount = benefit_amount),
    CONSTRAINT ck_promotion_redemptions_scope
        CHECK (num_nonnulls(cart_id, checkout_session_id) >= 1),
    CONSTRAINT ck_promotion_redemptions_reservation_window
        CHECK (expires_at > reserved_at),
    CONSTRAINT ck_promotion_redemptions_state_times
        CHECK ((state = 'reserved'
                AND committed_at IS NULL AND released_at IS NULL AND order_id IS NULL)
               OR (state = 'committed'
                   AND committed_at IS NOT NULL AND order_id IS NOT NULL AND released_at IS NULL)
               OR (state IN ('released','expired') AND released_at IS NOT NULL)),
    CONSTRAINT ck_promotion_redemptions_release_reason
        CHECK ((state IN ('released','expired'))
               = (release_reason IS NOT NULL)),
    CONSTRAINT ck_promotion_redemptions_release_reason_domain
        CHECK (release_reason IS NULL
               OR release_reason IN ('cancelled','payment_failed','expired','superseded')),
    CONSTRAINT ck_promotion_redemptions_applied_rank
        CHECK (applied_rank IS NULL OR applied_rank >= 1)
);

COMMENT ON TABLE promotion.promotion_redemptions IS
    'One claimed usage. Reserved -> Committed|Released|Expired; Committed is terminal (a post-placement '
    'cancellation is a Returns/Settlement compensation, not a state change). Per-line allocation is NOT '
    'stored here: the accepted snapshot belongs to Order (§Z/§AB/§BD).';

-- idempotency contract (kernel limits table + 06-CONTRACTS §C2)
CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_redemptions_idempotency
    ON promotion.promotion_redemptions (promotion_version_id, idempotency_key);

-- an order cannot commit the same promotion version twice
CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_redemptions_order
    ON promotion.promotion_redemptions (order_id, promotion_version_id)
    WHERE order_id IS NOT NULL;

CREATE INDEX IF NOT EXISTS ix_promotion_redemptions_version_state
    ON promotion.promotion_redemptions (promotion_version_id, state);

CREATE INDEX IF NOT EXISTS ix_promotion_redemptions_customer
    ON promotion.promotion_redemptions (customer_party_id, promotion_version_id)
    WHERE customer_party_id IS NOT NULL;

CREATE INDEX IF NOT EXISTS ix_promotion_redemptions_coupon
    ON promotion.promotion_redemptions (coupon_id, state)
    WHERE coupon_id IS NOT NULL;

CREATE INDEX IF NOT EXISTS ix_promotion_redemptions_checkout
    ON promotion.promotion_redemptions (checkout_session_id)
    WHERE checkout_session_id IS NOT NULL;

-- reservation expiry sweeper: stays tiny regardless of committed volume
CREATE INDEX IF NOT EXISTS ix_promotion_redemptions_reserved_expiry
    ON promotion.promotion_redemptions (expires_at)
    WHERE state = 'reserved';

-- -------------------------------------------------------------------------------------------------–
-- 9. RedemptionReward — per-reward grant + funding, the evidence a budget release/consume needs.
-- -------------------------------------------------------------------------------------------------–

CREATE TABLE IF NOT EXISTS promotion.promotion_redemption_rewards
(
    redemption_reward_id uuid           NOT NULL,
    redemption_id       uuid            NOT NULL,
    reward_id           uuid            NOT NULL,
    reward_kind         character varying(32) NOT NULL,
    benefit_amount      numeric(19,4)   NOT NULL,
    currency            character varying(3) NOT NULL,
    funding_platform_amount numeric(19,4) NOT NULL DEFAULT 0,
    funding_seller_amount   numeric(19,4) NOT NULL DEFAULT 0,
    funding_partner_amount  numeric(19,4) NOT NULL DEFAULT 0,
    CONSTRAINT pk_promotion_redemption_rewards PRIMARY KEY (redemption_reward_id),
    CONSTRAINT fk_promotion_redemption_rewards_promotion_redemptions_redemption_id
        FOREIGN KEY (redemption_id) REFERENCES promotion.promotion_redemptions (redemption_id)
        ON DELETE CASCADE,
    CONSTRAINT fk_promotion_redemption_rewards_promotion_rewards_reward_id
        FOREIGN KEY (reward_id) REFERENCES promotion.promotion_rewards (reward_id)
        ON DELETE RESTRICT,
    CONSTRAINT ck_promotion_redemption_rewards_benefit
        CHECK (benefit_amount >= 0),
    CONSTRAINT ck_promotion_redemption_rewards_currency_shape
        CHECK (currency ~ '^[A-Z]{3}$'),
    CONSTRAINT ck_promotion_redemption_rewards_funding_non_negative
        CHECK (funding_platform_amount >= 0
               AND funding_seller_amount >= 0
               AND funding_partner_amount >= 0),
    CONSTRAINT ck_promotion_redemption_rewards_funding_sum
        CHECK (funding_platform_amount + funding_seller_amount + funding_partner_amount = benefit_amount)
);

COMMENT ON TABLE promotion.promotion_redemption_rewards IS
    'Per-reward attribution at claim time; makes the budget release exact and the settlement split '
    'auditable. reward_kind is snapshotted so an old claim stays readable if the reward config is retired.';

CREATE UNIQUE INDEX IF NOT EXISTS ix_promotion_redemption_rewards_unique
    ON promotion.promotion_redemption_rewards (redemption_id, reward_id);

-- -------------------------------------------------------------------------------------------------–
-- 10. UsageCounter — the lockable counter from the kernel limits table.
-- PK (promotion_version_id, scope_kind, scope_id) is the lock target and its column order IS the
-- lock order (05-DOMAIN §10.2). Limit values live on the version, never here.
-- -------------------------------------------------------------------------------------------------–

CREATE TABLE IF NOT EXISTS promotion.promotion_usage_counters
(
    promotion_version_id uuid           NOT NULL,
    scope_kind          character varying(16) NOT NULL,
    scope_id            uuid            NOT NULL,
    reserved_count      integer         NOT NULL DEFAULT 0,
    committed_count     integer         NOT NULL DEFAULT 0,
    updated_at          timestamp with time zone NOT NULL,
    CONSTRAINT pk_promotion_usage_counters
        PRIMARY KEY (promotion_version_id, scope_kind, scope_id),
    CONSTRAINT fk_promotion_usage_counters_promotion_versions_promotion_version_id
        FOREIGN KEY (promotion_version_id) REFERENCES promotion.promotion_versions (promotion_version_id)
        ON DELETE RESTRICT,
    CONSTRAINT ck_promotion_usage_counters_scope_kind
        CHECK (scope_kind IN ('version','customer','organization','coupon')),
    CONSTRAINT ck_promotion_usage_counters_non_negative
        CHECK (reserved_count >= 0 AND committed_count >= 0)
);

COMMENT ON TABLE promotion.promotion_usage_counters IS
    'Derived, rebuildable projection of promotion_redemptions, present only so a limit check is one '
    'row lock instead of a COUNT(*) race. Reconciliation query: 05-DOMAIN §10.6.';

-- -------------------------------------------------------------------------------------------------–
-- 11. CampaignBudget — money and unit pool, reservation -> consumption -> release (§AT, §P, P0-32).
-- Natural key carries period and currency: a periodic campaign is a new row per period, and currency
-- is never mixed inside one pool (§AU).
-- -------------------------------------------------------------------------------------------------–

CREATE TABLE IF NOT EXISTS promotion.campaign_budgets
(
    budget_id        uuid            NOT NULL,
    -- fix 4 / SEC-01: a pool is never free-floating. It has an owner, and attaching
    -- it is an authorised act, so "may this seller spend this pool?" is expressible.
    owner_kind       character varying(8) NOT NULL,
    owner_party_id   uuid            NULL,
    code             character varying(64) NOT NULL,
    period_kind      character varying(16) NOT NULL,
    period_start     timestamp with time zone NOT NULL,
    period_end       timestamp with time zone NULL,
    currency         character varying(3) NOT NULL,
    budget_amount    numeric(19,4)   NOT NULL,
    reserved_amount  numeric(19,4)   NOT NULL DEFAULT 0,
    committed_amount numeric(19,4)   NOT NULL DEFAULT 0,
    quota_units      integer         NULL,
    reserved_units   integer         NOT NULL DEFAULT 0,
    committed_units  integer         NOT NULL DEFAULT 0,
    state            character varying(16) NOT NULL,
    row_version      integer         NOT NULL DEFAULT 0,
    created_at       timestamp with time zone NOT NULL,
    updated_at       timestamp with time zone NOT NULL,
    CONSTRAINT pk_campaign_budgets PRIMARY KEY (budget_id),
    CONSTRAINT ck_campaign_budgets_code_not_empty
        CHECK (length(code) > 0),
    CONSTRAINT ck_campaign_budgets_owner_kind
        CHECK (owner_kind IN ('platform','seller','partner')),
    -- a seller- or partner-owned pool must name its owner; a platform pool may not name one
    CONSTRAINT ck_campaign_budgets_owner_shape
        CHECK ((owner_kind = 'platform' AND owner_party_id IS NULL)
            OR (owner_kind IN ('seller','partner') AND owner_party_id IS NOT NULL)),
    CONSTRAINT ck_campaign_budgets_period_kind
        CHECK (period_kind IN ('lifetime','window','daily','monthly')),
    CONSTRAINT ck_campaign_budgets_period
        CHECK (period_end IS NULL OR period_end > period_start),
    CONSTRAINT ck_campaign_budgets_state
        CHECK (state IN ('active','paused','closed')),
    CONSTRAINT ck_campaign_budgets_currency_shape
        CHECK (currency ~ '^[A-Z]{3}$'),
    CONSTRAINT ck_campaign_budgets_amount
        CHECK (budget_amount > 0),
    CONSTRAINT ck_campaign_budgets_non_negative
        CHECK (reserved_amount >= 0 AND committed_amount >= 0
               AND reserved_units >= 0 AND committed_units >= 0),
    -- second net behind the protocol: an over-committed row is unwritable
    CONSTRAINT ck_campaign_budgets_not_oversubscribed
        CHECK (reserved_amount + committed_amount <= budget_amount),
    CONSTRAINT ck_campaign_budgets_quota
        CHECK (quota_units IS NULL
               OR (quota_units > 0 AND reserved_units + committed_units <= quota_units)),
    CONSTRAINT ck_campaign_budgets_units_without_quota
        CHECK (quota_units IS NOT NULL OR (reserved_units = 0 AND committed_units = 0)),
    CONSTRAINT ck_campaign_budgets_row_version
        CHECK (row_version >= 0)
);

COMMENT ON TABLE promotion.campaign_budgets IS
    'Budget/quota authority. reserved_amount is a claim in flight, committed_amount is a placed order. '
    'All mutations happen under the row lock order of 05-DOMAIN §10.2.';

CREATE UNIQUE INDEX IF NOT EXISTS ix_campaign_budgets_code_period
    ON promotion.campaign_budgets (code, period_start, currency);

CREATE INDEX IF NOT EXISTS ix_campaign_budgets_active_period
    ON promotion.campaign_budgets (state, period_end)
    WHERE state = 'active';

-- Deferred to here on purpose: promotion_versions is created before campaign_budgets, so its
-- budget reference is added after the principal table exists. (In the real migration the same
-- ordering applies - a forward FK would fail on a fresh database.)
ALTER TABLE promotion.promotion_versions
    ADD CONSTRAINT fk_promotion_versions_campaign_budgets_campaign_budget_id
        FOREIGN KEY (campaign_budget_id) REFERENCES promotion.campaign_budgets (budget_id)
        ON DELETE RESTRICT;

-- =====================================================================================================
-- 12. VERIFICATION QUERIES (read-only, safe to run at any time; they are NOT part of the migration)
-- =====================================================================================================

-- 12.1 The no-float invariant. Must return zero rows, in CI and in production.
-- SELECT table_name, column_name, data_type
-- FROM information_schema.columns
-- WHERE table_schema = 'promotion'
--   AND table_name NOT LIKE '\_\_ef%'
--   AND data_type IN ('real', 'double precision', 'money');

-- 12.2 Condition-tree bound audit: declared vs actual, and the 256 cap. Must return zero rows.
-- SELECT v.promotion_version_id, v.condition_node_count AS declared, count(n.node_id) AS actual
-- FROM promotion.promotion_versions v
-- LEFT JOIN promotion.promotion_condition_nodes n USING (promotion_version_id)
-- GROUP BY v.promotion_version_id, v.condition_node_count
-- HAVING v.condition_node_count <> count(n.node_id)
--     OR count(n.node_id) > 256
--     OR count(n.node_id) = 0;

-- 12.3 Every version has exactly one root, and every non-root has a parent in the same version.
-- SELECT n.promotion_version_id
-- FROM promotion.promotion_condition_nodes n
-- WHERE n.parent_node_id IS NULL
-- GROUP BY n.promotion_version_id
-- HAVING count(*) <> 1;

-- 12.4 Usage-counter reconciliation: 05-DOMAIN §10.6 (counter vs redemption truth). Zero rows expected.

-- 12.5 Funding reconciliation for claims. Zero rows expected.
-- SELECT r.redemption_id
-- FROM promotion.promotion_redemptions r
-- JOIN promotion.promotion_redemption_rewards rr USING (redemption_id)
-- GROUP BY r.redemption_id, r.benefit_amount
-- HAVING r.benefit_amount <> sum(rr.benefit_amount);

-- 12.6 Legacy visibility: how many promotions are still on the default-open legacy path, and how many
--     live promotions have no current version (which would fail closed):
-- SELECT rule_schema_version, count(*) FROM promotion.promotions GROUP BY 1 ORDER BY 1;
-- SELECT p.promotion_id FROM promotion.promotions p
-- WHERE p.status = 'Active' AND p.rule_schema_version = 1
--   AND NOT EXISTS (SELECT 1 FROM promotion.promotion_versions v
--                   WHERE v.promotion_id = p.promotion_id AND v.is_current);
