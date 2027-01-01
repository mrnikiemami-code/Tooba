using Microsoft.EntityFrameworkCore;

namespace Tooba.Order.Infrastructure.Persistence;

internal static class OrderPromotionStockPreparationMapping
{
    internal static void Map(ModelBuilder modelBuilder) => modelBuilder.Entity<OrderPromotionStockPreparationRow>(entity =>
    {
        entity.ToTable("promotion_stock_preparations", OrderDbContext.Schema, table =>
            table.HasCheckConstraint("ck_promotion_stock_preparation_ticks", "prepared_at_utc_ticks > 0"));
        entity.HasKey(x => x.OperationId).HasName("pk_promotion_stock_preparations");
        entity.Property(x => x.OperationId).ValueGeneratedNever();
        entity.Property(x => x.OriginalCaptureFingerprint).HasMaxLength(64).IsRequired();
        entity.Property(x => x.PayloadFingerprint).HasMaxLength(64).IsRequired();
        entity.Property(x => x.Payload).HasColumnType("text").IsRequired();
        entity.HasIndex(x => x.CheckoutId).IsUnique();
        entity.HasIndex(x => x.CartId).IsUnique();
        entity.HasOne<OrderPromotionCheckoutCaptureRow>().WithOne()
            .HasForeignKey<OrderPromotionStockPreparationRow>(x => x.OperationId)
            .HasConstraintName("fk_promotion_stock_preparation_capture").OnDelete(DeleteBehavior.Restrict);
    });
}
