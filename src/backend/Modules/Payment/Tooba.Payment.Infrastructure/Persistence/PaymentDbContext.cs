using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql.EntityFrameworkCore.PostgreSQL;
using Tooba.Persistence;
using Tooba.Payment.Domain.Aggregates;
using Tooba.Payment.Domain.ValueObjects;

namespace Tooba.Payment.Infrastructure.Persistence;

/// <summary>
/// DbContext مالک schema <c>payment</c>. سفارش و کارت را نگه نمی‌دارد.
/// </summary>
public sealed class PaymentDbContext : DbContext
{
    /// <summary>
    /// schema اختصاصی Payment.
    /// </summary>
    public const string Schema = "payment";

    /// <summary>
    /// DbContext را با گزینه‌های Host می‌سازد.
    /// </summary>
    public PaymentDbContext(DbContextOptions<PaymentDbContext> options)
        : base(options)
    {
    }

    /// <summary>
    /// پرداخت‌های مشتری.
    /// </summary>
    public DbSet<CustomerPayment> Payments => Set<CustomerPayment>();

    internal DbSet<PaymentV2InitiationRow> V2Initiations => Set<PaymentV2InitiationRow>();

    /// <summary>
    /// تلاش‌های درگاه.
    /// </summary>
    public DbSet<PaymentAttempt> Attempts => Set<PaymentAttempt>();

    /// <summary>
    /// تخصیص چندفروشنده.
    /// </summary>
    public DbSet<PaymentAllocation> Allocations => Set<PaymentAllocation>();

    /// <summary>
    /// دارایی‌های مدرک واریز متصل به پرداخت دستی.
    /// </summary>
    public DbSet<PaymentProofAsset> ProofAssets => Set<PaymentProofAsset>();

    /// <summary>override مهلت به‌ازای روش پرداخت.</summary>
    public DbSet<PaymentMethodHoldOverride> MethodHoldOverrides => Set<PaymentMethodHoldOverride>();

    /// <summary>مرجع مرکزی روش‌های پرداخت.</summary>
    public DbSet<PaymentMethod> Methods => Set<PaymentMethod>();

    /// <summary>نام‌های محلی‌شدهٔ روش‌های پرداخت.</summary>
    public DbSet<PaymentMethodTranslation> MethodTranslations => Set<PaymentMethodTranslation>();

    /// <summary>
    /// Outbox همین ماژول.
    /// </summary>
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    /// <summary>
    /// dedup webhook/callback ارائه‌دهنده.
    /// </summary>
    public DbSet<PaymentWebhookInboxRecord> WebhookInbox => Set<PaymentWebhookInboxRecord>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        PaymentV2InitiationMapping.Map(modelBuilder);
        modelBuilder.Entity<CustomerPayment>(entity =>
        {
            entity.ToTable("payments");
            // PostgreSQL assigns the durable method reference from the existing execution identity.
            // It is persistence metadata, not a replacement for the immutable ProviderCode snapshot.
            entity.Property<Guid>("PaymentMethodId").HasColumnName("payment_method_id")
                .ValueGeneratedOnAdd().Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
            entity.HasOne<PaymentMethod>().WithMany().HasForeignKey("PaymentMethodId")
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_payments_method_reference");
            entity.HasIndex("PaymentMethodId").HasDatabaseName("ix_payments_method_reference");
            entity.HasKey(x => x.PaymentId);
            entity.Property(x => x.PaymentId).ValueGeneratedNever();
            entity.Property(x => x.Currency).HasMaxLength(8);
            entity.Property(x => x.ProviderCode).HasMaxLength(64);
            entity.Property(x => x.IdempotencyKey).HasMaxLength(128);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.Amount).HasPrecision(19, 4);
            entity.Ignore(x => x.DomainEvents);
            entity.Ignore(x => x.Attempts);
            entity.Ignore(x => x.Allocations);
            entity.HasIndex(x => x.IdempotencyKey).IsUnique();
            entity.HasIndex(x => new { x.Status, x.UnpaidTimeoutAt });
            entity.HasMany<PaymentAttempt>().WithOne().HasForeignKey(x => x.PaymentId);
            entity.HasMany<PaymentAllocation>().WithOne().HasForeignKey(x => x.PaymentId);
        });
        modelBuilder.Entity<PaymentMethod>(entity =>
        {
            entity.ToTable("payment_methods");
            entity.HasKey(x => x.PaymentMethodId);
            entity.Property(x => x.PaymentMethodId).ValueGeneratedNever();
            entity.Property(x => x.Code).HasMaxLength(PaymentMethod.CodeMaxLength).IsRequired();
            entity.Property(x => x.Name).HasMaxLength(PaymentMethod.NameMaxLength).IsRequired();
            entity.Property(x => x.AccountingCode).HasMaxLength(PaymentMethod.AccountingCodeMaxLength);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => new { x.IsActive, x.SortOrder });
            entity.UseXminAsConcurrencyToken();
            entity.HasMany(x => x.Translations)
                .WithOne()
                .HasForeignKey(x => x.PaymentMethodId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(x => x.Translations).HasField("_translations").UsePropertyAccessMode(PropertyAccessMode.Field);
        });
        modelBuilder.Entity<PaymentMethodTranslation>(entity =>
        {
            entity.ToTable("payment_method_translations");
            entity.HasKey(x => x.TranslationId);
            entity.Property(x => x.TranslationId).ValueGeneratedNever();
            entity.Property(x => x.Name).HasMaxLength(PaymentMethodTranslation.NameMaxLength).IsRequired();
            entity.HasIndex(x => new { x.PaymentMethodId, x.LanguageId }).IsUnique();
        });
        modelBuilder.Entity<PaymentMethodHoldOverride>(entity =>
        {
            entity.ToTable("payment_method_hold_overrides");
            // PostgreSQL assigns the durable method reference from the existing execution identity.
            // It is persistence metadata, not a replacement for the immutable ProviderCode snapshot.
            entity.Property<Guid>("PaymentMethodId").HasColumnName("payment_method_id")
                .ValueGeneratedOnAdd().Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
            entity.HasOne<PaymentMethod>().WithMany().HasForeignKey("PaymentMethodId")
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_payment_method_hold_overrides_method_reference");
            entity.HasIndex("PaymentMethodId").HasDatabaseName("ix_payment_method_hold_overrides_method_reference");
            entity.HasKey(x => x.ProviderCode);
            entity.Property(x => x.ProviderCode).HasMaxLength(64);
        });
        modelBuilder.Entity<PaymentAttempt>(entity =>
        {
            entity.ToTable("attempts");
            // PostgreSQL assigns the durable method reference from the existing execution identity.
            // It is persistence metadata, not a replacement for the immutable ProviderCode snapshot.
            entity.Property<Guid>("PaymentMethodId").HasColumnName("payment_method_id")
                .ValueGeneratedOnAdd().Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
            entity.HasOne<PaymentMethod>().WithMany().HasForeignKey("PaymentMethodId")
                .OnDelete(DeleteBehavior.Restrict).HasConstraintName("fk_attempts_method_reference");
            entity.HasIndex("PaymentMethodId").HasDatabaseName("ix_attempts_method_reference");
            entity.HasKey(x => x.AttemptId);
            entity.Property(x => x.AttemptId).ValueGeneratedNever();
            entity.Property(x => x.ProviderCode).HasMaxLength(64);
            entity.Property(x => x.ProviderRequestReference).HasMaxLength(128);
            entity.Property(x => x.ProviderTransactionReference).HasMaxLength(128);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.CustomerTransferReference).HasMaxLength(64);
            entity.HasIndex(x => x.ProviderTransactionReference).IsUnique().HasFilter("provider_transaction_reference IS NOT NULL");
        });
        modelBuilder.Entity<PaymentProofAsset>(entity =>
        {
            entity.ToTable("proof_assets");
            entity.HasKey(x => x.ProofAssetRowId);
            entity.Property(x => x.ProofAssetRowId).ValueGeneratedNever();
            entity.HasIndex(x => x.MediaAssetId).IsUnique();
            entity.HasIndex(x => x.PaymentId);
        });
        modelBuilder.Entity<PaymentAllocation>(entity =>
        {
            entity.ToTable("allocations");
            entity.HasKey(x => x.AllocationId);
            entity.Property(x => x.AllocationId).ValueGeneratedNever();
            entity.Property(x => x.Currency).HasMaxLength(8);
            entity.Property(x => x.AllocatedAmount).HasPrecision(19, 4);
            entity.Property(x => x.TargetKind).HasConversion<string>().HasMaxLength(32);
            entity.HasIndex(x => new { x.PaymentId, x.TargetKind, x.SellerOrderId });
        });
        OutboxMessageMapping.Map(modelBuilder, Schema);
        modelBuilder.Entity<PaymentWebhookInboxRecord>(entity =>
        {
            entity.ToTable("webhook_inbox");
            entity.HasKey(x => x.InboxId);
            entity.Property(x => x.InboxId).ValueGeneratedNever();
            entity.Property(x => x.ProviderCode).HasMaxLength(64);
            entity.Property(x => x.ProviderEventId).HasMaxLength(128);
            entity.HasIndex(x => new { x.ProviderCode, x.ProviderEventId }).IsUnique();
        });
    }
}

/// <summary>
/// کارخانهٔ زمان طراحی مهاجرت.
/// </summary>
public sealed class PaymentDbContextFactory : IDesignTimeDbContextFactory<PaymentDbContext>
{
    /// <inheritdoc />
    public PaymentDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseNpgsql("Host=127.0.0.1;Database=tooba_design;Username=tooba;Password=dev-placeholder")
            .Options;
        return new PaymentDbContext(options);
    }
}


