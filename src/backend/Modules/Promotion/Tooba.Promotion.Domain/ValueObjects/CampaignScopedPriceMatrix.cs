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

/// <summary>Identity-only owner facts for recomputing a frozen matrix binding without today's price.</summary>
public sealed record ScopedPriceOfferIdentity(Guid OfferId, Guid SellerId);

/// <summary>Exact immutable bundle revision, seller and composition binding.</summary>
public sealed record ScopedPriceBundleIdentity(ScopedBundleKey Key, Guid SellerId, string CompositionFingerprint);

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

    /// <summary>Legacy null kind is an Offer. A bundle is only an exact revision, never a reference Offer.</summary>
    public static bool HasValidTargetKey(SetPriceTargetInput t) =>
        t.TargetKind is null or "offer"
            ? t.OfferId is { } offer && offer != Guid.Empty && t.BundleId is null && t.BundleRevision is null
            : t.TargetKind == "bundle" && t.OfferId is null && t.BundleId is { } bundle
                && bundle != Guid.Empty && t.BundleRevision is > 0;

    /// <summary>Canonical target identity independent of row order and revision-owned row id.</summary>
    public static (string Kind, Guid Id, long Revision) TargetKey(SetPriceTargetInput t) =>
        t.TargetKind == "bundle" ? ("bundle", t.BundleId.GetValueOrDefault(), t.BundleRevision.GetValueOrDefault())
            : ("offer", t.OfferId.GetValueOrDefault(), 0);

    /// <summary>Require the complete eligible set and a positive price below its authoritative current
    /// whole-item price. Legacy Offer-only binding bytes remain unchanged.</summary>
    public static string RequireExactTargets(bool complete, IReadOnlyList<ScopedPriceOfferFact> facts,
        IReadOnlyList<SetPriceTargetInput> targets, string? market, string currency, Guid? ownerSellerId,
        IReadOnlyList<ScopedPriceBundleFact>? bundleFacts = null)
    {
        var bundles = bundleFacts ?? [];
        var count = facts.Count + bundles.Count;
        if (!complete || market is null || market.Length is < 1 or > 16 || market.Trim() != market
            || currency is not { Length: 3 } || currency.Any(ch => ch is < 'A' or > 'Z')
            || ownerSellerId == Guid.Empty || count is < 1 or > MaximumOffers || targets.Count != count
            || facts.Any(x => x is null || x.OfferId == Guid.Empty || x.SellerId == Guid.Empty
                || x.Currency != currency || x.BasePriceMinor < 0 || ownerSellerId is { } owner && x.SellerId != owner)
            || facts.Select(x => x.OfferId).Distinct().Count() != facts.Count
            || bundles.Any(x => x is null || x.Key is null || x.Key.BundleId == Guid.Empty || x.Key.BundleRevision < 1
                || x.PriceId == Guid.Empty || x.SellerId == Guid.Empty || x.Currency != currency
                || x.BasePriceMinor is <= 0 or > MaximumSafeMinor || ownerSellerId is { } owner && x.SellerId != owner
                || x.CompositionFingerprint is not { Length: 64 }
                || x.CompositionFingerprint.Any(ch => ch is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
            || bundles.Select(x => x.Key).Distinct().Count() != bundles.Count
            || targets.Any(x => x is null || x.TargetId == Guid.Empty || !HasValidTargetKey(x)
                || x.Currency != currency || x.SpecialPriceMinor is <= 0 or > MaximumSafeMinor)
            || targets.Select(x => x.TargetId).Distinct().Count() != targets.Count
            || targets.Select(TargetKey).Distinct().Count() != targets.Count) throw Invalid();

        var byOffer = facts.ToDictionary(x => x.OfferId);
        var byBundle = bundles.ToDictionary(x => x.Key);
        foreach (var target in targets)
        {
            if (target.TargetKind == "bundle")
            {
                var key = new ScopedBundleKey(target.BundleId!.Value, target.BundleRevision!.Value);
                if (!byBundle.TryGetValue(key, out var bundle) || target.SpecialPriceMinor >= bundle.BasePriceMinor)
                    throw Invalid();
            }
            else if (!byOffer.TryGetValue(target.OfferId!.Value, out var offer) || target.SpecialPriceMinor >= offer.BasePriceMinor)
                throw Invalid();
        }

        return RequireIdentityBinding(complete,
            facts.Select(x => new ScopedPriceOfferIdentity(x.OfferId, x.SellerId)).ToArray(),
            targets, market, currency, ownerSellerId,
            bundles.Select(x => new ScopedPriceBundleIdentity(x.Key, x.SellerId, x.CompositionFingerprint)).ToArray());
    }

    /// <summary>Recompute the exact owner/membership/composition binding only. In runtime the
    /// current paid quote can be lower than the special price; that is NoAward, not invalid
    /// frozen membership. The caller must provide owner-proved identities for ALL persisted
    /// targets, not a sample, current cart subset, or newly expanded dynamic selector.</summary>
    public static string RequireIdentityBinding(bool complete, IReadOnlyList<ScopedPriceOfferIdentity> facts,
        IReadOnlyList<SetPriceTargetInput> targets, string? market, string currency, Guid? ownerSellerId,
        IReadOnlyList<ScopedPriceBundleIdentity>? bundleFacts = null)
    {
        var bundles = bundleFacts ?? [];
        var count = facts.Count + bundles.Count;
        if (!complete || market is null || market.Length is < 1 or > 16 || market.Trim() != market
            || currency is not { Length: 3 } || currency.Any(ch => ch is < 'A' or > 'Z')
            || ownerSellerId == Guid.Empty || count is < 1 or > MaximumOffers || targets.Count != count
            || facts.Any(x => x is null || x.OfferId == Guid.Empty || x.SellerId == Guid.Empty
                || ownerSellerId is { } owner && x.SellerId != owner)
            || facts.Select(x => x.OfferId).Distinct().Count() != facts.Count
            || bundles.Any(x => x is null || x.Key is null || x.Key.BundleId == Guid.Empty || x.Key.BundleRevision < 1
                || x.SellerId == Guid.Empty || ownerSellerId is { } owner && x.SellerId != owner
                || x.CompositionFingerprint is not { Length: 64 }
                || x.CompositionFingerprint.Any(ch => ch is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
            || bundles.Select(x => x.Key).Distinct().Count() != bundles.Count
            || targets.Any(x => x is null || x.TargetId == Guid.Empty || !HasValidTargetKey(x)
                || x.Currency != currency || x.SpecialPriceMinor is <= 0 or > MaximumSafeMinor)
            || targets.Select(x => x.TargetId).Distinct().Count() != targets.Count
            || targets.Select(TargetKey).Distinct().Count() != targets.Count) throw Invalid();

        var keys = facts.Select(x => ("offer", x.OfferId, 0L))
            .Concat(bundles.Select(x => ("bundle", x.Key.BundleId, x.Key.BundleRevision))).ToHashSet();
        if (!keys.SetEquals(targets.Select(TargetKey))) throw Invalid();

        // v1 must remain byte-for-byte identical for every historical Offer-only matrix.
        var canonical = new StringBuilder(bundles.Count == 0 ? "scoped-price-v1|" : "scoped-price-v2|")
            .Append(market.Length).Append(':').Append(market)
            .Append('|').Append(currency).Append('|').Append(ownerSellerId?.ToString("D") ?? "-");
        foreach (var row in facts.OrderBy(x => x.OfferId))
        {
            if (bundles.Count > 0) canonical.Append("|offer:");
            else canonical.Append('|');
            canonical.Append(row.OfferId.ToString("D")).Append(':').Append(row.SellerId.ToString("D"));
        }
        foreach (var row in bundles.OrderBy(x => x.Key.BundleId).ThenBy(x => x.Key.BundleRevision))
            canonical.Append("|bundle:").Append(row.Key.BundleId.ToString("D")).Append(':')
                .Append(row.Key.BundleRevision.ToString(System.Globalization.CultureInfo.InvariantCulture)).Append(':')
                .Append(row.SellerId.ToString("D")).Append(':').Append(row.CompositionFingerprint);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()))).ToLowerInvariant();
    }

    /// <summary>Verify a confirmed Items matrix against the exact owner-resolved target identities.
    /// Historic unbound explicit matrices remain non-executable; no implicit reinterpretation.</summary>
    public static bool VerifyFrozenBinding(BenefitInput benefit, bool complete,
        IReadOnlyList<ScopedPriceOfferIdentity> offers, IReadOnlyList<ScopedPriceBundleIdentity> bundles,
        string? market, string currency, Guid? ownerSellerId)
    {
        if (benefit.SetPriceScopeMode != "items") return false;
        try
        {
            RequireShape(benefit, requireBinding: true);
            return benefit.SetPriceScopeBinding == RequireIdentityBinding(complete, offers,
                benefit.SetPriceTargets, market, currency, ownerSellerId, bundles);
        }
        catch (ContractOperationException) { return false; }
    }

    /// <summary>Keep historic explicit targets distinct; only a single unit SetPrice may carry an Items matrix.</summary>
    public static void RequireShape(BenefitInput benefit, bool requireBinding)
    {
        if (benefit.SetPriceScopeMode is null)
        {
            if (benefit.SetPriceScopeBinding is not null || benefit.SetPriceTargets?.Any(x => x?.TargetKind == "bundle") == true)
                throw Invalid();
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
