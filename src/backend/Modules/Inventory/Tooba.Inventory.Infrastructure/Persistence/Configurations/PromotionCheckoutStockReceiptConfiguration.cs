using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tooba.Inventory.Domain.Aggregates;

namespace Tooba.Inventory.Infrastructure.Persistence.Configurations;

internal sealed class PromotionCheckoutStockReceiptConfiguration : IEntityTypeConfiguration<PromotionCheckoutStockReceiptRecord>
{
    public void Configure(EntityTypeBuilder<PromotionCheckoutStockReceiptRecord> entity)
    {
        entity.ToTable("promotion_checkout_stock_receipts", t => t.HasCheckConstraint(
            "ck_promotion_checkout_stock_receipts_count", "hold_count > 0"));
        entity.HasKey(x => x.OperationId).HasName("pk_promotion_checkout_stock_receipts");
        entity.Property(x => x.OperationId).ValueGeneratedNever();
        entity.Property(x => x.ScopeFingerprint).HasMaxLength(128).IsRequired();
        entity.Property(x => x.RequestFingerprint).HasMaxLength(64).IsRequired();
        entity.Property(x => x.ReceiptFingerprint).HasMaxLength(64).IsRequired();
        entity.HasIndex(x => x.CheckoutId).IsUnique();
        entity.HasIndex(x => x.CartId).IsUnique();
    }
}

internal sealed class PromotionCheckoutStockHoldConfiguration : IEntityTypeConfiguration<PromotionCheckoutStockHoldRecord>
{
    public void Configure(EntityTypeBuilder<PromotionCheckoutStockHoldRecord> entity)
    {
        entity.ToTable("promotion_checkout_stock_holds", t => t.HasCheckConstraint(
            "ck_promotion_checkout_stock_holds_quantity", "quantity > 0"));
        entity.HasKey(x => x.ReservationId).HasName("pk_promotion_checkout_stock_holds");
        entity.Property(x => x.ReservationId).ValueGeneratedNever();
        entity.Property(x => x.Quantity).HasColumnType("numeric(18,6)");
        entity.HasIndex(x => x.OperationId);
        entity.HasOne<PromotionCheckoutStockReceiptRecord>().WithMany()
            .HasForeignKey(x => x.OperationId).HasConstraintName("fk_promotion_stock_hold_receipt").OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<StockReservation>().WithMany()
            .HasForeignKey(x => x.ReservationId).HasConstraintName("fk_promotion_stock_hold_reservation").OnDelete(DeleteBehavior.Restrict);
        entity.HasOne<StockPosition>().WithMany()
            .HasForeignKey(x => x.StockItemId).HasConstraintName("fk_promotion_stock_hold_position").OnDelete(DeleteBehavior.Restrict);
    }
}
