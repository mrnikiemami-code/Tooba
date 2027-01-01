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
                table.HasCheckConstraint("ck_order_original_checkout_tax_evidence", "(tax_evidence_payload IS NULL AND tax_evidence_payload_fingerprint IS NULL AND tax_owner_evidence_fingerprint IS NULL) OR (tax_evidence_payload IS NOT NULL AND octet_length(tax_evidence_payload) > 0 AND tax_evidence_payload_fingerprint IS NOT NULL AND tax_evidence_payload_fingerprint ~ '^[0-9a-f]{64}, "checkout_id <> '00000000-0000-0000-0000-000000000000' AND operation_id <> '00000000-0000-0000-0000-000000000000' AND cart_id <> '00000000-0000-0000-0000-000000000000' AND actor_user_id <> '00000000-0000-0000-0000-000000000000' AND store_id <> '00000000-0000-0000-0000-000000000000'");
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
            entity.Property(x => x.TaxEvidencePayload).HasColumnName("tax_evidence_payload").HasColumnType("text");
            entity.Property(x => x.TaxEvidencePayloadFingerprint).HasColumnName("tax_evidence_payload_fingerprint").HasMaxLength(64);
            entity.Property(x => x.TaxOwnerEvidenceFingerprint).HasColumnName("tax_owner_evidence_fingerprint").HasMaxLength(64);
            entity.HasIndex(x => x.OperationId).IsUnique().HasDatabaseName("ux_order_historical_financial_operation");
            entity.HasOne<CheckoutGroup>().WithOne().HasForeignKey<OrderHistoricalFinancialSnapshotRow>(x => x.CheckoutId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_order_historical_financial_checkout");
            entity.HasOne<OrderPromotionCheckoutCaptureRow>().WithOne().HasForeignKey<OrderHistoricalFinancialSnapshotRow>(x => x.OperationId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_order_historical_financial_original");
        });
    }
}
 AND tax_owner_evidence_fingerprint IS NOT NULL AND tax_owner_evidence_fingerprint ~ '^[0-9a-f]{64}, "checkout_id <> '00000000-0000-0000-0000-000000000000' AND operation_id <> '00000000-0000-0000-0000-000000000000' AND cart_id <> '00000000-0000-0000-0000-000000000000' AND actor_user_id <> '00000000-0000-0000-0000-000000000000' AND store_id <> '00000000-0000-0000-0000-000000000000'");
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
            entity.Property(x => x.TaxEvidencePayload).HasColumnName("tax_evidence_payload").HasColumnType("text");
            entity.Property(x => x.TaxEvidencePayloadFingerprint).HasColumnName("tax_evidence_payload_fingerprint").HasMaxLength(64);
            entity.Property(x => x.TaxOwnerEvidenceFingerprint).HasColumnName("tax_owner_evidence_fingerprint").HasMaxLength(64);
            entity.HasIndex(x => x.OperationId).IsUnique().HasDatabaseName("ux_order_historical_financial_operation");
            entity.HasOne<CheckoutGroup>().WithOne().HasForeignKey<OrderHistoricalFinancialSnapshotRow>(x => x.CheckoutId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_order_historical_financial_checkout");
            entity.HasOne<OrderPromotionCheckoutCaptureRow>().WithOne().HasForeignKey<OrderHistoricalFinancialSnapshotRow>(x => x.OperationId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_order_historical_financial_original");
        });
    }
}
)");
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
            entity.Property(x => x.TaxEvidencePayload).HasColumnName("tax_evidence_payload").HasColumnType("text");
            entity.Property(x => x.TaxEvidencePayloadFingerprint).HasColumnName("tax_evidence_payload_fingerprint").HasMaxLength(64);
            entity.Property(x => x.TaxOwnerEvidenceFingerprint).HasColumnName("tax_owner_evidence_fingerprint").HasMaxLength(64);
            entity.HasIndex(x => x.OperationId).IsUnique().HasDatabaseName("ux_order_historical_financial_operation");
            entity.HasOne<CheckoutGroup>().WithOne().HasForeignKey<OrderHistoricalFinancialSnapshotRow>(x => x.CheckoutId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_order_historical_financial_checkout");
            entity.HasOne<OrderPromotionCheckoutCaptureRow>().WithOne().HasForeignKey<OrderHistoricalFinancialSnapshotRow>(x => x.OperationId)
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_order_historical_financial_original");
        });
    }
}
