using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Explicit policy selection, independent of quantity ownership and mutual combinability.
/// First/priority are single-winner modes; an unapproved priority order for sets cannot be inferred.</summary>
public static class CampaignCompositionSelectionPolicy
{
    internal static bool Valid(CampaignCompositionRules rules) => rules.Objective switch
    {
        CampaignCompositionObjective.MaximizeDirectPayableReduction =>
            rules.Priority == CampaignCompositionPriority.NoPriority
            || rules.Priority == CampaignCompositionPriority.ExplicitOwnerOrder && rules.MaximumStack == 1,
        CampaignCompositionObjective.FirstEligibleByApprovedOrder =>
            rules.Priority == CampaignCompositionPriority.ExplicitOwnerOrder && rules.MaximumStack == 1,
        _ => false
    };

    // Owner release lock: preserve the existing diagnostic/composition implementation, but
    // never authorize economic execution of anything except a single Best or First.
    // No runtime configuration switch: reopening requires an explicit owner-approved code change.
    /// <summary>Check whether the approved selection rules allow economic execution.</summary>
    public static bool AllowsEconomicExecution(CampaignCompositionRules rules) =>
        rules.MaximumStack == 1 && (rules.Objective, rules.Priority) is
            (CampaignCompositionObjective.MaximizeDirectPayableReduction, CampaignCompositionPriority.NoPriority)
            or (CampaignCompositionObjective.FirstEligibleByApprovedOrder, CampaignCompositionPriority.ExplicitOwnerOrder);

    internal static bool TryOrder(CampaignCompositionCandidate[] candidates, CampaignCompositionAuthorityFacts basis,
        CampaignCompositionPolicySnapshot policy, ICampaignCompositionWorkBudget budget, CancellationToken token,
        out CampaignCompositionCandidate[] ordered)
    {
        ordered = candidates;
        budget.ChargeWork(candidates.Length);
        if (policy.Rules.Priority == CampaignCompositionPriority.NoPriority)
            return candidates.All(c => c.SelectionOrder is null);
        if (!Valid(policy.Rules)) return false;
        var seen = new HashSet<int>();
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            var rank = candidate.SelectionOrder;
            if (rank is null || rank.CandidateId != candidate.Id || rank.CommercialRevision != candidate.CommercialRevision || rank.Rank <= 0 || rank.Rank > candidates.Length || !seen.Add(rank.Rank)
                || rank.Version <= 0 || string.IsNullOrWhiteSpace(rank.ProofReference)
                || rank.Scope != basis.Scope || rank.Policy != policy.Identity
                || rank.ValidFrom < policy.EffectiveFrom || rank.ValidUntil > policy.EffectiveTo
                || rank.ValidFrom > basis.EvaluatedAt || rank.ValidUntil <= basis.EvaluatedAt
                || rank.ValidFrom.UtcTicks % 10 != 0 || rank.ValidUntil.UtcTicks % 10 != 0) return false;
            budget.ChargePayload(64L + 4L * rank.ProofReference.Length);
        }
        // A complete permutation is required; no input order, ID or undocumented tie-break.
        budget.ChargePayload(8L * candidates.Length);
        ordered = new CampaignCompositionCandidate[candidates.Length];
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            ordered[candidate.SelectionOrder!.Rank - 1] = candidate;
        }
        return true;
    }
}
