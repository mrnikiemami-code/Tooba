using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// Shared read-only binding of owner-captured economic material to the actual S13 batch.
// The caller must authenticate its own purpose and complete proof envelope first;
// this binder cannot issue acceptance, reserve capacity or create a signed capture.
internal sealed record CampaignOwnerSelectionCapture(DateTimeOffset CapturedAt, string PartitionVersion,
    string PaidMaterialFingerprint, CampaignCompositionAuthorityFacts Authority,
    CampaignCompositionCapacitySnapshot Capacity, IReadOnlyList<PromotionOwnerCandidateCapture> Candidates,
    IReadOnlyList<PromotionOwnerGiftCapture> Gifts, CampaignSelectedShippingOwnerEvidence Shipping,
    IReadOnlyList<CampaignSelectedDeferredOwnerEvidence> Deferred,
    IReadOnlyList<CampaignSelectedFundingOwnerEvidence> Funding, CampaignSelectedCapacityOwnerEvidence CapacityOwner);

internal sealed record CampaignOwnerSelectedFacts(CampaignCompositionCandidateSet Candidates,
    CampaignCompositionAuthorityFacts Authority, CampaignCompositionCapacitySnapshot Capacity,
    CampaignCompositionPolicySnapshot Policy, CampaignSelectedCompositionEvidence Evidence);

internal static class CampaignOwnerSelectionBinder
{
    internal static CampaignOwnerSelectedFacts? Bind(CampaignOwnerSelectionCapture c, CampaignCompositionPolicySnapshot policy,
        PromotionFinancialSubjectDocument subject, CampaignCompositionBatchProjection projection,
        CampaignCompositionPartitionInput partition, CampaignRewardBatchPreparation batch, string partitionVersion,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var a = c.Authority; var at = projection.EvaluatedAt;
        var scope = projection.Scope; var basis = partition.MerchandisePreparation?.Basis;
        if (scope is null || subject.ActorUserId == Guid.Empty || subject.CustomerId == Guid.Empty || subject.Scope != scope
            || subject.ValidFrom > at || subject.ValidUntil <= at || basis is null
            || !policy.IsCurrent(policy.Identity, scope, at)
            || a is not { Complete: true, Resources: not null } || c.Capacity is not { Complete: true, Entries: not null }
            || a.Scope != scope || a.CartId != projection.CartId || a.CartVersion != projection.CartVersion
            || a.EvaluatedAt != c.CapturedAt || c.CapturedAt > at || a.CurrentApprovedPolicy != policy.Identity
            || a.Currency is not { Code: not null } || a.Currency.Code != partition.Currency || a.Currency.Scale != partition.CurrencyScale
            || c.Capacity.BaselineFingerprint != a.BaselineFingerprint || c.Capacity.Currency != a.Currency
            || c.PartitionVersion != partitionVersion || c.PaidMaterialFingerprint != basis.StableMaterialFingerprint
            || basis.CartId != projection.CartId || basis.CartVersion != projection.CartVersion || basis.Scope != scope
            || basis.EvaluatedAt != at || a.SalesChannel is not int channel
            || c.Candidates is null || c.Gifts is null || c.Deferred is null || c.Funding is null
            || c.Candidates.Count != partition.Candidates.Count || partition.ResourceSeeds is null
            || c.CapacityOwner?.Bindings is null || c.Shipping?.Selection is not { Complete: true, Groups: not null }
            || c.Shipping.GroupProofReferences is null) return null;
        budget.ChargeWork((long)c.Candidates.Count + c.Gifts.Count + c.Deferred.Count + c.Funding.Count
            + partition.Candidates.Count + batch.Candidates.Count + c.CapacityOwner.Bindings.Count);
        if (!ResourcesMatch(partition.ResourceSeeds, a.Resources, budget)
            || !ShippingMatches(partition.ShippingGroups, c.Shipping.Selection.Groups, budget)) return null;

        var seeds = new Dictionary<CampaignCompositionCandidateId, CampaignCompositionCandidateSeed>();
        foreach (var seed in partition.Candidates) if (!seeds.TryAdd(seed.Id, seed)) return null;
        var rows = new Dictionary<CampaignCompositionCandidateId, CampaignRewardCandidatePreparation>();
        foreach (var row in batch.Candidates)
            if (row.Eligibility.Eligible == true && row.Eligibility.Currency == partition.Currency
                && !rows.TryAdd(new(row.Eligibility.CampaignId, row.Eligibility.RevisionId), row)) return null;
        if (rows.Count != seeds.Count) return null;
        var candidates = new Dictionary<CampaignCompositionCandidateId, CampaignCompositionCandidate>();
        var sources = new List<CampaignSelectedMerchandiseCampaign>(seeds.Count);
        foreach (var item in c.Candidates)
        {
            ct.ThrowIfCancellationRequested();
            if (item is null || item.Id is null || !seeds.TryGetValue(item.Id, out var seed)
                || !rows.TryGetValue(item.Id, out var row) || row.Terms is not { } terms || item.CommercialRevision <= 0
                || item.CommercialRevision != seed.Header.RevisionNumber
                || item.PayloadHash != seed.PayloadHash || item.TermsFingerprint != seed.Header.TermsFingerprint
                || item.RequiredGates is null || item.InvariantClaims is null || item.GateEvidence is null) return null;
            budget.ChargeWork((long)item.RequiredGates.Count + seed.RequiredGates.Count + item.InvariantClaims.Count);
            if (!item.RequiredGates.ToHashSet(StringComparer.Ordinal).IsSupersetOf(seed.RequiredGates)) return null;
            var gateContext = new CampaignGateContext(item.Id.CampaignId, item.Id.RevisionId, item.CommercialRevision,
                scope, policy.Identity, at);
            var verifier = PromotionOwnerGateCatalog.Bind(item.GateEvidence, gateContext, policy,
                policy.EffectiveFrom, policy.EffectiveTo, budget, ct);
            if (verifier is null) return null;
            var report = CampaignExecutionGatePolicy.Evaluate(gateContext, policy, item.RequiredGates, verifier, budget, ct);
            if (!report.AllSatisfied) return null;
            var candidate = new CampaignCompositionCandidate(item.Id, item.CommercialRevision, item.TermsFingerprint,
                a.Currency, seed.Header.SellerPartyId, seed.Header.CombinableWithCampaigns, seed.BenefitIds,
                seed.MatchedLineIds, seed.AuthorizedPaidSellers, item.InvariantClaimsComplete, item.InvariantClaims,
                item.RequiredGates, report, item.SelectionOrder);
            if (!candidates.TryAdd(item.Id, candidate)) return null;
            sources.Add(new(candidate, terms, seed.PriceProofs?.Unit ?? new Dictionary<Guid, CampaignRewardSetPriceMatrixProof>(),
                seed.PriceProofs?.EconomicBundle, seed.PayloadHash, batch.VerifiedCoupon));
        }
        if (candidates.Count != seeds.Count) return null;

        bool Identity(CampaignCompositionCandidateId id, long revision, string terms, string payload) =>
            id is not null && candidates.TryGetValue(id, out var item) && item.CommercialRevision == revision
            && item.TermsFingerprint == terms && seeds[id].PayloadHash == payload;
        bool Invocation(CampaignPolicyScope s, Guid cart, int version, DateTimeOffset time, CampaignRewardCurrency currency,
            string baseline, CampaignPolicyIdentity identity, int ch) => s == scope && cart == projection.CartId
            && version == projection.CartVersion && time == c.CapturedAt && currency == a.Currency
            && baseline == a.BaselineFingerprint && identity == policy.Identity && ch == channel;
        var gifts = new List<CampaignSelectedGiftOwnerEvidence>(c.Gifts.Count);
        var seen = new HashSet<CampaignCompositionCandidateId>();
        foreach (var gift in c.Gifts)
        {
            ct.ThrowIfCancellationRequested();
            if (gift is null || !Identity(gift.Id, gift.CommercialRevision, gift.TermsFingerprint, gift.PayloadHash)
                || !seen.Add(gift.Id) || seeds[gift.Id].GiftProofs is not { } proof
                || proof.SalesChannel != channel || gift.SalesChannel != channel || gift.GrantBindings is null) return null;
            gifts.Add(new(gift.Id, gift.CommercialRevision, gift.TermsFingerprint, gift.PayloadHash, scope, projection.CartId,
                projection.CartVersion, at, a.Currency, a.BaselineFingerprint, policy.Identity, channel,
                proof.Facts, proof.Choices, gift.GrantBindingsComplete, gift.GrantBindings));
        }
        if (seen.Count != seeds.Values.Count(s => s.GiftProofs is not null)) return null;
        var deferred = new List<CampaignSelectedDeferredOwnerEvidence>(c.Deferred.Count);
        seen.Clear();
        foreach (var d in c.Deferred)
        {
            ct.ThrowIfCancellationRequested();
            if (d is null || d.GrantBindings is null || !Identity(d.Id, d.CommercialRevision, d.TermsFingerprint, d.PayloadHash)
                || !seen.Add(d.Id) || !Invocation(d.Scope, d.CartId, d.CartVersion, d.EvaluatedAt, d.Currency,
                    d.BaselineFingerprint, d.Policy, d.SalesChannel)) return null;
            deferred.Add(d with { EvaluatedAt = at });
        }
        var funding = new List<CampaignSelectedFundingOwnerEvidence>(c.Funding.Count);
        seen.Clear();
        foreach (var f in c.Funding)
        {
            ct.ThrowIfCancellationRequested();
            if (f is null || f.EligiblePartnerIds is null || !Identity(f.Id, f.CommercialRevision, f.TermsFingerprint, f.PayloadHash)
                || !seen.Add(f.Id) || !Invocation(f.Scope, f.CartId, f.CartVersion, f.EvaluatedAt, f.Currency,
                    f.BaselineFingerprint, f.Policy, f.SalesChannel)) return null;
            funding.Add(f with { EvaluatedAt = at });
        }
        var cap = c.CapacityOwner; var shipping = c.Shipping;
        if (!cap.Complete || cap.CustomerId != subject.CustomerId
            || cap.CustomerProofReference != subject.ApprovalReference || !Invocation(cap.Scope, cap.CartId, cap.CartVersion,
                cap.EvaluatedAt, cap.Currency, cap.BaselineFingerprint, cap.Policy, cap.SalesChannel)
            || !Invocation(shipping.Scope, shipping.Selection.CartId, shipping.Selection.CartVersion,
                shipping.EvaluatedAt, shipping.Currency, shipping.BaselineFingerprint, shipping.Policy, shipping.SalesChannel)
            || shipping.Selection.SelectionRevision != a.ShippingSelectionRevision
            || shipping.SelectionProofReference != a.ShippingSelectionProofReference) return null;
        // Time is the fresh read time only; never regenerate approval/proof windows or
        // relabel a legacy capture as belonging to this invocation.
        var evidence = new CampaignSelectedCompositionEvidence(basis, sources.AsReadOnly(), gifts.AsReadOnly(),
            shipping with { EvaluatedAt = at }, deferred.AsReadOnly(), funding.AsReadOnly(), cap with { EvaluatedAt = at });
        return new(new(true, candidates.Values.ToArray()), a with { EvaluatedAt = at }, c.Capacity, policy, evidence);
    }

    private static bool ResourcesMatch(IReadOnlyList<CampaignCompositionResourceSeed> seeds,
        IReadOnlyList<CampaignCompositionResourceAuthority> resources, CampaignRewardWorkBudget budget)
    {
        budget.ChargeWork((long)seeds.Count + resources.Count);
        var actual = new Dictionary<CampaignCompositionResourceKey, CampaignCompositionResourceAuthority>();
        foreach (var row in resources)
            if (row is null || row.Key is null || !actual.TryAdd(row.Key, row)) return false;
        foreach (var seed in seeds)
            if (seed is null || seed.Key is null || !actual.Remove(seed.Key, out var row) || row.Scale != seed.Scale
                || row.QuantityScaled != seed.QuantityScaled || !SameIds(row.ShipmentLineIds, seed.ShipmentLineIds, budget)) return false;
        // Grant-only dimensions are explicitly externally approved, never physical
        // resources that were absent from the complete S13 partition.
        return actual.Keys.All(k => k.Kind == CampaignCompositionResourceKind.GrantDimension);
    }

    private static bool ShippingMatches(IReadOnlyList<CampaignCompositionShippingGroup> seeds,
        IReadOnlyList<CampaignRewardShippingGroup> groups, CampaignRewardWorkBudget budget)
    {
        if (seeds.Count != groups.Count) return false;
        budget.ChargeWork((long)seeds.Count + groups.Count);
        var map = new Dictionary<Guid, CampaignRewardShippingGroup>();
        foreach (var g in groups) if (g is null || !map.TryAdd(g.GroupId, g)) return false;
        foreach (var seed in seeds)
            if (seed is null || !map.Remove(seed.GroupId, out var g) || g.SellerId != seed.SellerId
                || g.MethodCode != seed.MethodCode || !SameIds(g.PaidLineIds, seed.LineIds, budget)) return false;
        return map.Count == 0;
    }

    private static bool SameIds(IReadOnlyList<Guid>? a, IReadOnlyList<Guid>? b, CampaignRewardWorkBudget budget)
    {
        if (a is null || b is null || a.Count != b.Count) return false;
        budget.ChargeWork((long)a.Count + b.Count);
        var set = a.ToHashSet();
        return set.Count == a.Count && b.All(set.Remove) && set.Count == 0;
    }
}
