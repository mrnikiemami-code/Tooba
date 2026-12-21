using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PromotionS11ContractFreeze : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "campaign_contract_revisions",
                schema: "promotion",
                columns: table => new
                {
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    campaign_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_number = table.Column<long>(type: "bigint", nullable: false),
                    contract_version = table.Column<short>(type: "smallint", nullable: false),
                    lifecycle = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    name = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    seller_party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    market = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    participation_deadline = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    terms_fingerprint = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    activated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ended_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    superseded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    withdrawn_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_contract_revisions", x => x.revision_id);
                    table.CheckConstraint("ck_ccr_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_ccr_deadline", "participation_deadline IS NULL OR participation_deadline < effective_from");
                    table.CheckConstraint("ck_ccr_fingerprint", "terms_fingerprint ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_ccr_lifecycle", "lifecycle IN ('draft','confirmed','published','active','expired','withdrawn','superseded')");
                    table.CheckConstraint("ck_ccr_market", "market IS NULL OR (char_length(market) BETWEEN 1 AND 16 AND market = btrim(market))");
                    table.CheckConstraint("ck_ccr_name", "char_length(btrim(name)) BETWEEN 1 AND 256");
                    table.CheckConstraint("ck_ccr_number", "revision_number >= 1");
                    table.CheckConstraint("ck_ccr_owner", "seller_party_id IS NULL OR seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_ccr_timestamps", "updated_at >= created_at");
                    table.CheckConstraint("ck_ccr_version", "contract_version = 1");
                    table.CheckConstraint("ck_ccr_window", "effective_to IS NULL OR effective_to > effective_from");
                    table.ForeignKey(
                        name: "fk_ccr_campaigns",
                        column: x => x.campaign_id,
                        principalSchema: "promotion",
                        principalTable: "commercial_campaigns",
                        principalColumn: "campaign_id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "campaign_benefits",
                schema: "promotion",
                columns: table => new
                {
                    benefit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    benefit_order = table.Column<int>(type: "integer", nullable: false),
                    form = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    family = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    tier_basis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    tier_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    quantity_precision = table.Column<short>(type: "smallint", nullable: true),
                    receipt_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    repeat_step = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    repeat_cap = table.Column<int>(type: "integer", nullable: true),
                    percentage_bps = table.Column<int>(type: "integer", nullable: true),
                    amount_minor = table.Column<long>(type: "bigint", nullable: true),
                    fixed_mode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    set_price_variant = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    bundle_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bundle_revision = table.Column<long>(type: "bigint", nullable: true),
                    bundle_composition_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    choose_n_count = table.Column<int>(type: "integer", nullable: true),
                    bundle_price_minor = table.Column<long>(type: "bigint", nullable: true),
                    choose_count = table.Column<int>(type: "integer", nullable: true),
                    shipping_discount_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    shipping_method_scope = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    shipping_percentage_bps = table.Column<int>(type: "integer", nullable: true),
                    shipping_amount_minor = table.Column<long>(type: "bigint", nullable: true),
                    credit_version = table.Column<short>(type: "smallint", nullable: true),
                    credit_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    credit_percentage_bps = table.Column<int>(type: "integer", nullable: true),
                    credit_amount_minor = table.Column<long>(type: "bigint", nullable: true),
                    credit_expiry_kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: true),
                    credit_expiry_days = table.Column<int>(type: "integer", nullable: true),
                    loyalty_version = table.Column<short>(type: "smallint", nullable: true),
                    loyalty_award_mode = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    loyalty_fixed_points = table.Column<int>(type: "integer", nullable: true),
                    loyalty_increment_minor = table.Column<long>(type: "bigint", nullable: true),
                    loyalty_points_per_increment = table.Column<int>(type: "integer", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_benefits", x => x.benefit_id);
                    table.CheckConstraint("ck_cb_amount_minor", "amount_minor IS NULL OR amount_minor > 0");
                    table.CheckConstraint("ck_cb_bundle_id", "bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_cb_bundle_mode", "bundle_composition_mode IS NULL OR bundle_composition_mode IN ('fixed_all_of','choose_n')");
                    table.CheckConstraint("ck_cb_bundle_price", "bundle_price_minor IS NULL OR bundle_price_minor > 0");
                    table.CheckConstraint("ck_cb_bundle_revision", "bundle_revision IS NULL OR bundle_revision >= 1");
                    table.CheckConstraint("ck_cb_choose_count", "choose_count IS NULL OR choose_count >= 1");
                    table.CheckConstraint("ck_cb_choose_n_count", "choose_n_count IS NULL OR choose_n_count >= 1");
                    table.CheckConstraint("ck_cb_choose_n_presence", "(bundle_composition_mode = 'choose_n') = (choose_n_count IS NOT NULL)");
                    table.CheckConstraint("ck_cb_credit_amount", "credit_amount_minor IS NULL OR credit_amount_minor > 0");
                    table.CheckConstraint("ck_cb_credit_days", "credit_expiry_days IS NULL OR credit_expiry_days >= 1");
                    table.CheckConstraint("ck_cb_credit_expiry", "credit_expiry_kind IS NULL OR credit_expiry_kind IN ('never','days')");
                    table.CheckConstraint("ck_cb_credit_kind", "credit_kind IS NULL OR credit_kind IN ('percentage','fixed')");
                    table.CheckConstraint("ck_cb_credit_pct", "credit_percentage_bps IS NULL OR credit_percentage_bps BETWEEN 1 AND 10000");
                    table.CheckConstraint("ck_cb_credit_version", "credit_version IS NULL OR credit_version = 2");
                    table.CheckConstraint("ck_cb_family", "(form = 'single' AND family IN ('percentage_off','fixed_amount_off','set_price','gift_product','gift_bundle','gift_choice','shipping_discount','cashback','loyalty_points')) OR (form = 'tiered' AND family IS NULL)");
                    table.CheckConstraint("ck_cb_family_required", "(form = 'single' AND family = 'percentage_off' AND receipt_mode IS NOT NULL AND percentage_bps IS NOT NULL) OR (form = 'single' AND family = 'fixed_amount_off' AND receipt_mode IS NOT NULL AND amount_minor IS NOT NULL AND fixed_mode IS NOT NULL) OR (form = 'single' AND family = 'set_price' AND receipt_mode IS NOT NULL AND set_price_variant IS NOT NULL AND ((set_price_variant = 'unit' AND bundle_id IS NULL AND bundle_revision IS NULL AND bundle_composition_mode IS NULL AND bundle_price_minor IS NULL) OR (set_price_variant = 'bundle' AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_composition_mode IS NOT NULL AND bundle_price_minor IS NOT NULL))) OR (form = 'single' AND family IN ('gift_product','gift_bundle') AND receipt_mode IS NOT NULL AND choose_count IS NULL) OR (form = 'single' AND family = 'gift_choice' AND receipt_mode IS NOT NULL AND choose_count = 1) OR (form = 'single' AND family = 'shipping_discount' AND receipt_mode IS NOT NULL AND shipping_discount_kind IS NOT NULL AND shipping_method_scope IS NOT NULL AND ((shipping_discount_kind = 'free' AND shipping_percentage_bps IS NULL AND shipping_amount_minor IS NULL) OR (shipping_discount_kind = 'percentage' AND shipping_percentage_bps IS NOT NULL AND shipping_amount_minor IS NULL) OR (shipping_discount_kind = 'fixed' AND shipping_percentage_bps IS NULL AND shipping_amount_minor IS NOT NULL))) OR (form = 'single' AND family = 'cashback' AND receipt_mode IS NOT NULL AND credit_version = 2 AND credit_kind IS NOT NULL AND credit_expiry_kind IS NOT NULL AND ((credit_kind = 'percentage' AND credit_percentage_bps IS NOT NULL AND credit_amount_minor IS NULL) OR (credit_kind = 'fixed' AND credit_percentage_bps IS NULL AND credit_amount_minor IS NOT NULL)) AND ((credit_expiry_kind = 'never' AND credit_expiry_days IS NULL) OR (credit_expiry_kind = 'days' AND credit_expiry_days IS NOT NULL))) OR (form = 'single' AND family = 'loyalty_points' AND receipt_mode IS NOT NULL AND loyalty_version = 2 AND loyalty_award_mode IS NOT NULL AND ((loyalty_award_mode = 'fixed' AND loyalty_fixed_points IS NOT NULL AND loyalty_increment_minor IS NULL AND loyalty_points_per_increment IS NULL) OR (loyalty_award_mode = 'per_spend_increment' AND loyalty_fixed_points IS NULL AND loyalty_increment_minor IS NOT NULL AND loyalty_points_per_increment IS NOT NULL))) OR (form = 'tiered' AND family IS NULL AND tier_basis IS NOT NULL AND tier_mode IS NOT NULL AND percentage_bps IS NULL AND amount_minor IS NULL AND fixed_mode IS NULL AND set_price_variant IS NULL AND bundle_id IS NULL AND bundle_revision IS NULL AND bundle_composition_mode IS NULL AND choose_n_count IS NULL AND bundle_price_minor IS NULL AND choose_count IS NULL AND shipping_discount_kind IS NULL AND shipping_method_scope IS NULL AND shipping_percentage_bps IS NULL AND shipping_amount_minor IS NULL AND credit_version IS NULL AND credit_kind IS NULL AND credit_percentage_bps IS NULL AND credit_amount_minor IS NULL AND credit_expiry_kind IS NULL AND credit_expiry_days IS NULL AND loyalty_version IS NULL AND loyalty_award_mode IS NULL AND loyalty_fixed_points IS NULL AND loyalty_increment_minor IS NULL AND loyalty_points_per_increment IS NULL)");
                    table.CheckConstraint("ck_cb_fixed_mode", "fixed_mode IS NULL OR fixed_mode IN ('total','per_unit','repeating_combination')");
                    table.CheckConstraint("ck_cb_form", "form IN ('single','tiered')");
                    table.CheckConstraint("ck_cb_loyalty_increment", "loyalty_increment_minor IS NULL OR loyalty_increment_minor > 0");
                    table.CheckConstraint("ck_cb_loyalty_mode", "loyalty_award_mode IS NULL OR loyalty_award_mode IN ('fixed','per_spend_increment')");
                    table.CheckConstraint("ck_cb_loyalty_per", "loyalty_points_per_increment IS NULL OR loyalty_points_per_increment >= 1");
                    table.CheckConstraint("ck_cb_loyalty_points", "loyalty_fixed_points IS NULL OR loyalty_fixed_points >= 1");
                    table.CheckConstraint("ck_cb_loyalty_version", "loyalty_version IS NULL OR loyalty_version = 2");
                    table.CheckConstraint("ck_cb_order", "benefit_order >= 0");
                    table.CheckConstraint("ck_cb_percentage_bps", "percentage_bps IS NULL OR percentage_bps BETWEEN 0 AND 10000");
                    table.CheckConstraint("ck_cb_quantity_precision", "(form = 'tiered' AND tier_basis = 'quantity' AND quantity_precision IS NOT NULL AND quantity_precision BETWEEN 0 AND 9) OR (form = 'tiered' AND (tier_basis IS DISTINCT FROM 'quantity') AND quantity_precision IS NULL) OR (form = 'single' AND quantity_precision IS NULL)");
                    table.CheckConstraint("ck_cb_receipt_consistency", "(form = 'single' AND (family IN ('percentage_off','gift_choice','shipping_discount','cashback','loyalty_points') OR (family = 'set_price' AND set_price_variant = 'unit') OR (family = 'fixed_amount_off' AND fixed_mode IN ('total','per_unit'))) AND receipt_mode = 'once' AND repeat_step IS NULL AND repeat_cap IS NULL) OR (form = 'single' AND family = 'set_price' AND set_price_variant = 'bundle' AND receipt_mode IN ('once','repeating') AND repeat_step IS NULL AND (receipt_mode = 'repeating' OR repeat_cap IS NULL)) OR (form = 'single' AND family IN ('gift_product','gift_bundle') AND ((receipt_mode = 'once' AND repeat_step IS NULL AND repeat_cap IS NULL) OR (receipt_mode = 'repeating' AND repeat_step IS NOT NULL))) OR (form = 'single' AND family = 'fixed_amount_off' AND fixed_mode = 'repeating_combination' AND receipt_mode = 'repeating' AND repeat_step IS NULL) OR (form = 'tiered' AND receipt_mode IS NULL AND repeat_step IS NULL AND repeat_cap IS NULL)");
                    table.CheckConstraint("ck_cb_receipt_mode", "receipt_mode IS NULL OR receipt_mode IN ('once','repeating')");
                    table.CheckConstraint("ck_cb_repeat_cap", "repeat_cap IS NULL OR repeat_cap >= 1");
                    table.CheckConstraint("ck_cb_repeat_step", "repeat_step IS NULL OR repeat_step > 0");
                    table.CheckConstraint("ck_cb_set_price_variant", "set_price_variant IS NULL OR set_price_variant IN ('unit','bundle')");
                    table.CheckConstraint("ck_cb_shipping_amount", "shipping_amount_minor IS NULL OR shipping_amount_minor > 0");
                    table.CheckConstraint("ck_cb_shipping_kind", "shipping_discount_kind IS NULL OR shipping_discount_kind IN ('free','percentage','fixed')");
                    table.CheckConstraint("ck_cb_shipping_pct", "shipping_percentage_bps IS NULL OR shipping_percentage_bps BETWEEN 1 AND 10000");
                    table.CheckConstraint("ck_cb_shipping_scope", "shipping_method_scope IS NULL OR shipping_method_scope IN ('all_authorized','selected')");
                    table.CheckConstraint("ck_cb_tier_basis", "(form = 'tiered' AND tier_basis IN ('quantity','spend')) OR (form = 'single' AND tier_basis IS NULL)");
                    table.CheckConstraint("ck_cb_tier_mode", "(form = 'tiered' AND tier_mode IN ('final','cumulative')) OR (form = 'single' AND tier_mode IS NULL)");
                    table.ForeignKey(
                        name: "fk_cb_revisions",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_contract_transitions",
                schema: "promotion",
                columns: table => new
                {
                    transition_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    to_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    actor_party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    reason = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    terms_fingerprint = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_contract_transitions", x => x.transition_id);
                    table.CheckConstraint("ck_contract_transitions_actor", "actor_party_id IS NULL OR actor_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_contract_transitions_fp", "terms_fingerprint IS NULL OR terms_fingerprint ~ '^[0-9a-f]{64}$'");
                    table.CheckConstraint("ck_contract_transitions_from", "from_status IS NULL OR from_status IN ('draft','confirmed','published','active','expired','withdrawn','superseded')");
                    table.CheckConstraint("ck_contract_transitions_to", "to_status IN ('draft','confirmed','published','active','expired','withdrawn','superseded')");
                    table.ForeignKey(
                        name: "fk_contract_transitions_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_funder_limits",
                schema: "promotion",
                columns: table => new
                {
                    limit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    funder_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    cap_minor = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_funder_limits", x => x.limit_id);
                    table.CheckConstraint("ck_funder_limits_cap", "cap_minor IS NULL OR cap_minor >= 0");
                    table.CheckConstraint("ck_funder_limits_kind", "funder_kind IN ('platform','seller','partner')");
                    table.CheckConstraint("ck_funder_limits_party", "party_id IS NULL OR party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_funder_limits_shape", "(funder_kind = 'platform' AND party_id IS NULL) OR (funder_kind = 'seller') OR (funder_kind = 'partner' AND party_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_funder_limits_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_limits",
                schema: "promotion",
                columns: table => new
                {
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    limits_version = table.Column<short>(type: "smallint", nullable: false),
                    budget_mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    budget_cap_minor = table.Column<long>(type: "bigint", nullable: true),
                    max_campaign_orders = table.Column<int>(type: "integer", nullable: true),
                    max_uses_per_customer = table.Column<int>(type: "integer", nullable: true),
                    per_customer_period = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    max_monetary_per_order_minor = table.Column<long>(type: "bigint", nullable: true),
                    claim_policy = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    coupon_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_limits", x => x.revision_id);
                    table.CheckConstraint("ck_limits_budget_cap", "(budget_mode = 'limited' AND (budget_cap_minor IS NULL OR budget_cap_minor >= 0)) OR (budget_mode = 'unlimited' AND budget_cap_minor IS NULL)");
                    table.CheckConstraint("ck_limits_budget_mode", "budget_mode IN ('limited','unlimited')");
                    table.CheckConstraint("ck_limits_claim", "claim_policy IN ('auto','code')");
                    table.CheckConstraint("ck_limits_coupon", "(claim_policy = 'auto' AND coupon_code IS NULL) OR (claim_policy = 'code' AND coupon_code IS NOT NULL AND coupon_code = upper(coupon_code) AND coupon_code !~ '\\s' AND char_length(coupon_code) BETWEEN 1 AND 64)");
                    table.CheckConstraint("ck_limits_money", "max_monetary_per_order_minor IS NULL OR max_monetary_per_order_minor >= 0");
                    table.CheckConstraint("ck_limits_orders", "max_campaign_orders IS NULL OR max_campaign_orders >= 0");
                    table.CheckConstraint("ck_limits_period", "per_customer_period IN ('campaign','day','week','month')");
                    table.CheckConstraint("ck_limits_uses", "max_uses_per_customer IS NULL OR max_uses_per_customer >= 0");
                    table.CheckConstraint("ck_limits_version", "limits_version = 2");
                    table.ForeignKey(
                        name: "fk_limits_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_benefit_caps",
                schema: "promotion",
                columns: table => new
                {
                    benefit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    cap_amount = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_benefit_caps", x => new { x.benefit_id, x.unit });
                    table.CheckConstraint("ck_benefit_caps_amount", "cap_amount IS NULL OR cap_amount >= 0");
                    table.CheckConstraint("ck_benefit_caps_unit", "unit IN ('money','count','points')");
                    table.ForeignKey(
                        name: "fk_benefit_caps_benefit",
                        column: x => x.benefit_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefits",
                        principalColumn: "benefit_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_benefit_caps_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_benefit_combination_items",
                schema: "promotion",
                columns: table => new
                {
                    combination_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    benefit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    product_id = table.Column<Guid>(type: "uuid", nullable: false),
                    required_quantity = table.Column<int>(type: "integer", nullable: false),
                    item_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_benefit_combination_items", x => x.combination_item_id);
                    table.CheckConstraint("ck_combo_items_order", "item_order >= 0");
                    table.CheckConstraint("ck_combo_items_product", "product_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_combo_items_quantity", "required_quantity >= 1");
                    table.ForeignKey(
                        name: "fk_combo_items_benefit",
                        column: x => x.benefit_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefits",
                        principalColumn: "benefit_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_combo_items_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_benefit_gift_items",
                schema: "promotion",
                columns: table => new
                {
                    gift_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    benefit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    row_order = table.Column<int>(type: "integer", nullable: false),
                    row_kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bundle_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bundle_revision = table.Column<long>(type: "bigint", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false),
                    supplier_party_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_benefit_gift_items", x => x.gift_item_id);
                    table.CheckConstraint("ck_gift_items_bundle", "bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_gift_items_identity", "(row_kind = 'offer' AND offer_id IS NOT NULL AND bundle_id IS NULL AND bundle_revision IS NULL) OR (row_kind = 'bundle' AND offer_id IS NULL AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)");
                    table.CheckConstraint("ck_gift_items_kind", "row_kind IN ('offer','bundle')");
                    table.CheckConstraint("ck_gift_items_offer", "offer_id IS NULL OR offer_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_gift_items_order", "row_order >= 0");
                    table.CheckConstraint("ck_gift_items_quantity", "quantity > 0");
                    table.CheckConstraint("ck_gift_items_supplier", "supplier_party_id IS NULL OR supplier_party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.ForeignKey(
                        name: "fk_gift_items_benefit",
                        column: x => x.benefit_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefits",
                        principalColumn: "benefit_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_gift_items_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_benefit_set_price_targets",
                schema: "promotion",
                columns: table => new
                {
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    benefit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    special_price_minor = table.Column<long>(type: "bigint", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    target_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_benefit_set_price_targets", x => x.target_id);
                    table.CheckConstraint("ck_sp_targets_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_sp_targets_offer", "offer_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_sp_targets_order", "target_order >= 0");
                    table.CheckConstraint("ck_sp_targets_price", "special_price_minor > 0");
                    table.ForeignKey(
                        name: "fk_sp_targets_benefit",
                        column: x => x.benefit_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefits",
                        principalColumn: "benefit_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_sp_targets_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_benefit_shipping_methods",
                schema: "promotion",
                columns: table => new
                {
                    benefit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    method_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_benefit_shipping_methods", x => new { x.benefit_id, x.method_code });
                    table.CheckConstraint("ck_shipping_methods_code", "char_length(method_code) BETWEEN 1 AND 64 AND method_code = btrim(method_code)");
                    table.CheckConstraint("ck_shipping_methods_order", "method_order >= 0");
                    table.ForeignKey(
                        name: "fk_shipping_methods_benefit",
                        column: x => x.benefit_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefits",
                        principalColumn: "benefit_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_shipping_methods_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_benefit_tiers",
                schema: "promotion",
                columns: table => new
                {
                    tier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    benefit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    basis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    tier_order = table.Column<int>(type: "integer", nullable: false),
                    quantity_from = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    quantity_to = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: true),
                    spend_from_minor = table.Column<long>(type: "bigint", nullable: true),
                    spend_to_minor = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_benefit_tiers", x => x.tier_id);
                    table.CheckConstraint("ck_tiers_basis", "basis IN ('quantity','spend')");
                    table.CheckConstraint("ck_tiers_bounds", "(basis = 'quantity' AND quantity_from IS NOT NULL AND quantity_to IS NOT NULL AND quantity_from > 0 AND quantity_to >= quantity_from AND spend_from_minor IS NULL AND spend_to_minor IS NULL) OR (basis = 'spend' AND spend_from_minor IS NOT NULL AND spend_to_minor IS NOT NULL AND spend_from_minor > 0 AND spend_to_minor >= spend_from_minor AND quantity_from IS NULL AND quantity_to IS NULL)");
                    table.CheckConstraint("ck_tiers_order", "tier_order >= 0");
                    table.ForeignKey(
                        name: "fk_tiers_benefit",
                        column: x => x.benefit_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefits",
                        principalColumn: "benefit_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tiers_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_funding_plans",
                schema: "promotion",
                columns: table => new
                {
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_scope = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    benefit_id = table.Column<Guid>(type: "uuid", nullable: true),
                    mode = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_funding_plans", x => x.plan_id);
                    table.CheckConstraint("ck_funding_plans_mode", "mode IN ('platform','seller','partner','shared')");
                    table.CheckConstraint("ck_funding_plans_scope", "plan_scope IN ('campaign_default','benefit_override')");
                    table.CheckConstraint("ck_funding_plans_target", "(plan_scope = 'campaign_default' AND benefit_id IS NULL) OR (plan_scope = 'benefit_override' AND benefit_id IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_funding_plans_benefit",
                        column: x => x.benefit_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefits",
                        principalColumn: "benefit_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_funding_plans_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_benefit_tier_components",
                schema: "promotion",
                columns: table => new
                {
                    component_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    component_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    percentage_bps = table.Column<int>(type: "integer", nullable: true),
                    amount_minor = table.Column<long>(type: "bigint", nullable: true),
                    component_order = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_benefit_tier_components", x => x.component_id);
                    table.CheckConstraint("ck_tier_components_amount", "amount_minor IS NULL OR amount_minor > 0");
                    table.CheckConstraint("ck_tier_components_kind", "component_kind IN ('percentage','fixed')");
                    table.CheckConstraint("ck_tier_components_order", "component_order >= 0");
                    table.CheckConstraint("ck_tier_components_percentage", "percentage_bps IS NULL OR percentage_bps BETWEEN 0 AND 10000");
                    table.CheckConstraint("ck_tier_components_shape", "(component_kind = 'percentage' AND percentage_bps IS NOT NULL AND amount_minor IS NULL) OR (component_kind = 'fixed' AND percentage_bps IS NULL AND amount_minor IS NOT NULL)");
                    table.ForeignKey(
                        name: "fk_tier_components_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tier_components_tier",
                        column: x => x.tier_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefit_tiers",
                        principalColumn: "tier_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_benefit_tier_gifts",
                schema: "promotion",
                columns: table => new
                {
                    tier_gift_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gift_order = table.Column<int>(type: "integer", nullable: false),
                    row_kind = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    offer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bundle_id = table.Column<Guid>(type: "uuid", nullable: true),
                    bundle_revision = table.Column<long>(type: "bigint", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(18,4)", precision: 18, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_benefit_tier_gifts", x => x.tier_gift_id);
                    table.CheckConstraint("ck_tier_gifts_bundle", "bundle_id IS NULL OR bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_tier_gifts_identity", "(row_kind = 'offer' AND offer_id IS NOT NULL AND bundle_id IS NULL AND bundle_revision IS NULL) OR (row_kind = 'bundle' AND offer_id IS NULL AND bundle_id IS NOT NULL AND bundle_revision IS NOT NULL AND bundle_revision >= 1)");
                    table.CheckConstraint("ck_tier_gifts_kind", "row_kind IN ('offer','bundle')");
                    table.CheckConstraint("ck_tier_gifts_offer", "offer_id IS NULL OR offer_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_tier_gifts_order", "gift_order >= 0");
                    table.CheckConstraint("ck_tier_gifts_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_tier_gifts_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tier_gifts_tier",
                        column: x => x.tier_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefit_tiers",
                        principalColumn: "tier_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_funding_allocations",
                schema: "promotion",
                columns: table => new
                {
                    allocation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    plan_id = table.Column<Guid>(type: "uuid", nullable: false),
                    allocation_order = table.Column<int>(type: "integer", nullable: false),
                    party_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    share_bps = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_funding_allocations", x => x.allocation_id);
                    table.CheckConstraint("ck_funding_alloc_order", "allocation_order >= 0");
                    table.CheckConstraint("ck_funding_alloc_party", "party_id IS NULL OR party_id <> '00000000-0000-0000-0000-000000000000'::uuid");
                    table.CheckConstraint("ck_funding_alloc_party_type", "party_type IN ('platform','seller','partner')");
                    table.CheckConstraint("ck_funding_alloc_share", "share_bps IS NULL OR share_bps BETWEEN 0 AND 10000");
                    table.ForeignKey(
                        name: "fk_funding_alloc_plan",
                        column: x => x.plan_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_funding_plans",
                        principalColumn: "plan_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_funding_alloc_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_gift_valuations",
                schema: "promotion",
                columns: table => new
                {
                    valuation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    benefit_id = table.Column<Guid>(type: "uuid", nullable: false),
                    gift_item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tier_gift_id = table.Column<Guid>(type: "uuid", nullable: true),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    authority = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    authority_party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    valuation_basis = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    amount_minor = table.Column<long>(type: "bigint", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: true),
                    validity_days = table.Column<int>(type: "integer", nullable: true),
                    agreement_ref = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    approved_by_party_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_gift_valuations", x => x.valuation_id);
                    table.CheckConstraint("ck_gift_val_amount", "amount_minor IS NULL OR amount_minor > 0");
                    table.CheckConstraint("ck_gift_val_authority", "authority IS NULL OR authority IN ('marketplace','supplier')");
                    table.CheckConstraint("ck_gift_val_basis", "valuation_basis IS NULL OR valuation_basis IN ('per_unit','per_package')");
                    table.CheckConstraint("ck_gift_val_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_gift_val_party_refs", "(authority_party_id IS NULL OR authority_party_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (approved_by_party_id IS NULL OR approved_by_party_id <> '00000000-0000-0000-0000-000000000000'::uuid)");
                    table.CheckConstraint("ck_gift_val_status", "status IN ('pending_supplier','valued','blocked')");
                    table.CheckConstraint("ck_gift_val_target", "(gift_item_id IS NOT NULL AND tier_gift_id IS NULL) OR (gift_item_id IS NULL AND tier_gift_id IS NOT NULL)");
                    table.CheckConstraint("ck_gift_val_validity", "validity_days IS NULL OR validity_days >= 1");
                    table.CheckConstraint("ck_gift_val_valued", "(status = 'valued' AND authority IS NOT NULL AND valuation_basis IS NOT NULL AND amount_minor IS NOT NULL AND currency IS NOT NULL AND approved_at IS NOT NULL) OR (status <> 'valued' AND amount_minor IS NULL AND currency IS NULL)");
                    table.ForeignKey(
                        name: "fk_gift_val_benefit",
                        column: x => x.benefit_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefits",
                        principalColumn: "benefit_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_gift_val_gift_item",
                        column: x => x.gift_item_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefit_gift_items",
                        principalColumn: "gift_item_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_gift_val_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_gift_val_tier_gift",
                        column: x => x.tier_gift_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefit_tier_gifts",
                        principalColumn: "tier_gift_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "campaign_tier_caps",
                schema: "promotion",
                columns: table => new
                {
                    cap_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    component_id = table.Column<Guid>(type: "uuid", nullable: true),
                    tier_gift_id = table.Column<Guid>(type: "uuid", nullable: true),
                    unit = table.Column<string>(type: "character varying(8)", maxLength: 8, nullable: false),
                    cap_amount = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_campaign_tier_caps", x => x.cap_id);
                    table.CheckConstraint("ck_tier_caps_amount", "cap_amount IS NULL OR cap_amount >= 0");
                    table.CheckConstraint("ck_tier_caps_kind", "target_kind IN ('component','gift_row','aggregate')");
                    table.CheckConstraint("ck_tier_caps_target", "(target_kind = 'component' AND component_id IS NOT NULL AND tier_gift_id IS NULL AND unit = 'money') OR (target_kind = 'gift_row' AND tier_gift_id IS NOT NULL AND component_id IS NULL AND unit = 'count') OR (target_kind = 'aggregate' AND component_id IS NULL AND tier_gift_id IS NULL AND unit = 'money')");
                    table.CheckConstraint("ck_tier_caps_unit", "unit IN ('money','count','points')");
                    table.ForeignKey(
                        name: "fk_tier_caps_component",
                        column: x => x.component_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefit_tier_components",
                        principalColumn: "component_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tier_caps_gift",
                        column: x => x.tier_gift_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefit_tier_gifts",
                        principalColumn: "tier_gift_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tier_caps_revision",
                        column: x => x.revision_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_contract_revisions",
                        principalColumn: "revision_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tier_caps_tier",
                        column: x => x.tier_id,
                        principalSchema: "promotion",
                        principalTable: "campaign_benefit_tiers",
                        principalColumn: "tier_id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_benefit_caps_revision",
                schema: "promotion",
                table: "campaign_benefit_caps",
                column: "revision_id");

            migrationBuilder.CreateIndex(
                name: "ux_benefit_caps_revision_benefit",
                schema: "promotion",
                table: "campaign_benefit_caps",
                columns: new[] { "revision_id", "benefit_id", "unit" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_combo_items_benefit",
                schema: "promotion",
                table: "campaign_benefit_combination_items",
                columns: new[] { "revision_id", "benefit_id", "item_order" });

            migrationBuilder.CreateIndex(
                name: "ux_combo_items_benefit_product",
                schema: "promotion",
                table: "campaign_benefit_combination_items",
                columns: new[] { "benefit_id", "product_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_gift_items_benefit",
                schema: "promotion",
                table: "campaign_benefit_gift_items",
                columns: new[] { "revision_id", "benefit_id", "row_order" });

            migrationBuilder.CreateIndex(
                name: "ux_gift_items_bundle",
                schema: "promotion",
                table: "campaign_benefit_gift_items",
                columns: new[] { "benefit_id", "bundle_id", "bundle_revision" },
                unique: true,
                filter: "row_kind = 'bundle'");

            migrationBuilder.CreateIndex(
                name: "ux_gift_items_offer",
                schema: "promotion",
                table: "campaign_benefit_gift_items",
                columns: new[] { "benefit_id", "offer_id" },
                unique: true,
                filter: "row_kind = 'offer'");

            migrationBuilder.CreateIndex(
                name: "ix_sp_targets_benefit",
                schema: "promotion",
                table: "campaign_benefit_set_price_targets",
                columns: new[] { "revision_id", "benefit_id", "target_order" });

            migrationBuilder.CreateIndex(
                name: "ux_sp_targets_benefit_offer",
                schema: "promotion",
                table: "campaign_benefit_set_price_targets",
                columns: new[] { "benefit_id", "offer_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_shipping_methods_benefit",
                schema: "promotion",
                table: "campaign_benefit_shipping_methods",
                columns: new[] { "revision_id", "benefit_id", "method_order" });

            migrationBuilder.CreateIndex(
                name: "ix_tier_components_tier",
                schema: "promotion",
                table: "campaign_benefit_tier_components",
                columns: new[] { "revision_id", "tier_id", "component_order" });

            migrationBuilder.CreateIndex(
                name: "ux_tier_components_tier_kind",
                schema: "promotion",
                table: "campaign_benefit_tier_components",
                columns: new[] { "tier_id", "component_kind" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_tier_gifts_tier",
                schema: "promotion",
                table: "campaign_benefit_tier_gifts",
                columns: new[] { "revision_id", "tier_id", "gift_order" });

            migrationBuilder.CreateIndex(
                name: "ux_tier_gifts_bundle",
                schema: "promotion",
                table: "campaign_benefit_tier_gifts",
                columns: new[] { "tier_id", "bundle_id", "bundle_revision" },
                unique: true,
                filter: "row_kind = 'bundle'");

            migrationBuilder.CreateIndex(
                name: "ux_tier_gifts_offer",
                schema: "promotion",
                table: "campaign_benefit_tier_gifts",
                columns: new[] { "tier_id", "offer_id" },
                unique: true,
                filter: "row_kind = 'offer'");

            migrationBuilder.CreateIndex(
                name: "ix_benefit_tiers_benefit",
                schema: "promotion",
                table: "campaign_benefit_tiers",
                columns: new[] { "revision_id", "benefit_id", "tier_order" });

            migrationBuilder.CreateIndex(
                name: "ux_benefit_tiers_benefit_order",
                schema: "promotion",
                table: "campaign_benefit_tiers",
                columns: new[] { "benefit_id", "tier_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_campaign_benefits_revision",
                schema: "promotion",
                table: "campaign_benefits",
                columns: new[] { "revision_id", "benefit_order" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_campaign_benefits_revision_benefit",
                schema: "promotion",
                table: "campaign_benefits",
                columns: new[] { "revision_id", "benefit_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_campaign_benefits_tier_basis",
                schema: "promotion",
                table: "campaign_benefits",
                columns: new[] { "benefit_id", "tier_basis" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_campaign_contract_revisions_campaign",
                schema: "promotion",
                table: "campaign_contract_revisions",
                columns: new[] { "campaign_id", "lifecycle" });

            migrationBuilder.CreateIndex(
                name: "ix_campaign_contract_revisions_lifecycle",
                schema: "promotion",
                table: "campaign_contract_revisions",
                columns: new[] { "lifecycle", "effective_from" });

            migrationBuilder.CreateIndex(
                name: "ux_campaign_contract_revisions_draft",
                schema: "promotion",
                table: "campaign_contract_revisions",
                column: "campaign_id",
                unique: true,
                filter: "lifecycle = 'draft'");

            migrationBuilder.CreateIndex(
                name: "ux_campaign_contract_revisions_number",
                schema: "promotion",
                table: "campaign_contract_revisions",
                columns: new[] { "campaign_id", "revision_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_contract_transitions_revision",
                schema: "promotion",
                table: "campaign_contract_transitions",
                columns: new[] { "revision_id", "occurred_at" });

            migrationBuilder.CreateIndex(
                name: "ix_funder_limits_revision",
                schema: "promotion",
                table: "campaign_funder_limits",
                columns: new[] { "revision_id", "funder_kind" });

            migrationBuilder.CreateIndex(
                name: "ux_funder_limits_partner",
                schema: "promotion",
                table: "campaign_funder_limits",
                columns: new[] { "revision_id", "party_id" },
                unique: true,
                filter: "funder_kind = 'partner'");

            migrationBuilder.CreateIndex(
                name: "ux_funder_limits_seller_default",
                schema: "promotion",
                table: "campaign_funder_limits",
                column: "revision_id",
                unique: true,
                filter: "funder_kind = 'seller' AND party_id IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_funding_alloc_plan",
                schema: "promotion",
                table: "campaign_funding_allocations",
                columns: new[] { "revision_id", "plan_id", "allocation_order" });

            migrationBuilder.CreateIndex(
                name: "ux_funding_alloc_partner",
                schema: "promotion",
                table: "campaign_funding_allocations",
                columns: new[] { "plan_id", "party_id" },
                unique: true,
                filter: "party_type = 'partner' AND party_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_funding_alloc_seller",
                schema: "promotion",
                table: "campaign_funding_allocations",
                column: "plan_id",
                unique: true,
                filter: "party_type = 'seller'");

            migrationBuilder.CreateIndex(
                name: "ix_campaign_funding_plans_benefit_id",
                schema: "promotion",
                table: "campaign_funding_plans",
                column: "benefit_id");

            migrationBuilder.CreateIndex(
                name: "ix_funding_plans_revision",
                schema: "promotion",
                table: "campaign_funding_plans",
                column: "revision_id",
                unique: true,
                filter: "plan_scope = 'campaign_default'");

            migrationBuilder.CreateIndex(
                name: "ux_funding_plans_override",
                schema: "promotion",
                table: "campaign_funding_plans",
                columns: new[] { "revision_id", "benefit_id" },
                unique: true,
                filter: "plan_scope = 'benefit_override'");

            migrationBuilder.CreateIndex(
                name: "ix_campaign_gift_valuations_benefit_id",
                schema: "promotion",
                table: "campaign_gift_valuations",
                column: "benefit_id");

            migrationBuilder.CreateIndex(
                name: "ix_gift_val_revision",
                schema: "promotion",
                table: "campaign_gift_valuations",
                columns: new[] { "revision_id", "benefit_id" });

            migrationBuilder.CreateIndex(
                name: "ux_gift_val_gift_item",
                schema: "promotion",
                table: "campaign_gift_valuations",
                column: "gift_item_id",
                unique: true,
                filter: "gift_item_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_gift_val_tier_gift",
                schema: "promotion",
                table: "campaign_gift_valuations",
                column: "tier_gift_id",
                unique: true,
                filter: "tier_gift_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_campaign_tier_caps_component_id",
                schema: "promotion",
                table: "campaign_tier_caps",
                column: "component_id");

            migrationBuilder.CreateIndex(
                name: "ix_campaign_tier_caps_tier_gift_id",
                schema: "promotion",
                table: "campaign_tier_caps",
                column: "tier_gift_id");

            migrationBuilder.CreateIndex(
                name: "ix_tier_caps_revision",
                schema: "promotion",
                table: "campaign_tier_caps",
                columns: new[] { "revision_id", "tier_id" });

            migrationBuilder.CreateIndex(
                name: "ux_tier_caps_aggregate",
                schema: "promotion",
                table: "campaign_tier_caps",
                column: "tier_id",
                unique: true,
                filter: "target_kind = 'aggregate'");

            migrationBuilder.CreateIndex(
                name: "ux_tier_caps_component",
                schema: "promotion",
                table: "campaign_tier_caps",
                columns: new[] { "tier_id", "component_id" },
                unique: true,
                filter: "target_kind = 'component'");

            migrationBuilder.CreateIndex(
                name: "ux_tier_caps_gift",
                schema: "promotion",
                table: "campaign_tier_caps",
                columns: new[] { "tier_id", "tier_gift_id" },
                unique: true,
                filter: "target_kind = 'gift_row'");


            // S11 frozen guard layer: immutability and lifecycle functions with their triggers.
            // EF cannot express trigger functions, so the frozen reference SQL block is applied verbatim.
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
""");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
"""
DROP FUNCTION IF EXISTS promotion.fn_contract_child_guard() CASCADE;
DROP FUNCTION IF EXISTS promotion.fn_contract_transition_guard() CASCADE;
DROP FUNCTION IF EXISTS promotion.fn_contract_revision_guard() CASCADE;
""");


            migrationBuilder.DropTable(
                name: "campaign_benefit_caps",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_benefit_combination_items",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_benefit_set_price_targets",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_benefit_shipping_methods",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_contract_transitions",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_funder_limits",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_funding_allocations",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_gift_valuations",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_limits",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_tier_caps",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_funding_plans",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_benefit_gift_items",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_benefit_tier_components",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_benefit_tier_gifts",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_benefit_tiers",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_benefits",
                schema: "promotion");

            migrationBuilder.DropTable(
                name: "campaign_contract_revisions",
                schema: "promotion");
        }
    }
}
