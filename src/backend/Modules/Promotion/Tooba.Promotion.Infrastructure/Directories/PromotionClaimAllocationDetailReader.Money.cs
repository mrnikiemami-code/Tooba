using System.Text.Json;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal static partial class PromotionClaimAllocationDetailReader
{
    private static PromotionClaimAwardAllocation Merchandise(PromotionClaimAllocationEnvelope e,
        PromotionClaimAllocationRow row, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var d = e.Detail;
        var family = (CampaignSelectedMerchandiseFamily)Integer(d, "family");
        Need(Enum.IsDefined(family));
        var lines = new List<PromotionClaimPaidLineAllocation>();
        var index = new Dictionary<Guid, PromotionClaimPaidLineAllocation>();
        foreach (var x in Items(d.GetProperty("lines"), budget, token))
        {
            var line = new PromotionClaimPaidLineAllocation(Id(x, "lineId"), Id(x, "sellerId"), Id(x, "priceId"),
                MaybeId(x, "offerId"), MaybeId(x, "productId"), Bundle(x.GetProperty("bundle")),
                Scale(x, "quantityPrecision"), Positive(x, "matchedQuantityScaled"), Minor(x, "consumedQuantityScaled"),
                Minor(x, "originalBaseMinor"), Minor(x, "preBenefitMinor"), Minor(x, "discountMinor"), Minor(x, "remainingMinor"));
            Need(index.TryAdd(line.LineId, line) && (line.Bundle is null ? line.OfferId.HasValue : line.OfferId is null && line.QuantityScale == 0)
                && line.ConsumedQuantityScaled <= line.MatchedQuantityScaled && line.PreBenefitMinor <= line.OriginalBaseMinor
                && line.DiscountMinor <= line.PreBenefitMinor && line.RemainingMinor == line.PreBenefitMinor - line.DiscountMinor
                && (line.DiscountMinor > 0 || line.ConsumedQuantityScaled > 0));
            lines.Add(line);
        }
        Need(lines.Sum(x => x.DiscountMinor) == e.AmountMinor);
        var one = lines.Count == 1 ? lines[0] : null;
        Need(row.LineId == one?.LineId && row.OriginalMinor == one?.PreBenefitMinor && row.RemainingMinor == one?.RemainingMinor
            && row.QuantityScaled == (one is { ConsumedQuantityScaled: > 0 } ? (long?)one.ConsumedQuantityScaled : null)
            && row.QuantityScale == (one is { ConsumedQuantityScaled: > 0 } ? (int?)one.QuantityScale : null)
            && row.ComponentId is null && row.ShipmentGroupId is null);
        var tier = d.GetProperty("tierComponents");
        var tierAmounts = new Dictionary<(Guid Tier, Guid Component, Guid Line), long>();
        Need((family == CampaignSelectedMerchandiseFamily.Tier) == (tier.ValueKind != JsonValueKind.Null));
        if (tier.ValueKind != JsonValueKind.Null)
            foreach (var x in Items(tier, budget, token))
            {
                var key = (Id(x, "tierId"), Id(x, "componentId"), Id(x, "lineId"));
                var amount = Minor(x, "minor");
                if (amount > 0)
                    Need(index.ContainsKey(key.Item3) && tierAmounts.TryAdd(key, amount));
            }
        var amounts = new Dictionary<Guid, long>();
        budget.ChargeWork(e.Portions.Count + lines.Count);
        foreach (var p in e.Portions)
        {
            token.ThrowIfCancellationRequested();
            Need(p.LineId is Guid lineId && index.TryGetValue(lineId, out var line)
                && p.SellerId == line.SellerId && p.PriceId == line.PriceId
                && p.ShipmentGroupId is null && p.GiftRowId is null);
            if (family == CampaignSelectedMerchandiseFamily.Tier)
            {
                Need(p.TierId is Guid tierId && p.ComponentId is Guid componentId
                    && tierAmounts.Remove((tierId, componentId, p.LineId!.Value), out var minor) && minor == p.AmountMinor);
            }
            else Need(p.TierId is null && p.ComponentId is null);
            amounts[p.LineId!.Value] = checked(amounts.GetValueOrDefault(p.LineId.Value) + p.AmountMinor);
        }
        Need(tierAmounts.Count == 0 && lines.All(x => amounts.GetValueOrDefault(x.LineId) == x.DiscountMinor));

        var slices = Slices(d.GetProperty("quantitySlices"), "merchandise", budget, token);
        // The exact historical resource identity stays with the interval. A slice
        // may belong to a consumed zero-discount line, but never an unrelated seller.
        foreach (var s in slices)
        {
            token.ThrowIfCancellationRequested(); budget.ChargeWork(1);
            Need(index.TryGetValue(s.SubjectId, out var line) && line.SellerId == s.SellerId
                && line.Bundle == s.Bundle && (s.ComponentOfferId.HasValue || line.QuantityScale == s.QuantityScale));
        }

        var groups = new List<PromotionClaimSetPriceGroup>();
        var priceGroups = d.GetProperty("setPriceGroups");
        var pack = d.GetProperty("economicBundle");
        Need(family == CampaignSelectedMerchandiseFamily.SetPrice
            ? (pack.ValueKind == JsonValueKind.Null) != (priceGroups.ValueKind == JsonValueKind.Null)
            : pack.ValueKind == JsonValueKind.Null && priceGroups.ValueKind == JsonValueKind.Null);
        if (priceGroups.ValueKind != JsonValueKind.Null)
        {
            var unique = new HashSet<Guid>();
            foreach (var g in Items(priceGroups, budget, token))
            {
                var value = new PromotionClaimSetPriceGroup(Id(g, "targetId"), Id(g, "sellerId"), Id(g, "priceId"),
                    MaybeId(g, "offerId"), Bundle(g.GetProperty("bundle")), Scale(g, "quantityPrecision"),
                    Positive(g, "stepScaled"), Minor(g, "consumedQuantityScaled"), Minor(g, "baseUnitMinor"), Minor(g, "specialUnitMinor"));
                Need(unique.Add(value.TargetId) && (value.Bundle is null ? value.OfferId.HasValue
                    : value.OfferId is null && value.QuantityScale == 0)
                    && value.ConsumedQuantityScaled % value.StepScaled == 0);
                groups.Add(value);
            }
        }

        PromotionClaimEconomicBundleAllocation? bundle = null;
        if (pack.ValueKind != JsonValueKind.Null)
        {
            var key = Bundle(pack.GetProperty("key")); Need(key is not null);
            var units = Positive(pack, "selectedCompleteUnits");
            var unitPrice = Minor(pack, "specialPriceMinor"); var total = Minor(pack, "specialTotalMinor");
            Need((Int128)units * unitPrice == total);
            var components = new List<PromotionClaimEconomicBundleComponent>();
            var unique = new HashSet<Guid>();
            foreach (var c in Items(pack.GetProperty("components"), budget, token))
            {
                var component = new PromotionClaimEconomicBundleComponent(Id(c, "offerId"), Id(c, "priceId"),
                    Scale(c, "quantityPrecision"), Positive(c, "requiredQuantityScaled"), Positive(c, "consumedQuantityScaled"),
                    Minor(c, "discountMinor"));
                Need(unique.Add(component.OfferId) && (Int128)units * component.RequiredQuantityScaled == component.ConsumedQuantityScaled);
                components.Add(component);
            }
            var seller = Id(pack, "sellerId");
            Need(components.Count > 0 && components.Sum(c => c.DiscountMinor) == e.AmountMinor
                && lines.All(l => l.SellerId == seller));
            bundle = new(key!, seller, Fingerprint(pack, "compositionFingerprint"), units, unitPrice, total, components.AsReadOnly());
        }
        Need(lines.Count > 0 || slices.Count > 0);
        return Make(e, lines: lines.AsReadOnly(), bundle: bundle, prices: groups.AsReadOnly(), slices: slices);
    }

    private static PromotionClaimAwardAllocation Shipping(PromotionClaimAllocationEnvelope e,
        PromotionClaimAllocationRow row, PromotionClaimRow claim, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var groups = new List<PromotionClaimShipmentAllocation>();
        var index = new Dictionary<Guid, PromotionClaimShipmentAllocation>();
        var paidLines = new HashSet<Guid>();
        long? selection = null;
        foreach (var g in Items(e.Detail.GetProperty("groups"), budget, token))
        {
            var c = g.GetProperty("charge");
            var value = new PromotionClaimShipmentAllocation(Id(c, "groupId"), Id(c, "sellerId"),
                Positive(c, "selectionRevision"), Text(c, "methodCode"), Id(c, "fulfillmentOwnerId"),
                Text(c, "fulfillmentOwnerKind"), Text(c, "captureId"), Positive(c, "captureRevision"), Text(c, "quoteId"),
                c.GetProperty("validFrom").GetDateTimeOffset(), c.GetProperty("validUntil").GetDateTimeOffset(),
                Minor(c, "chargeMinor"), Positive(g, "discountMinor"), Ids(g.GetProperty("paidLineIds"), budget, token));
            selection ??= value.SelectionRevision;
            Need(index.TryAdd(value.GroupId, value) && selection == value.SelectionRevision
                && Id(c, "cartId") == claim.CartId && Integer(c, "cartVersion") == claim.CartVersion
                && Text(c, "currency") == claim.Currency && Integer(c, "currencyScale") == claim.CurrencyScale
                && (value.FulfillmentOwnerKind switch { "seller" => value.FulfillmentOwnerId == value.SellerId,
                    "platform" or "store" => true, _ => false })
                && value.ValidFrom <= claim.AcceptedFrom && claim.AcceptedFrom < value.ValidUntil
                && value.DiscountMinor <= value.ChargeMinor && value.PaidLineIds.Count > 0);
            foreach (var id in value.PaidLineIds) { budget.ChargeWork(1); Need(paidLines.Add(id)); }
            groups.Add(value);
        }
        Need(groups.Sum(g => g.DiscountMinor) == e.AmountMinor);
        var one = groups.Count == 1 ? groups[0] : null;
        Need(row.ShipmentGroupId == one?.GroupId && row.OriginalMinor == one?.ChargeMinor
            && row.RemainingMinor == (one is null ? (long?)null : one.ChargeMinor - one.DiscountMinor)
            && row.LineId is null && row.ComponentId is null && row.QuantityScale is null && row.QuantityScaled is null);
        var portionIds = new HashSet<Guid>();
        foreach (var p in e.Portions)
        {
            token.ThrowIfCancellationRequested(); budget.ChargeWork(1);
            Need(p.ShipmentGroupId is Guid groupId && index.TryGetValue(groupId, out var group)
                && portionIds.Add(groupId) && p.SellerId == group.SellerId && p.AmountMinor == group.DiscountMinor
                && p.GiftRowId is null && p.LineId is null && p.PriceId is null && p.TierId is null && p.ComponentId is null);
        }
        Need(portionIds.Count == groups.Count);
        var slices = Slices(e.Detail.GetProperty("shipmentSlices"), "shipment", budget, token);
        var sliced = new HashSet<Guid>();
        foreach (var s in slices)
        {
            token.ThrowIfCancellationRequested(); budget.ChargeWork(1);
            Need(index.TryGetValue(s.SubjectId, out var g) && sliced.Add(s.SubjectId) && s.SellerId == g.SellerId);
            budget.ChargeWork(s.ShipmentLineIds.Count + g!.PaidLineIds.Count);
            Need(s.ShipmentLineIds.ToHashSet().SetEquals(g.PaidLineIds));
        }
        Need(sliced.Count == groups.Count && groups.Count > 0);
        return Make(e, groups: groups.AsReadOnly(), slices: slices);
    }
}
