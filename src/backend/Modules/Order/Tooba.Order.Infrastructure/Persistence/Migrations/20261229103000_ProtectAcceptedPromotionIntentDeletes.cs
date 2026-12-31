using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Tooba.Order.Infrastructure.Persistence;

#nullable disable

namespace Tooba.Order.Infrastructure.Persistence.Migrations;

/// <summary>Prevent deleting the Order-owned evidence of an accepted Promotion intent.</summary>
[DbContext(typeof(OrderDbContext))]
[Migration("20261229103000_ProtectAcceptedPromotionIntentDeletes")]
public partial class ProtectAcceptedPromotionIntentDeletes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TRIGGER IF EXISTS trg_accepted_promotion_intent_no_delete
                ON "order".accepted_promotion_intents;
            DROP FUNCTION IF EXISTS "order".reject_accepted_promotion_intent_delete();
            CREATE OR REPLACE FUNCTION "order".reject_accepted_promotion_intent_delete()
            RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                RAISE EXCEPTION 'order.accepted_promotion_intent.delete_forbidden'
                    USING ERRCODE = '23514';
            END;
            $$;
            CREATE TRIGGER trg_accepted_promotion_intent_no_delete
                BEFORE DELETE ON "order".accepted_promotion_intents
                FOR EACH ROW EXECUTE FUNCTION "order".reject_accepted_promotion_intent_delete();
            """);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TRIGGER IF EXISTS trg_accepted_promotion_intent_no_delete
                ON "order".accepted_promotion_intents;
            DROP FUNCTION IF EXISTS "order".reject_accepted_promotion_intent_delete();
            """);
    }
}
