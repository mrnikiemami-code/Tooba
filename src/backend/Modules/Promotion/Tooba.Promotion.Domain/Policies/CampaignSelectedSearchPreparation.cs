using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>One-search-only immutable indexes. Fresh mutable quantity ledgers, shipping balances,
/// order-cap replay and movements for every alternative; never cache any calculated award.</summary>
internal sealed class CampaignSelectedSearchPreparation
{
    private readonly CampaignSelectedMerchandiseBasis basis;
    private readonly CampaignCompositionAuthorityFacts authority;
    private readonly CampaignCompositionPolicySnapshot policy;
    private readonly IReadOnlyDictionary<CampaignCompositionCandidateId, int> indexes;
    private readonly CampaignCompositionCandidate[] candidates;
    private readonly CampaignCompositionConflictGraph graph;
    private readonly CampaignSelectedQuantityFence ledgerTemplate;
    private readonly CampaignSelectedMoneyIndex money;
    private readonly CampaignSelectedShippingOwnerEvidence shippingEvidence;
    private readonly CampaignSelectedShippingBasis shipping;
    private readonly CampaignSelectedCapacityOwnerEvidence owner;
    private readonly IReadOnlyDictionary<CampaignCompositionCandidateId, IReadOnlyList<CampaignSelectedCapacityBinding>> bindings;
    private readonly ICampaignCompositionWorkBudget budget;

    internal CampaignSelectedSearchPreparation(CampaignSelectedMerchandiseBasis basis, CampaignCompositionAuthorityFacts authority,
        CampaignCompositionPolicySnapshot policy, CampaignCompositionCandidate[] candidates, CampaignCompositionConflictGraph graph,
        CampaignSelectedQuantityFence ledgerTemplate, CampaignSelectedMoneyIndex money, CampaignSelectedShippingOwnerEvidence shippingEvidence,
        CampaignSelectedShippingBasis shipping, CampaignSelectedCapacityOwnerEvidence owner,
        IReadOnlyDictionary<CampaignCompositionCandidateId, IReadOnlyList<CampaignSelectedCapacityBinding>> bindings,
        ICampaignCompositionWorkBudget budget)
    {
        this.basis = basis; this.authority = authority; this.policy = policy; this.candidates = candidates; this.graph = graph;
        this.ledgerTemplate = ledgerTemplate; this.money = money; this.shippingEvidence = shippingEvidence; this.shipping = shipping;
        this.owner = owner; this.bindings = bindings; this.budget = budget;
        budget.ChargeWork(candidates.Length); budget.ChargePayload(48L * candidates.Length);
        indexes = candidates.Select((c, i) => (c.Id, i)).ToDictionary(x => x.Id, x => x.i);
    }

    internal bool TrySelect(CampaignSelectedMerchandiseBasis actualBasis, CampaignCompositionAuthorityFacts actualAuthority,
        CampaignCompositionPolicySnapshot actualPolicy, IReadOnlyList<CampaignSelectedMerchandiseCampaign> selected,
        ICampaignCompositionWorkBudget work, CancellationToken token, out CampaignCompositionCandidate[] subset)
    {
        subset = [];
        if (!ReferenceEquals(basis, actualBasis) || !ReferenceEquals(authority, actualAuthority)
            || !ReferenceEquals(policy, actualPolicy) || !ReferenceEquals(budget, work)) return false;
        budget.ChargeWork(selected.Count); budget.ChargePayload(24L * selected.Count);
        var path = new List<int>(selected.Count);
        var result = new CampaignCompositionCandidate[selected.Count];
        for (int i = 0; i < selected.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var c = selected[i].Candidate;
            if (!indexes.TryGetValue(c.Id, out int index) || !ReferenceEquals(candidates[index], c)
                || path.Count > 0 && index <= path[^1] || !graph.CanAppend(index, path, work, token)) return false;
            path.Add(index); result[i] = c;
        }
        subset = result; return true;
    }

    internal CampaignSelectedQuantityFence NewLedger() => ledgerTemplate.NewLedger();
    internal CampaignSelectedMoneyLedger NewMoneyLedger() => money.NewLedger();

    internal CampaignSelectedShippingBasis? ResolveShipping(CampaignSelectedShippingOwnerEvidence? evidence,
        CampaignCompositionAuthorityFacts actualAuthority) =>
        ReferenceEquals(evidence, shippingEvidence) && ReferenceEquals(authority, actualAuthority) ? shipping : null;

    internal CampaignSelectedCapacityOwnerEvidence ProjectOwner(IReadOnlyList<CampaignCompositionCandidate> selected,
        ICampaignCompositionWorkBudget work, CancellationToken token)
    {
        var rows = new List<CampaignSelectedCapacityBinding>();
        foreach (var c in selected)
        {
            token.ThrowIfCancellationRequested();
            if (!bindings.TryGetValue(c.Id, out var list)) continue;
            work.ChargeWork(list.Count); work.ChargePayload(8L * list.Count);
            rows.AddRange(list);
        }
        return owner with { Bindings = rows.AsReadOnly() };
    }

    internal bool MatchesProjectedOwner(CampaignSelectedCapacityOwnerEvidence projected,
        IReadOnlyList<CampaignCompositionCandidate> selected, ICampaignCompositionWorkBudget work, CancellationToken token)
    {
        if (!ReferenceEquals(work, budget) || projected.CustomerId != owner.CustomerId
            || projected.CustomerProofReference != owner.CustomerProofReference) return false;
        int i = 0;
        foreach (var c in selected)
        {
            token.ThrowIfCancellationRequested();
            if (!bindings.TryGetValue(c.Id, out var list)) continue;
            work.ChargeWork(list.Count);
            foreach (var b in list)
                if (i >= projected.Bindings.Count || !ReferenceEquals(b, projected.Bindings[i++])) return false;
        }
        return i == projected.Bindings.Count;
    }
}
