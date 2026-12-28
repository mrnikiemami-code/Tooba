using System.Numerics;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Full economic identity. Different owner/price revisions or qualifiers never merge.</summary>
public sealed record CampaignRewardPaidGroupKey(Guid SellerId, Guid? OfferId, Guid? VariantId, Guid? ProductId,
    ScopedBundleKey? Bundle, string? CompositionFingerprint, CampaignRewardPriceFact Price,
    CampaignRewardQuantityFact? QuantityPolicy, int QuantityPrecision, long UnitMinor);

/// <summary>Paid line accounting, independent of gift/component demand.</summary>
public sealed record CampaignRewardPaidMoneyLine(Guid LineId, long ScaledQuantity,
    CampaignRewardFraction ExactMinor, long BaseMinor);

/// <summary>One economic group. Partial consumption is measured against its actual aggregate
/// basis and quantity, not against an invented rounded unit or a count of cart lines.</summary>
public sealed record CampaignRewardPaidMoneyGroup(CampaignRewardPaidGroupKey Key, long ScaledQuantity,
    CampaignRewardFraction ExactMinor, long BaseMinor, IReadOnlyList<CampaignRewardPaidMoneyLine> Lines, QuantityRoundingMode? OwnerBaseRounding = null)
{
    /// <summary>Computes the exact proportional basis for a consumed scaled quantity.</summary>
    public bool TryConsumed(long scaledQuantity, out CampaignRewardFraction basis) =>
        CampaignRewardMath.TryConsumed(BaseMinor, scaledQuantity, ScaledQuantity, out basis);
}

/// <summary>Tax-exclusive accounting basis for one candidate scope and currency.</summary>
public sealed record CampaignRewardPaidMoneyBasis(CampaignRewardCurrency Currency, long TotalMinor,
    IReadOnlyList<CampaignRewardPaidMoneyGroup> Groups);

/// <summary>Compile only facts already loaded by the S12/S13 owner readers. No re-quote, I/O,
/// normalization or new financial authority. Null ownerBaseRounding means an aggregate that
/// needs monetary quantization cannot be used until the owner supplies that policy.</summary>
public static class CampaignRewardPaidBasisCompiler
{
    private sealed record Line(Guid Id, long Quantity, CampaignRewardFraction Exact);

    /// <summary>Compiles loaded owner purchase facts into a verified tax-exclusive accounting basis.</summary>
    public static bool TryCompile(CampaignRewardCurrency currency, QuantityRoundingMode quantityMode,
        QuantityRoundingMode? ownerBaseRounding, DateTimeOffset at, IReadOnlyList<EligibilityPurchase> purchases,
        out CampaignRewardPaidMoneyBasis? basis, out string? blocker)
    {
        basis = null;
        blocker = "PAID_MONEY_BASIS_UNPROVED";
        if (!currency.IsValid || !Enum.IsDefined(quantityMode)
            || ownerBaseRounding is { } mode && !Enum.IsDefined(mode)) return false;

        var ids = new HashSet<Guid>();
        var priceKeys = new Dictionary<Guid, CampaignRewardPaidGroupKey>();
        var grouped = new Dictionary<CampaignRewardPaidGroupKey, List<Line>>();
        foreach (var purchase in purchases)
        {
            if (!purchase.HasValidIdentity || !ids.Add(purchase.LineId)
                || purchase.RewardFacts is not { } facts || facts.LineId != purchase.LineId
                || facts.Price is not { } price || price.PriceId == Guid.Empty
                || purchase.PriceId != price.PriceId || price.Currency != currency.Code
                || price.ValidFrom > at || price.ValidTo is { } end && at >= end
                || purchase.SalePrice is not decimal unit
                || purchase.MerchandiseAmount is not decimal raw
                || !CampaignRewardMoney.TryFromMajor(currency, unit, out var money))
                return false;

            int precision;
            CampaignRewardQuantityFact? policy;
            if (purchase.Bundle is not null)
            {
                if (!price.ImmutableAuthoredAmount || price.Authority != "BundleBase"
                    || price.AuthoredScale != currency.Scale || purchase.PriceCurrencyScale != currency.Scale
                    || price.MerchandisingCampaignId is not null || purchase.MerchandisingCampaignId is not null
                    || string.IsNullOrWhiteSpace(purchase.BundleCompositionFingerprint)
                    || facts.Offer is not null || facts.Quantity is not null
                    || facts.Components is not { Count: > 0 }) return false;
                precision = 0;
                policy = null;
            }
            else
            {
                if (price.ImmutableAuthoredAmount || string.IsNullOrWhiteSpace(price.OwnerVersion)
                    || price.AuthoredScale is { } authoredScale && authoredScale != currency.Scale
                    || price.MerchandisingCampaignId != purchase.MerchandisingCampaignId
                    || price.Authority != (purchase.MerchandisingCampaignId.HasValue ? "MerchandisingCampaign" : "Base")
                    || facts.Offer is not { } offer || !offer.SaleCapable || offer.OfferId != purchase.OfferId
                    || offer.VariantId != purchase.VariantId || offer.SellerId != purchase.SellerId
                    || facts.Quantity is not { } quantity || quantity.UnitOfMeasureId == Guid.Empty
                    || quantity.RoundingMode != quantityMode || facts.Components is { Count: > 0 }) return false;
                precision = quantity.DecimalPlaces;
                policy = quantity;
            }
            if (!CampaignRewardMath.TryQuantity(purchase.Quantity, precision, policy?.Step,
                    purchase.Bundle is not null, false, out var scaledQuantity)
                || !CampaignRewardMath.TryExtended(money.Minor, scaledQuantity, precision, out var exact)
                || !TryRawMinor(raw, currency.Scale, out var rawExact) || rawExact != exact)
                return false;

            var key = new CampaignRewardPaidGroupKey(purchase.SellerId, purchase.OfferId, purchase.VariantId,
                purchase.ProductId, purchase.Bundle, purchase.BundleCompositionFingerprint, price, policy,
                precision, money.Minor);
            // A single immutable PriceId/owner revision must not assert conflicting facts.
            if (priceKeys.TryGetValue(price.PriceId, out var existing) && existing != key) return false;
            priceKeys[price.PriceId] = key;
            if (!grouped.TryGetValue(key, out var lines)) grouped.Add(key, lines = []);
            lines.Add(new(purchase.LineId, scaledQuantity, exact));
        }

        var output = new List<CampaignRewardPaidMoneyGroup>(grouped.Count);
        long total = 0;
        foreach (var (key, lines) in grouped.OrderBy(g => g.Key.SellerId).ThenBy(g => g.Key.Price.PriceId))
        {
            long quantity = 0;
            foreach (var line in lines)
            {
                if (!CampaignRewardMath.TryAddMinor(quantity, line.Quantity, out var next)) return false;
                quantity = next;
            }
            if (!CampaignRewardMath.TryExtended(key.UnitMinor, quantity, key.QuantityPrecision, out var exact))
                return false;
            long amount;
            if (exact.Denominator == BigInteger.One)
            {
                if (exact.Numerator > CampaignRewardMath.MaximumMinor) return false;
                amount = (long)exact.Numerator;
            }
            else
            {
                if (!ownerBaseRounding.HasValue)
                {
                    blocker = "PAID_BASE_ROUNDING_UNPROVED";
                    return false;
                }
                if (!CampaignRewardMath.TryRoundOwnerBase(exact, ownerBaseRounding.Value, out amount)) return false;
            }
            if (!CampaignRewardMath.TryAddMinor(total, amount, out var nextTotal)) return false;

            var inputs = new List<CampaignRewardAllocationInput>(lines.Count);
            foreach (var line in lines)
            {
                // Ceiling is only a technical accounting capacity for distributing the already
                // established aggregate. It is not a second monetary quantization of the base.
                if (!CampaignRewardMath.TryRoundOwnerBase(line.Exact, QuantityRoundingMode.Ceiling, out var capacity)
                    || !CampaignRewardFraction.TryCreate(line.Quantity, 1, out var weight)) return false;
                inputs.Add(new(line.Id, capacity, weight));
            }
            if (!CampaignRewardAllocator.TryAllocate(amount, inputs, out var allocations)) return false;
            var amounts = allocations.ToDictionary(x => x.Id, x => x.Minor);
            var moneyLines = lines.OrderBy(x => x.Id)
                .Select(x => new CampaignRewardPaidMoneyLine(x.Id, x.Quantity, x.Exact, amounts[x.Id])).ToArray();
            output.Add(new(key, quantity, exact, amount, Array.AsReadOnly(moneyLines), ownerBaseRounding));
            total = nextTotal;
        }
        basis = new(currency, total, output.AsReadOnly());
        blocker = null;
        return true;
    }

    // Verify the owner-provided raw decimal extension exactly, including fractional minor units.
    // Decimal's internal 96-bit coefficient + exponent are lossless; no double/rounding.
    private static bool TryRawMinor(decimal major, int scale, out CampaignRewardFraction exact)
    {
        exact = default;
        if (major < 0 || scale is < 0 or > 4) return false;
        var bits = decimal.GetBits(major);
        var coefficient = (BigInteger)unchecked((uint)bits[0])
            | ((BigInteger)unchecked((uint)bits[1]) << 32)
            | ((BigInteger)unchecked((uint)bits[2]) << 64);
        int decimalScale = (bits[3] >> 16) & 0xff;
        return CampaignRewardFraction.TryCreate(coefficient * BigInteger.Pow(10, scale),
            BigInteger.Pow(10, decimalScale), out exact);
    }
}
