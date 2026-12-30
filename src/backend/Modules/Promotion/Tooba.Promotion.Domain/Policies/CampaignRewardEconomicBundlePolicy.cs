using System.Numerics;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Special price for complete packs formed from exact paid component Offers. Parent
/// bundle purchases are not component purchases. Independent proposals only; S14 owns overlap.</summary>
public static class CampaignRewardEconomicBundlePolicy
{
    private static readonly IReadOnlyList<string> Gates = Array.AsReadOnly(new[]
    {
        "GATE-BUNDLE-CATALOG-CONTRACT", "GATE-COMPOSITION-CONFLICT", "GATE-SETPRICE-UNCONVENTIONAL-THRESHOLD"
    });
    private sealed record Component(CampaignRewardEconomicBundleComponent Proof, CampaignRewardGoodsScope.Group? Group,
        long Required, CampaignRewardFraction RawPerPack);
    private sealed record Portion(Component Component, long Quantity, CampaignRewardFraction Raw,
        long Capacity, IReadOnlyList<LinePortion> Lines);
    private sealed record LinePortion(Guid Id, long Quantity, long Capacity, CampaignRewardFraction Weight);

    /// <summary>پشتیبانی خانواده و شکل مزیت را بررسی می‌کند.</summary>
    public static bool Supports(BenefitInput b) =>
        b.Form == "single" && b.Family == "set_price" && b.SetPriceVariant == "bundle";

    /// <summary>محاسبه مستقل مزایا را بدون ایجاد تعهد اجرا می‌کند.</summary>
    public static IReadOnlyList<CampaignRewardEconomicBundleProposal> CalculateIndependent(
        IReadOnlyList<BenefitInput> benefits, CampaignRewardPaidMoneyBasis? basis,
        IReadOnlyCollection<Guid> matchedIds, Guid? seller, string market, string currency,
        IReadOnlyDictionary<Guid, CampaignRewardEconomicBundleProof> proofs)
    {
        var supported = benefits.Where(Supports).OrderBy(b => b.BenefitId).ToArray();
        if (supported.Length == 0) return [];
        if (supported.Select(b => b.BenefitId).Distinct().Count() != supported.Length)
            return Array.AsReadOnly(supported.Select(b => b.BenefitId).Distinct()
                .Select(id => Failure(id, CampaignRewardGoodsStatus.Invalid, "BUNDLE_TERMS_INVALID")).ToArray());
        CampaignRewardGoodsScope? scope = null;
        if (basis is not null) CampaignRewardGoodsScope.TryCreate(basis, matchedIds, seller, null, out scope);
        var byOffer = scope?.Groups.Where(g => g.Paid.Key.Bundle is null)
            .ToLookup(g => g.Paid.Key.OfferId!.Value);
        return Array.AsReadOnly(supported.Select(b => Calculate(b, scope, byOffer, seller, market, currency,
            proofs.GetValueOrDefault(b.BenefitId))).ToArray());
    }

    /// <summary>Selected all-of packs retain the exact S13 quantity/price arithmetic.
    /// A changed paid scope requires a residual quantity proof; no proportional unit-price guess.</summary>
    internal static CampaignRewardEconomicBundleProposal CalculateSelected(BenefitInput benefit,
        CampaignRewardPaidMoneyBasis basis, IReadOnlyCollection<Guid> matchedIds, Guid? seller,
        string market, string currency, CampaignRewardEconomicBundleProof? proof,
        IReadOnlyDictionary<Guid, long> remaining)
    {
        if (!Supports(benefit) || !CampaignRewardGoodsScope.TryCreate(basis, matchedIds, seller, remaining, out var scope)
            || scope is null || scope.Remaining != scope.OriginalBase)
            return Failure(benefit.BenefitId, CampaignRewardGoodsStatus.Blocked, "BUNDLE_RESIDUAL_SCOPE_UNPROVED");
        var byOffer = scope.Groups.Where(g => g.Paid.Key.Bundle is null).ToLookup(g => g.Paid.Key.OfferId!.Value);
        return Calculate(benefit, scope, byOffer, seller, market, currency, proof);
    }

    private static CampaignRewardEconomicBundleProposal Calculate(BenefitInput b, CampaignRewardGoodsScope? scope,
        ILookup<Guid, CampaignRewardGoodsScope.Group>? byOffer, Guid? seller, string market, string currency,
        CampaignRewardEconomicBundleProof? proof)
    {
        var id = b.BenefitId;
        if (!TryTerms(b, out var moneyCap, out var countCap))
            return Failure(id, CampaignRewardGoodsStatus.Invalid, "BUNDLE_TERMS_INVALID");
        if (b.BundleCompositionMode != "fixed_all_of")
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "BUNDLE_COMPOSITION_GATED");
        if (scope is null || byOffer is null || scope.Currency.Code != currency)
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "BUNDLE_PAID_SCOPE_UNPROVED");
        if (proof is null || !proof.Complete || proof.Key != new ScopedBundleKey(b.BundleId!.Value, b.BundleRevision!.Value)
            || proof.SellerId == Guid.Empty || seller is Guid owner && proof.SellerId != owner
            || proof.Market != market || proof.Currency != currency
            || proof.CompositionFingerprint is not { Length: 64 }
            || proof.CompositionFingerprint.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
            || proof.Components is not { Count: > 0 }
            || proof.Components.Any(c => c is null || c.QuantityPolicy is null)
            || proof.Components.Select(c => c.OfferId).Distinct().Count() != proof.Components.Count
            || proof.FullPaidOfferDemand is null || !CampaignRewardMath.IsMinor(proof.MaximumCompleteBundleUnits))
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "BUNDLE_OWNER_PROOF_UNPROVED");

        long available = CampaignRewardMath.MaximumMinor;
        long stockUnits = CampaignRewardMath.MaximumMinor;
        var rawPerPack = Whole(0);
        var components = new List<Component>(proof.Components.Count);
        foreach (var component in proof.Components.OrderBy(c => c.OfferId))
        {
            var q = component.QuantityPolicy;
            if (component.OfferId == Guid.Empty || component.VariantId == Guid.Empty
                || component.SellerId != proof.SellerId || q.UnitOfMeasureId == Guid.Empty || !Enum.IsDefined(q.RoundingMode)
                || !CampaignRewardMath.TryQuantity(component.RequiredQuantity, q.DecimalPlaces, q.Step, false, false, out var required)
                || !CampaignRewardMath.TryQuantityFactor(q.DecimalPlaces, out var factor)
                || component.AvailableQuantity < 0 || !proof.FullPaidOfferDemand.TryGetValue(component.OfferId, out var demand)
                || demand < 0)
                return Failure(id, CampaignRewardGoodsStatus.Blocked, "BUNDLE_COMPONENT_PROOF_UNPROVED");
            // The same paid units are re-priced, not reserved again as a new bundle.
            // Inventory Available must cover ALL cart obligations on this component.
            if (demand > component.AvailableQuantity)
                return Failure(id, CampaignRewardGoodsStatus.Blocked, "BUNDLE_PAID_STOCK_UNPROVED");
            decimal packCapacity;
            try { packCapacity = (component.AvailableQuantity - component.AvailableQuantity % component.RequiredQuantity)
                / component.RequiredQuantity; }
            catch (OverflowException) { return Failure(id, CampaignRewardGoodsStatus.Invalid, "BUNDLE_ARITHMETIC_INVALID"); }
            if (packCapacity != decimal.Truncate(packCapacity) || packCapacity > CampaignRewardMath.MaximumMinor)
                return Failure(id, CampaignRewardGoodsStatus.Invalid, "BUNDLE_ARITHMETIC_INVALID");
            stockUnits = Math.Min(stockUnits, (long)packCapacity);

            var matches = byOffer[component.OfferId].ToArray();
            // No policy approves selecting a favorable quote or mixing price intervals yet.
            if (matches.Length > 1)
                return Failure(id, CampaignRewardGoodsStatus.Blocked, "BUNDLE_PRICE_CONTEXT_UNPROVED");
            var group = matches.SingleOrDefault();
            var raw = Whole(0);
            if (group is not null)
            {
                var key = group.Paid.Key;
                if (key.SellerId != component.SellerId || key.VariantId != component.VariantId
                    || key.QuantityPolicy != q || key.QuantityPrecision != q.DecimalPlaces
                    || key.Price.ImmutableAuthoredAmount || string.IsNullOrWhiteSpace(key.Price.OwnerVersion)
                    || key.Price.Authority != (key.Price.MerchandisingCampaignId.HasValue ? "MerchandisingCampaign" : "Base")
                    || demand < (decimal)group.Paid.ScaledQuantity / factor
                    || !CampaignRewardMath.TryExtended(key.UnitMinor, required, q.DecimalPlaces, out raw))
                    return Failure(id, CampaignRewardGoodsStatus.Blocked, "BUNDLE_COMPONENT_PAID_PROOF_UNPROVED");
            }
            available = Math.Min(available, group is null ? 0 : group.Paid.ScaledQuantity / required);
            if (!rawPerPack.TryAdd(raw, out var nextRaw))
                return Failure(id, CampaignRewardGoodsStatus.Invalid, "BUNDLE_ARITHMETIC_INVALID");
            rawPerPack = nextRaw;
            components.Add(new(component, group, required, raw));
        }
        if (stockUnits != proof.MaximumCompleteBundleUnits || stockUnits < available)
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "BUNDLE_STOCK_PROOF_UNPROVED");

        long count = b.ReceiptMode == "once" ? Math.Min(available, 1) : available;
        if (b.RepeatCap is int repeatCap) count = Math.Min(count, repeatCap);
        if (countCap is long cap) count = Math.Min(count, cap);
        long special = b.BundlePriceMinor!.Value;
        var rawSavingPerPack = Whole(0);
        string reason = "BUNDLE_PROPOSAL";
        if (available == 0) { count = 0; reason = "BUNDLE_INCOMPLETE"; }
        else if (!rawPerPack.TrySubtract(Whole(special), out rawSavingPerPack) || rawSavingPerPack.IsZero)
        { count = 0; rawSavingPerPack = Whole(0); reason = "PRICE_NOT_LOWER"; }
        else
        {
            if (moneyCap is long money)
            {
                // Strict half-away boundary: n * saving < money + 1/2, no pack loop.
                BigInteger fit = money == 0 ? BigInteger.Zero :
                    (((BigInteger)2 * money + 1) * rawSavingPerPack.Denominator - 1)
                    / (2 * rawSavingPerPack.Numerator);
                count = (long)BigInteger.Min(count, fit);
            }
            if (count == 0) reason = "BUNDLE_NATIVE_CAP";
        }

        if (!rawPerPack.TryMultiply(Whole(count), out var rawBase)
            || !rawSavingPerPack.TryMultiply(Whole(count), out var rawSavings)
            || (BigInteger)special * count > CampaignRewardMath.MaximumMinor
            || !CampaignRewardMath.TryRoundAward(rawSavings, out var discount)
            || moneyCap is long limit && discount > limit
            || !CampaignRewardMath.TrySubtractMinor(scope.OriginalBase, discount, out var post))
            return Failure(id, CampaignRewardGoodsStatus.Invalid, "BUNDLE_ARITHMETIC_INVALID");
        if (discount == 0 && count > 0)
        {
            // A rounded-zero saving is not a promise of a repriced pack.
            count = 0; rawBase = Whole(0); rawSavings = Whole(0); reason = "BUNDLE_ZERO_ROUNDED_AWARD";
        }
        long specialTotal = special * count;
        if (!rawSavings.TryAdd(Whole(specialTotal), out var reconciled) || reconciled != rawBase
            || !TryAllocate(scope, components, count, rawBase, discount, out var portions, out var lines))
            return Failure(id, CampaignRewardGoodsStatus.Blocked, "BUNDLE_ALLOCATION_CAPACITY_UNPROVED");

        return new(id, discount > 0 ? CampaignRewardGoodsStatus.Calculated : CampaignRewardGoodsStatus.NoAward,
            reason, new(proof.Key, proof.SellerId, proof.CompositionFingerprint, currency, scope.Currency.Scale,
                scope.OriginalBase, available, stockUnits, count, special, specialTotal, rawBase, rawSavings,
                discount, post, countCap, moneyCap, portions, lines), Gates);
    }

    private static bool TryTerms(BenefitInput b, out long? money, out long? count)
    {
        money = count = null;
        if (b.BenefitId == Guid.Empty || b.BundleId is null || b.BundleId == Guid.Empty || b.BundleRevision is not > 0
            || b.BundlePriceMinor is not long price || price <= 0 || !CampaignRewardMath.IsMinor(price)
            || b.BundleCompositionMode is not ("fixed_all_of" or "choose_n")
            || (b.BundleCompositionMode == "choose_n" ? b.ChooseNCount is not > 0 : b.ChooseNCount is not null)
            || b.ReceiptMode is not ("once" or "repeating") || b.RepeatStep is not null
            || b.RepeatCap is < 1 || b.ReceiptMode == "once" && b.RepeatCap is not null
            || b.SetPriceScopeMode is not null || b.SetPriceScopeBinding is not null
            || b.SetPriceTargets is not { Count: 0 } || b.GiftItems is not { Count: 0 }
            || b.CombinationItems is not { Count: 0 } || b.ShippingMethods is not { Count: 0 }
            || b.Tiers is not { Count: 0 } || b.Caps is null || b.Caps.Count > 2) return false;
        var units = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cap in b.Caps)
        {
            if (cap is null || cap.BenefitId != b.BenefitId || !units.Add(cap.Unit)
                || !CampaignContractRules.IsValidBenefitCapShape(cap)) return false;
            if (cap.Unit == "money") money = cap.CapAmount;
            else if (cap.Unit == "count") count = cap.CapAmount;
            else return false;
        }
        return true;
    }

    private static bool TryAllocate(CampaignRewardGoodsScope scope, IReadOnlyList<Component> components, long count,
        CampaignRewardFraction rawBase, long discount,
        out IReadOnlyList<CampaignRewardEconomicBundleConsumption> results, out IReadOnlyList<CampaignRewardGoodsLine> lines)
    {
        results = []; lines = [];
        var portions = new List<Portion>();
        var accounted = Whole(0);
        if (count > 0)
            foreach (var component in components)
            {
                if (component.Group is not { } group) return false;
                var scaled = (BigInteger)count * component.Required;
                if (scaled > group.Paid.ScaledQuantity) return false;
                long take = (long)scaled;
                if (!component.RawPerPack.TryMultiply(Whole(count), out var raw)
                    || !CampaignRewardMath.TryConsumed(group.Remaining, take, group.Paid.ScaledQuantity, out var actual)
                    || !accounted.TryAdd(actual, out var nextAccounted)
                    || !Ceiling(actual, out var groupCapacity) || !Ceiling(raw, out var rawCapacity)) return false;
                accounted = nextAccounted;
                var part = new List<LinePortion>();
                long left = take;
                foreach (var line in group.ConsumptionLines())
                {
                    if (left == 0) break;
                    long used = Math.Min(left, line.Paid.ScaledQuantity);
                    var key = group.Paid.Key;
                    if (!CampaignRewardMath.TryQuantityFactor(key.QuantityPrecision, out var factor)
                        || !CampaignRewardMath.TryQuantity((decimal)used / factor, key.QuantityPrecision,
                            key.QuantityPolicy!.Step, false, false, out var exactQty) || used != exactQty
                        || !CampaignRewardMath.TryExtended(key.UnitMinor, used, key.QuantityPrecision, out var weight)
                        || !CampaignRewardMath.TryConsumed(line.Remaining, used, line.Paid.ScaledQuantity, out var actualLine)
                        || !Ceiling(actualLine, out var lineCapacity))
                        return false;
                    part.Add(new(line.Paid.LineId, used, Math.Min(line.Remaining, lineCapacity), weight));
                    left -= used;
                }
                if (left != 0 || !CampaignRewardMath.TrySumMinor(part.Select(p => p.Capacity), out var capacity)) return false;
                portions.Add(new(component, take, raw, Math.Min(capacity, Math.Min(group.Remaining,
                    Math.Min(groupCapacity, rawCapacity))), part.AsReadOnly()));
            }
        // No rounding-policy drift may manufacture a different pack price.
        if (!CampaignRewardMath.TryRoundAward(accounted, out var accountingBase)
            || !CampaignRewardMath.TryRoundAward(rawBase, out var quoteBase) || accountingBase != quoteBase
            || !CampaignRewardAllocator.TryAllocate(discount, portions.Select(p =>
                new CampaignRewardAllocationInput(p.Component.Proof.OfferId, p.Capacity, p.Raw)).ToArray(),
                out var awarded)) return false;
        var byComponent = awarded.ToDictionary(a => a.Id, a => a.Minor);
        var byLine = new Dictionary<Guid, (long Qty, long Discount)>();
        var consumed = new List<CampaignRewardEconomicBundleConsumption>();
        foreach (var portion in portions)
        {
            var key = portion.Component.Group!.Paid.Key;
            long amount = byComponent[portion.Component.Proof.OfferId];
            if (!CampaignRewardAllocator.TryAllocate(amount, portion.Lines.Select(p =>
                new CampaignRewardAllocationInput(p.Id, p.Capacity, p.Weight)).ToArray(), out var shares)) return false;
            var allocations = shares.ToDictionary(s => s.Id, s => s.Minor);
            foreach (var line in portion.Lines)
                if (!byLine.TryAdd(line.Id, (line.Quantity, allocations[line.Id]))) return false;
            consumed.Add(new(portion.Component.Proof.OfferId, key.Price.PriceId, key.QuantityPrecision,
                portion.Component.Required, portion.Quantity, portion.Raw, amount));
        }
        var output = new List<CampaignRewardGoodsLine>();
        foreach (var g in scope.Groups)
            foreach (var l in g.Lines)
            {
                var (quantity, amount) = byLine.GetValueOrDefault(l.Paid.LineId);
                if (quantity < 0 || quantity > l.Paid.ScaledQuantity || quantity == 0 && amount != 0
                    || !CampaignRewardMath.TrySubtractMinor(l.Remaining, amount, out var after)) return false;
                var key = g.Paid.Key;
                output.Add(new(l.Paid.LineId, key.SellerId, key.Price.PriceId, key.OfferId, key.ProductId,
                    key.Bundle, key.QuantityPrecision, l.Paid.ScaledQuantity, quantity, l.Paid.BaseMinor,
                    l.Remaining, amount, after));
            }
        if (!CampaignRewardMath.TrySumMinor(output.Select(l => l.DiscountMinor), out var total) || total != discount
            || !CampaignRewardMath.TrySumMinor(consumed.Select(c => c.DiscountMinor), out var componentTotal)
            || componentTotal != discount
            || !CampaignRewardMath.TrySumMinor(output.Select(l => l.RemainingMinor), out var post)
            || post != scope.OriginalBase - discount) return false;
        results = consumed.AsReadOnly();
        lines = Array.AsReadOnly(output.OrderBy(l => l.LineId).ToArray());
        return true;
    }

    private static CampaignRewardFraction Whole(long value)
    {
        CampaignRewardFraction.TryCreate(value, 1, out var result);
        return result;
    }
    private static bool Ceiling(CampaignRewardFraction value, out long amount) =>
        CampaignRewardMath.TryRoundOwnerBase(value, QuantityRoundingMode.Ceiling, out amount);
    private static CampaignRewardEconomicBundleProposal Failure(Guid id, CampaignRewardGoodsStatus status, string reason) =>
        new(id, status, reason, null, Gates);
}
