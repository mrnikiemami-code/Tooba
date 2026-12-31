using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Internal ICampaignCompositionRepricer for a complete, frozen owner partition.
/// No I/O or cross-request cache. Each subset is calculated once (the existing bounded
/// cap replay is part of that calculation) and carries the actual material receipt.</summary>
internal sealed class CampaignSelectedCompositionRepricer : ICampaignCompositionRepricer
{
    private readonly CampaignSelectedCompositionEvidence evidence;
    private readonly CampaignCompositionAuthorityFacts authority;
    private readonly CampaignCompositionPolicySnapshot policy;
    private readonly CampaignCompositionCapacityPolicy capacity;
    private readonly ICampaignCompositionWorkBudget budget;
    private readonly CampaignSelectedSearchPreparation prepared;
    private readonly IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedMerchandiseCampaign> sources;
    private readonly IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedGiftOwnerEvidence> gifts;
    private readonly IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedDeferredOwnerEvidence> deferred;
    private readonly IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedFundingOwnerEvidence> funding;

    private CampaignSelectedCompositionRepricer(CampaignSelectedCompositionEvidence evidence,
        CampaignCompositionAuthorityFacts authority, CampaignCompositionPolicySnapshot policy,
        CampaignCompositionCapacityPolicy capacity, ICampaignCompositionWorkBudget budget, CampaignSelectedSearchPreparation prepared,
        IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedMerchandiseCampaign> sources,
        IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedGiftOwnerEvidence> gifts,
        IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedDeferredOwnerEvidence> deferred,
        IReadOnlyDictionary<CampaignCompositionCandidateId, CampaignSelectedFundingOwnerEvidence> funding)
    {
        this.evidence = evidence; this.authority = authority; this.policy = policy; this.capacity = capacity;
        this.budget = budget; this.prepared = prepared; this.sources = sources; this.gifts = gifts;
        this.deferred = deferred; this.funding = funding;
    }

    internal static CampaignSelectedCompositionRepricer? Prepare(CampaignCompositionCandidateSet original,
        CampaignCompositionAuthorityFacts authority, CampaignCompositionCandidate[] frozen,
        CampaignCompositionPolicySnapshot policy, CampaignCompositionCapacityPolicy capacity, CampaignCompositionConflictGraph graph,
        CampaignSelectedCompositionEvidence evidence, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        if (evidence.Basis is not { } basis || evidence.Sources is null || evidence.Sources.Count != frozen.Length
            || evidence.Gifts is null || evidence.Deferred is null || evidence.Funding is null
            || evidence.Funding.Count != frozen.Length || evidence.Shipping is null || evidence.CapacityOwner is null
            || basis.Scope != authority.Scope || basis.CartId != authority.CartId || basis.CartVersion != authority.CartVersion
            || basis.EvaluatedAt != authority.EvaluatedAt || basis.Money.Currency != authority.Currency
            || !CampaignCanonicalWriter.IsFingerprint(basis.StableMaterialFingerprint)) return null;
        budget.ChargeWork((long)frozen.Length + original.Candidates.Count + evidence.Sources.Count);
        budget.ChargePayload(96L * frozen.Length);
        var originalById = original.Candidates.ToDictionary(c => c.Id);
        var frozenById = frozen.ToDictionary(c => c.Id);
        var sources = new Dictionary<CampaignCompositionCandidateId, CampaignSelectedMerchandiseCampaign>();
        foreach (var source in evidence.Sources)
        {
            token.ThrowIfCancellationRequested();
            // Only one complete candidate authority. A different object, even with
            // the same revision id, must not override the matched lines or gate report.
            if (source?.Candidate?.Id is not { } id || !originalById.TryGetValue(id, out var originalCandidate)
                || !ReferenceEquals(source.Candidate, originalCandidate) || !frozenById.TryGetValue(id, out var c)
                || !sources.TryAdd(id, source with { Candidate = c })) return null;
        }
        var gifts = Index(evidence.Gifts, e => e.Id);
        var deferred = Index(evidence.Deferred, e => e.Id);
        var funding = Index(evidence.Funding, e => e.Id);
        if (gifts is null || deferred is null || funding is null) return null;
        var bindings = CampaignSelectedCapacityBindingIndex.Prepare(sources, gifts, funding, evidence.CapacityOwner,
            authority, policy, capacity, budget, token);
        if (bindings is null) return null;
        var quantity = CampaignSelectedQuantityFence.Create(basis, authority, budget, token);
        var shipping = CampaignSelectedShippingBasisFence.Prepare(basis, authority, policy, evidence.Shipping, budget, token);
        var money = CampaignSelectedMoneyIndex.Create(basis, frozen, budget, token);
        if (quantity is null || shipping is null || money is null) return null;
        var prepared = new CampaignSelectedSearchPreparation(basis, authority, policy, frozen, graph, quantity, money,
            evidence.Shipping, shipping, evidence.CapacityOwner, bindings, budget);
        return new(evidence, authority, policy, capacity, budget, prepared, sources, gifts, deferred, funding);

        Dictionary<CampaignCompositionCandidateId, T>? Index<T>(IReadOnlyList<T> rows,
            Func<T, CampaignCompositionCandidateId> key) where T : class
        {
            budget.ChargeWork(rows.Count); budget.ChargePayload(48L * rows.Count);
            var result = new Dictionary<CampaignCompositionCandidateId, T>();
            foreach (var row in rows)
            {
                token.ThrowIfCancellationRequested();
                if (row is null || key(row) is not { } id || !sources.ContainsKey(id) || !result.TryAdd(id, row)) return null;
            }
            return result;
        }
    }

    public CampaignCompositionAlternative Reprice(CampaignCompositionAuthorityFacts authority,
        IReadOnlyList<CampaignCompositionCandidate> selected, CampaignCompositionCapacitySnapshot capacity,
        CampaignCompositionPolicySnapshot policy, ICampaignCompositionWorkBudget budget, CancellationToken token) =>
        RepriceWithReceipt(authority, selected, capacity, policy, budget, token, out _);

    internal CampaignCompositionAlternative RepriceWithReceipt(CampaignCompositionAuthorityFacts actualAuthority,
        IReadOnlyList<CampaignCompositionCandidate> selected, CampaignCompositionCapacitySnapshot actualCapacity,
        CampaignCompositionPolicySnapshot actualPolicy, ICampaignCompositionWorkBudget work, CancellationToken token,
        out CampaignSelectedPlanMaterialReceipt? receipt)
    {
        receipt = null;
        token.ThrowIfCancellationRequested();
        work.ChargeWork(selected.Count); work.ChargePayload(64L * selected.Count);
        var ids = Array.AsReadOnly(selected.Select(c => c.Id).ToArray());
        CampaignCompositionAlternative Empty(CampaignCompositionAlternativeStatus status) =>
            new(status, actualAuthority.BaselineFingerprint, actualPolicy.Identity, actualAuthority.Currency, ids);
        if (!ReferenceEquals(authority, actualAuthority) || !ReferenceEquals(policy, actualPolicy)
            || !ReferenceEquals(budget, work) || !capacity.Matches(actualCapacity, actualAuthority))
            return Empty(CampaignCompositionAlternativeStatus.Unknown);
        var sourceRows = new List<CampaignSelectedMerchandiseCampaign>(selected.Count);
        var giftRows = new List<CampaignSelectedGiftOwnerEvidence>();
        var deferredRows = new List<CampaignSelectedDeferredOwnerEvidence>();
        var fundingRows = new List<CampaignSelectedFundingOwnerEvidence>(selected.Count);
        foreach (var c in selected)
        {
            token.ThrowIfCancellationRequested();
            if (!sources.TryGetValue(c.Id, out var source) || !ReferenceEquals(source.Candidate, c)
                || !funding.TryGetValue(c.Id, out var proof)) return Empty(CampaignCompositionAlternativeStatus.Unknown);
            sourceRows.Add(source); fundingRows.Add(proof);
            if (gifts.TryGetValue(c.Id, out var gift)) giftRows.Add(gift);
            if (deferred.TryGetValue(c.Id, out var grant)) deferredRows.Add(grant);
        }
        var owner = prepared.ProjectOwner(selected, work, token);
        var result = CampaignSelectedPlanFence.Calculate(evidence.Basis, authority, sourceRows, policy, giftRows,
            evidence.Shipping, deferredRows, fundingRows, capacity.Snapshot, owner, work, token, capacity, prepared);
        if (result.Status == CampaignSelectedPlanFenceStatus.ResourceLimit) throw new CampaignCompositionBudgetExceededException();
        if (result.Status != CampaignSelectedPlanFenceStatus.Prepared || result.Receipt is not { } actual)
        {
            // Only conclusive economic exclusions may be skipped. Missing owner proof,
            // unknown valuation, unapproved order, choice or material mismatch is not a loss.
            bool rejected = result.Status == CampaignSelectedPlanFenceStatus.PolicyBlocked
                && (result.Reason == CampaignSelectedPlanFenceReason.PayableFloorExceeded
                    || result.CapacityReason == CampaignSelectedCapacityPhaseReason.CapacityExceeded
                    || result.CostReason is CampaignSelectedCostPhaseReason.AuthoredBudgetExceeded
                        or CampaignSelectedCostPhaseReason.AuthoredFunderLimitExceeded);
            return Empty(rejected ? CampaignCompositionAlternativeStatus.Rejected : CampaignCompositionAlternativeStatus.Unknown);
        }
        receipt = actual;
        return new(CampaignCompositionAlternativeStatus.Calculated, authority.BaselineFingerprint, policy.Identity,
            authority.Currency, ids, actual.RemainingDirectPayableMinor, actual.HasGrant,
            actual.CommitmentFingerprint, actual.Calculation.AdditionalDemands);
    }
}
