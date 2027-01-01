using Microsoft.EntityFrameworkCore;
using Tooba.Order.Domain.Aggregates;

namespace Tooba.Order.Infrastructure.Persistence;

internal static class OrderHistoricalFinancialSnapshotMapping
{
    internal static void Map(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<OrderHistoricalFinancialSnapshotRow>(entity =>
        {
            entity.ToTable("historical_financial_snapshots", OrderDbContext.Schema, table =>
            {
                table.HasCheckConstraint("ck_order_historical_financial_ids", "checkout_id <> '00000000-0000-0000-0000-000000000000' AND operation_id <> '00000000-0000-0000-0000-000000000000' AND cart_id <> '00000000-0000-0000-0000-000000000000' AND actor_user_id <> '00000000-0000-0000-0000-000000000000' AND store_id <> '00000000-0000-0000-0000-000000000000'");
                table.HasCheckConstraint("ck_order_historical_financial_version", "schema_version = 1 AND accepted_payable_minor >= 0 AND accepted_at_utc_ticks > 0");
                table.HasCheckConstraint("ck_order_historical_financial_digests", "original_capture_fingerprint ~ '^[0-9a-f]{64}$' AND snapshot_fingerprint ~ '^[0-9a-f]{64}$' AND payload_fingerprint ~ '^[0-9a-f]{64}$' AND octet_length(payload) > 0");
            });
            entity.HasKey(x => x.CheckoutId).HasName("pk_order_historical_financial_snapshots");
            entity.Property(x => x.CheckoutId).HasColumnName("checkout_id").ValueGeneratedNever();
            entity.Property(x => x.OperationId).HasColumnName("operation_id");
            entity.Property(x => x.CartId).HasColumnName("cart_id");
            entity.Property(x => x.ActorUserId).HasColumnName("actor_user_id");
            entity.Property(x => x.StoreId).HasColumnName("store_id");
            entity.Property(x => x.SchemaVersion).HasColumnName("schema_version");
            entity.Property(x => x.AcceptedPayableMinor).HasColumnName("accepted_payable_minor");
            entity.Property(x => x.OriginalCaptureFingerprint).HasColumnName("original_capture_fingerprint").IsRequired().HasMaxLength(64);
            entity.Property(x => x.SnapshotFingerprint).HasColumnName("snapshot_fingerprint").IsRequired().HasMaxLength(64);
            entity.Property(x => x.PayloadFingerprint).HasColumnName("payload_fingerprint").IsRequired().HasMaxLength(64);
            entity.Property(x => x.Payload).HasColumnName("payload").IsRequired().HasColumnType("text");
            entity.Property(x => x.AcceptedAtUtcTicks).HasColumnName("accepted_at_utc_ticks");
            entity.HasIndex(x => x.OperationId).IsUnique().HasDatabaseName("ux_order_historical_financial_operation");
            entity.HasOne<CheckoutGroup>().WithOne().HasForeignKey<OrderHistoricalFinancialSnapshotRow>(x => x.CheckoutId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_order_historical_financial_checkout");
            entity.HasOne<OrderPromotionCheckoutCaptureRow>().WithOne().HasForeignKey<OrderHistoricalFinancialSnapshotRow>(x => x.OperationId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_order_historical_financial_original");
        });
    }
}
