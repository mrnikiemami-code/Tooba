using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>One aggregate order-cap evaluation per campaign. No interim plan hash, no
/// per-benefit cap reuse, and no partial protected application. Direct award changes
/// require a future full baseline replay; a single percentage credit can be recalculated
/// now only under the explicit approved preserve-direct rule.</summary>
internal static class CampaignSelectedOrderCapFence
{
    internal static bool TryReconcile(CampaignCompositionCandidate candidate, CampaignRewardSnapshotTerms terms,
        CampaignRewardScopeStamp stamp, CampaignCompositionRules rules,
        IEnumerable<CampaignSelectedMerchandiseStep> merchandise, IEnumerable<CampaignSelectedShippingStep> shipping,
        IReadOnlyList<CampaignSelectedDeferredDraft> deferred, ICampaignCompositionWorkBudget budget, CancellationToken token,
        out CampaignSelectedOrderCapReceipt? receipt, out IReadOnlyDictionary<Guid, CampaignSelectedCreditAward> awards,
        out CampaignSelectedDeferredPhaseReason reason)
    {
        receipt = null; awards = new Dictionary<Guid, CampaignSelectedCreditAward>();
        reason = CampaignSelectedDeferredPhaseReason.OrderCapUnproved;
        budget.ChargeWork(terms.Document.Benefits.Count);
        var expected = new Dictionary<Guid, CampaignRewardCostDimension>();
        foreach (var b in terms.Document.Benefits)
        {
            token.ThrowIfCancellationRequested();
            if (b.Form == CampaignContractRules.Tiered)
            {
                budget.ChargeWork(b.Tiers.Count);
                if (b.Tiers.Any(t => t.Components.Count > 0)) expected.Add(b.BenefitId, CampaignRewardCostDimension.Merchandise);
            }
            else if (CampaignRewardGoodsPolicy.Supports(b) || CampaignRewardSetPriceScopedPolicy.Supports(b)
                || CampaignRewardEconomicBundlePolicy.Supports(b))
                expected.Add(b.BenefitId, CampaignRewardCostDimension.Merchandise);
            else if (CampaignRewardShippingPolicy.Supports(b)) expected.Add(b.BenefitId, CampaignRewardCostDimension.Shipping);
            else if (CampaignRewardCreditPolicy.Supports(b)) expected.Add(b.BenefitId, CampaignRewardCostDimension.DeferredCredit);
        }

        var demands = new List<CampaignRewardOrderCapDemand>();
        var actual = new HashSet<Guid>();
        foreach (var m in merchandise)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            if (!expected.ContainsKey(m.Id.BenefitId))
            {
                // Gift-only tier has a merchandise-step witness but no monetary dimension.
                if (m.Family != CampaignSelectedMerchandiseFamily.Tier || m.DiscountMinor != 0) return false;
                continue;
            }
            if (!Add(m.Id, CampaignRewardCostDimension.Merchandise, m.DiscountMinor)) return false;
        }
        foreach (var s in shipping)
        {
            token.ThrowIfCancellationRequested();
            if (s.Proposal.Calculation is not { } calc || !Add(s.Id, CampaignRewardCostDimension.Shipping, calc.DiscountMinor)) return false;
        }
        var credits = new Dictionary<Guid, CampaignSelectedDeferredDraft>();
        foreach (var d in deferred)
        {
            token.ThrowIfCancellationRequested();
            if (d.Credit is not { } credit) continue;
            if (!credits.TryAdd(d.Id.BenefitId, d) || !Add(d.Id, CampaignRewardCostDimension.DeferredCredit, credit.RequestedMinor)) return false;
        }
        if (actual.Count != expected.Count) return false;
        // No ordering of direct awards is used to reduce them. Authorized order is safe
        // here iff all direct demands together fit and precisely one percentage credit is last.
        if (!CampaignRewardMath.TrySumMinor(demands.Where(d => d.Dimension != CampaignRewardCostDimension.DeferredCredit)
            .Select(d => d.RequestedMinor), out var direct)) return false;
        var cap = terms.Document.Limits?.MaxMonetaryPerOrderMinor;
        bool approved = rules.CreditOrderCap == CampaignCreditOrderCapRule.PreserveDirectThenSinglePercentageCredit
            && credits.Count == 1 && credits.Values.Single().Benefit.CreditKind == "percentage"
            && cap is long c && direct <= c;
        budget.ChargeWork((long)demands.Count + terms.Document.Benefits.Count + (terms.Document.Limits?.FunderLimits?.Count ?? 0));
        budget.ChargePayload(64L * (terms.Document.Limits?.FunderLimits?.Count ?? 0));
        var limit = CampaignRewardOrderCapPolicy.EvaluateSelectedDemands(terms, stamp,
            approved ? CampaignRewardOrderCapPolicyKind.AuthorizedSelectedOrder : CampaignRewardOrderCapPolicyKind.Unproved, demands);
        if (limit.Status is not (CampaignRewardOrderCapStatus.WithinCap or CampaignRewardOrderCapStatus.RequiresRecalculation)
            || limit.RequestedMinor is not long requested || limit.Allowances.Count != demands.Count)
        {
            reason = limit.Status == CampaignRewardOrderCapStatus.RequiresComposition
                ? CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved : reason;
            return false;
        }
        bool recalc = limit.Status == CampaignRewardOrderCapStatus.RequiresRecalculation;
        if (recalc && !approved) return false;
        var final = new Dictionary<Guid, CampaignSelectedCreditAward>();
        long total = 0;
        for (int i = 0; i < demands.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(1);
            var d = demands[i];
            var a = limit.Allowances[i];
            if (a.BenefitId != d.BenefitId || a.Dimension != d.Dimension || a.RequestedMinor != d.RequestedMinor
                || !CampaignRewardMath.IsMinor(a.CeilingMinor) || a.CeilingMinor > d.RequestedMinor) return false;
            long award = a.CeilingMinor;
            if (d.Dimension == CampaignRewardCostDimension.DeferredCredit)
            {
                var work = credits[d.BenefitId];
                var credit = work.Credit!;
                long? allowance = cap.HasValue ? a.CeilingMinor : null;
                // Fresh arithmetic on the already reconciled net; no amended authored
                // terms, arbitrary rescaling or subtracting credit from current payable.
                if (credit.CampaignOrderCapMinor != cap
                    || !CampaignRewardCreditPolicy.TryRequested(work.Benefit, work.Net.NetMinor, credit.BenefitCapMinor, out var recalculated)
                    || recalculated != d.RequestedMinor
                    || !CampaignRewardCreditPolicy.TryApplyAllowance(recalculated, cap, allowance, out award)
                    || award != a.CeilingMinor) return false;
                final.Add(d.BenefitId, new(credit, award, allowance));
            }
            else if (award != d.RequestedMinor)
            {
                reason = CampaignSelectedDeferredPhaseReason.OrderCapRecalculationUnproved;
                return false;
            }
            if (!CampaignRewardMath.TryAddMinor(total, award, out total)) return false;
        }
        if (cap is long ceiling && total > ceiling || !recalc && total != requested || recalc && total >= requested)
            return false;
        receipt = new(candidate.Id, cap, requested, total, recalc, limit.Allowances);
        awards = final;
        return true;

        bool Add(CampaignSelectedBenefitId id, CampaignRewardCostDimension dimension, long amount)
        {
            budget.ChargeWork(1); budget.ChargePayload(48);
            if (id.CandidateId != candidate.Id || !expected.TryGetValue(id.BenefitId, out var type) || type != dimension
                || !actual.Add(id.BenefitId) || !CampaignRewardMath.IsMinor(amount)) return false;
            demands.Add(new(id.BenefitId, dimension, amount));
            return true;
        }
    }
}
