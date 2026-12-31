using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Exact immutable plan index. Build once per candidate. A malformed
/// override is never replaced by the default or normalized shares.</summary>
internal sealed class CampaignRewardFundingPlanIndex
{
    private readonly FundingPlanInput? _default;
    private readonly IReadOnlyDictionary<Guid, FundingPlanInput> _overrides;
    private CampaignRewardFundingPlanIndex(FundingPlanInput? @default, IReadOnlyDictionary<Guid, FundingPlanInput> overrides)
    { _default = @default; _overrides = overrides; }

    internal static CampaignRewardFundingPlanIndex Create(CampaignRewardSnapshotTerms terms)
    {
        var fallback = new CampaignRewardFundingPlanIndex(null, new Dictionary<Guid, FundingPlanInput>());
        var plans = terms.Document.FundingPlans;
        if (plans is null || plans.Any(p => p is null) || plans.Count == 0) return fallback;
        var planIds = new HashSet<Guid>();
        var allocationIds = new HashSet<Guid>();
        var benefitIds = terms.Document.Benefits.Select(b => b.BenefitId).ToHashSet();
        var overrides = new Dictionary<Guid, FundingPlanInput>();
        FundingPlanInput? defaultPlan = null;
        foreach (var p in plans)
        {
            if (p.PlanId == Guid.Empty || !planIds.Add(p.PlanId) || p.Allocations is not { Count: > 0 }
                || p.Allocations.Any(a => a is null || a.AllocationId == Guid.Empty || !allocationIds.Add(a.AllocationId)))
                return fallback;
            if (p.PlanScope == "campaign_default" && p.BenefitId is null && defaultPlan is null)
                defaultPlan = p;
            else if (p.PlanScope == "benefit_override" && p.BenefitId is Guid id && id != Guid.Empty
                && benefitIds.Contains(id) && overrides.TryAdd(id, p)) { }
            else return fallback;
        }
        return defaultPlan is null ? fallback : new(defaultPlan, overrides);
    }

    internal FundingPlanInput? Resolve(Guid benefitId) =>
        _default is null ? null : _overrides.GetValueOrDefault(benefitId) ?? _default;
}

/// <summary>Provisional exact monetary shares only. Actual partner economic admission,
/// settlement and live balances are absent; do not treat registry eligibility as consent.</summary>
public static class CampaignRewardFundingPolicy
{
    private static readonly IReadOnlyList<string> Gates = Array.AsReadOnly(new[]
        { "GATE-BUDGET-FUNDING-RESIDUAL-REFUND", "GATE-COMPOSITION-CONFLICT" });

    internal static CampaignRewardProvisionalFunding Blocked(bool marketplace, string reason, Guid? planId = null,
        string? extraGate = null) => new(CampaignRewardFundingStatus.Blocked, reason, planId, marketplace, [],
            extraGate is null ? Gates : Array.AsReadOnly(Gates.Append(extraGate).Order(StringComparer.Ordinal).ToArray()));

    /// <summary>Server-only pure calculation on attributed cost evidence, never a grant.</summary>
    public static CampaignRewardProvisionalFunding Calculate(CampaignRewardSnapshotTerms terms, BenefitInput benefit,
        CampaignRewardCandidateFacts facts, bool marketplace, CampaignRewardCostVector vector,
        IReadOnlyList<CampaignRewardCostPortion> portions)
    {
        CampaignRewardLimitPolicy.TryRead(terms.Document.Limits, out var limits);
        return Calculate(terms, benefit, CampaignRewardFundingPlanIndex.Create(terms), limits, facts, marketplace, vector, portions);
    }

    internal static CampaignRewardProvisionalFunding Calculate(CampaignRewardSnapshotTerms terms, BenefitInput benefit,
        CampaignRewardFundingPlanIndex plans, CampaignRewardLimitMetadata? limits, CampaignRewardCandidateFacts facts,
        bool marketplace, CampaignRewardCostVector vector, IReadOnlyList<CampaignRewardCostPortion> portions)
        => CalculateSelected(terms, benefit, plans, limits, facts.EligiblePartnerIds, facts.Gifts, marketplace, vector, portions);

    internal static CampaignRewardProvisionalFunding CalculateSelected(CampaignRewardSnapshotTerms terms, BenefitInput benefit,
        CampaignRewardFundingPlanIndex plans, CampaignRewardLimitMetadata? limits, IReadOnlyList<Guid>? eligiblePartnerIds,
        IReadOnlyList<CampaignRewardEffectiveGift>? gifts, bool marketplace, CampaignRewardCostVector vector,
        IReadOnlyList<CampaignRewardCostPortion> portions)
    {
        var plan = plans.Resolve(benefit.BenefitId);
        CampaignRewardProvisionalFunding Fail(string reason, string? gate = null) => Blocked(marketplace, reason, plan?.PlanId, gate);
        if (terms.Document.Benefits.Count(b => b.BenefitId == benefit.BenefitId) != 1
            || !terms.Document.Benefits.Contains(benefit)) return Fail("FUNDING_BENEFIT_UNPROVED");
        if (vector.LoyaltyPoints is > 0)
            return Fail("LOYALTY_MONETARY_VALUATION_UNPROVED", "GATE-LOYALTY-PROGRAM-FUNDING");
        if (vector.MonetaryValuationUnproved || vector.LoyaltyPoints is < 0 || limits is null)
            return Fail("FUNDING_COST_OR_LIMIT_UNPROVED");
        if (plan is null) return Fail("FUNDING_PLAN_UNPROVED");
        var eligiblePartners = (eligiblePartnerIds ?? []).ToHashSet();
        try
        {
            CampaignContractRules.ValidatePlan(plan, terms.SellerPartyId,
                new HashSet<Guid> { benefit.BenefitId }, eligiblePartners);
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException)
        { return Fail("FUNDING_PLAN_OR_PARTNER_UNPROVED",
            plan.Allocations.Any(a => a.PartyType == "partner") ? "GATE-PARTNER-MASTER-REGISTRY" : null); }
        if (!marketplace && plan.Allocations.Any(a => a.PartyType == "seller"))
            return Fail("FUNDING_STORE_ROLE_UNPROVED");
        if (plan.Allocations.Any(a => a.PartyType == "partner"))
            return Fail("FUNDING_PARTNER_ECONOMIC_ADMISSION_UNPROVED", "GATE-PARTNER-MASTER-REGISTRY");
        if (!TryReconcileVector(vector, portions) || portions.Any(p => !AppliesDimension(benefit, p.Dimension))
            || terms.SellerPartyId is Guid owner && portions.Any(p => p.SellerPartyId != owner))
            return Fail("FUNDING_COST_RECONCILIATION_UNPROVED");
        if (portions.Where(p => p.Dimension == CampaignRewardCostDimension.DeferredCredit)
            .Select(p => p.SellerPartyId).Distinct().Count() > 1)
            return Fail("FUNDING_CREDIT_SELLER_SCOPE_UNPROVED", "GATE-CREDIT-REDEMPTION-RELEASE");
        if (portions.Count == 0)
            return new(CampaignRewardFundingStatus.NotRequiredForZeroAward, "NO_POSITIVE_FUNDED_COST",
                plan.PlanId, marketplace, [], Gates);

        var weights = plan.Allocations.Select((a, i) => new CampaignRewardFundingShare(a.AllocationId, i, a.ShareBps ?? 10000)).ToArray();
        // Exact authored cap keys and effective gift binding are indexed before
        // allocation. No repeated cap/gift scan per provider or gift row.
        var caps = new Dictionary<(string Kind, Guid? PartyId), FunderLimitInput>();
        foreach (var row in limits.FunderLimits)
            if (!caps.TryAdd((row.FunderKind, row.PartyId), row)) return Fail("FUNDING_LIMIT_KEYS_INVALID");
        var bindings = (gifts ?? []).ToLookup(g => (g.Original.CommitmentId, g.Effective.CommitmentId));
        var output = new List<CampaignRewardProvisionalFundingShare>();
        foreach (var group in portions.GroupBy(p => p.Dimension).OrderBy(g => g.Key))
        {
            if (group.Key == CampaignRewardCostDimension.GiftCost)
            {
                foreach (var portion in group.OrderBy(p => p.Gift!.RowId))
                    if (!TryGift(benefit, plan, bindings, caps, portion, output))
                        return Fail("FUNDING_FROZEN_GIFT_SHARE_UNPROVED");
                continue;
            }
            if (group.Key == CampaignRewardCostDimension.Shipping && plan.Allocations.Any(a => a.PartyType == "seller")
                && group.Any(p => p.Shipping is not { FulfillmentOwnerKind: "seller" } charge
                    || charge.FulfillmentOwnerId != p.SellerPartyId))
                return Fail("FUNDING_SHIPMENT_OWNER_UNPROVED", "GATE-SHIPPING-QUOTE-SCOPE");
            if (!TryAllocateDimension(plan, caps, group.Key, group.ToArray(), weights, output))
                return Fail("FUNDING_ALLOCATION_UNPROVED");
        }
        foreach (var dimension in portions.GroupBy(p => p.Dimension))
            if (!CampaignRewardMath.TrySumMinor(dimension.Select(p => p.Minor), out var amount)
                || !CampaignRewardMath.TrySumMinor(output.Where(s => s.Dimension == dimension.Key).Select(s => s.Minor), out var funded)
                || amount != funded) return Fail("FUNDING_COST_RECONCILIATION_UNPROVED");
        return new(CampaignRewardFundingStatus.Provisional, "FUNDING_PROPOSAL_NOT_ADMITTED",
            plan.PlanId, marketplace, Array.AsReadOnly(output.ToArray()), Gates);
    }

    private static bool AppliesDimension(BenefitInput benefit, CampaignRewardCostDimension dimension) =>
        dimension switch
        {
            CampaignRewardCostDimension.Merchandise => benefit.Form == CampaignContractRules.Tiered
                || benefit.Form == "single" && benefit.Family is "percentage_off" or "fixed_amount_off" or "set_price",
            CampaignRewardCostDimension.GiftCost => benefit.Form == CampaignContractRules.Tiered
                || benefit.Form == "single" && benefit.Family is "gift_product" or "gift_bundle" or "gift_choice",
            CampaignRewardCostDimension.Shipping => CampaignRewardShippingPolicy.Supports(benefit),
            CampaignRewardCostDimension.DeferredCredit => CampaignRewardCreditPolicy.Supports(benefit),
            _ => false
        };

    private static bool TryReconcileVector(CampaignRewardCostVector vector, IReadOnlyList<CampaignRewardCostPortion> portions)
    {
        if (portions.Any(p => p.SellerPartyId == Guid.Empty || p.Minor <= 0
            || !CampaignRewardMath.IsMinor(p.Minor) || !Enum.IsDefined(p.Dimension)
            || p.Dimension == CampaignRewardCostDimension.LoyaltyPoints
            || p.Dimension == CampaignRewardCostDimension.GiftCost && p.Gift is null
            || p.Dimension == CampaignRewardCostDimension.Shipping && (p.Shipping is null
                || p.Shipping.GroupId == Guid.Empty || p.Shipping.SellerId != p.SellerPartyId
                || p.Minor > p.Shipping.ChargeMinor)
            || p.Dimension == CampaignRewardCostDimension.Merchandise && (p.LineId is null || p.LineId == Guid.Empty
                || p.PriceId is null || p.PriceId == Guid.Empty))) return false;
        if (portions.Select(p => (p.Dimension, p.LineId, p.TierId, p.ComponentId,
                ShippingGroup: p.Shipping?.GroupId, GiftRow: p.Gift?.RowId)).Distinct().Count() != portions.Count)
            return false;
        bool Matches(CampaignRewardCostDimension dim, long? amount) =>
            CampaignRewardMath.TrySumMinor(portions.Where(p => p.Dimension == dim).Select(p => p.Minor), out var total)
            && amount == total;
        return Matches(CampaignRewardCostDimension.Merchandise, vector.MerchandiseMinor)
            && Matches(CampaignRewardCostDimension.Shipping, vector.ShippingMinor)
            && Matches(CampaignRewardCostDimension.GiftCost, vector.GiftCostMinor)
            && Matches(CampaignRewardCostDimension.DeferredCredit, vector.DeferredCreditMinor);
    }

    /// <summary>Allocate BPS on aggregate actual savings first. Distribute each fixed
    /// allocation across actual seller costs, consuming exact seller capacities in
    /// stored allocation order. No gross weighting or independent per-seller rounding.</summary>
    private static bool TryAllocateDimension(FundingPlanInput plan,
        IReadOnlyDictionary<(string Kind, Guid? PartyId), FunderLimitInput> caps,
        CampaignRewardCostDimension dimension, IReadOnlyList<CampaignRewardCostPortion> portions,
        IReadOnlyList<CampaignRewardFundingShare> weights, List<CampaignRewardProvisionalFundingShare> output)
    {
        var basis = new Dictionary<Guid, long>();
        foreach (var group in portions.GroupBy(p => p.SellerPartyId))
        {
            if (!CampaignRewardMath.TrySumMinor(group.Select(p => p.Minor), out var amount)) return false;
            basis.Add(group.Key, amount);
        }
        if (!CampaignRewardMath.TrySumMinor(basis.Values, out var total)
            || !CampaignRewardAllocator.TryAllocateFunding(total, weights, out var allocated)) return false;
        var amounts = allocated.ToDictionary(a => a.Id, a => a.Minor);
        var remaining = new Dictionary<Guid, long>(basis);
        for (int i = 0; i < plan.Allocations.Count; i++)
        {
            var allocation = plan.Allocations[i];
            var inputs = new List<CampaignRewardAllocationInput>(basis.Count);
            foreach (var (seller, amount) in basis)
            {
                if (!CampaignRewardFraction.TryCreate(amount, 1, out var weight)) return false;
                inputs.Add(new(seller, remaining[seller], weight));
            }
            if (!CampaignRewardAllocator.TryAllocate(amounts[allocation.AllocationId], inputs, out var split)) return false;
            foreach (var share in split)
            {
                if (!CampaignRewardMath.TrySubtractMinor(remaining[share.Id], share.Minor, out var after)) return false;
                remaining[share.Id] = after;
                if (share.Minor > 0 && !TryAppend(output, caps, dimension, plan, allocation, i, share.Id, share.Minor))
                    return false;
            }
        }
        return remaining.Values.All(v => v == 0);
    }

    private static bool TryGift(BenefitInput benefit, FundingPlanInput plan,
        ILookup<(Guid Original, Guid Effective), CampaignRewardEffectiveGift> bindings,
        IReadOnlyDictionary<(string Kind, Guid? PartyId), FunderLimitInput> caps,
        CampaignRewardCostPortion portion, List<CampaignRewardProvisionalFundingShare> output)
    {
        if (portion.Gift is not { } row || row.RowId == Guid.Empty || row.PlanId != plan.PlanId
            || row.SupplierPartyId != portion.SellerPartyId || row.ProposedCostMinor != portion.Minor
            || row.EffectiveCommitmentId == Guid.Empty || row.OriginalCommitmentId == Guid.Empty) return false;
        var matches = bindings[(row.OriginalCommitmentId, row.EffectiveCommitmentId)].ToArray();
        if (matches.Length != 1) return false;
        var binding = matches[0];
        var effective = binding.Effective;
        if (effective.BenefitId != benefit.BenefitId || effective.PlanId != plan.PlanId
            || effective.SupplierPartyId != row.SupplierPartyId || effective.PriceId != row.PriceId
            || effective.GiftItemId != (row.TierId is null ? row.RowId : (Guid?)null)
            || effective.TierGiftId != (row.TierId is null ? (Guid?)null : row.RowId)
            || effective.UnitPriceMinor != row.FrozenUnitMinor || effective.TotalMinor != row.FrozenTotalMinor
            || effective.Quantity != row.FrozenQuantity || effective.RowKind != row.RowKind
            || effective.ReferenceOfferId != row.ReferenceOfferId || effective.BundleId != row.BundleId
            || effective.BundleRevision != row.BundleRevision
            || binding.SupplierRequestId != row.SupplierRequestId || binding.AgreementId != row.AgreementId
            || binding.AgreementFingerprint != row.AgreementFingerprint || binding.ProposalVersion != row.ProposalVersion
            || !CampaignRewardGiftEconomics.TryValue(effective, row.ProposedQuantity, out var cost, out var shares)
            || cost != portion.Minor || !shares.SequenceEqual(row.Shares) || shares.Count != plan.Allocations.Count)
            return false;
        for (int i = 0; i < shares.Count; i++)
        {
            var share = shares[i]; var allocation = plan.Allocations[i];
            if (share.AllocationOrder != i || share.AllocationId != allocation.AllocationId
                || share.PartyType != allocation.PartyType || share.PartyId != allocation.PartyId
                || share.ShareBps != (allocation.ShareBps ?? 10000) || share.ShareId == Guid.Empty) return false;
            if (share.ProposedMinor > 0 && !TryAppend(output, caps, CampaignRewardCostDimension.GiftCost,
                plan, allocation, i, row.SupplierPartyId, share.ProposedMinor, row.RowId,
                row.EffectiveCommitmentId, share.ShareId)) return false;
        }
        return true;
    }

    private static bool TryAppend(List<CampaignRewardProvisionalFundingShare> output,
        IReadOnlyDictionary<(string Kind, Guid? PartyId), FunderLimitInput> caps,
        CampaignRewardCostDimension dimension, FundingPlanInput plan,
        FundingAllocationInput allocation, int order, Guid seller, long amount, Guid? giftRow = null,
        Guid? commitment = null, Guid? frozenShare = null)
    {
        Guid? provider = allocation.PartyType == "seller" ? seller : allocation.PartyId;
        if (allocation.PartyType is not ("platform" or "seller" or "partner") || provider == Guid.Empty
            || allocation.PartyType == "platform" && provider is not null
            || allocation.PartyType != "platform" && provider is null) return false;
        var rule = caps.GetValueOrDefault((allocation.PartyType, provider));
        if (rule is null && allocation.PartyType == "seller") rule = caps.GetValueOrDefault(("seller", null));
        var cap = new CampaignRewardFunderLimitMatch(rule?.LimitId, rule?.CapMinor);
        output.Add(new(dimension, plan.PlanId, allocation.AllocationId, order, allocation.PartyType,
            provider, seller, amount, cap, giftRow, commitment, frozenShare));
        return true;
    }
}
