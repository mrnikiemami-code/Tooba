using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Request-local proof of the exact persisted unit SetPrice identities. Only missing
/// frozen keys are resolved at owner ports; no selector expansion, payment or stock mutation.</summary>
internal sealed class CampaignRewardSetPriceProofReader(IOfferLookupGateway offers,
    IOfferGiftEligibilityLookup capabilities, IOfferBundleLookup bundles)
{
    private sealed record Request(Guid RevisionId, BenefitInput Benefit, string Currency, int Scale,
        Guid? Seller, CampaignRewardPaidMoneyBasis Paid);

    internal async Task<IReadOnlyDictionary<Guid, IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof>>> ReadAsync(
        PreparedCartEligibility prepared, IReadOnlyDictionary<Guid, RewardSnapshotRead> snapshots,
        IReadOnlyDictionary<Guid, CampaignRewardCandidateFacts> facts, CampaignRewardWorkBudget budget,
        CancellationToken token)
    {
        var requests = new List<Request>();
        foreach (var batch in prepared.Batches)
            foreach (var d in batch.Decisions)
            {
                if (!CampaignRewardSnapshotReader.IsRewardCandidate(d)
                    || !snapshots.TryGetValue(d.RevisionId, out var read)
                    || !facts.TryGetValue(d.RevisionId, out var ownerFacts)
                    || ownerFacts.PaidMoneyBasis is not { } paid || ownerFacts.CurrencyScale is not int scale) continue;
                var terms = read.Terms;
                if (terms.Document.Currency != batch.Currency || terms.SellerPartyId != d.CampaignSellerId
                    || terms.RevisionId != d.RevisionId || terms.CampaignId != d.CampaignId
                    || terms.PromotionId != d.PromotionId || terms.PromotionVersionId != d.VersionId
                    || terms.RuleVersion != d.RuleVersion || terms.TermsFingerprint != d.TermsFingerprint
                    || paid.Currency.Code != batch.Currency || paid.Currency.Scale != scale) continue;
                foreach (var benefit in terms.Document.Benefits.Where(CampaignRewardSetPriceScopedPolicy.Supports))
                {
                    if (benefit.SetPriceScopeMode != "items" || benefit.SetPriceScopeBinding is null
                        || benefit.SetPriceTargets is not { Count: >= 1 and <= CampaignScopedPriceMatrix.MaximumOffers }
                        || benefit.SetPriceTargets.Any(t => t is null || !CampaignScopedPriceMatrix.HasValidTargetKey(t))) continue;
                    budget.ChargeWork(benefit.SetPriceTargets.Count);
                    requests.Add(new(d.RevisionId, benefit, batch.Currency, scale, terms.SellerPartyId, paid));
                }
            }

        var result = new Dictionary<Guid, Dictionary<Guid, CampaignRewardSetPriceMatrixProof>>();
        foreach (var partition in requests.GroupBy(r => (r.Currency, r.Scale)))
        {
            token.ThrowIfCancellationRequested();
            var currency = partition.Key.Currency;
            var targets = partition.SelectMany(r => r.Benefit.SetPriceTargets).ToArray();
            var offerKeys = targets.Where(t => t.TargetKind != "bundle").Select(t => t.OfferId!.Value)
                .Distinct().Order().ToArray();
            var bundleKeys = targets.Where(t => t.TargetKind == "bundle")
                .Select(t => new ScopedBundleKey(t.BundleId!.Value, t.BundleRevision!.Value)).Distinct()
                .OrderBy(k => k.BundleId).ThenBy(k => k.BundleRevision).ToArray();
            budget.ChargeWork((long)offerKeys.Length + bundleKeys.Length);
            var offerSet = offerKeys.ToHashSet();
            var bundleSet = bundleKeys.ToHashSet();
            // These bases are compiled from the same authoritative S12 cart partition;
            // no additional owner query for an already-proved paid identity/context.
            var paidKeys = partition.GroupBy(r => r.RevisionId).Select(g => g.First().Paid)
                .SelectMany(b => b.Groups).Select(g => g.Key).ToArray();
            var paidOffers = paidKeys.Where(k => k.OfferId is Guid offer && offerSet.Contains(offer)
                && k.Bundle is null)
                .Select(k => new ScopedPriceOfferIdentity(k.OfferId!.Value, k.SellerId))
                .GroupBy(k => k.OfferId).ToDictionary(g => g.Key, g => g.Distinct().ToArray());
            var paidBundles = paidKeys.Where(k => k.Bundle is not null && bundleSet.Contains(k.Bundle))
                .Select(k => new ScopedPriceBundleIdentity(k.Bundle!, k.SellerId, k.CompositionFingerprint!))
                .GroupBy(k => k.Key).ToDictionary(g => g.Key, g => g.Distinct().ToArray());
            var offerProofs = paidOffers.Where(kv => kv.Value.Length == 1)
                .ToDictionary(kv => kv.Key, kv => kv.Value[0]);
            var bundleProofs = paidBundles.Where(kv => kv.Value.Length == 1)
                .ToDictionary(kv => kv.Key, kv => kv.Value[0]);
            // A contradictory paid owner proof is not repaired by choosing a later row.
            var missingOffers = offerKeys.Where(k => !paidOffers.ContainsKey(k)).ToArray();
            var missingBundles = bundleKeys.Where(k => !paidBundles.ContainsKey(k)).ToArray();
            await ReadMissingIdentitiesAsync(missingOffers, missingBundles, currency, prepared,
                offerProofs, bundleProofs, budget, token);

            foreach (var r in partition)
            {
                var proof = BuildProof(r.Benefit, prepared.Cart.Market, currency, offerProofs, bundleProofs);
                if (!result.TryGetValue(r.RevisionId, out var byBenefit))
                    result.Add(r.RevisionId, byBenefit = new());
                // A duplicate candidate is not a usable proof.
                if (!byBenefit.TryAdd(r.Benefit.BenefitId, proof))
                    byBenefit[r.Benefit.BenefitId] = proof with { Complete = false };
            }
        }
        return result.ToDictionary(kv => kv.Key, kv => (IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof>)kv.Value);
    }

    internal static CampaignRewardSetPriceMatrixProof BuildProof(BenefitInput benefit, string market, string currency,
        IReadOnlyDictionary<Guid, ScopedPriceOfferIdentity> offers,
        IReadOnlyDictionary<ScopedBundleKey, ScopedPriceBundleIdentity> bundles)
    {
        var exactOffers = new List<ScopedPriceOfferIdentity>();
        var exactBundles = new List<ScopedPriceBundleIdentity>();
        bool complete = benefit.SetPriceTargets is { Count: >= 1 and <= CampaignScopedPriceMatrix.MaximumOffers };
        if (complete)
            foreach (var target in benefit.SetPriceTargets)
            {
                if (target is null || !CampaignScopedPriceMatrix.HasValidTargetKey(target)) { complete = false; continue; }
                if (target.TargetKind == "bundle")
                {
                    var key = new ScopedBundleKey(target.BundleId!.Value, target.BundleRevision!.Value);
                    if (bundles.TryGetValue(key, out var bundleFact) && bundleFact.Key == key) exactBundles.Add(bundleFact);
                    else complete = false;
                }
                else if (offers.TryGetValue(target.OfferId!.Value, out var offerFact)
                    && offerFact.OfferId == target.OfferId.Value) exactOffers.Add(offerFact);
                else complete = false;
            }
        return new(market, currency, complete, exactOffers.AsReadOnly(), exactBundles.AsReadOnly());
    }

    // Frozen nonpaid membership is identity/capability proof, not economic admission.
    // The actual paid price and paid Bundle readiness have already been verified by S12.
    private async Task ReadMissingIdentitiesAsync(Guid[] missingOffers, ScopedBundleKey[] missingBundles,
        string currency, PreparedCartEligibility prepared, Dictionary<Guid, ScopedPriceOfferIdentity> offerOutput,
        Dictionary<ScopedBundleKey, ScopedPriceBundleIdentity> bundleOutput,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        var definitions = new Dictionary<BundleRevisionKey, BundleDefinitionReference>();
        budget.ChargeWork(missingBundles.Length);
        foreach (var chunk in missingBundles.Chunk(20))
        {
            token.ThrowIfCancellationRequested();
            var keys = chunk.Select(k => new BundleRevisionKey(k.BundleId, k.BundleRevision)).ToArray();
            try
            {
                var rows = prepared.OwnerRead?.BundleSession is { } session
                    ? await session.ReadDefinitionsAsync(keys, token) : await bundles.FindBundlesBatchAsync(keys, token);
                foreach (var key in keys)
                    if (rows.TryGetValue(key, out var definition) && MatchesDefinition(key, definition, currency))
                    {
                        budget.ChargeWork(definition.Components.Count);
                        definitions.Add(key, definition);
                    }
            }
            catch (ContractOperationException) { /* Exact missing identity remains incomplete. */ }
            catch (TimeoutException) { /* No synthetic identity. */ }
        }
        var identityKeys = missingOffers.Concat(definitions.Values.SelectMany(d => d.Components.Select(c => c.OfferId)))
            .Distinct().ToArray();
        budget.ChargeProduct(identityKeys.Length, 2);
        var identities = prepared.OwnerRead?.BundleSession is { } ownerSession
            ? await ownerSession.ReadOfferFactsAsync(identityKeys, token)
            : await CampaignRewardSupplyReader.ReadBatchAsync(identityKeys,
                (ids, ct) => CampaignRewardSupplyReader.ReadOfferProofAsync(offers, capabilities, ids, ct), token);

        foreach (var id in missingOffers)
            if (identities.TryGetValue(id, out var f) && MatchesIdentity(id, f, prepared.Cart.Channel))
                offerOutput.Add(id, new(id, f.Identity.SellerPartyId));

        foreach (var (key, definition) in definitions)
            if (definition.Components.All(c => identities.TryGetValue(c.OfferId, out var f)
                && MatchesIdentity(c.OfferId, f, prepared.Cart.Channel)
                && f.Identity.SellerPartyId == c.SellerPartyId))
            {
                var scopedKey = new ScopedBundleKey(key.BundleId, key.BundleRevision);
                bundleOutput.Add(scopedKey, new(scopedKey, definition.SellerPartyId, definition.CompositionFingerprint));
            }
    }

    internal static bool MatchesIdentity(Guid id, OfferIdentityCapabilityFact? f, SalesChannel channel) =>
        f?.Identity is { } identity && identity.OfferId == id && identity.SellerPartyId != Guid.Empty
        && identity.CatalogVariantId != Guid.Empty && identity.Channel == channel
        && identity.Status == OfferStatus.Active && f.Capability is { } capability && capability.OfferId == id
        && capability.Exists && capability.SaleCapable;

    private static bool MatchesDefinition(BundleRevisionKey key, BundleDefinitionReference? d, string currency) =>
        d is not null && d.BundleId == key.BundleId && d.BundleRevision == key.BundleRevision
        && d.SellerPartyId != Guid.Empty && d.Currency == currency
        && d.CompositionMode == BundleCompositionMode.FixedAllOf && d.IsPublishable && d.GateCode is null
        && d.CompositionFingerprint is { Length: 64 }
        && d.CompositionFingerprint.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')
        && d.Components is { Count: > 0 } && d.Components.All(c => c.OfferId != Guid.Empty
            && c.SellerPartyId == d.SellerPartyId && c.Quantity > 0)
        && d.Components.Select(c => c.OfferId).Distinct().Count() == d.Components.Count;

}
