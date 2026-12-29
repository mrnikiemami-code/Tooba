using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Selected cost/funding from the same final calculation, never a combination
/// of independently priced benefit diagnostics. Capacity and final commitment follow.</summary>
internal static class CampaignSelectedCostPhase
{
    internal static CampaignSelectedCostPhaseResult Calculate(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? giftEvidence,
        CampaignSelectedShippingOwnerEvidence? shippingEvidence, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence>? deferredEvidence,
        IReadOnlyList<CampaignSelectedFundingOwnerEvidence>? fundingEvidence, ICampaignCompositionWorkBudget budget, CancellationToken token)
        => CalculateForCapacityPhase(basis, authority, selected, policy, giftEvidence, shippingEvidence,
            deferredEvidence, fundingEvidence, budget, token, out _);

    internal static CampaignSelectedCostPhaseResult CalculateForCapacityPhase(CampaignSelectedMerchandiseBasis? basis,
        CampaignCompositionAuthorityFacts? authority, IReadOnlyList<CampaignSelectedMerchandiseCampaign>? selected,
        CampaignCompositionPolicySnapshot? policy, IReadOnlyList<CampaignSelectedGiftOwnerEvidence>? giftEvidence,
        CampaignSelectedShippingOwnerEvidence? shippingEvidence, IReadOnlyList<CampaignSelectedDeferredOwnerEvidence>? deferredEvidence,
        IReadOnlyList<CampaignSelectedFundingOwnerEvidence>? fundingEvidence, ICampaignCompositionWorkBudget budget,
        CancellationToken token, out CampaignSelectedMerchandiseExecution? completed, CampaignSelectedSearchPreparation? prepared = null)
    {
        completed = null;
        token.ThrowIfCancellationRequested();
        try
        {
            var deferred = CampaignSelectedDeferredPhase.CalculateForCostPhase(basis, authority, selected, policy, giftEvidence,
                shippingEvidence, deferredEvidence, budget, token, out var execution, prepared);
            if (deferred.Preview is not { } preview || execution is null)
                return new(deferred.Status switch
                {
                    CampaignSelectedDeferredPhaseStatus.PolicyBlocked => CampaignSelectedCostPhaseStatus.PolicyBlocked,
                    CampaignSelectedDeferredPhaseStatus.ChoiceRequired => CampaignSelectedCostPhaseStatus.ChoiceRequired,
                    CampaignSelectedDeferredPhaseStatus.ResourceLimit => CampaignSelectedCostPhaseStatus.ResourceLimit,
                    _ => CampaignSelectedCostPhaseStatus.IncompleteFacts
                }, CampaignSelectedCostPhaseReason.DeferredStageBlocked, DeferredReason: deferred.Reason);
            var result = CalculateCore(basis!, selected!, policy!, giftEvidence!, fundingEvidence, preview, execution, budget, token);
            if (result.Status == CampaignSelectedCostPhaseStatus.Prepared && result.Preview is not null) completed = execution;
            return result;
        }
        catch (CampaignCompositionBudgetExceededException)
        {
            token.ThrowIfCancellationRequested();
            return Fail(CampaignSelectedCostPhaseReason.ResourceExhausted, CampaignSelectedCostPhaseStatus.ResourceLimit);
        }
    }

    private static CampaignSelectedCostPhaseResult CalculateCore(CampaignSelectedMerchandiseBasis basis,
        IReadOnlyList<CampaignSelectedMerchandiseCampaign> selected, CampaignCompositionPolicySnapshot policy,
        IReadOnlyList<CampaignSelectedGiftOwnerEvidence> gifts, IReadOnlyList<CampaignSelectedFundingOwnerEvidence>? evidence,
        CampaignSelectedDeferredPhasePreview preview, CampaignSelectedMerchandiseExecution execution,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        if (evidence is null) return Fail(CampaignSelectedCostPhaseReason.FundingOwnerUnproved);
        var authority = execution.Authority;
        var ship = preview.ShippingPhase;
        var merch = ship.GiftPhase.Merchandise;
        budget.ChargeWork((long)selected.Count + gifts.Count + evidence.Count + merch.Steps.Count + ship.GiftPhase.Gifts.Count
            + ship.Shipping.Count + preview.Deferred.Count + preview.OrderCaps.Count);
        var sources = selected.ToDictionary(s => s.Candidate.Id);
        var giftProofs = gifts.ToDictionary(g => g.Id);
        var proofs = new Dictionary<CampaignCompositionCandidateId, CampaignSelectedFundingOwnerEvidence>();
        foreach (var e in evidence)
        {
            token.ThrowIfCancellationRequested();
            if (e?.Id is null || !proofs.TryAdd(e.Id, e)) return Fail(CampaignSelectedCostPhaseReason.FundingOwnerUnproved);
        }
        var moneyRows = merch.Steps.ToLookup(s => s.Id.CandidateId);
        var giftRows = ship.GiftPhase.Gifts.ToLookup(s => s.Id.CandidateId);
        var shipRows = ship.Shipping.ToLookup(s => s.Id.CandidateId);
        var deferredRows = preview.Deferred.ToLookup(s => s.Id.CandidateId);
        var capRows = preview.OrderCaps.ToDictionary(c => c.CandidateId);
        var output = new List<CampaignSelectedCampaignFunding>();
        long allCost = 0, allDirect = 0, allGift = 0, allCredit = 0;
        var marketplace = basis.Scope.Edition == ToobaEdition.Marketplace;
        foreach (var candidate in execution.Candidates)
        {
            token.ThrowIfCancellationRequested();
            var source = sources[candidate.Id] with { Candidate = candidate };
            var terms = source.Terms;
            if (!proofs.Remove(candidate.Id, out var proof) || !Matches(source, authority, policy, proof, budget, token))
                return Fail(CampaignSelectedCostPhaseReason.FundingOwnerUnproved);
            if (giftProofs.TryGetValue(candidate.Id, out var giftProof))
            {
                var partners = giftProof.Facts.EligiblePartnerIds ?? [];
                budget.ChargeWork(partners.Count);
                if (!partners.ToHashSet().SetEquals(proof.EligiblePartnerIds))
                    return Fail(CampaignSelectedCostPhaseReason.FundingOwnerUnproved);
            }
            if (!CampaignSelectedMerchandiseCalculator.TryProject(basis, candidate, merch.RemainingByLine,
                budget, token, out var full) || full is null)
                return Fail(CampaignSelectedCostPhaseReason.CostAttributionUnproved);
            var stamp = new CampaignRewardScopeStamp(authority.CartId, authority.CartVersion, candidate.Id.CampaignId,
                candidate.Id.RevisionId, candidate.TermsFingerprint, authority.Currency.Code!, authority.Currency.Scale,
                candidate.MatchedLineIds);
            var costs = CampaignRewardCostPolicy.ProjectSelected(source, stamp, full, moneyRows[candidate.Id], giftRows[candidate.Id],
                shipRows[candidate.Id], deferredRows[candidate.Id], budget, token);
            if (costs is null || costs.Count != terms.Document.Benefits.Count) return Fail(CampaignSelectedCostPhaseReason.CostAttributionUnproved);
            if (costs.Any(c => c.Vector.LoyaltyPoints is > 0))
                return Fail(CampaignSelectedCostPhaseReason.PointsValuationUnproved, CampaignSelectedCostPhaseStatus.PolicyBlocked);
            if (!CampaignRewardLimitPolicy.TryRead(terms.Document.Limits, out var limits) || limits is null)
                return Fail(CampaignSelectedCostPhaseReason.FundingUnproved);
            if (terms.Document.FundingPlans is null) return Fail(CampaignSelectedCostPhaseReason.FundingUnproved);
            var benefits = terms.Document.Benefits.ToDictionary(b => b.BenefitId);
            budget.ChargeWork((long)benefits.Count + terms.Document.FundingPlans.Count + limits.FunderLimits.Count);
            foreach (var plan in terms.Document.FundingPlans)
            {
                token.ThrowIfCancellationRequested();
                if (plan?.Allocations is null) return Fail(CampaignSelectedCostPhaseReason.FundingUnproved);
                budget.ChargeWork(plan.Allocations.Count);
            }
            var plans = CampaignRewardFundingPlanIndex.Create(terms);
            var funded = new List<CampaignSelectedBenefitFunding>();
            var frozenPlans = new Dictionary<Guid, FundingPlanInput>();
            var gates = candidate.Gates!.Decisions.Select(g => g.GateId).ToHashSet(StringComparer.Ordinal);
            var providers = new Dictionary<(string Kind, Guid? Provider), (long Amount, CampaignRewardFunderLimitMatch Limit)>();
            long costTotal = 0, direct = 0, gift = 0, credit = 0, fundedTotal = 0;
            foreach (var cost in costs)
            {
                token.ThrowIfCancellationRequested();
                var v = cost.Vector;
                if (v.MonetaryValuationUnproved || !CampaignRewardMath.TrySumMinor([v.MerchandiseMinor!.Value, v.ShippingMinor!.Value,
                    v.GiftCostMinor!.Value, v.DeferredCreditMinor!.Value], out var total)
                    || !CampaignRewardMath.TryAddMinor(costTotal, total, out costTotal)
                    || !CampaignRewardMath.TryAddMinor(direct, v.MerchandiseMinor.Value, out direct)
                    || !CampaignRewardMath.TryAddMinor(direct, v.ShippingMinor.Value, out direct)
                    || !CampaignRewardMath.TryAddMinor(gift, v.GiftCostMinor.Value, out gift)
                    || !CampaignRewardMath.TryAddMinor(credit, v.DeferredCreditMinor.Value, out credit))
                    return Fail(CampaignSelectedCostPhaseReason.FundingTotalUnproved);
                var benefit = benefits[cost.Id.BenefitId];
                var plan = plans.Resolve(benefit.BenefitId);
                budget.ChargeWork((long)benefits.Count + limits.FunderLimits.Count + proof.EligiblePartnerIds.Count
                    + (giftProof?.Facts.Gifts?.Count ?? 0));
                budget.ChargeProduct(cost.Portions.Count, 8L + (plan?.Allocations.Count ?? 0));
                var funding = CampaignRewardFundingPolicy.CalculateSelected(terms, benefit, plans, limits,
                    proof.EligiblePartnerIds, giftProof?.Facts.Gifts, marketplace, v, cost.Portions);
                if (funding.Status is not (CampaignRewardFundingStatus.Provisional or CampaignRewardFundingStatus.NotRequiredForZeroAward)
                    || funding.ExecutionGates.Any(g => !gates.Contains(g)))
                    return Fail(CampaignSelectedCostPhaseReason.FundingUnproved, CampaignSelectedCostPhaseStatus.PolicyBlocked, funding.Reason);
                budget.ChargeWork(funding.Shares.Count);
                if (!CampaignRewardMath.TrySumMinor(funding.Shares.Select(s => s.Minor), out var shareTotal)
                    || shareTotal != total || !CampaignRewardMath.TryAddMinor(fundedTotal, shareTotal, out fundedTotal))
                    return Fail(CampaignSelectedCostPhaseReason.FundingTotalUnproved);
                foreach (var share in funding.Shares)
                {
                    token.ThrowIfCancellationRequested();
                    budget.ChargeWork(1); budget.ChargePayload(96);
                    var key = (Kind: share.PartyType, Provider: share.ProviderPartyId);
                    if (!providers.TryGetValue(key, out var current))
                    {
                        budget.ChargeWork(limits.FunderLimits.Count);
                        if (!CampaignRewardLimitPolicy.TryResolveFunder(limits, key.Kind, key.Provider, out var limit)
                            || limit is null) return Fail(CampaignSelectedCostPhaseReason.FundingTotalUnproved);
                        current = (0, limit);
                    }
                    if (share.Limit != current.Limit || !CampaignRewardMath.TryAddMinor(current.Amount, share.Minor, out var sum))
                        return Fail(CampaignSelectedCostPhaseReason.FundingTotalUnproved);
                    providers[key] = (sum, current.Limit);
                }
                if (plan is null || funding.PlanId != plan.PlanId)
                    return Fail(CampaignSelectedCostPhaseReason.FundingTotalUnproved);
                if (!frozenPlans.TryGetValue(plan.PlanId, out var frozenPlan))
                {
                    budget.ChargeWork(plan.Allocations.Count);
                    frozenPlan = plan with { Allocations = Array.AsReadOnly(plan.Allocations.ToArray()) };
                    frozenPlans.Add(plan.PlanId, frozenPlan);
                }
                funded.Add(new(cost, funding, frozenPlan));
            }
            if (limits.BudgetCapMinor is long budgetCap && costTotal > budgetCap)
                return Fail(CampaignSelectedCostPhaseReason.AuthoredBudgetExceeded, CampaignSelectedCostPhaseStatus.PolicyBlocked);
            var funders = new List<CampaignSelectedFunderCost>();
            CampaignCompositionInputFreeze.ChargeSort(providers.Count, budget);
            foreach (var (key, value) in providers.OrderBy(p => p.Key.Kind, StringComparer.Ordinal).ThenBy(p => p.Key.Provider))
            {
                token.ThrowIfCancellationRequested();
                if (value.Limit.CapMinor is long cap && value.Amount > cap)
                    return Fail(CampaignSelectedCostPhaseReason.AuthoredFunderLimitExceeded, CampaignSelectedCostPhaseStatus.PolicyBlocked);
                funders.Add(new(key.Kind, key.Provider, value.Amount, value.Limit));
            }
            if (costTotal != fundedTotal || !CampaignRewardMath.TrySumMinor(funders.Select(f => f.Minor), out var providerTotal)
                || providerTotal != costTotal || !capRows.Remove(candidate.Id, out var capReceipt)
                || !CampaignRewardMath.TryAddMinor(direct, credit, out var capTotal) || capTotal != capReceipt.AwardedMinor
                || !CampaignRewardMath.TryAddMinor(allCost, costTotal, out allCost)
                || !CampaignRewardMath.TryAddMinor(allDirect, direct, out allDirect)
                || !CampaignRewardMath.TryAddMinor(allGift, gift, out allGift)
                || !CampaignRewardMath.TryAddMinor(allCredit, credit, out allCredit))
                return Fail(CampaignSelectedCostPhaseReason.FundingTotalUnproved);
            output.Add(new(candidate.Id, costTotal, limits, funded.AsReadOnly(), funders.AsReadOnly()));
        }
        if (proofs.Count != 0 || capRows.Count != 0
            || !CampaignRewardMath.TrySubtractMinor(ship.OriginalDirectPayableMinor, ship.RemainingDirectPayableMinor, out var saving)
            || saving != allDirect || ship.GiftPhase.Aggregate.ProposedCostMinor != allGift
            || !CampaignRewardMath.TrySumMinor(preview.Deferred.Where(d => d.Credit is not null).Select(d => d.Credit!.AwardMinor), out var expectedCredit)
            || expectedCredit != allCredit || !CampaignRewardMath.TrySumMinor([allDirect, allGift, allCredit], out var expected)
            || expected != allCost) return Fail(CampaignSelectedCostPhaseReason.FundingTotalUnproved);
        return new(CampaignSelectedCostPhaseStatus.Prepared, CampaignSelectedCostPhaseReason.Prepared,
            new(preview, output.AsReadOnly(), allCost));
    }

    private static bool Matches(CampaignSelectedMerchandiseCampaign source, CampaignCompositionAuthorityFacts authority,
        CampaignCompositionPolicySnapshot policy, CampaignSelectedFundingOwnerEvidence proof,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var c = source.Candidate;
        if (proof.Id != c.Id || proof.CommercialRevision != c.CommercialRevision || proof.TermsFingerprint != c.TermsFingerprint
            || !CampaignCanonicalWriter.IsFingerprint(source.PayloadHash) || proof.PayloadHash != source.PayloadHash
            || proof.Scope != authority.Scope || proof.CartId != authority.CartId || proof.CartVersion != authority.CartVersion
            || proof.EvaluatedAt != authority.EvaluatedAt || proof.Currency != authority.Currency
            || proof.BaselineFingerprint != authority.BaselineFingerprint || proof.Policy != policy.Identity
            || authority.SalesChannel is not > 0 || proof.SalesChannel != authority.SalesChannel
            || string.IsNullOrWhiteSpace(proof.FundingProofReference) || proof.EligiblePartnerIds is null) return false;
        budget.ChargeWork((long)c.Gates!.Decisions.Count + proof.EligiblePartnerIds.Count);
        var gate = c.Gates.Decisions.SingleOrDefault(g => g.GateId == "GATE-BUDGET-FUNDING-RESIDUAL-REFUND");
        if (gate is not { Status: CampaignGateStatus.SatisfiedByApprovedEvidence } || gate.ProofReference != proof.FundingProofReference)
            return false;
        var ids = new HashSet<Guid>();
        foreach (var id in proof.EligiblePartnerIds)
        {
            token.ThrowIfCancellationRequested();
            if (id == Guid.Empty || !ids.Add(id)) return false;
        }
        return true;
    }

    private static CampaignSelectedCostPhaseResult Fail(CampaignSelectedCostPhaseReason reason,
        CampaignSelectedCostPhaseStatus status = CampaignSelectedCostPhaseStatus.IncompleteFacts, string? fundingReason = null) =>
        new(status, reason, FundingReason: fundingReason);
}
