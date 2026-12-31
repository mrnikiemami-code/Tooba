using Microsoft.EntityFrameworkCore;

namespace Tooba.Order.Infrastructure.Persistence;

internal static class OrderPromotionCheckoutCaptureMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OrderPromotionCheckoutCaptureRow>(entity =>
        {
            entity.ToTable("promotion_checkout_captures", OrderDbContext.Schema, table =>
            {
                table.HasCheckConstraint("ck_order_promotion_checkout_capture_ids",
                    "operation_id <> '00000000-0000-0000-0000-000000000000' AND intent_id <> '00000000-0000-0000-0000-000000000000' AND claim_id <> '00000000-0000-0000-0000-000000000000' AND checkout_id <> '00000000-0000-0000-0000-000000000000' AND cart_id <> '00000000-0000-0000-0000-000000000000' AND actor_user_id <> '00000000-0000-0000-0000-000000000000' AND store_id <> '00000000-0000-0000-0000-000000000000'");
                table.HasCheckConstraint("ck_order_promotion_checkout_capture_versions",
                    "cart_version >= 0 AND schema_version IN (1, 2) AND captured_at_utc_ticks > 0");
                table.HasCheckConstraint("ck_order_promotion_checkout_capture_fingerprints",
                    "acceptance_reference ~ '^s15:[0-9a-f]{64}$' AND payable_fingerprint ~ '^[0-9a-f]{64}$' AND payload_fingerprint ~ '^[0-9a-f]{64}$' AND octet_length(payload) > 0");
            });
            entity.HasKey(x => x.OperationId).HasName("pk_promotion_checkout_captures");
            entity.Property(x => x.OperationId).HasColumnName("operation_id").ValueGeneratedNever();
            entity.Property(x => x.IntentId).HasColumnName("intent_id");
            entity.Property(x => x.ClaimId).HasColumnName("claim_id");
            entity.Property(x => x.CheckoutId).HasColumnName("checkout_id");
            entity.Property(x => x.CartId).HasColumnName("cart_id");
            entity.Property(x => x.ActorUserId).HasColumnName("actor_user_id");
            entity.Property(x => x.StoreId).HasColumnName("store_id");
            entity.Property(x => x.CartVersion).HasColumnName("cart_version");
            entity.Property(x => x.SchemaVersion).HasColumnName("schema_version");
            entity.Property(x => x.AcceptanceReference).HasColumnName("acceptance_reference").IsRequired().HasMaxLength(68);
            entity.Property(x => x.PayableFingerprint).HasColumnName("payable_fingerprint").IsRequired().HasMaxLength(64);
            entity.Property(x => x.PayloadFingerprint).HasColumnName("payload_fingerprint").IsRequired().HasMaxLength(64);
            entity.Property(x => x.Payload).HasColumnName("payload").IsRequired().HasColumnType("text");
            entity.Property(x => x.CapturedAtUtcTicks).HasColumnName("captured_at_utc_ticks");
            entity.HasIndex(x => x.IntentId).IsUnique().HasDatabaseName("ux_promotion_checkout_capture_intent");
            entity.HasIndex(x => x.ClaimId).IsUnique().HasDatabaseName("ux_promotion_checkout_capture_claim");
            entity.HasIndex(x => x.CheckoutId).IsUnique().HasDatabaseName("ux_promotion_checkout_capture_checkout");
            entity.HasIndex(x => new { x.StoreId, x.ActorUserId, x.CartId }).IsUnique().HasDatabaseName("ux_promotion_checkout_capture_scope_cart");
        });
    }
}
