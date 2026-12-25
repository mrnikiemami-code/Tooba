using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tooba.Promotion.Infrastructure.Persistence.Migrations;

/// <summary>Separates each condition's physical selection-set key from the committed item-scope origin.</summary>
[DbContext(typeof(PromotionDbContext))]
[Migration("20261225010000_PromotionConditionSetAdoptionIdentity")]
public sealed class PromotionConditionSetAdoptionIdentity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "adopted_item_scope_set_id", schema: "promotion",
            table: "promotion_condition_selection_sets", type: "uuid", nullable: true);

        // Historical copies used the source key as their own key. Backfill only when the currently
        // committed source is proven identical in scope and membership. Never guess from an id alone.
        migrationBuilder.Sql("""
            UPDATE promotion.promotion_condition_selection_sets c
            SET adopted_item_scope_set_id = s.selection_set_id
            FROM promotion.promotion_item_scope_selection_sets s,
                 promotion.promotion_versions v,
                 promotion.promotions p
            WHERE c.selection_set_id = s.selection_set_id
              AND c.promotion_version_id = v.promotion_version_id
              AND v.promotion_id = p.promotion_id
              AND p.rule_schema_version = 1
              AND p.seller_party_id IS NOT DISTINCT FROM s.owner_seller_id
              AND c.reference_kind = s.kind || '_id'
              AND c.revision = s.revision AND c.member_count = s.member_count
              AND EXISTS (
                  SELECT 1 FROM promotion.commercial_campaigns cc
                  JOIN promotion.campaign_contract_revisions cr ON cr.campaign_id = cc.campaign_id
                  WHERE cc.campaign_id = p.campaign_id
                    AND cr.revision_number = (
                        SELECT max(newer.revision_number)
                        FROM promotion.campaign_contract_revisions newer
                        WHERE newer.campaign_id = cc.campaign_id)
                    AND cr.currency = s.currency
                    AND (cc.market IS NULL OR cc.market = s.market)
              )
              AND NOT EXISTS (
                  SELECT 1 FROM promotion.promotion_condition_members cm
                  WHERE cm.selection_set_id = c.selection_set_id
                    AND NOT EXISTS (
                        SELECT 1 FROM promotion.promotion_item_scope_selection_members sm
                        WHERE sm.selection_set_id = s.selection_set_id AND sm.member_id = cm.reference_id)
              )
              AND NOT EXISTS (
                  SELECT 1 FROM promotion.promotion_item_scope_selection_members sm
                  WHERE sm.selection_set_id = s.selection_set_id
                    AND NOT EXISTS (
                        SELECT 1 FROM promotion.promotion_condition_members cm
                        WHERE cm.selection_set_id = c.selection_set_id AND cm.reference_id = sm.member_id)
              );
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DO $$
            BEGIN
                IF EXISTS (SELECT 1 FROM promotion.promotion_condition_selection_sets
                           WHERE adopted_item_scope_set_id IS NOT NULL
                             AND adopted_item_scope_set_id <> selection_set_id) THEN
                    RAISE EXCEPTION 'Cannot downgrade while distinct condition adoptions exist';
                END IF;
            END $$;
            """);
        migrationBuilder.DropColumn(name: "adopted_item_scope_set_id", schema: "promotion",
            table: "promotion_condition_selection_sets");
    }
}
