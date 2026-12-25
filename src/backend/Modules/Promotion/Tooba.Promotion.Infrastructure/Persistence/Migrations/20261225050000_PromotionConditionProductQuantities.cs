using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Adds typed per-product minimums without reinterpreting stored aggregate conditions.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261225050000_PromotionConditionProductQuantities")]
public sealed class PromotionConditionProductQuantities : Migration
{
    private const string OriginalShape = "(((((((node_kind = 'group' AND group_operator IS NOT NULL AND group_operator IN ('all','any','not') AND predicate_family IS NULL AND predicate_fact IS NULL AND comparison_operator IS NULL AND NOT include_descendants) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND predicate_family IS NOT NULL AND predicate_family = 'target' AND predicate_fact IS NOT NULL AND predicate_fact IN ('offer_id','product_id','variant_id','brand_id','category_id','seller_party_id') AND comparison_operator IS NOT NULL AND ((predicate_fact = 'offer_id' AND comparison_operator IN ('in','not_in','all_of')) OR (predicate_fact <> 'offer_id' AND comparison_operator IN ('eq','neq','in','not_in'))) AND (NOT include_descendants OR predicate_fact = 'category_id'))) AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND NOT include_descendants AND (member_count = 0 OR predicate_family = 'qualifying_quantity') AND (scope_seller_id IS NULL OR scope_seller_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND ((predicate_family = 'qualifying_quantity' AND predicate_fact = 'qualifying_quantity' AND reference_kind IN ('product_id','variant_id') AND comparison_operator IN ('eq','neq','lt','lte','gt','gte','between') AND scope_seller_id IS NULL AND member_count >= 0 AND value_amount > 0 AND ((comparison_operator = 'between' AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL)) AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND reference_codes IS NULL AND payment_method_ids IS NULL) OR (predicate_family = 'history' AND predicate_fact = 'first_purchase' AND comparison_operator = 'exists' AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL) OR (predicate_family = 'history' AND predicate_fact IN ('history_order_count','history_purchase_amount') AND (comparison_operator IN ('eq','neq','lt','lte','gt','gte','between') AND value_amount >= 0 AND ((comparison_operator = 'between' AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL))) AND ((history_window = 'all' AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL) OR (history_window = 'days' AND value_window_days > 0 AND value_date_from IS NULL AND value_date_to IS NULL) OR (history_window = 'dates' AND value_window_days IS NULL AND value_date_from IS NOT NULL AND value_date_to IS NOT NULL AND value_date_from <= value_date_to)) AND value_time_from IS NULL AND value_time_to IS NULL AND ((predicate_fact = 'history_order_count' AND (value_currency IS NULL AND value_unit IS NULL) AND (value_amount = trunc(value_amount) AND (value_amount_upper IS NULL OR value_amount_upper = trunc(value_amount_upper)))) OR (predicate_fact = 'history_purchase_amount' AND (value_currency ~ '^[A-Z]{3}$' AND value_unit IS NULL)))) OR (predicate_family = 'money' AND predicate_fact IN ('cart_amount','cart_line_count','cart_quantity','cart_weight') AND (comparison_operator IN ('eq','neq','lt','lte','gt','gte','between') AND value_amount >= 0 AND ((comparison_operator = 'between' AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL))) AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND ((predicate_fact = 'cart_amount' AND (value_currency ~ '^[A-Z]{3}$' AND value_unit IS NULL)) OR (predicate_fact = 'cart_line_count' AND (value_currency IS NULL AND value_unit IS NULL) AND (value_amount = trunc(value_amount) AND (value_amount_upper IS NULL OR value_amount_upper = trunc(value_amount_upper)))) OR (predicate_fact = 'cart_quantity' AND (value_currency IS NULL AND value_unit IS NULL)) OR (predicate_fact = 'cart_weight' AND value_currency IS NULL AND value_unit IN ('g','kg')))) OR (predicate_family = 'time' AND predicate_fact = 'clock_range' AND comparison_operator = 'between' AND value_time_from IS NOT NULL AND value_time_to IS NOT NULL AND extract(second from value_time_from) = 0 AND extract(second from value_time_to) = 0 AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL)))) IS TRUE) AND reference_codes IS NULL AND payment_method_ids IS NULL) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND NOT include_descendants AND member_count = 0 AND comparison_operator IN ('eq','neq','in','not_in') AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND ((predicate_family = 'context_set' AND predicate_fact IN ('market','currency') AND scope_seller_id IS NULL AND (reference_codes IS NOT NULL AND cardinality(reference_codes) BETWEEN 1 AND 200 AND array_position(reference_codes, NULL) IS NULL AND (comparison_operator NOT IN ('eq','neq') OR cardinality(reference_codes) = 1) AND payment_method_ids IS NULL AND array_position(reference_codes, '') IS NULL)) OR (predicate_family = 'logistics_set' AND predicate_fact = 'shipping_method' AND (scope_seller_id IS NULL OR scope_seller_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND (reference_codes IS NOT NULL AND cardinality(reference_codes) BETWEEN 1 AND 200 AND array_position(reference_codes, NULL) IS NULL AND (comparison_operator NOT IN ('eq','neq') OR cardinality(reference_codes) = 1) AND payment_method_ids IS NULL AND array_position(reference_codes, '') IS NULL)) OR (predicate_family = 'payment_set' AND predicate_fact = 'payment_method' AND scope_seller_id IS NULL AND reference_codes IS NULL AND payment_method_ids IS NOT NULL AND cardinality(payment_method_ids) BETWEEN 1 AND 200 AND array_position(payment_method_ids, NULL) IS NULL AND (comparison_operator NOT IN ('eq','neq') OR cardinality(payment_method_ids) = 1) AND array_position(payment_method_ids, '00000000-0000-0000-0000-000000000000'::uuid) IS NULL) OR (predicate_family = 'weekday_set' AND predicate_fact = 'weekday' AND scope_seller_id IS NULL AND (reference_codes IS NOT NULL AND cardinality(reference_codes) BETWEEN 1 AND 200 AND array_position(reference_codes, NULL) IS NULL AND (comparison_operator NOT IN ('eq','neq') OR cardinality(reference_codes) = 1) AND payment_method_ids IS NULL AND array_position(reference_codes, '') IS NULL) AND cardinality(reference_codes) <= 7 AND reference_codes <@ ARRAY['sat','sun','mon','tue','wed','thu','fri']::text[])))) IS TRUE";
    private const string ProductShape = "(node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND predicate_family = 'product_qty' AND predicate_fact = 'qualifying_product_quantities' AND comparison_operator = 'gte' AND NOT include_descendants AND member_count = 0 AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND reference_kind IS NULL AND reference_codes IS NULL AND payment_method_ids IS NULL)";

    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint("ck_promotion_condition_nodes_shape", "promotion_condition_nodes", "promotion");
        migrationBuilder.AddCheckConstraint("ck_promotion_condition_nodes_shape", "promotion_condition_nodes",
            $"({OriginalShape} OR {ProductShape}) IS TRUE", "promotion");
        migrationBuilder.CreateTable(
            name: "promotion_condition_product_quantities", schema: "promotion",
            columns: table => new
            {
                node_id = table.Column<Guid>(type: "uuid", nullable: false),
                product_id = table.Column<Guid>(type: "uuid", nullable: false),
                required_quantity = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_promotion_condition_product_quantities", x => new { x.node_id, x.product_id });
                table.ForeignKey("fk_product_quantity_condition_node", x => x.node_id,
                    principalSchema: "promotion", principalTable: "promotion_condition_nodes",
                    principalColumn: "node_id", onDelete: ReferentialAction.Cascade);
                table.CheckConstraint("ck_promotion_condition_product_quantity", "product_id <> '00000000-0000-0000-0000-000000000000'::uuid AND required_quantity > 0");
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.promotion_condition_product_quantities)
                    OR EXISTS (SELECT 1 FROM promotion.promotion_condition_nodes WHERE predicate_family = 'product_qty') THEN
                    RAISE EXCEPTION 'Cannot downgrade while per-product conditions exist';
                END IF;
            END $$;
            """);
        migrationBuilder.DropTable("promotion_condition_product_quantities", "promotion");
        migrationBuilder.DropCheckConstraint("ck_promotion_condition_nodes_shape", "promotion_condition_nodes", "promotion");
        migrationBuilder.AddCheckConstraint("ck_promotion_condition_nodes_shape", "promotion_condition_nodes",
            OriginalShape, "promotion");
    }
}
