using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations
{
    /// <summary>Typed operands for numeric, history and clock draft conditions; preserves existing node rows.</summary>
    public partial class PromotionScalarConditions : Migration
    {
/// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>("scope_seller_id", "promotion_condition_nodes", schema: "promotion", type: "uuid", nullable: true);
            migrationBuilder.AddColumn<decimal>("value_amount", "promotion_condition_nodes", schema: "promotion", type: "numeric(19,4)", precision: 19, scale: 4, nullable: true);
            migrationBuilder.AddColumn<decimal>("value_amount_upper", "promotion_condition_nodes", schema: "promotion", type: "numeric(19,4)", precision: 19, scale: 4, nullable: true);
            migrationBuilder.AddColumn<string>("value_currency", "promotion_condition_nodes", schema: "promotion", type: "character varying(3)", maxLength: 3, nullable: true);
            migrationBuilder.AddColumn<string>("value_unit", "promotion_condition_nodes", schema: "promotion", type: "character varying(2)", maxLength: 2, nullable: true);
            migrationBuilder.AddColumn<string>("history_window", "promotion_condition_nodes", schema: "promotion", type: "character varying(8)", maxLength: 8, nullable: true);
            migrationBuilder.AddColumn<int>("value_window_days", "promotion_condition_nodes", schema: "promotion", type: "integer", nullable: true);
            migrationBuilder.AddColumn<DateOnly>("value_date_from", "promotion_condition_nodes", schema: "promotion", type: "date", nullable: true);
            migrationBuilder.AddColumn<DateOnly>("value_date_to", "promotion_condition_nodes", schema: "promotion", type: "date", nullable: true);
            migrationBuilder.AddColumn<TimeOnly>("value_time_from", "promotion_condition_nodes", schema: "promotion", type: "time without time zone", nullable: true);
            migrationBuilder.AddColumn<TimeOnly>("value_time_to", "promotion_condition_nodes", schema: "promotion", type: "time without time zone", nullable: true);
            migrationBuilder.DropCheckConstraint("ck_promotion_condition_nodes_shape", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.AddCheckConstraint("ck_promotion_condition_nodes_shape", "promotion_condition_nodes",
                "((((node_kind = 'group' AND group_operator IS NOT NULL AND group_operator IN ('all','any','not') AND predicate_family IS NULL AND predicate_fact IS NULL AND comparison_operator IS NULL AND NOT include_descendants) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND predicate_family IS NOT NULL AND predicate_family = 'target' AND predicate_fact IS NOT NULL AND predicate_fact IN ('offer_id','product_id','variant_id','brand_id','category_id','seller_party_id') AND comparison_operator IS NOT NULL AND ((predicate_fact = 'offer_id' AND comparison_operator IN ('in','not_in','all_of')) OR (predicate_fact <> 'offer_id' AND comparison_operator IN ('eq','neq','in','not_in'))) AND (NOT include_descendants OR predicate_fact = 'category_id'))) AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND NOT include_descendants AND member_count = 0 AND (scope_seller_id IS NULL OR scope_seller_id <> '00000000-0000-0000-0000-000000000000'::uuid) AND ((predicate_family = 'history' AND predicate_fact = 'first_purchase' AND comparison_operator = 'exists' AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL) OR (predicate_family = 'history' AND predicate_fact IN ('history_order_count','history_purchase_amount') AND (comparison_operator IN ('eq','neq','lt','lte','gt','gte','between') AND value_amount >= 0 AND ((comparison_operator = 'between' AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL))) AND ((history_window = 'all' AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL) OR (history_window = 'days' AND value_window_days > 0 AND value_date_from IS NULL AND value_date_to IS NULL) OR (history_window = 'dates' AND value_window_days IS NULL AND value_date_from IS NOT NULL AND value_date_to IS NOT NULL AND value_date_from <= value_date_to)) AND value_time_from IS NULL AND value_time_to IS NULL AND ((predicate_fact = 'history_order_count' AND (value_currency IS NULL AND value_unit IS NULL) AND (value_amount = trunc(value_amount) AND (value_amount_upper IS NULL OR value_amount_upper = trunc(value_amount_upper)))) OR (predicate_fact = 'history_purchase_amount' AND (value_currency ~ '^[A-Z]{3}$' AND value_unit IS NULL)))) OR (predicate_family = 'money' AND predicate_fact IN ('cart_amount','cart_line_count','cart_quantity','cart_weight') AND (comparison_operator IN ('eq','neq','lt','lte','gt','gte','between') AND value_amount >= 0 AND ((comparison_operator = 'between' AND value_amount_upper >= value_amount) OR (comparison_operator <> 'between' AND value_amount_upper IS NULL))) AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL AND value_time_from IS NULL AND value_time_to IS NULL AND ((predicate_fact = 'cart_amount' AND (value_currency ~ '^[A-Z]{3}$' AND value_unit IS NULL)) OR (predicate_fact = 'cart_line_count' AND (value_currency IS NULL AND value_unit IS NULL) AND (value_amount = trunc(value_amount) AND (value_amount_upper IS NULL OR value_amount_upper = trunc(value_amount_upper)))) OR (predicate_fact = 'cart_quantity' AND (value_currency IS NULL AND value_unit IS NULL)) OR (predicate_fact = 'cart_weight' AND value_currency IS NULL AND value_unit IN ('g','kg')))) OR (predicate_family = 'time' AND predicate_fact = 'clock_range' AND comparison_operator = 'between' AND value_time_from IS NOT NULL AND value_time_to IS NOT NULL AND extract(second from value_time_from) = 0 AND extract(second from value_time_to) = 0 AND scope_seller_id IS NULL AND value_amount IS NULL AND value_amount_upper IS NULL AND value_currency IS NULL AND value_unit IS NULL AND history_window IS NULL AND value_window_days IS NULL AND value_date_from IS NULL AND value_date_to IS NULL)))) IS TRUE", schema: "promotion");
        }

/// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DO $$ BEGIN
                    IF EXISTS (SELECT 1 FROM promotion.promotion_condition_nodes WHERE predicate_family IN ('history','money','time')) THEN
                        RAISE EXCEPTION 'Cannot downgrade while scalar promotion conditions exist';
                    END IF;
                END $$;
                """);
            migrationBuilder.DropCheckConstraint("ck_promotion_condition_nodes_shape", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.AddCheckConstraint("ck_promotion_condition_nodes_shape", "promotion_condition_nodes",
                "(node_kind = 'group' AND group_operator IS NOT NULL AND group_operator IN ('all','any','not') AND predicate_family IS NULL AND predicate_fact IS NULL AND comparison_operator IS NULL AND NOT include_descendants) OR (node_kind = 'predicate' AND parent_node_id IS NOT NULL AND group_operator IS NULL AND predicate_family IS NOT NULL AND predicate_family = 'target' AND predicate_fact IS NOT NULL AND predicate_fact IN ('offer_id','product_id','variant_id','brand_id','category_id','seller_party_id') AND comparison_operator IS NOT NULL AND ((predicate_fact = 'offer_id' AND comparison_operator IN ('in','not_in','all_of')) OR (predicate_fact <> 'offer_id' AND comparison_operator IN ('eq','neq','in','not_in'))) AND (NOT include_descendants OR predicate_fact = 'category_id'))", schema: "promotion");
            migrationBuilder.DropColumn("scope_seller_id", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("value_amount", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("value_amount_upper", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("value_currency", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("value_unit", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("history_window", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("value_window_days", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("value_date_from", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("value_date_to", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("value_time_from", "promotion_condition_nodes", schema: "promotion");
            migrationBuilder.DropColumn("value_time_to", "promotion_condition_nodes", schema: "promotion");
        }
    }
}
