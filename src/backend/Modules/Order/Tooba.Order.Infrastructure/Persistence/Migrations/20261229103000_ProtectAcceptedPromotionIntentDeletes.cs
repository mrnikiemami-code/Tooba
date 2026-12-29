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
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TRIGGER IF EXISTS trg_accepted_promotion_intent_no_delete
                ON "order".accepted_promotion_intents;
            CREATE TRIGGER trg_accepted_promotion_intent_no_delete
                BEFORE DELETE ON "order".accepted_promotion_intents
                FOR EACH ROW EXECUTE FUNCTION "order".guard_accepted_promotion_intent_identity();
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            DROP TRIGGER IF EXISTS trg_accepted_promotion_intent_no_delete
                ON "order".accepted_promotion_intents;
            """);
    }
}
