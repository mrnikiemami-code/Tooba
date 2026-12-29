using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure S14-05 boundary. Must recalculate every whole alternative on the same
/// immutable baseline and return its exact commitments; never sum independent S13 proposals.
/// No production calculator or policy approval is registered by S14-04.</summary>
public interface ICampaignCompositionRepricer
{
    /// <summary>محاسبه خالص یک ترکیب کامل با همان مبنا، ظرفیت و ترتیب اقتصادی مصوب.</summary>
    CampaignCompositionAlternative Reprice(CampaignCompositionAuthorityFacts authority,
        IReadOnlyList<CampaignCompositionCandidate> selected, CampaignCompositionCapacitySnapshot capacity,
        CampaignCompositionPolicySnapshot policy, ICampaignCompositionWorkBudget budget, CancellationToken token);
}

/// <summary>Exact bounded composition in one currency partition. No FX, owner I/O,
/// monetary write, policy fallback or partial winner on technical exhaustion.</summary>
public static class CampaignCompositionPolicy
{
    /// <summary>بررسی تمام ترکیب‌های مجاز و انتخاب تشخیصی صرفاً با مدرک و سیاست معتبر.</summary>
    public static CampaignCompositionResult Evaluate(CampaignCompositionCandidateSet? set,
        CampaignCompositionAuthorityFacts? authority, CampaignCompositionCapacitySnapshot? capacity,
        CampaignCompositionPolicySnapshot? policy, ICampaignCompositionRepricer? repricer,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            return EvaluateCore(set, authority, capacity, policy, repricer, null, budget, token, out _);
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return new(CampaignCompositionStatus.ResourceLimit, CampaignCompositionReason.ResourceExhausted);
        }
    }

    /// <summary>Server-only real selected arithmetic path. The diagnostic winner is bound to
    /// the exact material receipt retained by the search, never recomputed after choosing.</summary>
    internal static CampaignSelectedCompositionEvaluation EvaluateSelected(CampaignCompositionCandidateSet? set,
        CampaignCompositionAuthorityFacts? authority, CampaignCompositionCapacitySnapshot? capacity,
        CampaignCompositionPolicySnapshot? policy, CampaignSelectedCompositionEvidence? evidence,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (evidence?.Sources is null || set?.Candidates is null || evidence.Sources.Count != set.Candidates.Count)
            return new(Incomplete(CampaignCompositionReason.UnprovedInput));
        try
        {
            var result = EvaluateCore(set, authority, capacity, policy, null, evidence, budget, token, out var receipt);
            return new(result, receipt);
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return new(new(CampaignCompositionStatus.ResourceLimit, CampaignCompositionReason.ResourceExhausted));
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException)
        {
            token.ThrowIfCancellationRequested();
            return new(Incomplete(CampaignCompositionReason.UnprovedRecalculation));
        }
    }

    private static CampaignCompositionResult EvaluateCore(CampaignCompositionCandidateSet? set,
        CampaignCompositionAuthorityFacts? authority, CampaignCompositionCapacitySnapshot? capacity,
        CampaignCompositionPolicySnapshot? policy, ICampaignCompositionRepricer? repricer,
        CampaignSelectedCompositionEvidence? selectedEvidence, ICampaignCompositionWorkBudget budget, CancellationToken token,
        out CampaignSelectedPlanMaterialReceipt? winnerReceipt)
    {
        winnerReceipt = null;
        if (set is not { Complete: true, Candidates: not null }
            || authority is not { Complete: true, Scope: { IsValid: true } } || authority.CartId == Guid.Empty
            || authority.CartVersion <= 0 || !authority.Currency.IsValid
            || !CampaignCanonicalWriter.IsFingerprint(authority.BaselineFingerprint)
            || !CampaignRewardMath.IsMinor(authority.OriginalDirectPayableMinor) || authority.Resources is null)
            return Incomplete(CampaignCompositionReason.UnprovedInput);
        if (set.Candidates.Count == 0)
            return new(CampaignCompositionStatus.NoEligible, CampaignCompositionReason.NoGrant);
        if (policy is null || !policy.IsCurrent(authority.CurrentApprovedPolicy, authority.Scope, authority.EvaluatedAt))
            return Block(CampaignCompositionReason.MissingOrStalePolicy);
        // Only explicitly modelled and approved rules: best complete compatible sets,
        // first eligible singleton, or best singleton with approved priority tie-break.
        var rules = policy.Rules;
        if (rules.CompetitionScope != CampaignCompetitionScope.CurrencyPartition
            || !CampaignCompositionSelectionPolicy.Valid(rules)
            || rules.Tie != CampaignCompositionTie.BlockDifferentCommitments
            || rules.PricePrecedence != CampaignPricePrecedence.SetPriceFirst
            || rules.Overlap != CampaignOverlapRule.DisallowSharedQuantity || rules.MaximumStack <= 0
            || !CampaignRewardMath.IsMinor(rules.PayableFloorMinor)
            || rules.PayableFloorMinor > authority.OriginalDirectPayableMinor)
            return Block(CampaignCompositionReason.MissingOrStalePolicy);
        if (!CampaignCompositionInputFreeze.TryFreeze(set, authority, budget, token, out var basis, out var candidates))
            return Incomplete(CampaignCompositionReason.UnprovedInput);
        if (!CampaignCompositionSelectionPolicy.TryOrder(candidates, basis, policy, budget, token, out candidates))
            return Block(CampaignCompositionReason.MissingOrStalePolicy);
        foreach (var candidate in candidates)
        {
            token.ThrowIfCancellationRequested();
            if (!GatesMatch(candidate, basis, policy, budget, token))
                return Block(CampaignCompositionReason.MissingGateEvidence);
        }
        var capacities = CampaignCompositionCapacityPolicy.Freeze(capacity, basis, budget, token);
        if (capacities is null) return Incomplete(CampaignCompositionReason.UnprovedCapacity);
        if (repricer is null && selectedEvidence is null) return Incomplete(CampaignCompositionReason.UnprovedRecalculation);

        var graph = CampaignCompositionConflictGraph.Build(candidates, budget, token, singletonOnly: rules.MaximumStack == 1);
        var selectedRepricer = selectedEvidence is null ? null : CampaignSelectedCompositionRepricer.Prepare(
            set, basis, candidates, policy, capacities, graph, selectedEvidence, budget, token);
        if (selectedEvidence is not null && selectedRepricer is null)
            return Incomplete(CampaignCompositionReason.UnprovedRecalculation);
        var depth = Math.Min(rules.MaximumStack, candidates.Length);
        budget.ChargeWork(depth);
        var path = new List<int>(depth);
        var next = 0;
        long bestScore = 0; // the unchanged cart has no monetary reduction and no new grant
        CampaignCompositionWinner? best = null;
        CampaignSelectedPlanMaterialReceipt? bestReceipt = null;
        bool tie = false;

        // Iterative ordered DFS; one reversible path, no recursive stack and no powerset.
        // Every compatible singleton and subset up to the approved depth is visited once.
        // Never prune a subtree because a prefix was rejected or has a low current score:
        // recalculation, shared capacities and downstream obligations can change that score.
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (next >= candidates.Length || path.Count == depth)
            {
                if (path.Count == 0) break;
                next = path[^1] + 1;
                path.RemoveAt(path.Count - 1);
                continue;
            }
            var index = next++;
            if (!graph.CanAppend(index, path, budget, token)) continue;
            path.Add(index);
            budget.ChargeWork(3L * path.Count);
            budget.ChargePayload(32L * path.Count);
            var selected = Array.AsReadOnly(path.Select(i => candidates[i]).ToArray());
            var ids = Array.AsReadOnly(selected.Select(c => c.Id).ToArray());
            CampaignSelectedPlanMaterialReceipt? receipt = null;
            var alternative = selectedRepricer is null
                ? repricer!.Reprice(basis, selected, capacities.Snapshot, policy, budget, token)
                : selectedRepricer.RepriceWithReceipt(basis, selected, capacities.Snapshot, policy, budget, token, out receipt);
            token.ThrowIfCancellationRequested();
            if (!MatchesAlternative(alternative, basis, ids, policy))
                return Incomplete(CampaignCompositionReason.UnprovedRecalculation);
            if (alternative.Status == CampaignCompositionAlternativeStatus.Rejected)
            {
                if (alternative.RemainingDirectPayableMinor.HasValue || alternative.HasGrant.HasValue
                    || alternative.CommitmentFingerprint is not null || alternative.AdditionalDemands is not null || receipt is not null)
                    return Incomplete(CampaignCompositionReason.UnprovedRecalculation);
            }
            else if (alternative.Status == CampaignCompositionAlternativeStatus.Calculated)
            {
                if (alternative.RemainingDirectPayableMinor is not long remaining
                    || remaining < rules.PayableFloorMinor
                    || !CampaignRewardMath.TrySubtractMinor(basis.OriginalDirectPayableMinor, remaining, out var score)
                    || alternative.HasGrant is not bool grant
                    || !CampaignCanonicalWriter.IsFingerprint(alternative.CommitmentFingerprint)
                    || !grant && (score != 0 || alternative.AdditionalDemands is not { Count: 0 }))
                    return Incomplete(CampaignCompositionReason.UnprovedRecalculation);

                CampaignCompositionCapacityCheck capacityCheck;
                IReadOnlyList<CampaignCompositionAdditionalDemand> demands;
                if (selectedRepricer is not null)
                {
                    // Internal selected calculation checked the exact same frozen index and
                    // normalized the actual demands. Reuse that receipt; external repricers
                    // still go through the independent capacity check below.
                    if (receipt is null || receipt.InvocationBaselineFingerprint != basis.BaselineFingerprint
                        || receipt.Policy != policy.Identity || receipt.Currency != basis.Currency
                        || receipt.RemainingDirectPayableMinor != remaining || receipt.HasGrant != grant
                        || receipt.CommitmentFingerprint != alternative.CommitmentFingerprint
                        || !CampaignCanonicalWriter.IsFingerprint(receipt.SelectedEvidenceFingerprint)
                        || !receipt.CandidateIds.SequenceEqual(ids)
                        || !ReferenceEquals(receipt.Calculation.Capacity, capacities.Snapshot)
                        || !ReferenceEquals(receipt.Calculation.AdditionalDemands, alternative.AdditionalDemands))
                        return Incomplete(CampaignCompositionReason.UnprovedRecalculation);
                    demands = receipt.Calculation.AdditionalDemands;
                    capacityCheck = CampaignCompositionCapacityCheck.Fits;
                }
                else capacityCheck = capacities.Check(alternative.AdditionalDemands, budget, token, out demands);
                if (capacityCheck == CampaignCompositionCapacityCheck.Unknown)
                    return Incomplete(CampaignCompositionReason.UnprovedCapacity);
                if (capacityCheck == CampaignCompositionCapacityCheck.Fits && grant)
                {
                    if (rules.Objective == CampaignCompositionObjective.FirstEligibleByApprovedOrder)
                    {
                        // All earlier candidates were definitively rejected/no grant. A technical
                        // failure or unknown earlier result would have returned above, never fallen through.
                        winnerReceipt = receipt;
                        return new(CampaignCompositionStatus.Evaluated, CampaignCompositionReason.FirstEligible,
                            new(ids, remaining, score, alternative.CommitmentFingerprint!, demands));
                    }
                    if (score > bestScore)
                    {
                        bestScore = score;
                        best = new(ids, remaining, score, alternative.CommitmentFingerprint!, demands);
                        bestReceipt = receipt;
                        tie = false;
                    }
                    else if (score == bestScore && (best is null || rules.Priority != CampaignCompositionPriority.ExplicitOwnerOrder))
                    {
                        // A zero direct reduction with a real grant is a tie against the
                        // unchanged cart, not an implied preference for a free gift or points.
                        // Same score with different commitments never uses traversal IDs as a tie break.
                        if (best is null || best.CommitmentFingerprint != alternative.CommitmentFingerprint
                            || !SameDemands(best.AdditionalDemands, demands, budget, token)) tie = true;
                    }
                }
            }
            else return Incomplete(CampaignCompositionReason.UnprovedRecalculation);

            // Global exclusivity is definitive; it is safe to skip every descendant.
            if (!candidates[index].CombinableWithCampaigns) next = candidates.Length;
        }

        token.ThrowIfCancellationRequested();
        if (tie) return Block(CampaignCompositionReason.DifferentCommitmentsTie);
        if (best is null) return new(CampaignCompositionStatus.NoEligible, CampaignCompositionReason.NoGrant);
        if (selectedEvidence is not null && bestReceipt is null) return Incomplete(CampaignCompositionReason.UnprovedRecalculation);
        winnerReceipt = bestReceipt;
        return new(CampaignCompositionStatus.Evaluated, CampaignCompositionReason.ExactMaximum, best);
    }

    private static bool MatchesAlternative(CampaignCompositionAlternative? alternative,
        CampaignCompositionAuthorityFacts basis, IReadOnlyList<CampaignCompositionCandidateId> ids,
        CampaignCompositionPolicySnapshot policy) =>
        alternative is not null && alternative.BaselineFingerprint == basis.BaselineFingerprint
        && alternative.Policy == policy.Identity && alternative.Currency == basis.Currency
        && alternative.CandidateIds is not null && alternative.CandidateIds.Count == ids.Count
        && alternative.CandidateIds.SequenceEqual(ids);

    private static bool SameDemands(IReadOnlyList<CampaignCompositionAdditionalDemand> left,
        IReadOnlyList<CampaignCompositionAdditionalDemand> right, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (left.Count != right.Count) return false;
        budget.ChargeWork(left.Count);
        for (var i = 0; i < left.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (left[i] != right[i]) return false;
        }
        return true;
    }

    internal static bool GatesMatch(CampaignCompositionCandidate candidate, CampaignCompositionAuthorityFacts basis,
        CampaignCompositionPolicySnapshot policy, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        if (candidate.Gates is not { AllSatisfied: true } gates) return false;
        budget.ChargeWork((long)gates.Decisions.Count + candidate.RequiredGates.Count + CampaignExecutionGateCatalog.AlwaysRequired.Count);
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var gate in gates.Decisions)
        {
            token.ThrowIfCancellationRequested();
            if (gate is null || !CampaignExecutionGateCatalog.IsKnown(gate.GateId) || !ids.Add(gate.GateId)
                || gate.Status != CampaignGateStatus.SatisfiedByApprovedEvidence || gate.Reason != CampaignGateReason.Verified
                || gate.CampaignId != candidate.Id.CampaignId || gate.RevisionId != candidate.Id.RevisionId
                || gate.CommercialRevision != candidate.CommercialRevision || gate.Scope != basis.Scope
                || gate.Policy != policy.Identity || string.IsNullOrWhiteSpace(gate.ProofReference)
                || gate.EffectiveFrom is not { } from || gate.EffectiveTo is not { } to
                || from < policy.EffectiveFrom || to > policy.EffectiveTo || from > basis.EvaluatedAt || to <= basis.EvaluatedAt)
                return false;
            budget.ChargePayload(4L * gate.ProofReference.Length);
        }
        return CampaignExecutionGateCatalog.AlwaysRequired.All(ids.Contains) && candidate.RequiredGates.All(ids.Contains);
    }

    private static CampaignCompositionResult Incomplete(CampaignCompositionReason reason) =>
        new(CampaignCompositionStatus.IncompleteFacts, reason);

    private static CampaignCompositionResult Block(CampaignCompositionReason reason) =>
        new(CampaignCompositionStatus.PolicyBlocked, reason);
}
