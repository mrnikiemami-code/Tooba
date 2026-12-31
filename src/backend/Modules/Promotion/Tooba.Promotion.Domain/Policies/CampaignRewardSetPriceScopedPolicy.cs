using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Independent unit SetPrice over the exact S12 matched paid scope and independently
/// verified frozen matrix identities. No dynamic expansion, pricing lookup or monetary admission.</summary>
public static class CampaignRewardSetPriceScopedPolicy
{
    private const string ThresholdGate = "GATE-SETPRICE-UNCONVENTIONAL-THRESHOLD";
    private const string CompositionGate = "GATE-COMPOSITION-CONFLICT";
    private const string QuantityGate = "GATE-SETPRICE-QUANTITY-SCOPE-PROOF";
    private sealed record Matched(CampaignRewardGoodsScope.Group Group, SetPriceTargetInput Target);
    private sealed record Portion(Guid Id, long Quantity, long Capacity, CampaignRewardFraction Raw);
    private sealed record Selected(CampaignRewardSetPriceGroup Result, Portion Group, long PromisedSaving, IReadOnlyList<Portion> Lines);

    /// <summary>پشتیبانی خانواده و شکل مزیت را بررسی می‌کند.</summary>
    public static bool Supports(BenefitInput b) =>
        b.Form == "single" && b.Family == "set_price" && b.SetPriceVariant == "unit";

    /// <summary>محاسبه مستقل مزایا را بدون ایجاد تعهد اجرا می‌کند.</summary>
    public static IReadOnlyList<CampaignRewardSetPriceProposal> CalculateIndependent(
        IReadOnlyList<BenefitInput> benefits, CampaignRewardPaidMoneyBasis? basis,
        IReadOnlyCollection<Guid> matchedIds, Guid? sellerId, string market, string currency,
        IReadOnlyDictionary<Guid, CampaignRewardSetPriceMatrixProof> proofs)
    {
        var supported = benefits.Where(Supports).OrderBy(b => b.BenefitId).ToArray();
        if (supported.Length == 0) return [];
        if (supported.Select(b => b.BenefitId).Distinct().Count() != supported.Length)
            return Array.AsReadOnly(supported.Select(b => b.BenefitId).Distinct().Select(id =>
                Failure(id, CampaignRewardGoodsStatus.Invalid, "SETPRICE_TERMS_INVALID")).ToArray());
        CampaignRewardGoodsScope? scope = null;
        if (basis is not null) CampaignRewardGoodsScope.TryCreate(basis, matchedIds, sellerId, null, out scope);
        return Array.AsReadOnly(supported.Select(b => Calculate(b, scope, sellerId, market,
            currency, proofs.GetValueOrDefault(b.BenefitId))).ToArray());
    }

    /// <summary>Recalculate on a selected scope. Native promised unit price is protected:
    /// a targeted economic group with a changed balance needs an exact residual quantity/price proof,
    /// not a discounted-unit approximation. Non-target line balances are conserved.</summary>
    internal static CampaignRewardSetPriceProposal CalculateSelected(BenefitInput benefit,
        CampaignRewardPaidMoneyBasis basis, IReadOnlyCollection<Guid> matchedIds, Guid? sellerId,
        string market, string currency, CampaignRewardSetPriceMatrixProof? proof,
        IReadOnlyDictionary<Guid, long> remaining)
    {
        if (!Supports(benefit) || !CampaignRewardGoodsScope.TryCreate(basis, matchedIds, sellerId, remaining, out var scope))
            return Failure(benefit.BenefitId, CampaignRewardGoodsStatus.Blocked, "SETPRICE_PAID_SCOPE_UNPROVED");
        return Calculate(benefit, scope, sellerId, market, currency, proof);
    }

    private static CampaignRewardSetPriceProposal Calculate(BenefitInput b, CampaignRewardGoodsScope? scope,
        Guid? seller, string market, string currency, CampaignRewardSetPriceMatrixProof? proof)
    {
        var id = b.BenefitId;
        if (!TryCaps(b, out var moneyCap, out var quantityCap))
            return Failure(id, CampaignRewardGoodsStatus.Invalid, "SETPRICE_TERMS_INVALID");
        if (scope is null || scope.Currency.Code != currency)
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_PAID_SCOPE_UNPROVED");
        if (proof is null || proof.Market != market || proof.Currency != currency
            || !CampaignScopedPriceMatrix.VerifyFrozenBinding(b, proof.Complete, proof.Offers, proof.Bundles, market, currency, seller))
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_BINDING_RECONFIRM_REQUIRED");

        var targets = b.SetPriceTargets.ToDictionary(CampaignScopedPriceMatrix.TargetKey);
        var offerOwners = proof.Offers.ToDictionary(o => o.OfferId);
        var bundleOwners = proof.Bundles.ToDictionary(o => o.Key);
        var matched = new List<Matched>();
        foreach (var group in scope.Groups)
        {
            var key = group.Paid.Key;
            var targetKey = key.Bundle is { } pack ? ("bundle", pack.BundleId, pack.BundleRevision)
                : ("offer", key.OfferId!.Value, 0L);
            if (!targets.TryGetValue(targetKey, out var target)) continue; // Never expand Items.
            if (group.Remaining != group.Paid.BaseMinor)
                return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_RESIDUAL_QUANTITY_UNPROVED", QuantityGate);
            if (key.Bundle is { } bundle)
            {
                if (!bundleOwners.TryGetValue(bundle, out var bundleOwner) || bundleOwner.SellerId != key.SellerId
                    || bundleOwner.CompositionFingerprint != key.CompositionFingerprint || key.Price.Authority != "BundleBase"
                    || !key.Price.ImmutableAuthoredAmount || key.Price.AuthoredScale != scope.Currency.Scale
                    || key.Price.MerchandisingCampaignId is not null)
                    return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_BUNDLE_PAID_PROOF_UNPROVED");
            }
            else if (!offerOwners.TryGetValue(key.OfferId!.Value, out var offerOwner) || offerOwner.SellerId != key.SellerId
                || key.Price.ImmutableAuthoredAmount || string.IsNullOrWhiteSpace(key.Price.OwnerVersion)
                || key.Price.Authority != (key.Price.MerchandisingCampaignId.HasValue ? "MerchandisingCampaign" : "Base"))
                return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_OFFER_PAID_PROOF_UNPROVED");
            matched.Add(new(group, target));
        }
        // Different paid quote/qualifier groups for the SAME frozen key are not an approved
        // opportunity to select the most favorable price. Leave the candidate gated.
        if (matched.GroupBy(m => CampaignScopedPriceMatrix.TargetKey(m.Target)).Any(g => g.Count() != 1))
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_PRICE_CONTEXT_UNPROVED");
        if (!TryWhole(0, out var raw)) return Failure(id, CampaignRewardGoodsStatus.Invalid, "SETPRICE_ARITHMETIC_INVALID");

        var pendingQuantity = quantityCap;
        if (quantityCap.HasValue && matched.Count > 0
            && !(matched.All(m => m.Group.Paid.Key.Bundle is not null)
                || matched.All(m => m.Group.Paid.Key.Bundle is null)
                    && matched.Select(m => m.Group.Paid.Key.QuantityPolicy!.UnitOfMeasureId).Distinct().Count() == 1))
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_QUANTITY_CONTEXT_UNPROVED", QuantityGate);

        var selections = new List<Selected>();
        foreach (var entry in matched.OrderBy(m => m.Group.Paid.Key.SellerId)
            .ThenBy(m => CampaignScopedPriceMatrix.TargetKey(m.Target).Id)
            .ThenBy(m => CampaignScopedPriceMatrix.TargetKey(m.Target).Kind, StringComparer.Ordinal)
            .ThenBy(m => CampaignScopedPriceMatrix.TargetKey(m.Target).Revision).ThenBy(m => m.Group.Paid.Key.Price.PriceId))
        {
            var group = entry.Group;
            var key = group.Paid.Key;
            bool bundle = key.Bundle is not null;
            if (!CampaignRewardSetPriceUnitMath.TrySelect(key.UnitMinor, entry.Target.SpecialPriceMinor,
                group.Paid.ScaledQuantity, key.QuantityPrecision, key.QuantityPolicy?.Step, bundle,
                pendingQuantity, raw, moneyCap, out var selection)
                || !raw.TryAdd(selection!.RawSavingsMinor, out var nextRaw))
                return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_NATIVE_MATH_UNPROVED");
            raw = nextRaw;
            if (pendingQuantity is { } remaining)
            {
                if (!CampaignRewardMath.TryQuantityFactor(key.QuantityPrecision, out var factor)
                    || !CampaignRewardFraction.TryCreate(selection.ConsumedQuantityScaled, factor, out var used)
                    || !remaining.TrySubtract(used, out var next))
                    return Failure(id, CampaignRewardGoodsStatus.Invalid, "SETPRICE_ARITHMETIC_INVALID");
                pendingQuantity = next;
            }
            var record = new CampaignRewardSetPriceGroup(entry.Target.TargetId, key.SellerId, key.Price.PriceId,
                key.OfferId, key.Bundle, selection);
            if (!TryPromisedSaving(group, record.Selection, out var promisedSaving))
                return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_PROMISED_PRICE_UNPROVED");
            if (!TryPortions(group, record, promisedSaving, out var selected))
                return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_ALLOCATION_CAPACITY_UNPROVED");
            selections.Add(selected!);
        }
        if (!CampaignRewardMath.TryRoundAward(raw, out var discount)
            || moneyCap is long cap && discount > cap
            || !CampaignRewardMath.TrySubtractMinor(scope.Remaining, discount, out var post)
            || !TryAllocateLines(scope, selections, discount, out var lines))
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "SETPRICE_ALLOCATION_CAPACITY_UNPROVED");

        var gates = new SortedSet<string>(StringComparer.Ordinal) { ThresholdGate, CompositionGate };
        if (quantityCap.HasValue) gates.Add(QuantityGate);
        if (proof.Bundles.Count > 0) gates.Add("GATE-BUNDLE-CATALOG-CONTRACT");
        var reason = discount > 0 ? "SETPRICE_PROPOSAL"
            : selections.Count == 0 ? "SETPRICE_NO_MATCHED_TARGET"
            : selections.All(s => s.Result.Selection.Reason == "PRICE_NOT_LOWER") ? "PRICE_NOT_LOWER"
            : raw.IsZero ? "SETPRICE_NATIVE_CAP" : "SETPRICE_ZERO_ROUNDED_AWARD";
        CampaignRewardFraction? requestedRaw = null;
        var groups = selections.Select(s => s.Result).ToArray();
        if (discount == 0)
        {
            requestedRaw = raw;
            if (!TryWhole(0, out raw)) return Failure(id, CampaignRewardGoodsStatus.Invalid, "SETPRICE_ARITHMETIC_INVALID");
            // A zero award does not reserve any native application or claim a repriced amount.
            groups = groups.Select(g => g with { Selection = g.Selection with {
                ConsumedQuantityScaled = 0, RawBaseMinor = raw, RawSpecialMinor = raw, RawSavingsMinor = raw } }).ToArray();
            lines = Array.AsReadOnly(lines.Select(l => l with { ConsumedQuantityScaled = 0 }).ToArray());
        }
        return new(id, discount > 0 ? CampaignRewardGoodsStatus.Calculated : CampaignRewardGoodsStatus.NoAward,
            reason, new(scope.Currency.Code!, scope.Currency.Scale, scope.Remaining, discount, post, raw,
                moneyCap, quantityCap, Array.AsReadOnly(groups), lines, requestedRaw),
            Array.AsReadOnly(gates.ToArray()));
    }

    private static bool TryCaps(BenefitInput b, out long? money, out CampaignRewardFraction? quantity)
    {
        money = null;
        quantity = null;
        if (b.BenefitId == Guid.Empty || b.ReceiptMode != "once" || b.RepeatStep is not null || b.RepeatCap is not null
            || b.BundleId is not null || b.BundleRevision is not null || b.BundlePriceMinor is not null
            || b.GiftItems is not { Count: 0 } || b.CombinationItems is not { Count: 0 }
            || b.ShippingMethods is not { Count: 0 } || b.Tiers is not { Count: 0 }
            || b.Caps is null || b.Caps.Count > 2) return false;
        var units = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cap in b.Caps)
        {
            if (cap is null || cap.BenefitId != b.BenefitId || !units.Add(cap.Unit)
                || !CampaignContractRules.IsValidBenefitCapShape(cap)) return false;
            if (cap.Unit == "money") money = cap.CapAmount;
            else if (cap.Unit == "quantity")
            {
                if (cap.QuantityAmount is decimal amount)
                {
                    if (!CampaignQuantity.TryToScaled(amount, cap.QuantityPrecision!.Value, out var scaled, allowZero: true)
                        || !CampaignRewardMath.TryQuantityFactor(cap.QuantityPrecision.Value, out var factor)
                        || !CampaignRewardFraction.TryCreate(scaled, factor, out var exact)) return false;
                    quantity = exact;
                }
            }
            else return false;
        }
        return true;
    }

    // Monetary rounding is the independently proven paid-basis owner policy, NOT UOM rounding.
    // The canonical consumed accounting amount and native quote must agree, and subtracting
    // the award must leave exactly the owner-rounded promised extension.
    private static bool TryPromisedSaving(CampaignRewardGoodsScope.Group group,
        CampaignRewardSetPriceStepSelection choice, out long saving)
    {
        saving = 0;
        var mode = group.Paid.OwnerBaseRounding;
        if (!group.Paid.TryConsumed(choice.ConsumedQuantityScaled, out var accounting)
            || !TryOwnerAmount(accounting, mode, out var consumed)
            || !TryOwnerAmount(choice.RawBaseMinor, mode, out var quote)
            || consumed != quote
            || !TryOwnerAmount(choice.RawSpecialMinor, mode, out var special)
            || !CampaignRewardMath.TrySubtractMinor(consumed, special, out saving)
            || !CampaignRewardMath.TryRoundOwnerBase(choice.RawSavingsMinor, QuantityRoundingMode.Floor, out var floor)
            || !TryCeiling(choice.RawSavingsMinor, out var ceiling)) return false;
        return saving >= floor && saving <= ceiling;
    }

    private static bool TryOwnerAmount(CampaignRewardFraction value, QuantityRoundingMode? mode, out long amount)
    {
        amount = 0;
        // Exact integer extensions do not require a rounding decision.
        if (value.Denominator == System.Numerics.BigInteger.One)
            return CampaignRewardMath.TryRoundOwnerBase(value, QuantityRoundingMode.Floor, out amount);
        return mode.HasValue && CampaignRewardMath.TryRoundOwnerBase(value, mode.Value, out amount);
    }

    private static bool TryPortions(CampaignRewardGoodsScope.Group group, CampaignRewardSetPriceGroup result,
        long promisedSaving, out Selected? selected)
    {
        selected = null;
        var choice = result.Selection;
        long left = choice.ConsumedQuantityScaled;
        var portions = new List<Portion>();
        foreach (var line in group.ConsumptionLines())
        {
            if (left == 0) break;
            long take = Math.Min(left, line.Paid.ScaledQuantity);
            if (take % choice.StepScaled != 0
                || !CampaignRewardMath.TryExtended(choice.BaseUnitMinor - choice.SpecialUnitMinor,
                    take, choice.QuantityPrecision, out var raw)
                || !CampaignRewardMath.TryConsumed(line.Remaining, take, line.Paid.ScaledQuantity, out var capacityExact)
                || !TryCeiling(capacityExact, out var capacity)) return false;
            portions.Add(new(line.Paid.LineId, take, Math.Min(capacity, line.Remaining), raw));
            left -= take;
        }
        if (left != 0 || !CampaignRewardMath.TryConsumed(group.Remaining, choice.ConsumedQuantityScaled,
                group.Paid.ScaledQuantity, out var groupExact)
            || !TryCeiling(groupExact, out var groupCapacity)
            || !CampaignRewardMath.TrySumMinor(portions.Select(p => p.Capacity), out var lineCapacity)) return false;
        selected = new(result, new(group.Paid.Key.Price.PriceId, choice.ConsumedQuantityScaled,
            Math.Min(lineCapacity, Math.Min(groupCapacity, group.Remaining)), choice.RawSavingsMinor), promisedSaving, portions.AsReadOnly());
        return true;
    }

    private static bool TryAllocateLines(CampaignRewardGoodsScope scope, IReadOnlyList<Selected> selections,
        long discount, out IReadOnlyList<CampaignRewardGoodsLine> lines)
    {
        lines = [];
        // Each exact economic group must keep its promised price. Independent raw-award
        // quantization is admissible only when the sum of those protected savings agrees.
        if (!CampaignRewardMath.TrySumMinor(selections.Select(s => s.PromisedSaving), out var promised)
            || promised != discount) return false;
        var amounts = new Dictionary<Guid, (long Quantity, long Discount)>();
        foreach (var selection in selections)
        {
            if (selection.PromisedSaving > selection.Group.Capacity
                || !CampaignRewardAllocator.TryAllocate(selection.PromisedSaving, selection.Lines.Select(l =>
                    new CampaignRewardAllocationInput(l.Id, l.Capacity, l.Raw)).ToArray(), out var allocated)) return false;
            var shares = allocated.ToDictionary(a => a.Id, a => a.Minor);
            foreach (var line in selection.Lines)
                if (!amounts.TryAdd(line.Id, (line.Quantity, shares[line.Id]))) return false;
        }
        var output = new List<CampaignRewardGoodsLine>();
        foreach (var group in scope.Groups)
        {
            var key = group.Paid.Key;
            foreach (var line in group.Lines)
            {
                var (quantity, amount) = amounts.GetValueOrDefault(line.Paid.LineId);
                if (quantity < 0 || quantity > line.Paid.ScaledQuantity || quantity == 0 && amount != 0
                    || !CampaignRewardMath.TrySubtractMinor(line.Remaining, amount, out var after)) return false;
                output.Add(new(line.Paid.LineId, key.SellerId, key.Price.PriceId, key.OfferId, key.ProductId,
                    key.Bundle, key.QuantityPrecision, line.Paid.ScaledQuantity, quantity, line.Paid.BaseMinor,
                    line.Remaining, amount, after));
            }
        }
        if (!CampaignRewardMath.TrySumMinor(output.Select(l => l.DiscountMinor), out var total) || total != discount
            || !CampaignRewardMath.TrySumMinor(output.Select(l => l.RemainingMinor), out var post)
            || post != scope.Remaining - discount) return false;
        lines = Array.AsReadOnly(output.OrderBy(l => l.LineId).ToArray());
        return true;
    }

    private static bool TryWhole(long value, out CampaignRewardFraction fraction) =>
        CampaignRewardFraction.TryCreate(value, 1, out fraction);

    private static bool TryCeiling(CampaignRewardFraction value, out long amount) =>
        CampaignRewardMath.TryRoundOwnerBase(value, QuantityRoundingMode.Ceiling, out amount);

    private static CampaignRewardSetPriceProposal Failure(Guid id, CampaignRewardGoodsStatus status, string reason,
        params string[] extra) => new(id, status, reason, null, Array.AsReadOnly(extra
            .Append(ThresholdGate).Append(CompositionGate).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()));
}
