using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Npgsql.EntityFrameworkCore.PostgreSQL;
using Tooba.Inventory.Domain.Aggregates;
using Tooba.Inventory.Domain.ValueObjects;
using Tooba.Inventory.Infrastructure.Persistence.Configurations;
using Tooba.Persistence;

namespace Tooba.Inventory.Infrastructure.Persistence;

/// <summary>
/// DbContext مالک schema <c>inventory</c>. موجودی را روی Product یا Offer نگه نمی‌دارد.
/// </summary>
public sealed class InventoryDbContext : DbContext
{
    /// <summary>
    /// schema اختصاصی Inventory.
    /// </summary>
    public const string Schema = "inventory";

    /// <summary>
    /// DbContext را با گزینه‌های Host می‌سازد.
    /// </summary>
    public InventoryDbContext(DbContextOptions<InventoryDbContext> options)
        : base(options)
    {
    }

    /// <summary>
    /// محل‌های نگهداری.
    /// </summary>
    public DbSet<InventoryLocation> Locations => Set<InventoryLocation>();

    /// <summary>
    /// موقعیت‌های موجودی Offer در محل.
    /// </summary>
    public DbSet<StockPosition> Positions => Set<StockPosition>();

    /// <summary>
    /// رزروهای Held/Released/Consumed.
    /// </summary>
    public DbSet<StockReservation> Reservations => Set<StockReservation>();

    /// <summary>
    /// dedup restock مرجوعی.
    /// </summary>
    public DbSet<ReturnRestockInboxRecord> ReturnRestockInbox => Set<ReturnRestockInboxRecord>();

    /// <summary>
    /// ژورنال پایدار مصرف رزرو؛ منبع حقیقت replay و exactly-once.
    /// </summary>
    public DbSet<ReservationConsumptionRecord> ReservationConsumptions => Set<ReservationConsumptionRecord>();

    /// <summary>
    /// TB-265-R2: هویت درخواست آزادسازی بخشی از رزرو نگه‌داشته‌شده، جدا از اثر واقعی و جدا از restock مرجوعی.
    /// </summary>
    public DbSet<HeldObligationReleaseRecord> HeldObligationReleases => Set<HeldObligationReleaseRecord>();

    /// <summary>Seller-facing owner facts.</summary>
    public DbSet<InventoryChangeFact> OfferInventoryChanges => Set<InventoryChangeFact>();

    /// <summary>Offer-wide new-sale allocation.</summary>
    public DbSet<OfferAllocation> OfferAllocations => Set<OfferAllocation>();

    /// <summary>
    /// Outbox همین ماژول.
    /// </summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<InventoryLocation>(entity =>
        {
            entity.ToTable("locations");
            entity.HasKey(x => x.LocationId);
            entity.Property(x => x.LocationId).ValueGeneratedNever();
            entity.Property(x => x.Code).HasMaxLength(32);
            entity.Property(x => x.Name).HasMaxLength(128);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.OwnerKind).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.SellerPartyId).HasColumnName("seller_party_id");
            entity.Ignore(x => x.DomainEvents);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => new { x.OwnerKind, x.SellerPartyId });
        });
        modelBuilder.Entity<StockPosition>(entity =>
        {
            entity.ToTable("stock_positions");
            entity.HasKey(x => x.StockItemId);
            entity.Property(x => x.StockItemId).ValueGeneratedNever();
            entity.Property(x => x.OnHand).HasColumnType("numeric(18,6)");
            entity.Property(x => x.Reserved).HasColumnType("numeric(18,6)");
            entity.Ignore(x => x.Available);
            entity.UseXminAsConcurrencyToken();
            entity.Ignore(x => x.DomainEvents);
            entity.HasIndex(x => new { x.OfferId, x.LocationId }).IsUnique();
        });
        modelBuilder.Entity<StockReservation>(entity =>
        {
            entity.ToTable("reservations");
            entity.HasKey(x => x.ReservationId);
            entity.Property(x => x.ReservationId).ValueGeneratedNever();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.ExternalReference).HasMaxLength(128);
            entity.Property(x => x.Purpose).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Quantity).HasColumnType("numeric(18,6)");
            entity.Property(x => x.IdempotencyKey).HasMaxLength(128);
            entity.HasIndex(x => x.IdempotencyKey).IsUnique().HasFilter("idempotency_key IS NOT NULL");
        });
        modelBuilder.Entity<ReturnRestockInboxRecord>(entity =>
        {
            entity.ToTable("return_restock_inbox");
            entity.HasKey(x => x.IdempotencyKey);
            entity.Property(x => x.IdempotencyKey).HasMaxLength(128);
            entity.HasIndex(x => x.ReservationId);
        });
        modelBuilder.Entity<ReservationConsumptionRecord>(entity =>
        {
            entity.ToTable("reservation_consumptions");
            entity.HasKey(x => x.ReservationId);
            entity.Property(x => x.ReservationId).ValueGeneratedNever();
            entity.Property(x => x.Quantity).HasColumnType("numeric(18,6)");
            entity.Property(x => x.ConsumerKey).HasMaxLength(128);
        });
        modelBuilder.Entity<HeldObligationReleaseRecord>(entity =>
        {
            entity.ToTable("held_obligation_releases");
            entity.HasKey(x => x.IdempotencyKey);
            entity.Property(x => x.IdempotencyKey).HasMaxLength(190);
            entity.Property(x => x.Purpose).HasMaxLength(64);
            entity.Property(x => x.RequestedQuantity).HasColumnType("numeric(18,6)");
            entity.Property(x => x.ReleasedQuantity).HasColumnType("numeric(18,6)");
            entity.Property(x => x.Outcome).HasMaxLength(32);
            entity.HasIndex(x => x.ReservationId);
        });
        modelBuilder.ApplyConfiguration(new PromotionCheckoutStockReceiptConfiguration());
        modelBuilder.ApplyConfiguration(new PromotionCheckoutStockHoldConfiguration());
        modelBuilder.ApplyConfiguration(new InventoryChangeFactConfiguration());
        modelBuilder.ApplyConfiguration(new OfferAllocationConfiguration());
        OutboxMessageMapping.Map(modelBuilder, Schema);
    }
}

/// <summary>
/// کارخانهٔ design-time مهاجرت Inventory.
/// </summary>
public sealed class InventoryDbContextFactory : IDesignTimeDbContextFactory<InventoryDbContext>
{
    /// <inheritdoc />
    public InventoryDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<InventoryDbContext>();
        ToobaNpgsql.ConfigureModuleContext(
            options,
            ToobaNpgsql.DesignTimeConnectionString(),
            InventoryDbContext.Schema,
            typeof(InventoryDbContext));
        return new InventoryDbContext(options.Options);
    }
}
