using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record RewardFactRead(IReadOnlyDictionary<Guid, CampaignRewardCandidateFacts> Candidates, RewardGiftRead? GiftRead = null,
    RewardPartnerRead? PartnerRead = null);

// Owner facts are request-local and intentionally not part of the immutable snapshot cache.
internal sealed class CampaignRewardFactsReader(ICurrencyReferenceReader currencies, ICatalogCheckoutLookup catalog,
    CampaignRewardGiftTermsReader giftTerms, CampaignRewardSupplyReader supplyReader,
    CampaignRewardPartnerReader partners)
{
    internal const long MaxWorkItems = 100_000;
    internal const string ResourceLimit = "EVALUATION_RESOURCE_LIMIT";

    internal async Task<RewardFactRead> ReadAsync(
        PreparedCartEligibility prepared, IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots, CancellationToken token)
    {
        if (snapshots.Count == 0) return new(new Dictionary<Guid, CampaignRewardCandidateFacts>());
        var candidates = prepared.Batches.SelectMany(b => b.Decisions.Where(d => d.Eligible == true
            && snapshots.ContainsKey(d.RevisionId))).ToArray();
        if (!WithinWorkBudget(candidates, snapshots))
        {
            // Do not arbitrarily grant or truncate a subset based on array order.
            return new(candidates.ToDictionary(d => d.RevisionId, _ => new CampaignRewardCandidateFacts(null, null, [],
                [ResourceLimit])));
        }

        IReadOnlyList<SystemCurrencyView> current = [];
        QuantityRoundingMode? rounding = null;
        try { current = await currencies.ListActiveAsync(token); }
        catch (ContractOperationException) { /* Unavailable registry cannot supply a default. */ }
        catch (TimeoutException) { /* Fail closed. */ }
        try
        {
            var mode = await catalog.GetGlobalRoundingModeAsync(token);
            if (Enum.IsDefined(mode)) rounding = mode;
        }
        catch (ContractOperationException) { /* Unavailable owner cannot supply a default. */ }
        catch (TimeoutException) { /* Fail closed. */ }
        var scales = current.GroupBy(c => c.Code, StringComparer.Ordinal)
            .Where(g => g.Count() == 1 && g.Single().DecimalPlaces is >= 0 and <= 4)
            .ToDictionary(g => g.Key, g => g.Single().DecimalPlaces, StringComparer.Ordinal);

        var giftRead = await giftTerms.ReadAsync(prepared, snapshots, token);
        var supply = await supplyReader.ReadAsync(prepared, giftRead, rounding, token);
        if (supply.ResourceLimit)
            return new(candidates.ToDictionary(d => d.RevisionId, _ => new CampaignRewardCandidateFacts(null, null, [],
                [ResourceLimit])));
        var partnerRead = await partners.ReadAsync(snapshots, token);
        var result = new Dictionary<Guid, CampaignRewardCandidateFacts>(candidates.Length);
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            var terms = snapshots[candidate.RevisionId].Terms;
            var gates = new HashSet<string>(StringComparer.Ordinal);
            var executionGates = new HashSet<string>(StringComparer.Ordinal);
            int? scale = scales.TryGetValue(terms.Document.Currency, out var configured)
                && configured == terms.CurrencyScale ? configured : null;
            if (!scale.HasValue) gates.Add("CURRENCY_SCALE_UNPROVED");
            if (!rounding.HasValue) gates.Add("ROUNDING_POLICY_UNPROVED");
            var lines = new List<CampaignRewardPaidLineFacts>(candidate.Purchases.Count);
            foreach (var line in candidate.Purchases)
            {
                if (line.RewardFacts is not { } facts || facts.LineId != line.LineId)
                {
                    gates.Add("PAID_LINE_OWNER_FACTS_UNPROVED");
                    continue;
                }
                if (line.Bundle is null && (facts.Quantity is not { } quantity
                    || quantity.UnitOfMeasureId == Guid.Empty || quantity.DecimalPlaces is < 0 or > 6
                    || quantity.Step is <= 0 || !Enum.IsDefined(quantity.RoundingMode)
                    || rounding != quantity.RoundingMode || facts.Offer is not { } offer
                    || offer.OfferId != line.OfferId || offer.SellerId != line.SellerId || offer.VariantId != line.VariantId
                    || !offer.SaleCapable))
                    gates.Add("PAID_QUANTITY_OR_IDENTITY_UNPROVED");
                if (line.Bundle is not null && (facts.Components is not { Count: > 0 }
                    || facts.Components.Any(c => c.Offer is null || !c.Offer.SaleCapable
                        || c.Offer.OfferId != c.OfferId || c.Offer.SellerId != line.SellerId || c.UnitsPerBundle <= 0)))
                    gates.Add("BUNDLE_COMPONENT_FACTS_UNPROVED");
                if (line.SalePrice is not decimal unit || unit < 0 || line.MerchandiseAmount is null || line.PriceId is null
                    || line.PriceId == Guid.Empty || !scale.HasValue || decimal.Round(unit, scale.Value) != unit
                    || facts.Price is not { } price || price.PriceId != line.PriceId || price.Currency != terms.Document.Currency
                    || price.ValidFrom > prepared.At || price.ValidTo is { } end && prepared.At >= end
                    || (line.Bundle is not null
                        ? !price.ImmutableAuthoredAmount || price.Authority != "BundleBase"
                            || price.AuthoredScale != scale || line.PriceCurrencyScale != scale
                        : price.ImmutableAuthoredAmount || string.IsNullOrWhiteSpace(price.OwnerVersion)
                            || price.MerchandisingCampaignId != line.MerchandisingCampaignId
                            || price.Authority != (line.MerchandisingCampaignId.HasValue ? "MerchandisingCampaign" : "Base")))
                    gates.Add("PAID_PRICE_UNPROVED");
                lines.Add(facts);
            }
            var gifts = giftRead.Gifts.GetValueOrDefault(candidate.RevisionId) ?? [];
            if (gifts.Count != terms.Gifts.Count) gates.Add("GIFT_SUPPLIER_OR_AGREEMENT_UNPROVED");
            var giftSupply = supply.Rows.GetValueOrDefault(candidate.RevisionId) ?? [];
            if (gifts.Count != giftSupply.Count || giftSupply.Any(s => s.Blocker is not null))
                gates.Add("GIFT_SUPPLY_FACTS_UNPROVED");
            if (terms.Gifts.Count > 0) executionGates.Add("GATE-GIFT-SUPPLY-VALUATION-CONTRACT");
            var requiredPartners = partnerRead.RequiredByRevision[candidate.RevisionId];
            var eligiblePartners = requiredPartners.Where(partnerRead.Eligible.Contains).Order().ToArray();
            if (eligiblePartners.Length != requiredPartners.Count) gates.Add("PARTNER_OWNER_FACTS_UNPROVED");
            if (requiredPartners.Count > 0) executionGates.Add("GATE-PARTNER-MASTER-REGISTRY");
            if (terms.Document.Benefits.Any(b => b.Family == "shipping_discount"))
                gates.Add("GATE-SHIPPING-QUOTE-SCOPE");
            result.Add(candidate.RevisionId, new(scale, rounding, lines.AsReadOnly(), gates.Order(StringComparer.Ordinal).ToArray(), gifts,
                giftSupply, gifts.Count > 0 ? supply.PaidDemand : null, executionGates.Order(StringComparer.Ordinal).ToArray(), eligiblePartners));
        }
        return new(result, giftRead, partnerRead);
    }

    internal async Task<IReadOnlySet<Guid>> VerifyAsync(PreparedCartEligibility prepared, RewardFactRead read,
        CancellationToken token)
    {
        var changed = read.GiftRead is null ? new HashSet<Guid>()
            : (await giftTerms.VerifyAsync(prepared, read.GiftRead, token)).ToHashSet();
        if (read.PartnerRead is not null) changed.UnionWith(await partners.VerifyAsync(read.PartnerRead, token));
        return changed;
    }

    internal static bool WithinWorkBudget(IReadOnlyCollection<EligibilityDecision> candidates,
        IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots)
    {
        long work = 0;
        foreach (var candidate in candidates)
        {
            var terms = snapshots[candidate.RevisionId].Terms;
            long relations = 0;
            foreach (var benefit in terms.Document.Benefits)
            {
                relations += 1L + benefit.GiftItems.Count + benefit.SetPriceTargets.Count
                    + benefit.CombinationItems.Count + benefit.ShippingMethods.Count + benefit.Caps.Count;
                foreach (var tier in benefit.Tiers)
                    relations += 1L + tier.Components.Count + tier.Gifts.Count + tier.Caps.Count;
            }
            var lines = candidate.Purchases.Count;
            if (relations > MaxWorkItems || lines > MaxWorkItems) return false;
            work += relations * Math.Max(1, lines);
            foreach (var line in candidate.Purchases) work += line.RewardFacts?.Components?.Count ?? 0;
            if (work > MaxWorkItems) return false;
        }
        return true;
    }
}
