using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Inventory.Contracts.Availability;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed record RewardSupplyRead(IReadOnlyDictionary<Guid, IReadOnlyList<CampaignRewardGiftSupply>> Rows,
    IReadOnlyDictionary<Guid, decimal>? PaidDemand, bool ResourceLimit = false);

// Collect the whole cart's paid demand exactly once. Stock read is only for actual gift demand;
// paid demand on those same identities is supplied separately for the later pure feasibility policy.
internal sealed class CampaignRewardSupplyReader(IOfferBundleLookup bundles, IOfferLookupGateway offers,
    IOfferGiftEligibilityLookup capabilities, IInventoryAvailabilityGateway inventory, ICatalogCheckoutLookup catalog)
{
    private sealed record GiftDemand(Guid RevisionId, CampaignRewardGiftCommitment Gift,
        string? Fingerprint, IReadOnlyList<BundleComponent>? Components);

    internal async Task<RewardSupplyRead> ReadAsync(PreparedCartEligibility prepared, RewardGiftRead gifts,
        QuantityRoundingMode? rounding, CancellationToken token)
    {
        var effective = gifts.Gifts.SelectMany(p => p.Value.Select(g => (Revision: p.Key, Gift: g.Effective))).ToArray();
        if (effective.Length == 0) return new(new Dictionary<Guid, IReadOnlyList<CampaignRewardGiftSupply>>(), null);
        var paid = new Dictionary<Guid, decimal>();
        var knownOffers = new Dictionary<Guid, CampaignRewardOfferFact>();
        var knownQuantities = new Dictionary<Guid, CampaignRewardQuantityFact>();
        var definitions = new Dictionary<BundleRevisionKey, BundleDefinitionReference>();
        var conflictedOffers = new HashSet<Guid>();
        var conflictedQuantities = new HashSet<Guid>();
        var conflictedBundles = new HashSet<BundleRevisionKey>();
        var paidLines = prepared.PaidPurchases;
        var paidComplete = paidLines is not null && paidLines.Values.Sum(p => (long)p.Count)
            == (long)prepared.Cart.Lines.Count + prepared.Cart.BundleLines.Count;
        long work = effective.Length;
        foreach (var partition in paidLines ?? new Dictionary<string, IReadOnlyList<EligibilityPurchase>>())
        {
            foreach (var line in partition.Value)
            {
                token.ThrowIfCancellationRequested();
                if (++work > CampaignRewardFactsReader.MaxWorkItems) return Limit();
                if (!line.HasValidIdentity || line.RewardFacts is not { } facts || facts.LineId != line.LineId)
                { paidComplete = false; continue; }
                try
                {
                    if (line.Bundle is not { } bundle)
                    {
                        if (facts.Offer is not { } offer || offer.OfferId != line.OfferId || offer.SellerId != line.SellerId
                            || offer.VariantId != line.VariantId || !offer.SaleCapable)
                        { paidComplete = false; continue; }
                        MergeOffer(offer);
                        if (facts.Quantity is { } q) MergeQuantity(offer.VariantId, q);
                        AddDemand(offer.OfferId, line.Quantity);
                    }
                    else
                    {
                        if (facts.Components is not { Count: > 0 } || line.BundleCompositionFingerprint is not { Length: 64 }
                            || facts.Components.Select(c => c.OfferId).Distinct().Count() != facts.Components.Count)
                        { paidComplete = false; continue; }
                        work += facts.Components.Count;
                        if (work > CampaignRewardFactsReader.MaxWorkItems) return Limit();
                        var components = new List<BundleComponent>();
                        foreach (var c in facts.Components)
                        {
                            if (c.Offer is not { } owner || owner.OfferId != c.OfferId || owner.SellerId != line.SellerId
                                || !owner.SaleCapable || c.UnitsPerBundle <= 0) { paidComplete = false; continue; }
                            MergeOffer(owner);
                            AddDemand(c.OfferId, checked(c.UnitsPerBundle * line.Quantity));
                            components.Add(new(c.OfferId, c.UnitsPerBundle, line.SellerId));
                        }
                        if (components.Count != facts.Components.Count) continue;
                        var key = new BundleRevisionKey(bundle.BundleId, bundle.BundleRevision);
                        // Exact already-validated owner definition carried by the S12 sale proof.
                        var definition = new BundleDefinitionReference(key.BundleId, key.BundleRevision,
                            BundleCompositionMode.FixedAllOf, line.SellerId, partition.Key,
                            line.BundleCompositionFingerprint, components, true);
                        if (definitions.TryGetValue(key, out var previous)
                            && (previous.SellerPartyId != definition.SellerPartyId || previous.Currency != definition.Currency
                                || previous.CompositionFingerprint != definition.CompositionFingerprint
                                || !previous.Components.SequenceEqual(components)))
                        { conflictedBundles.Add(key); definitions.Remove(key); }
                        else if (!conflictedBundles.Contains(key)) definitions.TryAdd(key, definition);
                    }
                }
                catch (OverflowException) { paidComplete = false; }
            }
        }
        // Gift-only bundles do not enter the paid sale-readiness policy.
        var missingBundles = effective.Where(e => e.Gift.RowKind == "bundle" && e.Gift.BundleId.HasValue
                && e.Gift.BundleRevision.HasValue).Select(e => new BundleRevisionKey(e.Gift.BundleId!.Value, e.Gift.BundleRevision!.Value))
            .Distinct().Where(k => !definitions.ContainsKey(k) && !conflictedBundles.Contains(k)).ToArray();
        foreach (var chunk in missingBundles.Chunk(20)) // Catalog owner uses 20-key definition batches.
        {
            try
            {
                var rows = await bundles.FindBundlesBatchAsync(chunk, token);
                foreach (var key in chunk)
                    if (rows.TryGetValue(key, out var row) && row.BundleId == key.BundleId && row.BundleRevision == key.BundleRevision)
                        definitions.TryAdd(key, row);
            }
            catch (ContractOperationException) { }
            catch (TimeoutException) { }
        }
        var demand = new List<GiftDemand>(effective.Length);
        foreach (var entry in effective)
        {
            var gift = entry.Gift;
            if (gift.RowKind == "offer")
                demand.Add(new(entry.Revision, gift, null, [new(gift.ReferenceOfferId, 1, gift.SupplierPartyId)]));
            else if (gift.RowKind == "bundle" && gift.BundleId is Guid id && gift.BundleRevision is long version
                && definitions.TryGetValue(new(id, version), out var definition) && ValidBundle(gift, definition))
                demand.Add(new(entry.Revision, gift, definition.CompositionFingerprint, definition.Components));
            else demand.Add(new(entry.Revision, gift, null, null));
            work += demand[^1].Components?.Count ?? 0;
            if (work > CampaignRewardFactsReader.MaxWorkItems) return Limit();
        }
        var keys = demand.Where(d => d.Components is not null).SelectMany(d => d.Components!)
            .Select(c => c.OfferId).Distinct().ToArray();
        var missing = keys.Where(id => !knownOffers.ContainsKey(id) && !conflictedOffers.Contains(id)).ToArray();
        var identities = await ReadBatchAsync(missing, offers.FindOffersBatchAsync, token);
        var caps = await ReadBatchAsync(missing, capabilities.GetOfferGiftEligibilityBatchAsync, token);
        foreach (var id in missing)
            if (identities.TryGetValue(id, out var identity) && identity.OfferId == id && identity.CatalogVariantId != Guid.Empty
                && identity.SellerPartyId != Guid.Empty && identity.Channel == prepared.Cart.Channel && identity.Status == OfferStatus.Active
                && caps.TryGetValue(id, out var cap) && cap.OfferId == id && cap.Exists)
                MergeOffer(new(id, identity.CatalogVariantId, identity.SellerPartyId, cap.SaleCapable,
                    cap.GiftCapable && cap.EligibleForGift, null));
        var needStock = keys.Where(id => knownOffers.TryGetValue(id, out var fact) && fact.AvailableQuantity is null).ToArray();
        var stock = await ReadBatchAsync(needStock, inventory.GetAvailabilityBatchAsync, token);
        foreach (var id in needStock)
            if (stock.TryGetValue(id, out var actual) && actual.OfferId == id && actual.Available >= 0
                && actual.CatalogVariantId == knownOffers[id].VariantId)
                knownOffers[id] = knownOffers[id] with { AvailableQuantity = actual.Available };
        var variants = keys.Where(knownOffers.ContainsKey).Select(id => knownOffers[id].VariantId).Distinct()
            .Where(id => !knownQuantities.ContainsKey(id) && !conflictedQuantities.Contains(id)).ToArray();
        var policies = await ReadBatchAsync(variants, catalog.GetEffectiveQuantityPoliciesForVariantIdsAsync, token);
        foreach (var pair in policies)
            if (pair.Value.ProductId != Guid.Empty) MergeQuantity(pair.Key, new(pair.Value.UnitOfMeasureId,
                pair.Value.DecimalPlaces, pair.Value.Step, pair.Value.RoundingMode));
        var rowsByRevision = demand.Select(d =>
        {
            var list = new List<CampaignRewardSupplyComponent>();
            if (d.Components is not null)
                foreach (var c in d.Components)
                {
                    if (!knownOffers.TryGetValue(c.OfferId, out var offer) || offer.SellerId != d.Gift.SupplierPartyId
                        || !offer.GiftEligible || offer.AvailableQuantity is null
                        || !knownQuantities.TryGetValue(offer.VariantId, out var q) || !ValidQuantity(q, c.Quantity, d.Gift, rounding))
                        continue;
                    list.Add(new(offer, c.Quantity, q));
                }
            var valid = paidComplete && d.Components is { Count: > 0 } && list.Count == d.Components.Count;
            return (d.RevisionId, Row: new CampaignRewardGiftSupply(d.Gift.CommitmentId, d.Fingerprint,
                list.AsReadOnly(), valid ? null : "GIFT_SUPPLY_FACTS_UNPROVED"));
        }).GroupBy(x => x.RevisionId).ToDictionary(g => g.Key,
            g => (IReadOnlyList<CampaignRewardGiftSupply>)g.Select(x => x.Row).ToArray());
        return new(rowsByRevision, paidComplete ? new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, decimal>(paid) : null);

        void AddDemand(Guid id, decimal quantity) => paid[id] = checked(paid.GetValueOrDefault(id) + quantity);
        void MergeOffer(CampaignRewardOfferFact fact)
        {
            if (conflictedOffers.Contains(fact.OfferId)) return;
            if (knownOffers.TryGetValue(fact.OfferId, out var existing))
            {
                if (existing.VariantId != fact.VariantId || existing.SellerId != fact.SellerId
                    || existing.SaleCapable != fact.SaleCapable || existing.GiftEligible != fact.GiftEligible
                    || existing.AvailableQuantity.HasValue && fact.AvailableQuantity.HasValue
                        && existing.AvailableQuantity != fact.AvailableQuantity)
                { conflictedOffers.Add(fact.OfferId); knownOffers.Remove(fact.OfferId); return; }
                fact = fact with { AvailableQuantity = fact.AvailableQuantity ?? existing.AvailableQuantity };
            }
            knownOffers[fact.OfferId] = fact;
        }
        void MergeQuantity(Guid variant, CampaignRewardQuantityFact fact)
        {
            if (conflictedQuantities.Contains(variant)) return;
            if (knownQuantities.TryGetValue(variant, out var existing) && existing != fact)
            { conflictedQuantities.Add(variant); knownQuantities.Remove(variant); return; }
            knownQuantities[variant] = fact;
        }
    }

    private static RewardSupplyRead Limit() => new(new Dictionary<Guid, IReadOnlyList<CampaignRewardGiftSupply>>(), null, true);

    private static bool ValidBundle(CampaignRewardGiftCommitment gift, BundleDefinitionReference definition) =>
        definition.SellerPartyId == gift.SupplierPartyId && definition.Currency == gift.Currency
        && definition.BundleId == gift.BundleId && definition.BundleRevision == gift.BundleRevision
        && definition.CompositionMode == BundleCompositionMode.FixedAllOf && definition.IsPublishable && definition.GateCode is null
        && definition.CompositionFingerprint is { Length: 64 } && gift.Quantity == decimal.Truncate(gift.Quantity)
        && definition.Components is { Count: > 0 } && definition.Components.All(c => c.OfferId != Guid.Empty
            && c.SellerPartyId == gift.SupplierPartyId && c.Quantity > 0)
        && definition.Components.Select(c => c.OfferId).Distinct().Count() == definition.Components.Count;

    private static bool ValidQuantity(CampaignRewardQuantityFact q, decimal units, CampaignRewardGiftCommitment gift,
        QuantityRoundingMode? rounding)
    {
        if (q.UnitOfMeasureId == Guid.Empty || q.DecimalPlaces is < 0 or > 6 || q.Step is <= 0
            || rounding != q.RoundingMode || units <= 0 || gift.Quantity <= 0) return false;
        try
        {
            bool Exact(decimal value) => value == decimal.Round(value, q.DecimalPlaces)
                && (q.Step is null || value % q.Step.Value == 0);
            return (gift.RowKind != "bundle" || Exact(units)) && Exact(checked(units * gift.Quantity));
        }
        catch (OverflowException) { return false; }
    }

    internal static async Task<Dictionary<Guid, T>> ReadBatchAsync<T>(IReadOnlyCollection<Guid> keys,
        Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyDictionary<Guid, T>>> reader, CancellationToken token)
    {
        var output = new Dictionary<Guid, T>();
        foreach (var chunk in keys.Chunk(200))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var map = await reader(chunk, token);
                foreach (var id in chunk)
                    if (map.TryGetValue(id, out var value) && value is not null) output.Add(id, value);
            }
            catch (ContractOperationException) { /* Unknown owner fact, never default. */ }
            catch (TimeoutException) { }
        }
        return output;
    }
}
