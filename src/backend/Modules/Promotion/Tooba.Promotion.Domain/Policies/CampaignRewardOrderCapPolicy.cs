using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>One campaign order cap across a trusted future S14 selected plan.
/// No best-deal selection, arbitrary priority, or partial protected promise.</summary>
public static class CampaignRewardOrderCapPolicy
{
    private static readonly IReadOnlyList<string> Gates = Array.AsReadOnly(new[]
        { "GATE-BUDGET-FUNDING-RESIDUAL-REFUND", "GATE-COMPOSITION-CONFLICT" });

    internal static bool IsOrderDimension(CampaignRewardCostDimension dimension) =>
        dimension is CampaignRewardCostDimension.Merchandise or CampaignRewardCostDimension.Shipping
            or CampaignRewardCostDimension.DeferredCredit;

    private static bool MatchesDimension(BenefitInput benefit, CampaignRewardCostDimension dimension) =>
        dimension switch
        {
            CampaignRewardCostDimension.Merchandise => benefit.Form == CampaignContractRules.Tiered
                ? benefit.Tiers.Any(t => t.Components.Count > 0)
                : benefit.Form == "single" && benefit.Family is "percentage_off" or "fixed_amount_off" or "set_price",
            CampaignRewardCostDimension.Shipping => CampaignRewardShippingPolicy.Supports(benefit),
            CampaignRewardCostDimension.DeferredCredit => CampaignRewardCreditPolicy.Supports(benefit),
            _ => false
        };

    // Conservative protection: a mixed/fixed tier is not re-written as a percent
    // award. S14 may recompute a different set of complete applications with its
    // actual selected context, but this policy cannot fragment one.
    internal static bool IsDivisible(BenefitInput benefit, CampaignRewardCostDimension dimension) =>
        dimension switch
        {
            CampaignRewardCostDimension.Merchandise => benefit.Form == CampaignContractRules.Tiered
                ? benefit.Tiers.Count > 0 && benefit.Tiers.All(t => t.Gifts.Count == 0
                    && t.Components.All(c => c.ComponentKind == "percentage"))
                : benefit.Family == "percentage_off",
            CampaignRewardCostDimension.Shipping => benefit.ShippingDiscountKind == "percentage",
            CampaignRewardCostDimension.DeferredCredit => benefit.CreditKind == "percentage",
            _ => false
        };

    internal static IReadOnlyList<string> RequiredGates => Gates;

    /// <summary>سقف مصوب سفارش را بر نتیجه مزایا اعمال می‌کند.</summary>
    public static CampaignRewardOrderCapProposal ApplyOrderCap(CampaignRewardSnapshotTerms terms,
        CampaignRewardScopeStamp scope, CampaignRewardOrderCapSelection? selected)
    {
        bool identityValid = selected is not null && selected.Scope is not null
            && CampaignRewardDeferredBasisPolicy.MatchesScope(selected.Scope, scope)
            && selected.SelectedPlanId != Guid.Empty
            && CampaignRewardDeferredBasisPolicy.ValidFingerprint(selected.SelectedPlanFingerprint);
        var result = Evaluate(terms, scope, selected?.Policy, selected?.OrderedDemands, selected is not null, identityValid);
        return new(scope, selected?.SelectedPlanId, selected?.SelectedPlanFingerprint, result.Status, result.Reason,
            result.OrderCapMinor, result.RequestedMinor, result.Allowances, Gates);
    }

    // Same cap arithmetic, before a final economic PlanId/PlanFingerprint can exist.
    // Internal callers must supply actual demand rows from the same invocation.
    internal static CampaignSelectedOrderCapEvaluation EvaluateSelectedDemands(CampaignRewardSnapshotTerms terms,
        CampaignRewardScopeStamp scope, CampaignRewardOrderCapPolicyKind policy,
        IReadOnlyList<CampaignRewardOrderCapDemand> demands) => Evaluate(terms, scope, policy, demands, true, true);

    private static CampaignSelectedOrderCapEvaluation Evaluate(CampaignRewardSnapshotTerms terms,
        CampaignRewardScopeStamp scope, CampaignRewardOrderCapPolicyKind? policy,
        IReadOnlyList<CampaignRewardOrderCapDemand>? demands, bool provided, bool identityValid)
    {
        long? cap = null, requested = null;
        CampaignSelectedOrderCapEvaluation Result(CampaignRewardOrderCapStatus status, string reason,
            IReadOnlyList<CampaignRewardOrderCapAllowance>? allowances = null) =>
            new(status, reason, cap, requested, allowances ?? []);
        if (!CampaignRewardDeferredBasisPolicy.MatchesTerms(scope, terms)
            || !CampaignRewardLimitPolicy.TryRead(terms.Document.Limits, out var limits) || limits is null)
            return Result(CampaignRewardOrderCapStatus.Invalid, "ORDER_CAP_TERMS_UNPROVED");
        cap = limits.MaxMonetaryPerOrderMinor;
        if (!provided)
            return Result(CampaignRewardOrderCapStatus.RequiresComposition, "ORDER_CAP_SELECTED_PLAN_REQUIRED");
        if (!identityValid || policy is null || !Enum.IsDefined(policy.Value) || demands is null)
            return Result(CampaignRewardOrderCapStatus.Invalid, "ORDER_CAP_SELECTED_PLAN_INVALID");

        var termsById = terms.Document.Benefits.ToLookup(b => b.BenefitId);
        var seen = new HashSet<Guid>();
        var rows = new List<(CampaignRewardOrderCapDemand Demand, bool Divisible)>();
        foreach (var row in demands)
        {
            if (row is null || row.BenefitId == Guid.Empty || !seen.Add(row.BenefitId)
                || !IsOrderDimension(row.Dimension) || !CampaignRewardMath.IsMinor(row.RequestedMinor)
                || termsById[row.BenefitId].Count() != 1)
                return Result(CampaignRewardOrderCapStatus.Invalid, "ORDER_CAP_DEMAND_INVALID");
            var benefit = termsById[row.BenefitId].Single();
            if (!MatchesDimension(benefit, row.Dimension))
                return Result(CampaignRewardOrderCapStatus.Invalid, "ORDER_CAP_DEMAND_INVALID");
            rows.Add((row, IsDivisible(benefit, row.Dimension)));
        }
        if (!CampaignRewardMath.TrySumMinor(rows.Select(r => r.Demand.RequestedMinor), out var total))
            return Result(CampaignRewardOrderCapStatus.Invalid, "ORDER_CAP_ARITHMETIC_INVALID");
        requested = total;
        if (cap is null || total <= cap.Value)
            return Result(CampaignRewardOrderCapStatus.WithinCap, "ORDER_CAP_WITHIN_AUTHORED_LIMIT",
                Array.AsReadOnly(rows.Select(r => new CampaignRewardOrderCapAllowance(r.Demand.BenefitId,
                    r.Demand.Dimension, r.Demand.RequestedMinor, r.Demand.RequestedMinor)).ToArray()));
        if (policy != CampaignRewardOrderCapPolicyKind.AuthorizedSelectedOrder)
            return Result(CampaignRewardOrderCapStatus.RequiresComposition, "ORDER_CAP_PRIORITY_UNPROVED");

        var remaining = cap.Value;
        var allowed = new List<CampaignRewardOrderCapAllowance>(rows.Count);
        foreach (var (demand, divisible) in rows)
        {
            if (demand.RequestedMinor > remaining && !divisible)
                // No silent dropping/partial protection or different winner; S14
                // must choose/recalculate a compatible complete application itself.
                return Result(CampaignRewardOrderCapStatus.RequiresComposition, "ORDER_CAP_PROTECTED_APPLICATION");
            long amount = Math.Min(demand.RequestedMinor, remaining);
            if (!CampaignRewardMath.TrySubtractMinor(remaining, amount, out var next))
                return Result(CampaignRewardOrderCapStatus.Invalid, "ORDER_CAP_ARITHMETIC_INVALID");
            remaining = next;
            allowed.Add(new(demand.BenefitId, demand.Dimension, demand.RequestedMinor, amount));
        }
        // These are ceilings only. S14 must recompute paid-line capacities,
        // eligible net for cashback/points, and funding after any reduction.
        return Result(CampaignRewardOrderCapStatus.RequiresRecalculation, "ORDER_CAP_RECALCULATE_SELECTED_PLAN",
            Array.AsReadOnly(allowed.ToArray()));
    }
}
