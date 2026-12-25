using System.Security.Cryptography;
using System.Text;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Offer-owner and Pricing-owner facts, in exact campaign-currency minor units.</summary>
public sealed record ScopedPriceOfferFact(Guid OfferId, Guid SellerId, long BasePriceMinor, string Currency);

/// <summary>An immutable bundle scope identity; a reference Offer is never its identity.</summary>
public sealed record ScopedBundleKey(Guid BundleId, long BundleRevision);

/// <summary>Independently proved Offer/Inventory readiness and Pricing-owned whole bundle price.</summary>
public sealed record ScopedPriceBundleFact(ScopedBundleKey Key, Guid SellerId, long BasePriceMinor,
    string Currency, Guid PriceId, string CompositionFingerprint);

/// <summary>Exact matrix admission. The browser cannot supply authoritative membership or price facts.</summary>
public static class CampaignScopedPriceMatrix
{
    /// <summary>Maximum complete scope targets.</summary>
    public const int MaximumOffers = 60;
    /// <summary>Exact integer limit of the existing frontend minor-unit wire.</summary>
    public const long MaximumSafeMinor = 9007199254740991L;

    /// <summary>Convert authored currency amount once using the Pricing-owned configured scale; never round.</summary>
    public static bool TryToMinor(decimal amount, int decimalPlaces, out long minor)
    {
        minor = 0;
        if (decimalPlaces is < 0 or > 4 || amount < 0) return false;
        decimal factor = 1;
        for (var i = 0; i < decimalPlaces; i++) factor *= 10;
        if (amount > long.MaxValue / factor) return false;
        var scaled = amount * factor;
        if (scaled != decimal.Truncate(scaled) || scaled > long.MaxValue) return false;
        minor = (long)scaled;
        return minor / factor == amount;
    }

    /// <summary>Require exactly the complete eligible set, positive prices strictly below the actual current Offer prices,
    /// and a stable server-derived binding to the authoritative scope keys (not client state or row order).</summary>
    public static string RequireExactTargets(bool complete, IReadOnlyList<ScopedPriceOfferFact> facts,
        IReadOnlyList<SetPriceTargetInput> targets, string? market, string currency, Guid? ownerSellerId)
    {
        if (!complete || market is null || market.Length is < 1 or > 16 || market.Trim() != market
            || currency is not { Length: 3 } || currency.Any(ch => ch is < 'A' or > 'Z')
            || ownerSellerId == Guid.Empty || facts.Count is < 1 or > MaximumOffers || targets.Count != facts.Count
            || facts.Any(x => x is null || x.OfferId == Guid.Empty || x.SellerId == Guid.Empty
                || x.Currency != currency || x.BasePriceMinor < 0 || ownerSellerId is { } owner && x.SellerId != owner)
            || facts.Select(x => x.OfferId).Distinct().Count() != facts.Count
            || targets.Any(x => x is null || x.TargetId == Guid.Empty || x.OfferId == Guid.Empty
                || x.Currency != currency || x.SpecialPriceMinor is <= 0 or > MaximumSafeMinor)
            || targets.Select(x => x.TargetId).Distinct().Count() != targets.Count
            || targets.Select(x => x.OfferId).Distinct().Count() != targets.Count) throw Invalid();

        var byOffer = facts.ToDictionary(x => x.OfferId);
        foreach (var target in targets)
            if (!byOffer.TryGetValue(target.OfferId, out var fact) || target.SpecialPriceMinor >= fact.BasePriceMinor)
                throw Invalid();

        var canonical = new StringBuilder("scoped-price-v1|").Append(market.Length).Append(':').Append(market)
            .Append('|').Append(currency).Append('|').Append(ownerSellerId?.ToString("D") ?? "-");
        foreach (var row in facts.OrderBy(x => x.OfferId))
            canonical.Append('|').Append(row.OfferId.ToString("D")).Append(':').Append(row.SellerId.ToString("D"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()))).ToLowerInvariant();
    }

    /// <summary>Keep historic explicit targets distinct; only a single unit SetPrice may carry an Items matrix.</summary>
    public static void RequireShape(BenefitInput benefit, bool requireBinding)
    {
        if (benefit.SetPriceScopeMode is null)
        {
            if (benefit.SetPriceScopeBinding is not null) throw Invalid();
            return;
        }
        if (benefit.SetPriceScopeMode != "items" || benefit.Form != "single" || benefit.Family != "set_price"
            || benefit.SetPriceVariant != "unit" || benefit.SetPriceTargets is not { Count: >= 1 and <= MaximumOffers })
            throw Invalid();
        if (benefit.SetPriceScopeBinding is null)
        {
            if (requireBinding) throw Invalid();
        }
        else if (benefit.SetPriceScopeBinding.Length != 64
            || benefit.SetPriceScopeBinding.Any(ch => ch is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
            throw Invalid();
    }

    private static ContractOperationException Invalid() => new(PromotionErrorCodes.CampaignValidation);
}
