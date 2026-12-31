using System.Numerics;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Single cash benefits, on a proven paid, tax-exclusive scope only. Each proposal
/// uses the same baseline independently until S14 supplies an accepted remaining map.</summary>
public static partial class CampaignRewardGoodsPolicy
{
    private const string CompositionGate = "GATE-COMPOSITION-CONFLICT";
    private sealed record LinePortion(CampaignRewardGoodsScope.Line Line, long Quantity,
        long Capacity, CampaignRewardFraction Weight);
    private sealed record Portion(CampaignRewardGoodsScope.Group Group, long Capacity,
        CampaignRewardFraction Weight, IReadOnlyList<LinePortion> Lines);

    /// <summary>پشتیبانی خانواده و شکل مزیت را بررسی می‌کند.</summary>
    public static bool Supports(BenefitInput benefit) =>
        benefit.Form == "single" && benefit.Family is "percentage_off" or "fixed_amount_off";

    /// <summary>محاسبه مستقل مزایا را بدون ایجاد تعهد اجرا می‌کند.</summary>
    public static IReadOnlyList<CampaignRewardGoodsProposal> CalculateIndependent(
        IReadOnlyList<BenefitInput> benefits, CampaignRewardPaidMoneyBasis? basis,
        IReadOnlyCollection<Guid> matchedIds, Guid? sellerId)
    {
        var supported = benefits.Where(Supports).OrderBy(b => b.BenefitId).ToArray();
        if (supported.Length == 0) return [];
        if (supported.Select(b => b.BenefitId).Distinct().Count() != supported.Length)
            return Array.AsReadOnly(supported.Select(b => b.BenefitId).Distinct()
                .Select(id => Failure(id, CampaignRewardGoodsStatus.Invalid, "CASH_TERMS_INVALID")).ToArray());
        var scope = CreateScope(basis, matchedIds, sellerId, null);
        return Array.AsReadOnly(supported.Select(b => Calculate(b, scope)).ToArray());
    }

    /// <summary>Recompute on an admitted remaining basis without re-quoting or changing eligibility.</summary>
    public static CampaignRewardGoodsProposal Calculate(BenefitInput benefit, CampaignRewardPaidMoneyBasis? basis,
        IReadOnlyCollection<Guid> matchedIds, Guid? sellerId, IReadOnlyDictionary<Guid, long>? remaining = null) =>
        Calculate(benefit, CreateScope(basis, matchedIds, sellerId, remaining));

    internal static CampaignRewardGoodsProposal CalculateSelectedDemand(BenefitInput benefit, CampaignRewardPaidMoneyBasis basis,
        IReadOnlyCollection<Guid> matchedIds, Guid? sellerId, IReadOnlyDictionary<Guid, long> remaining, long? orderCeiling) =>
        Calculate(benefit, CreateScope(basis, matchedIds, sellerId, remaining), orderCeiling);

    private static CampaignRewardGoodsScope? CreateScope(CampaignRewardPaidMoneyBasis? basis,
        IReadOnlyCollection<Guid> matchedIds, Guid? sellerId, IReadOnlyDictionary<Guid, long>? remaining) =>
        basis is not null && CampaignRewardGoodsScope.TryCreate(basis, matchedIds, sellerId, remaining, out var scope)
            ? scope : null;

    private static CampaignRewardGoodsProposal Calculate(BenefitInput benefit, CampaignRewardGoodsScope? scope, long? orderCeiling = null)
    {
        var id = benefit.BenefitId;
        if (!TryTerms(benefit, out var cap) || orderCeiling is long ceiling
            && (benefit.Family != "percentage_off" || !CampaignRewardMath.IsMinor(ceiling)))
            return Failure(id, CampaignRewardGoodsStatus.Invalid, "CASH_TERMS_INVALID");
        if (scope is null)
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "CASH_PAID_SCOPE_UNPROVED");
        if (benefit.FixedMode == "repeating_combination")
            return CalculateCombination(benefit, scope, cap);
        var perUnit = benefit.FixedMode == "per_unit";
        if (perUnit && !scope.HasComparableUnits(allowBundles: true))
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "CASH_UNIT_CONTEXT_UNPROVED");

        if (!TryWhole(scope.Remaining, out var consumedBase) || !TryWhole(0, out var raw))
            return InvalidMath(id);
        var portions = new List<Portion>(scope.Groups.Count);
        bool groupCapped = false;
        foreach (var group in scope.Groups)
        {
            if (!TryWhole(group.Remaining, out var groupBase)) return InvalidMath(id);
            var weight = groupBase;
            long capacity = group.Remaining;
            if (perUnit)
            {
                if (!CampaignRewardMath.TryExtended(benefit.AmountMinor!.Value, group.Paid.ScaledQuantity,
                    group.Paid.Key.QuantityPrecision, out var requested)
                    || !TryMin(requested, groupBase, out weight)
                    || !requested.TryCompare(groupBase, out var comparison)
                    || !TryAccumulate(ref raw, weight)
                    || !TryCeiling(weight, out capacity)) return InvalidMath(id);
                groupCapped |= comparison > 0;
            }
            var lines = new List<LinePortion>(group.Lines.Count);
            foreach (var line in group.Lines)
            {
                if (!TryWhole(perUnit ? line.Paid.ScaledQuantity : line.Remaining, out var lineWeight))
                    return InvalidMath(id);
                lines.Add(new(line, line.Paid.ScaledQuantity, line.Remaining, lineWeight));
            }
            portions.Add(new(group, capacity, weight, lines.AsReadOnly()));
        }
        if (benefit.Family == "percentage_off")
        {
            if (!CampaignRewardFraction.TryCreate((BigInteger)scope.Remaining * benefit.PercentageBps!.Value,
                10000, out raw)) return InvalidMath(id);
        }
        else if (!perUnit && !TryWhole(benefit.AmountMinor!.Value, out raw)) return InvalidMath(id);

        return Finish(id, scope, raw, consumedBase, cap, groupCapped, null, portions, [], orderCeiling: orderCeiling);
    }

    private static bool TryTerms(BenefitInput b, out long? cap)
    {
        cap = null;
        if (!Supports(b) || b.BenefitId == Guid.Empty || b.RepeatStep is not null
            || b.GiftItems is not { Count: 0 } || b.SetPriceTargets is not { Count: 0 }
            || b.ShippingMethods is not { Count: 0 } || b.Tiers is not { Count: 0 }
            || b.CombinationItems is null || b.Caps is null || b.Caps.Count > 1) return false;
        if (b.Caps.Count == 1)
        {
            var row = b.Caps[0];
            if (row.BenefitId != b.BenefitId || row.Unit != "money"
                || !CampaignContractRules.IsValidBenefitCapShape(row)) return false;
            cap = row.CapAmount;
        }
        if (b.Family == "percentage_off")
            return b.ReceiptMode == "once" && b.RepeatCap is null && b.FixedMode is null
                && b.AmountMinor is null && b.PercentageBps is >= 0 and <= 10000 && b.CombinationItems.Count == 0;
        if (b.PercentageBps is not null || b.AmountMinor is not long amount
            || amount <= 0 || !CampaignRewardMath.IsMinor(amount)) return false;
        if (b.FixedMode == "repeating_combination")
            return b.ReceiptMode == "repeating" && b.RepeatCap is not < 1
                && b.CombinationItems.Count is >= 1 and <= 50
                && b.CombinationItems.All(c => c.CombinationItemId != Guid.Empty && c.ProductId != Guid.Empty
                    && c.RequiredQuantity > 0)
                && b.CombinationItems.Select(c => c.CombinationItemId).Distinct().Count() == b.CombinationItems.Count
                && b.CombinationItems.Select(c => c.ProductId).Distinct().Count() == b.CombinationItems.Count;
        return b.FixedMode is "total" or "per_unit" && b.ReceiptMode == "once"
            && b.RepeatCap is null && b.CombinationItems.Count == 0;
    }

    private static CampaignRewardGoodsProposal Finish(Guid id, CampaignRewardGoodsScope scope,
        CampaignRewardFraction raw, CampaignRewardFraction consumedBase, long? cap, bool groupCapped,
        long? repetitions, IReadOnlyList<Portion> portions, IReadOnlyList<string> executionGates,
        bool moneyCapReducedRepetitions = false, long? availableRepetitions = null, bool repeatCapApplied = false,
        long? orderCeiling = null)
    {
        if (!raw.TryCompare(consumedBase, out var baseComparison)
            || !TryMin(raw, consumedBase, out var bounded)
            || !TryWhole(scope.Remaining, out var remaining)
            || !TryMin(bounded, remaining, out bounded)) return InvalidMath(id);
        bool capApplied = moneyCapReducedRepetitions;
        if (cap is long limit)
        {
            if (!TryWhole(limit, out var capFraction) || !bounded.TryCompare(capFraction, out var comparison)
                || !TryMin(bounded, capFraction, out bounded)) return InvalidMath(id);
            capApplied |= comparison > 0;
        }
        if (orderCeiling is long selectedLimit && (!TryWhole(selectedLimit, out var selectedCap)
            || !TryMin(bounded, selectedCap, out bounded))) return InvalidMath(id);
        // Exactly one award quantization. Group/line ceiling below is allocation capacity, not
        // rounding of an additional award. The allocator must conserve this exact integer.
        if (!CampaignRewardMath.TryRoundAward(bounded, out var discount)
            || !CampaignRewardMath.TrySubtractMinor(scope.Remaining, discount, out var post))
            return InvalidMath(id);

        var groupInputs = portions.Select(p => new CampaignRewardAllocationInput(
            p.Group.Paid.Key.Price.PriceId, p.Capacity, p.Weight)).ToArray();
        if (!CampaignRewardAllocator.TryAllocate(discount, groupInputs, out var groupAllocations))
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "CASH_ALLOCATION_CAPACITY_UNPROVED");
        var groupAmounts = groupAllocations.ToDictionary(a => a.Id, a => a.Minor);
        var coverage = new Dictionary<Guid, (long Quantity, long Discount)>();
        foreach (var portion in portions)
        {
            var inputs = portion.Lines.Select(l => new CampaignRewardAllocationInput(
                l.Line.Paid.LineId, l.Capacity, l.Weight)).ToArray();
            if (!CampaignRewardAllocator.TryAllocate(groupAmounts[portion.Group.Paid.Key.Price.PriceId],
                inputs, out var allocated))
                return Failure(id, CampaignRewardGoodsStatus.Blocked, "CASH_ALLOCATION_CAPACITY_UNPROVED");
            var amounts = allocated.ToDictionary(a => a.Id, a => a.Minor);
            foreach (var line in portion.Lines)
                if (!coverage.TryAdd(line.Line.Paid.LineId,
                    (line.Quantity, amounts[line.Line.Paid.LineId]))) return InvalidMath(id);
        }

        var output = new List<CampaignRewardGoodsLine>();
        foreach (var group in scope.Groups)
        {
            var key = group.Paid.Key;
            foreach (var line in group.Lines)
            {
                var (qty, amount) = coverage.GetValueOrDefault(line.Paid.LineId);
                if (qty < 0 || qty > line.Paid.ScaledQuantity || qty == 0 && amount != 0
                    || !CampaignRewardMath.TrySubtractMinor(line.Remaining, amount, out var after))
                    return InvalidMath(id);
                output.Add(new(line.Paid.LineId, key.SellerId, key.Price.PriceId, key.OfferId,
                    key.ProductId, key.Bundle, key.QuantityPrecision, line.Paid.ScaledQuantity, qty,
                    line.Paid.BaseMinor, line.Remaining, amount, after));
            }
        }
        if (!CampaignRewardMath.TrySumMinor(output.Select(x => x.DiscountMinor), out var sum) || sum != discount
            || !CampaignRewardMath.TrySumMinor(output.Select(x => x.RemainingMinor), out var balance) || balance != post)
            return InvalidMath(id);
        CampaignRewardFraction? requestedRaw = null;
        if (discount == 0 && repetitions.HasValue)
        {
            // Only complete combinations count as native applications; ordinary full-scope
            // percentage/fixed metadata is unchanged when no award is calculated.
            requestedRaw = raw;
            if (!TryWhole(0, out raw) || !TryWhole(0, out consumedBase)) return InvalidMath(id);
            repetitions = 0;
            output = output.Select(l => l with { ConsumedQuantityScaled = 0 }).ToList();
        }
        var calculation = new CampaignRewardGoodsCalculation(scope.Currency.Code!, scope.Currency.Scale,
            scope.OriginalBase, scope.Remaining, consumedBase, raw, cap, capApplied, groupCapped || baseComparison > 0,
            repetitions, discount, post, Array.AsReadOnly(output.OrderBy(x => x.LineId).ToArray()),
            availableRepetitions, repeatCapApplied, requestedRaw);
        return new(id, discount == 0 ? CampaignRewardGoodsStatus.NoAward : CampaignRewardGoodsStatus.Calculated,
            discount == 0 ? "NO_CASH_AWARD" : "CASH_PROPOSAL", calculation,
            Array.AsReadOnly(executionGates.Append(CompositionGate).Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal).ToArray()));
    }

    private static bool TryWhole(long value, out CampaignRewardFraction fraction) =>
        CampaignRewardFraction.TryCreate(value, 1, out fraction);

    private static bool TryMin(CampaignRewardFraction left, CampaignRewardFraction right, out CampaignRewardFraction value)
    {
        value = default;
        if (!left.TryCompare(right, out var order)) return false;
        value = order <= 0 ? left : right;
        return true;
    }

    private static bool TryAccumulate(ref CampaignRewardFraction total, CampaignRewardFraction value)
    {
        if (!total.TryAdd(value, out var next)) return false;
        total = next;
        return true;
    }

    private static bool TryCeiling(CampaignRewardFraction exact, out long amount) =>
        CampaignRewardMath.TryRoundOwnerBase(exact, QuantityRoundingMode.Ceiling, out amount);

    private static CampaignRewardGoodsProposal InvalidMath(Guid id) =>
        Failure(id, CampaignRewardGoodsStatus.Invalid, "CASH_ARITHMETIC_INVALID");

    private static CampaignRewardGoodsProposal Failure(Guid id, CampaignRewardGoodsStatus status, string reason) =>
        new(id, status, reason, null, Array.AsReadOnly(new[] { CompositionGate }));
}
