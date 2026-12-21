using Tooba.Offer.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql.EntityFrameworkCore.PostgreSQL;
using Tooba.Offer.Domain;

namespace Tooba.Offer.Infrastructure.Persistence.Configurations;

/// <summary>
/// Configures SellerOffer persistence.
/// </summary>
public sealed class SellerOfferConfiguration : IEntityTypeConfiguration<SellerOffer>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<SellerOffer> entity)
    {
        entity.ToTable("offers");
        entity.HasKey(x => x.OfferId);
        entity.Property(x => x.OfferId).ValueGeneratedNever();
        entity.Property(x => x.SellerSku).HasMaxLength(64);
        entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(32);
        entity.Property(x => x.ReturnPolicyChoice).HasMaxLength(32).HasDefaultValue("Default");
        entity.Property(x => x.CustomReturnWindowDays);
        entity.Property(x => x.MinimumOrderQuantity).HasColumnType("numeric(18,6)");
        entity.Property(x => x.MaximumOrderQuantity).HasColumnType("numeric(18,6)");
        // Explicit fulfillment assignment (TB-228): nullable by design — an unassigned legacy listing stays
        // unassigned and is never implicitly Seller/Platform. Only the stable id is copied, never a type code.
        entity.Property(x => x.FulfillmentResponsibility).HasConversion<string>().HasMaxLength(16);
        entity.Property(x => x.FulfillmentShippingTypeId);
        // TB-296: explicit shipping selection mode. Nullable so legacy rows read as Automatic and are never
        // silently rewritten by the migration.
        entity.Property(x => x.ShippingSelectionMode).HasConversion<string>().HasMaxLength(16);
        // TB-287: durable immutable creation-intent fingerprint; nullable so legacy rows stay unbackfilled.
        entity.Property(x => x.CreationIntentFingerprint).HasMaxLength(64);
        entity.Property(x => x.SaleCapable).HasDefaultValue(true);
        entity.Property(x => x.GiftCapable).HasDefaultValue(false);
        entity.UseXminAsConcurrencyToken();
        entity.Ignore(x => x.DomainEvents);
        entity.HasIndex(x => new { x.SellerPartyId, x.CatalogVariantId, x.Channel })
            .IsUnique()
            .HasFilter("status <> 'Archived'");
        entity.HasIndex(x => new { x.SellerPartyId, x.SellerSku })
            .IsUnique()
            .HasFilter("seller_sku IS NOT NULL");
    }
}
