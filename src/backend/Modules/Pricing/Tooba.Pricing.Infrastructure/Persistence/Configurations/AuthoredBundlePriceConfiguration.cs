using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Tooba.Pricing.Domain.Aggregates;

namespace Tooba.Pricing.Infrastructure.Persistence.Configurations;

/// <summary>Pricing-local mapping; bundle references never become Offer identifiers or foreign schema FKs.</summary>
public sealed class AuthoredBundlePriceConfiguration : IEntityTypeConfiguration<AuthoredBundlePrice>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuthoredBundlePrice> entity)
    {
        entity.ToTable("bundle_prices", table => table.HasCheckConstraint("ck_bundle_prices_shape",
            "bundle_revision >= 1 AND price_id <> '00000000-0000-0000-0000-000000000000'::uuid AND bundle_id <> '00000000-0000-0000-0000-000000000000'::uuid AND seller_party_id <> '00000000-0000-0000-0000-000000000000'::uuid AND actor_user_id <> '00000000-0000-0000-0000-000000000000'::uuid AND amount >= 0 AND currency_scale BETWEEN 0 AND 4 AND trunc(amount, currency_scale) = amount AND composition_fingerprint ~ '^[0-9a-f]{64}$' AND currency ~ '^[A-Z]{3}$' AND (valid_to IS NULL OR valid_to > valid_from) AND ((retired_at IS NULL AND retired_by IS NULL) OR (retired_at IS NOT NULL AND retired_by IS NOT NULL))"));
        entity.HasKey(x => x.PriceId);
        entity.Property(x => x.PriceId).ValueGeneratedNever();
        entity.Property(x => x.Market).HasMaxLength(16);
        entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(32);
        entity.Property(x => x.Currency).HasMaxLength(3);
        entity.Property(x => x.CompositionFingerprint).HasMaxLength(64);
        entity.Property(x => x.Amount).HasPrecision(19, 4);
        entity.HasIndex(x => new { x.BundleId, x.BundleRevision, x.SellerPartyId, x.Market, x.Channel, x.Currency, x.ValidFrom })
            .HasDatabaseName("ix_bundle_prices_exact_scope");
    }
}
