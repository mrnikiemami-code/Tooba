using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Read exact economic bundle owner proofs for a positive snapshot batch. No parent
/// price lookup: only the actual paid component quotes compiled by S12/S13 are economic inputs.</summary>
internal sealed class CampaignRewardEconomicBundleProofReader(IOfferBundleLookup bundles, ICatalogCheckoutLookup catalog)
{
    private sealed record Request(Guid Revision, BenefitInput Benefit, BundleRevisionKey Key,
        Guid? Seller, string Currency, QuantityRoundingMode Rounding);

    internal async Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>>> ReadAsync(
        PreparedCartEligibility prepared, IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots,
        RewardFactRead facts, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        var result = new Dictionary<Guid, Dictionary<Guid, CampaignRewardEconomicBundleProof>>();
        if (facts.Supply is not { PaidDemand: not null } supply) return Freeze(result);
        var requests = new List<Request>();
        foreach (var batch in prepared.Batches)
            foreach (var d in batch.Decisions)
            {
                if (!CampaignRewardSnapshotReader.IsRewardCandidate(d)
                    || !snapshots.TryGetValue(d.RevisionId, out var read)
                    || !facts.Candidates.TryGetValue(d.RevisionId, out var f)
                    || f.PaidMoneyBasis is not { } paid || f.CurrencyScale is not int scale
                    || f.RoundingMode is not { } rounding) continue;
                var terms = read.Terms;
                if (terms.Document.Currency != batch.Currency || terms.SellerPartyId != d.CampaignSellerId
                    || terms.RevisionId != d.RevisionId || terms.CampaignId != d.CampaignId
                    || terms.PromotionId != d.PromotionId || terms.PromotionVersionId != d.VersionId
                    || terms.RuleVersion != d.RuleVersion || terms.TermsFingerprint != d.TermsFingerprint
                    || paid.Currency.Code != batch.Currency || paid.Currency.Scale != scale) continue;
                foreach (var b in terms.Document.Benefits.Where(CampaignRewardEconomicBundlePolicy.Supports))
                    if (b.BundleCompositionMode == "fixed_all_of" && b.BundleId is Guid id && id != Guid.Empty
                        && b.BundleRevision is long rev && rev > 0)
                    {
                        budget.ChargeWork(1);
                        requests.Add(new(d.RevisionId, b, new(id, rev), terms.SellerPartyId, batch.Currency, rounding));
                    }
            }
        if (requests.Count == 0) return Freeze(result);
        var owners = new Dictionary<(string Currency, BundleRevisionKey Key), BundleSaleProof>();
        foreach (var partition in requests.GroupBy(r => r.Currency))
        {
            var byKey = partition.ToLookup(r => r.Key);
            if (prepared.OwnerRead?.BundleSession is { } session)
            {
                budget.ChargeProduct(byKey.Count, 3);
                foreach (var chunk in byKey.Select(g => g.Key).Chunk(60))
                {
                    token.ThrowIfCancellationRequested();
                    var proofs = await session.ReadSaleProofsAsync(chunk, partition.Key, token);
                    foreach (var key in chunk)
                        if (proofs.TryGetValue(key, out var proof) && proof is not null)
                        {
                            budget.ChargeWork(proof.Components?.Count ?? 0);
                            // Actual seller is the authoritative Catalog definition, not caller input.
                            var target = new BundleSaleProofTarget(key, proof.Definition.SellerPartyId);
                            if (byKey[key].Any(r => r.Seller is null || r.Seller == target.SellerPartyId)
                                && ValidOwnerProof(target, proof, partition.Key, prepared.Cart.Channel))
                                owners.Add((partition.Key, key), proof);
                        }
                }
                continue;
            }
            var targets = new List<BundleSaleProofTarget>();
            var discovered = new Dictionary<BundleRevisionKey, BundleDefinitionReference>();
            var find = new List<BundleRevisionKey>();
            foreach (var group in byKey)
            {
                var sellers = group.Select(r => r.Seller).Distinct().ToArray();
                // A single seller-owned context already supplies the expected owner;
                // the Catalog proof port itself resolves/validates the exact definition.
                if (sellers.Length == 1 && sellers[0] is Guid seller && seller != Guid.Empty)
                    targets.Add(new(group.Key, seller));
                else find.Add(group.Key);
            }
            budget.ChargeProduct(byKey.Count, 3);
            // Platform/contradictory contexts require actual definition owner; never choose
            // a seller from the request or a random paid line. No repeat per benefit.
            foreach (var chunk in find.Chunk(20))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var definitions = await bundles.FindBundlesBatchAsync(chunk, token);
                    foreach (var key in chunk)
                        if (definitions.TryGetValue(key, out var d) && ValidDefinition(key, d, partition.Key)
                            && byKey[key].Any(r => r.Seller is null || r.Seller == d.SellerPartyId))
                            {
                                targets.Add(new(key, d.SellerPartyId));
                                discovered.Add(key, d);
                            }
                }
                catch (ContractOperationException) { /* Exact missing proof stays blocked. */ }
                catch (TimeoutException) { /* No guessed owner. */ }
            }
            foreach (var chunk in targets.OrderBy(t => t.Key.BundleId).ThenBy(t => t.Key.BundleRevision).Chunk(60))
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    var proofs = await bundles.GetSaleProofBatchAsync(new(chunk, partition.Key, prepared.Cart.Channel), token);
                    foreach (var target in chunk)
                        if (proofs.TryGetValue(target.Key, out var proof) && proof is not null)
                        {
                            budget.ChargeWork(proof.Components?.Count ?? 0);
                            if (ValidOwnerProof(target, proof, partition.Key, prepared.Cart.Channel)
                                && (!discovered.TryGetValue(target.Key, out var definition)
                                    || definition.CompositionFingerprint == proof.Definition.CompositionFingerprint
                                    && definition.Components.SequenceEqual(proof.Definition.Components)))
                                owners.Add((partition.Key, target.Key), proof);
                        }
                }
                catch (ContractOperationException) { /* No synthetic readiness. */ }
                catch (TimeoutException) { /* Missing proof is fail-closed. */ }
            }
        }

        // Reuse exact quantity policies already gathered from the same paid/gift owner
        // read, and resolve only missing unique variants through Catalog in bounded batches.
        var variants = owners.Values.SelectMany(o => o.Components.Select(c => c.Identity!.CatalogVariantId)).Distinct().ToArray();
        budget.ChargeProduct(variants.Length, 2);
        var variantSet = variants.ToHashSet();
        var quantities = (supply.QuantityFacts ?? new Dictionary<Guid, CampaignRewardQuantityFact>())
            .Where(kv => variantSet.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
        var missing = variants.Where(v => !quantities.ContainsKey(v) && supply.ConflictedQuantities?.Contains(v) != true).ToArray();
        var quantityRows = prepared.OwnerRead is { } ownerRead
            ? await ownerRead.ReadQuantitiesAsync(catalog, missing, token)
            : await CampaignRewardSupplyReader.ReadBatchAsync(missing, catalog.GetEffectiveQuantityPoliciesForVariantIdsAsync, token);
        foreach (var (key, q) in quantityRows)
            if (q.ProductId != Guid.Empty)
                quantities.TryAdd(key, new(q.UnitOfMeasureId, q.DecimalPlaces, q.Step, q.RoundingMode));
        // Catalog's physical-specification authority, not a positive invented shipping weight.
        var physical = prepared.OwnerRead is { } index
            ? await index.ReadWeightsAsync(catalog, variants, token)
            : await CampaignRewardSupplyReader.ReadBatchAsync(variants, catalog.GetShippingWeightGramsByVariantIdsAsync, token);
        foreach (var r in requests)
        {
            token.ThrowIfCancellationRequested();
            if (!owners.TryGetValue((r.Currency, r.Key), out var owner)
                || r.Seller is Guid seller && seller != owner.Definition.SellerPartyId) continue;
            budget.ChargeWork(owner.Components.Count);
            var proof = BuildProofFromWeights(owner, prepared.Cart.Market, r.Currency, r.Rounding, quantities,
                physical, supply);
            if (proof is null) continue;
            if (!result.TryGetValue(r.Revision, out var byBenefit))
                result.Add(r.Revision, byBenefit = new());
            if (!byBenefit.TryAdd(r.Benefit.BenefitId, proof))
                byBenefit[r.Benefit.BenefitId] = proof with { Complete = false };
        }
        return Freeze(result);
    }

    internal static CampaignRewardEconomicBundleProof? BuildProof(BundleSaleProof proof, string market, string currency,
        QuantityRoundingMode rounding, IReadOnlyDictionary<Guid, CampaignRewardQuantityFact> quantities,
        IReadOnlyDictionary<Guid, CatalogPhysicalSpecificationFacts> physical, RewardSupplyRead supply) =>
        BuildProofFromWeights(proof, market, currency, rounding, quantities,
            physical.ToDictionary(p => p.Key, p => p.Value.WeightGrams), supply);

    private static CampaignRewardEconomicBundleProof? BuildProofFromWeights(BundleSaleProof proof, string market, string currency,
        QuantityRoundingMode rounding, IReadOnlyDictionary<Guid, CampaignRewardQuantityFact> quantities,
        IReadOnlyDictionary<Guid, long?> physical, RewardSupplyRead supply)
    {
        if (supply.PaidDemand is null
            || proof.Readiness.MaximumCompleteBundleUnits is < 0 or > CampaignRewardMath.MaximumMinor
            || proof.Readiness.MaximumCompleteBundleUnits != decimal.Truncate(proof.Readiness.MaximumCompleteBundleUnits))
            return null;
        var components = new List<CampaignRewardEconomicBundleComponent>();
        var demand = new Dictionary<Guid, decimal>();
        var facts = proof.Components.ToDictionary(c => c.OfferId);
        foreach (var c in proof.Definition.Components)
        {
            if (!facts.TryGetValue(c.OfferId, out var fact) || fact.Identity is not { } identity
                || fact.AvailableQuantity is not decimal available || available < 0
                || supply.ConflictedOffers?.Contains(c.OfferId) == true
                || supply.ConflictedQuantities?.Contains(identity.CatalogVariantId) == true
                || !quantities.TryGetValue(identity.CatalogVariantId, out var q) || q.RoundingMode != rounding
                || q.UnitOfMeasureId == Guid.Empty
                || !CampaignRewardMath.TryQuantity(c.Quantity, q.DecimalPlaces, q.Step, false, false, out _)
                || !physical.TryGetValue(identity.CatalogVariantId, out var weight) || weight is not > 0)
                return null;
            if (supply.OfferFacts is not null && supply.OfferFacts.TryGetValue(c.OfferId, out var paid)
                && (paid.SellerId != c.SellerPartyId || paid.VariantId != identity.CatalogVariantId || !paid.SaleCapable
                    || paid.AvailableQuantity is decimal known && known != available))
                return null;
            // A zero is meaningful only after the complete-cart demand map was proved.
            demand.Add(c.OfferId, supply.PaidDemand.GetValueOrDefault(c.OfferId));
            components.Add(new(c.OfferId, identity.CatalogVariantId, c.SellerPartyId, c.Quantity, q, available));
        }
        return new(new(proof.Definition.BundleId, proof.Definition.BundleRevision),
            proof.Definition.SellerPartyId, market, currency, proof.Definition.CompositionFingerprint,
            true, (long)proof.Readiness.MaximumCompleteBundleUnits, components.AsReadOnly(),
            new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, decimal>(demand));
    }

    private static bool ValidDefinition(BundleRevisionKey key, BundleDefinitionReference? d, string currency) =>
        d is not null && d.BundleId == key.BundleId && d.BundleRevision == key.BundleRevision
        && d.Currency == currency && d.SellerPartyId != Guid.Empty && d.IsPublishable && d.GateCode is null
        && d.CompositionMode == BundleCompositionMode.FixedAllOf && d.CompositionFingerprint is { Length: 64 }
        && d.CompositionFingerprint.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')
        && d.Components is { Count: > 0 }
        && d.Components.All(c => c is not null && c.OfferId != Guid.Empty && c.SellerPartyId == d.SellerPartyId && c.Quantity > 0)
        && d.Components.Select(c => c.OfferId).Distinct().Count() == d.Components.Count;

    internal static bool ValidOwnerProof(BundleSaleProofTarget target, BundleSaleProof? proof, string currency, SalesChannel channel)
    {
        if (proof is null || !ValidDefinition(target.Key, proof.Definition, currency)
            || proof.Definition.SellerPartyId != target.SellerPartyId
            || proof.Readiness is not { } ready || ready.Key != target.Key || !ready.SaleCapable
            || ready.CompositionFingerprint != proof.Definition.CompositionFingerprint
            || ready.MaximumCompleteBundleUnits < 0 || ready.Available != (ready.MaximumCompleteBundleUnits >= 1)
            || (ready.Available ? ready.ReasonCode is not null : ready.ReasonCode != OfferBundleContractReasons.BundleUnavailable)
            || proof.Components is null || proof.Components.Count != proof.Definition.Components.Count
            || proof.Components.Any(c => c is null)
            || proof.Components.Select(c => c.OfferId).Distinct().Count() != proof.Components.Count)
            return false;
        var byOffer = proof.Components.ToDictionary(c => c.OfferId);
        var fulfillment = new HashSet<(OfferFulfillmentResponsibility, Guid)>();
        foreach (var component in proof.Definition.Components)
        {
            if (!byOffer.TryGetValue(component.OfferId, out var f) || f.Identity is not { } i
                || i.OfferId != component.OfferId || i.CatalogVariantId == Guid.Empty || i.SellerPartyId != component.SellerPartyId
                || i.Channel != channel || i.Status != OfferStatus.Active
                || i.FulfillmentResponsibility is not { } responsibility || !Enum.IsDefined(responsibility)
                || i.FulfillmentShippingTypeId is not Guid type || type == Guid.Empty
                || f.Capability is not { Exists: true, SaleCapable: true } cap || cap.OfferId != component.OfferId
                || f.AvailableQuantity is null or < 0)
                return false;
            fulfillment.Add((responsibility, type));
        }
        // Same explicit owner/type, never infer from seller/channel/labels. This plus
        // actual Catalog physical specs is diagnostic evidence, not S15 delivery authority.
        return fulfillment.Count == 1;
    }

    private static IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>> Freeze(
        Dictionary<Guid, Dictionary<Guid, CampaignRewardEconomicBundleProof>> result) =>
        result.ToDictionary(kv => kv.Key, kv => (IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof>)kv.Value);
}
