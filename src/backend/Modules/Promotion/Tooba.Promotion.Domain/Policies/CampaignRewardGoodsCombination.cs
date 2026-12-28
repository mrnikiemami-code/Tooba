using System.Numerics;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

public static partial class CampaignRewardGoodsPolicy
{
    private sealed record ProductDemand(CombinationItemInput Requirement, long RequiredScaled,
        IReadOnlyList<CampaignRewardGoodsScope.Group> Groups);

    /// <summary>Calculate complete combinations without expanding physical units or selecting
    /// profitable variants. Only quantities covered by complete applications can receive savings.</summary>
    private static CampaignRewardGoodsProposal CalculateCombination(BenefitInput benefit,
        CampaignRewardGoodsScope scope, long? moneyCap)
    {
        var id = benefit.BenefitId;
        // Owner U04: never invent cross-seller, mixed-unit or bundle-component grouping.
        if (!scope.HasComparableUnits(allowBundles: false)
            || scope.Groups.Select(g => g.Paid.Key.SellerId).Distinct().Count() != 1)
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "CASH_COMBINATION_CONTEXT_UNPROVED");
        var amount = benefit.AmountMinor!.Value;
        var precision = scope.Groups.Max(g => g.Paid.Key.QuantityPrecision);
        if (!CampaignRewardMath.TryQuantityFactor(precision, out var commonFactor)) return InvalidMath(id);

        // S12 already restricted the paid scope to consented/owned purchase matches.
        // A product absent from these known matches has genuinely zero demand, not an invented line.
        var groupsByProduct = scope.Groups.GroupBy(g => g.Paid.Key.ProductId!.Value)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<CampaignRewardGoodsScope.Group>)Array.AsReadOnly(
                g.OrderBy(x => x.Paid.Key.OfferId).ThenBy(x => x.Paid.Key.Price.PriceId).ToArray()));
        var demands = new List<ProductDemand>(benefit.CombinationItems.Count);
        long available = CampaignRewardMath.MaximumMinor;
        foreach (var requirement in benefit.CombinationItems.OrderBy(c => c.ProductId))
        {
            var required = (Int128)requirement.RequiredQuantity * commonFactor;
            if (required <= 0 || required > CampaignRewardMath.MaximumMinor) return InvalidMath(id);
            var groups = groupsByProduct.GetValueOrDefault(requirement.ProductId) ?? [];
            long demand = 0;
            foreach (var group in groups)
            {
                if (!TryScale(group.Paid.ScaledQuantity, group.Paid.Key.QuantityPrecision, commonFactor, out var actual)
                    || !CampaignRewardMath.TryAddMinor(demand, actual, out var next)) return InvalidMath(id);
                demand = next;
            }
            available = Math.Min(available, demand / (long)required);
            demands.Add(new(requirement, (long)required, groups));
        }

        var repetitions = benefit.RepeatCap is int countCap ? Math.Min(available, countCap) : available;
        var repeatCapApplied = repetitions < available;
        // Money cap authorizes complete native fixed applications, not a partial invented
        // promise. A cap below one full authored amount cannot fund even one application.
        var beforeMoneyCap = repetitions;
        if (moneyCap is long limit) repetitions = Math.Min(repetitions, limit / amount);
        var moneyCapReduced = repetitions < beforeMoneyCap;

        if (!TryWhole(0, out var consumedBase)
            || !CampaignRewardFraction.TryCreate((BigInteger)repetitions * amount, 1, out var raw))
            return InvalidMath(id);
        var portions = new List<Portion>();
        if (repetitions > 0)
        {
            // Each product walks its economically stable groups and then its capacity-aware lines once.
            // n*r is bounded by the total product demand already proved above.
            foreach (var demand in demands)
            {
                var target = (Int128)repetitions * demand.RequiredScaled;
                if (target > CampaignRewardMath.MaximumMinor) return InvalidMath(id);
                long left = (long)target;
                foreach (var group in demand.Groups)
                {
                    if (left == 0) break;
                    if (!TryScale(group.Paid.ScaledQuantity, group.Paid.Key.QuantityPrecision,
                        commonFactor, out var groupAvailable)) return InvalidMath(id);
                    var take = Math.Min(left, groupAvailable);
                    if (!TryConsumeGroup(group, commonFactor, take, out var portion, out var exactBase))
                        return Failure(id, CampaignRewardGoodsStatus.Blocked, "CASH_COMBINATION_CONSUMPTION_UNPROVED");
                    if (!TryAccumulate(ref consumedBase, exactBase)) return InvalidMath(id);
                    portions.Add(portion!);
                    left -= take;
                }
                if (left != 0) return InvalidMath(id);
            }
        }

        // This is independent math even when multiple price qualifiers exist; it never selects
        // a more profitable order or authorizes composition. Excess lines remain at zero savings.
        return Finish(id, scope, raw, consumedBase, moneyCap, false, repetitions, portions, [],
            moneyCapReduced, available, repeatCapApplied);
    }

    private static bool TryScale(long qty, int precision, long commonFactor, out long scaled)
    {
        scaled = 0;
        if (!CampaignRewardMath.IsMinor(qty)
            || !CampaignRewardMath.TryQuantityFactor(precision, out var factor)
            || commonFactor < factor || commonFactor % factor != 0) return false;
        var candidate = (Int128)qty * (commonFactor / factor);
        if (candidate > CampaignRewardMath.MaximumMinor) return false;
        scaled = (long)candidate;
        return true;
    }

    private static bool TryConsumeGroup(CampaignRewardGoodsScope.Group group, long commonFactor, long take,
        out Portion? portion, out CampaignRewardFraction exactBase)
    {
        portion = null;
        exactBase = default;
        var key = group.Paid.Key;
        if (take <= 0 || !CampaignRewardMath.TryQuantityFactor(key.QuantityPrecision, out var factor)
            || commonFactor < factor || commonFactor % factor != 0) return false;
        var multiplier = commonFactor / factor;
        if (take % multiplier != 0) return false; // No coercion to the next allowed unit.
        var targetQty = take / multiplier;
        if (targetQty > group.Paid.ScaledQuantity || !TryWhole(0, out exactBase)) return false;
        // Standalone uses the same aggregate accounting basis regardless of a line split.
        // On an admitted S14 plan, asymmetric actual residuals belong to their own lines;
        // do not distribute another line's remaining price to this consumed line.
        bool standaloneBasis = group.Remaining == group.Paid.BaseMinor;
        if (standaloneBasis && !CampaignRewardMath.TryConsumed(group.Remaining, targetQty,
            group.Paid.ScaledQuantity, out exactBase)) return false;

        var lines = new List<LinePortion>();
        long left = targetQty;
        long totalCapacity = 0;
        foreach (var line in group.ConsumptionLines())
        {
            if (left == 0) break;
            long consumed = Math.Min(left, line.Paid.ScaledQuantity);
            if (!CampaignRewardMath.TryQuantity((decimal)consumed / factor, key.QuantityPrecision,
                    key.QuantityPolicy!.Step, bundle: false, allowZero: false, out var checkedQty)
                || checkedQty != consumed
                || !CampaignRewardMath.TryConsumed(line.Remaining, consumed, line.Paid.ScaledQuantity, out var lineBasis))
                return false;
            var weight = lineBasis;
            if (standaloneBasis)
            {
                if (!CampaignRewardMath.TryConsumed(group.Remaining, consumed, group.Paid.ScaledQuantity, out weight))
                    return false;
            }
            else if (!TryAccumulate(ref exactBase, lineBasis)) return false;
            if (!TryCeiling(weight, out var groupCapacity) || !TryCeiling(lineBasis, out var lineCapacity))
                return false;
            // The line cannot receive more than its actual remaining base or its consumed
            // proportional capacity. If penny attribution cannot fund the aggregate exact award,
            // Finish blocks rather than shifting a discount onto an unconsumed line.
            var capacity = Math.Min(line.Remaining, standaloneBasis ? lineCapacity
                : Math.Min(groupCapacity, lineCapacity));
            if (!CampaignRewardMath.TryAddMinor(totalCapacity, capacity, out var nextCapacity)) return false;
            totalCapacity = nextCapacity;
            lines.Add(new(line, consumed, capacity, weight));
            left -= consumed;
        }
        if (left != 0 || !TryCeiling(exactBase, out var aggregateCapacity)) return false;
        portion = new(group, Math.Min(totalCapacity, aggregateCapacity), exactBase, lines.AsReadOnly());
        return true;
    }
}
