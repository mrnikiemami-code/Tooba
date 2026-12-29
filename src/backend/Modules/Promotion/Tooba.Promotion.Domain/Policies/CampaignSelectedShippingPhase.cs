using System.Collections;
using System.Collections.ObjectModel;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Price the exact selected shipping groups after goods and gifts, in the same
/// invocation. Never accept an independent proposal, caller preview or carrier tariff.</summary>
internal static class CampaignSelectedShippingPhase
{
    internal static CampaignSelectedShippingPhaseResult Calculate(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? giftEvidence,
        CampaignSelectedShippingOwnerEvidence? shippingEvidence, ICampaignCompositionWorkBudget budget, CancellationToken token)
        => CalculateForDeferredPhase(basis, authority, selected, policy, giftEvidence, shippingEvidence, budget, token, out _);

    internal static CampaignSelectedShippingPhaseResult CalculateForDeferredPhase(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? giftEvidence,
        CampaignSelectedShippingOwnerEvidence? shippingEvidence, ICampaignCompositionWorkBudget budget, CancellationToken token,
        out CampaignSelectedMerchandiseExecution? completed, CampaignSelectedOrderCapReplay? replay = null, CampaignSelectedSearchPreparation? prepared = null)
    {
        completed = null;
        token.ThrowIfCancellationRequested();
        try
        {
            var gifts = CampaignSelectedGiftPhase.CalculateForShippingPhase(basis, authority, selected, policy,
                giftEvidence, budget, token, out var execution, replay, prepared);
            if (gifts.Preview is not { } preview || execution is null)
                return new(gifts.Status switch
                {
                    CampaignSelectedGiftPhaseStatus.ResourceLimit => CampaignSelectedShippingPhaseStatus.ResourceLimit,
                    CampaignSelectedGiftPhaseStatus.PolicyBlocked => CampaignSelectedShippingPhaseStatus.PolicyBlocked,
                    CampaignSelectedGiftPhaseStatus.ChoiceRequired => CampaignSelectedShippingPhaseStatus.ChoiceRequired,
                    _ => CampaignSelectedShippingPhaseStatus.IncompleteFacts
                }, CampaignSelectedShippingPhaseReason.GiftStageBlocked, GiftReason: gifts.Reason, MerchandiseReason: gifts.MerchandiseReason);
            var shipping = prepared is null
                ? CampaignSelectedShippingBasisFence.Prepare(basis!, execution.Authority, policy!, shippingEvidence, budget, token)
                : prepared.ResolveShipping(shippingEvidence, execution.Authority);
            if (shipping is null) return Fail(CampaignSelectedShippingPhaseReason.UnprovedShippingBasis);
            var result = CalculateCore(selected!, preview, execution, shipping, budget, token, replay);
            if (result.Status == CampaignSelectedShippingPhaseStatus.Prepared && result.Preview is not null) completed = execution;
            return result;
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return Fail(CampaignSelectedShippingPhaseReason.ResourceExhausted, CampaignSelectedShippingPhaseStatus.ResourceLimit);
        }
    }

    private static CampaignSelectedShippingPhaseResult CalculateCore(IReadOnlyList<CampaignSelectedMerchandiseCampaign> selected,
        CampaignSelectedGiftPhasePreview gifts, CampaignSelectedMerchandiseExecution execution,
        CampaignSelectedShippingBasis shipping, ICampaignCompositionWorkBudget budget, CancellationToken token, CampaignSelectedOrderCapReplay? replay)
    {
        var authority = execution.Authority;
        var selection = shipping.Selection;
        budget.ChargeWork((long)selected.Count + gifts.DeferredBenefits.Count);
        var sources = selected.ToDictionary(s => s.Candidate.Id);
        var pending = gifts.DeferredBenefits.ToHashSet();
        var steps = new List<CampaignSelectedShippingStep>();
        var groups = shipping.GroupsById;
        var remaining = new Dictionary<Guid, long>();
        var readGroups = new HashSet<Guid>();
        long totalDiscount = 0;
        foreach (var candidate in execution.Candidates)
        {
            token.ThrowIfCancellationRequested();
            var terms = sources[candidate.Id].Terms;
            budget.ChargeWork((long)terms.Document.Benefits.Count + candidate.Gates!.Decisions.Count);
            var benefits = terms.Document.Benefits.Where(CampaignRewardShippingPolicy.Supports).ToArray();
            if (benefits.Length == 0) continue;
            var projected = CampaignSelectedShippingBasisFence.Project(shipping, candidate, budget, token);
            if (projected is null) return Fail(CampaignSelectedShippingPhaseReason.UnprovedShippingBasis);
            var gates = candidate.Gates.Decisions.Select(d => d.GateId).ToHashSet(StringComparer.Ordinal);
            var stamp = new CampaignRewardScopeStamp(authority.CartId, authority.CartVersion, candidate.Id.CampaignId,
                candidate.Id.RevisionId, candidate.TermsFingerprint, authority.Currency.Code!, authority.Currency.Scale,
                candidate.MatchedLineIds);
            CampaignCompositionInputFreeze.ChargeSort(benefits.Length, budget);
            foreach (var benefit in benefits.OrderBy(b => b.BenefitId))
            {
                token.ThrowIfCancellationRequested();
                var id = new CampaignSelectedBenefitId(candidate.Id, benefit.BenefitId);
                if (!pending.Remove(id)) return Fail(CampaignSelectedShippingPhaseReason.ShippingCalculationUnproved);
                // The complete owner partition was already verified. Only candidate-intersecting
                // full groups and explicit non-shippable matched lines reach the same S13 allocator.
                budget.ChargeWork((long)projected.Groups.Count + projected.NonShippablePaidLineIds!.Count
                    + candidate.MatchedLineIds.Count + terms.Document.Benefits.Count + (benefit.ShippingMethods?.Count ?? 0));
                foreach (var group in projected.Groups)
                {
                    token.ThrowIfCancellationRequested();
                    budget.ChargeWork(group.PaidLineIds.Count);
                    CampaignCompositionInputFreeze.ChargeSort(group.PaidLineIds.Count, budget);
                }
                CampaignCompositionInputFreeze.ChargeSort(projected.Groups.Count, budget);
                var proposal = CampaignRewardShippingPolicy.CalculateSelectedDemand(terms, benefit, stamp, authority.Currency.Scale,
                    authority.EvaluatedAt, shipping.PaidSellers, projected, replay?.Ceiling(id, CampaignRewardCostDimension.Shipping));
                token.ThrowIfCancellationRequested();
                if (proposal.Status is not (CampaignRewardDeferredStatus.Calculated or CampaignRewardDeferredStatus.NoAward)
                    || proposal.BenefitId != benefit.BenefitId || proposal.Calculation is not { } calc
                    || !CampaignRewardDeferredBasisPolicy.MatchesScope(proposal.Scope, stamp)
                    || (proposal.Status == CampaignRewardDeferredStatus.NoAward) != (calc.DiscountMinor == 0))
                    return Fail(CampaignSelectedShippingPhaseReason.ShippingCalculationUnproved);
                budget.ChargeWork(proposal.ExecutionGates.Count);
                if (proposal.ExecutionGates.Any(g => !gates.Contains(g)))
                    return Fail(CampaignSelectedShippingPhaseReason.MissingGateEvidence, CampaignSelectedShippingPhaseStatus.PolicyBlocked);

                var slices = new List<CampaignSelectedQuantitySlice>();
                long eligibleFee = 0, allocated = 0;
                foreach (var row in calc.Groups)
                {
                    token.ThrowIfCancellationRequested();
                    budget.ChargeWork(1L + row.PaidLineIds.Count);
                    budget.ChargePayload(96L + 16L * row.PaidLineIds.Count);
                    if (!groups.TryGetValue(row.Charge.GroupId, out var original) || original.Charge != row.Charge
                        || !original.PaidLineIds.SequenceEqual(row.PaidLineIds)
                        || !CampaignRewardMath.TryAddMinor(eligibleFee, row.Charge.ChargeMinor, out eligibleFee)
                        || !CampaignRewardMath.TryAddMinor(allocated, row.DiscountMinor, out allocated)
                        || !CampaignRewardMath.TrySubtractMinor(row.Charge.ChargeMinor, row.DiscountMinor, out var after))
                        return Fail(CampaignSelectedShippingPhaseReason.ShippingAttributionUnproved);
                    // Every eligible group is a read dependency, even if this particular
                    // allocation is zero. Without an approved intra-shipping priority,
                    // no second benefit may price the same original group.
                    if (!readGroups.Add(row.Charge.GroupId))
                        return Fail(CampaignSelectedShippingPhaseReason.SharedShipmentOrderUnproved, CampaignSelectedShippingPhaseStatus.PolicyBlocked);
                    budget.ChargePayload(32);
                    remaining.Add(row.Charge.GroupId, after);
                    if (row.DiscountMinor > 0)
                    {
                        var resource = shipping.ResourcesByGroup[row.Charge.GroupId];
                        slices.Add(new(resource.Key, 0, 0, 1));
                    }
                }
                if (allocated != calc.DiscountMinor || eligibleFee != calc.EligibleChargeMinor
                    || !CampaignRewardMath.TryAddMinor(totalDiscount, allocated, out totalDiscount))
                    return Fail(CampaignSelectedShippingPhaseReason.ShippingAttributionUnproved);
                steps.Add(new(id, proposal, slices.AsReadOnly()));
            }
        }
        var deferred = gifts.DeferredBenefits.Where(pending.Contains).ToArray();
        if (!CampaignSelectedMerchandiseInvariantFence.Matches(execution.Candidates, gifts.Merchandise.Steps, deferred,
            budget, token, gifts.Gifts, steps))
            return Fail(CampaignSelectedShippingPhaseReason.InvariantClaimsUnproved);
        // Each group was applied at most once and every row reconciled against its original
        // authoritative charge. The sparse overrides therefore conserve the original total.
        if (!CampaignRewardMath.TrySubtractMinor(shipping.OriginalChargeMinor, totalDiscount, out var netShipping)
            || !CampaignRewardMath.TryAddMinor(gifts.Merchandise.RemainingMinor, netShipping, out var direct)
            || !CampaignRewardMath.TrySubtractMinor(authority.OriginalDirectPayableMinor, direct, out var directSaving)
            || !CampaignRewardMath.TrySubtractMinor(gifts.Merchandise.OriginalMinor, gifts.Merchandise.RemainingMinor, out var merchandiseSaving)
            || !CampaignRewardMath.TryAddMinor(merchandiseSaving, totalDiscount, out var expectedSaving)
            || directSaving != expectedSaving)
            return Fail(CampaignSelectedShippingPhaseReason.ShippingAttributionUnproved);
        var balances = new BalanceView(selection.Groups, new ReadOnlyDictionary<Guid, long>(remaining));
        return new(CampaignSelectedShippingPhaseStatus.Prepared, CampaignSelectedShippingPhaseReason.Prepared,
            new(gifts, shipping.OriginalChargeMinor, netShipping, authority.OriginalDirectPayableMinor, direct,
                balances, steps.AsReadOnly(), Array.AsReadOnly(deferred)));
    }

    // Complete immutable balances are available for diagnostics/commitment readers without
    // allocating a new full partition for every alternative. Overrides never mutate after return.
    private sealed class BalanceView(IReadOnlyList<CampaignRewardShippingGroup> groups, IReadOnlyDictionary<Guid, long> overrides)
        : IReadOnlyList<CampaignSelectedShippingGroupBalance>
    {
        public int Count => groups.Count;
        public CampaignSelectedShippingGroupBalance this[int index]
        {
            get
            {
                var g = groups[index];
                return new(g.Charge!, g.PaidLineIds, overrides.GetValueOrDefault(g.GroupId, g.Charge!.ChargeMinor));
            }
        }
        public IEnumerator<CampaignSelectedShippingGroupBalance> GetEnumerator()
        {
            for (int i = 0; i < Count; i++) yield return this[i];
        }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static CampaignSelectedShippingPhaseResult Fail(CampaignSelectedShippingPhaseReason reason,
        CampaignSelectedShippingPhaseStatus status = CampaignSelectedShippingPhaseStatus.IncompleteFacts) => new(status, reason);
}
