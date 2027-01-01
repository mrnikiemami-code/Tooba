using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Tooba.Cart.Domain;
using Tooba.Persistence;

namespace Tooba.Cart.Infrastructure.Persistence;

/// <summary>
/// DbContext مالک schema <c>cart</c>. سفارش و پرداخت و موجودی را نگه نمی‌دارد.
/// </summary>
public sealed class CartDbContext : DbContext
{
    /// <summary>
    /// schema اختصاصی Cart.
    /// </summary>
    public const string Schema = "cart";

    /// <summary>
    /// DbContext را با گزینه‌های Host می‌سازد.
    /// </summary>
    public CartDbContext(DbContextOptions<CartDbContext> options)
        : base(options)
    {
    }

    /// <summary>
    /// سبدهای پایدار.
    /// </summary>
    public DbSet<ShoppingCart> Carts => Set<ShoppingCart>();

    /// <summary>
    /// خطوط Offer داخل سبد.
    /// </summary>
    public DbSet<CartLine> Lines => Set<CartLine>();

    /// <summary>
    /// Outbox همین ماژول.
    /// </summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<ShoppingCart>(entity =>
        {
            entity.ToTable("carts");
            entity.HasKey(x => x.CartId);
            entity.Property(x => x.CartId).ValueGeneratedNever();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.AccessKind).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.GuestCredentialHash).HasMaxLength(128);
            entity.Property(x => x.Market).HasMaxLength(16);
            // Default selection only. Mapped to the existing physical "currency" column; no schema change.
            entity.Property(x => x.DefaultCurrency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.ConversionIntent).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Version).IsConcurrencyToken();
            entity.Ignore(x => x.DomainEvents);
            entity.HasMany(x => x.Lines).WithOne().HasForeignKey(x => x.CartId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(x => x.OwnerUserId);
            entity.HasIndex(x => x.ExpiresAt);
        });
        modelBuilder.Entity<CartLine>(entity =>
        {
            entity.ToTable("cart_lines");
            entity.HasKey(x => x.LineId);
            entity.Property(x => x.LineId).ValueGeneratedNever();
            entity.Property(x => x.Quantity).HasColumnType("numeric(18,6)");
            entity.Property(x => x.QuotedAmount).HasPrecision(19, 4);
            entity.Property(x => x.QuotedCurrency).HasMaxLength(3);
            entity.Property(x => x.MerchandisingCampaignId).HasColumnName("merchandising_campaign_id");
            entity.HasIndex(x => new { x.CartId, x.OfferId }).IsUnique();
        });
        modelBuilder.Entity<PromotionCheckoutCartConversionRecord>(entity =>
        {
            entity.ToTable("promotion_checkout_conversions", t => t.HasCheckConstraint(
                "ck_promotion_checkout_conversion_version", "original_version > 0 AND converted_version > original_version"));
            entity.HasKey(x => x.OperationId).HasName("pk_promotion_checkout_conversions");
            entity.Property(x => x.OperationId).ValueGeneratedNever();
            entity.Property(x => x.OriginalCaptureFingerprint).HasMaxLength(64).IsRequired();
            entity.Property(x => x.RequestFingerprint).HasMaxLength(64).IsRequired();
            entity.HasIndex(x => x.CartId).IsUnique();
            entity.HasIndex(x => x.CheckoutId).IsUnique();
            entity.HasOne<ShoppingCart>().WithMany().HasForeignKey(x => x.CartId)
                .HasConstraintName("fk_promotion_checkout_conversion_cart").OnDelete(DeleteBehavior.Restrict);
        });
        OutboxMessageMapping.Map(modelBuilder, Schema);
    }
}

/// <summary>
/// کارخانهٔ design-time مهاجرت Cart.
/// </summary>
public sealed class CartDbContextFactory : IDesignTimeDbContextFactory<CartDbContext>
{
    /// <inheritdoc />
    public CartDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CartDbContext>();
        ToobaNpgsql.ConfigureModuleContext(
            options,
            ToobaNpgsql.DesignTimeConnectionString(),
            CartDbContext.Schema,
            typeof(CartDbContext));
        return new CartDbContext(options.Options);
    }
}
