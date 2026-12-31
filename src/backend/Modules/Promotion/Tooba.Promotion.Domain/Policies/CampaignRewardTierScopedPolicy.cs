using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Bind tier arithmetic to the exact S12 paid scope, not the full cart or gift demand.
/// Standalone candidates share one pre-campaign basis; S14 owns composition and admission.</summary>
public static class CampaignRewardTierScopedPolicy
{
    private const string CompositionGate = "GATE-COMPOSITION-CONFLICT";
    // The confirmed precision is the declared authoring quantum; the reward snapshot does not
    // retain a current, complete scope-wide UOM/step proof. Exact matched-line math remains
    // diagnostic and cannot take the place of that proof for quantity execution.
    private const string QuantityScopeGate = "GATE-TIER-QUANTITY-SCOPE-PROOF";

    /// <summary>محاسبه مستقل مزایا را بدون ایجاد تعهد اجرا می‌کند.</summary>
    public static IReadOnlyList<CampaignRewardTierProposal> CalculateIndependent(
        IReadOnlyList<BenefitInput> benefits, CampaignRewardPaidMoneyBasis? basis,
        IReadOnlyCollection<Guid> matchedIds, Guid? sellerId)
    {
        var supported = benefits.Where(b => b.Form == CampaignContractRules.Tiered)
            .OrderBy(b => b.BenefitId).ToArray();
        if (supported.Length == 0) return [];
        if (supported.Select(b => b.BenefitId).Distinct().Count() != supported.Length)
            return Array.AsReadOnly(supported.Select(b => b.BenefitId).Distinct().Select(id =>
                Failure(id, CampaignRewardGoodsStatus.Invalid, "TIER_TERMS_INVALID")).ToArray());
        CampaignRewardGoodsScope? scope = null;
        if (basis is not null) CampaignRewardGoodsScope.TryCreate(basis, matchedIds, sellerId, null, out scope);
        return Array.AsReadOnly(supported.Select(b => Calculate(b, scope)).ToArray());
    }

    /// <summary>Selected arithmetic on an exact scope, including a separately proved residual
    /// native scope when the approved S14 policy explicitly uses its threshold. A changed balance
    /// on an unchanged scope is not a residual quantity proof.</summary>
    internal static CampaignRewardTierProposal CalculateSelected(BenefitInput benefit,
        CampaignRewardPaidMoneyBasis basis, IReadOnlyCollection<Guid> matchedIds, Guid? sellerId,
        IReadOnlyDictionary<Guid, long> remaining, long? orderCeiling = null)
    {
        if (benefit.Form != CampaignContractRules.Tiered
            || !CampaignRewardGoodsScope.TryCreate(basis, matchedIds, sellerId, remaining, out var scope)
            || scope is null || scope.OriginalBase != scope.Remaining)
            return Failure(benefit.BenefitId, CampaignRewardGoodsStatus.Blocked, "TIER_SELECTED_BASIS_UNPROVED", QuantityScopeGate);
        return Calculate(benefit, scope, orderCeiling);
    }

    private static CampaignRewardTierProposal Calculate(BenefitInput benefit, CampaignRewardGoodsScope? scope, long? orderCeiling = null)
    {
        var id = benefit.BenefitId;
        if (scope is null) return Failure(id, CampaignRewardGoodsStatus.Blocked, "TIER_PAID_SCOPE_UNPROVED");
        long? quantity = null;
        if (benefit.TierBasis == "quantity")
        {
            if (benefit.QuantityPrecision is not short precision || precision is < 0 or > 6)
                return Failure(id, CampaignRewardGoodsStatus.Invalid, "TIER_TERMS_INVALID");
            // Inspect ALL actual eligible groups. No first-page sample, rounded quantity,
            // cross-UOM conversion or comparison of packs with ordinary Offer units.
            if (!scope.HasComparableUnits(allowBundles: true)
                || scope.Groups.Any(g => g.Paid.Key.QuantityPrecision != precision)
                || !CampaignRewardMath.TrySumMinor(scope.Groups.Select(g => g.Paid.ScaledQuantity), out var totalQuantity))
                return Failure(id, CampaignRewardGoodsStatus.Blocked, "TIER_QUANTITY_CONTEXT_UNPROVED", QuantityScopeGate);
            quantity = totalQuantity;
        }
        if (!CampaignRewardTierPolicy.TryCalculateSelectedDemand(benefit, scope.OriginalBase, quantity, orderCeiling, out var tier))
            return Failure(id, CampaignRewardGoodsStatus.Invalid, "TIER_TERMS_OR_MATH_INVALID");

        var gifts = tier!.ReachedTiers.SelectMany(t => t.GiftIntents).ToArray();
        if (gifts.Any(g => g.Blocker is not null || g.ProposedQuantity is null))
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "TIER_GIFT_COUNT_UNIT_UNPROVED");

        // First allocate the entire money amount by the existing group/line allocator.
        // Then attribute individual components within these fixed line capacities; no
        // component can increase the total line discount or spend the same penny twice.
        if (!TryAllocateLines(scope, tier.ProposedMoneyMinor, out var lines)
            || !TryAttributeComponents(tier, lines, out var componentLines)
            || !CampaignRewardMath.TrySubtractMinor(scope.OriginalBase, tier.ProposedMoneyMinor, out var post))
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "TIER_ALLOCATION_UNPROVED");

        var gates = new SortedSet<string>(StringComparer.Ordinal) { CompositionGate };
        if (quantity.HasValue) gates.Add(QuantityScopeGate);
        if (tier.RequiresQuantityAllocationPolicy) gates.Add("GATE-MARGINAL-TIER");
        if (gifts.Any(g => g.ProposedQuantity > 0)) gates.Add("GATE-GIFT-SUPPLY-VALUATION-CONTRACT");
        bool proposed = tier.ProposedMoneyMinor > 0 || gifts.Any(g => g.ProposedQuantity > 0);
        return new(id, proposed ? CampaignRewardGoodsStatus.Calculated : CampaignRewardGoodsStatus.NoAward,
            proposed ? "TIER_PROPOSAL" : "NO_TIER_AWARD",
            new(scope.Currency.Code!, scope.Currency.Scale, tier, post, lines, componentLines),
            Array.AsReadOnly(gates.ToArray()));
    }

    private static bool TryAllocateLines(CampaignRewardGoodsScope scope, long amount,
        out IReadOnlyList<CampaignRewardTierPaidLine> lines)
    {
        lines = [];
        if (!TryAllocate(amount, scope.Groups.Select(g => (g.Paid.Key.Price.PriceId, g.Remaining)).ToArray(),
            out var groups)) return false;
        var allocated = new List<CampaignRewardTierPaidLine>();
        foreach (var group in scope.Groups)
        {
            var key = group.Paid.Key;
            if (!TryAllocate(groups[key.Price.PriceId], group.Lines.Select(l => (l.Paid.LineId, l.Remaining)).ToArray(),
                out var lineShares)) return false;
            foreach (var line in group.Lines)
            {
                long discount = lineShares[line.Paid.LineId];
                if (!CampaignRewardMath.TrySubtractMinor(line.Remaining, discount, out var after)) return false;
                allocated.Add(new(line.Paid.LineId, key.SellerId, key.Price.PriceId, key.OfferId, key.ProductId,
                    key.Bundle, key.QuantityPrecision, line.Paid.ScaledQuantity, line.Paid.BaseMinor, discount, after));
            }
        }
        if (!CampaignRewardMath.TrySumMinor(allocated.Select(l => l.DiscountMinor), out var sum) || sum != amount
            || !CampaignRewardMath.TrySumMinor(allocated.Select(l => l.PostBenefitMinor), out var remaining)
            || remaining != scope.OriginalBase - amount) return false;
        lines = Array.AsReadOnly(allocated.OrderBy(l => l.LineId).ToArray());
        return true;
    }

    private static bool TryAttributeComponents(CampaignRewardTierCalculation tier,
        IReadOnlyList<CampaignRewardTierPaidLine> lines,
        out IReadOnlyList<CampaignRewardTierLineShare> componentLines)
    {
        componentLines = [];
        var capacities = lines.ToDictionary(l => l.LineId, l => l.DiscountMinor);
        var positive = new List<CampaignRewardTierLineShare>();
        // Canonical authored tier order followed by stable component ID. This is allocation
        // provenance only; no choice of the most profitable tier or benefit is made here.
        foreach (var reached in tier.ReachedTiers)
            foreach (var c in reached.Components.OrderBy(c => c.ComponentId))
            {
                if (c.ActualMinor == 0) continue;
                if (!TryAllocate(c.ActualMinor, capacities.Select(kv => (kv.Key, kv.Value)).ToArray(), out var shares))
                    return false;
                foreach (var share in shares.OrderBy(s => s.Key))
                {
                    if (share.Value == 0) continue;
                    if (!CampaignRewardMath.TrySubtractMinor(capacities[share.Key], share.Value, out var remaining))
                        return false;
                    capacities[share.Key] = remaining;
                    positive.Add(new(reached.TierId, c.ComponentId, share.Key, share.Value));
                }
            }
        if (capacities.Values.Any(n => n != 0)) return false;
        componentLines = Array.AsReadOnly(positive.ToArray());
        return true;
    }

    private static bool TryAllocate(long amount, IReadOnlyList<(Guid Id, long Capacity)> items,
        out IReadOnlyDictionary<Guid, long> shares)
    {
        shares = new Dictionary<Guid, long>();
        var inputs = new List<CampaignRewardAllocationInput>(items.Count);
        foreach (var item in items)
        {
            if (!CampaignRewardFraction.TryCreate(item.Capacity, 1, out var weight)) return false;
            inputs.Add(new(item.Id, item.Capacity, weight));
        }
        if (!CampaignRewardAllocator.TryAllocate(amount, inputs, out var allocated)) return false;
        shares = allocated.ToDictionary(a => a.Id, a => a.Minor);
        return true;
    }

    private static CampaignRewardTierProposal Failure(Guid id, CampaignRewardGoodsStatus status,
        string reason, params string[] gates) =>
        new(id, status, reason, null, Array.AsReadOnly(gates.Append(CompositionGate)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()));
}
