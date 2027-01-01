using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Inventory.Contracts.Checkout;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Aggregates;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Domain.Enums;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Actual independent Order/Inventory/Tax/Offer facts required by the isolated aggregate
/// factory. Not a caller request, configurable approval, or proof issuer. No owner is registered
/// for this candidate until the actual owner integrations and policy gates are available.</summary>
internal sealed record OrderPromotionLineOwnerFacts(Guid OrderLineId, Guid OfferId, Guid VariantId, Guid ReferencePriceId,
    OrderHistoricalQuantity Quantity, string UnitCode, string UnitDisplay, Guid? CategoryId,
    bool IsReturnable, int ReturnWindowDays, string ReturnPolicySource, string ReturnPolicyLabel,
    OrderHistoricalTaxSlice Tax, decimal TaxRate, long DutyMinor, string TaxOwnerReference,
    Guid? ReservationId, string? InventoryReceiptReference, OrderHistoricalBundleBinding? Bundle,
    string PhysicalOwnerReference);
internal sealed record OrderPromotionShippingOwnerFacts(Guid OrderShippingGroupId, OrderShippingGroupPlan Plan,
    IReadOnlyList<Guid> OrderLineIds, string AcceptedQuoteVersion, IReadOnlyList<OrderHistoricalTaxSlice> Taxes,
    string ShippingOwnerReference, string? GiftMembershipOwnerReference);
internal sealed record OrderPromotionCheckoutOwnerFacts(Guid BuyerPartyId, string BuyerOwnerReference, OrderMode Mode,
    IReadOnlyDictionary<Guid, string> SellerOrderNumbers, IReadOnlyList<OrderPromotionLineOwnerFacts> Lines,
    IReadOnlyList<OrderPromotionShippingOwnerFacts> ShippingGroups, IReadOnlyList<Guid> NonShippableOrderLineIds,
    string NonShippableOwnerReference);
internal sealed record OrderPromotionCheckoutAggregateCandidate(CheckoutGroup Checkout, OrderHistoricalFinancialSnapshot History,
    string OriginalCaptureFingerprint)
{
    public override string ToString() => nameof(OrderPromotionCheckoutAggregateCandidate);
}

/// <summary>Builds real, detached Order domain aggregates from the exact H0/H1/H2 and independently
/// read physical/Tax facts. No SaveChanges, stock operation, cart conversion or payment. The actual
/// primary transaction must stage this exact Checkout and original H2 together; no legacy submit.</summary>
internal static class OrderPromotionCheckoutAggregateFactory
{
    private static readonly JsonSerializerOptions ShippingJson = new()
    { Converters = { new OrderPromotionCheckoutCaptureShippingCodec() } };

    /// <summary>Physical materialization candidate with independent exact committed Inventory
    /// evidence; the final Order owner transaction still must prove the Cart/process fence.</summary>
    internal static OrderPromotionCheckoutAggregateCandidate? CreateWithStockReceipt(
        OriginalOrderPromotionCheckoutCapture original, OrderPromotionReserveAuthority? authority,
        OrderPromotionReserveReceipt? reserve, PromotionClaimAllocationsSnapshot? h1,
        OrderHistoricalFinancialSnapshot history, OrderPromotionCheckoutOwnerFacts owners,
        PromotionCheckoutStockRequest stockRequest, PromotionCheckoutStockResult stockResult,
        DateTimeOffset now, int rowBudget) =>
        OrderPromotionCheckoutStockReceiptBinding.Matches(original, h1, stockRequest, stockResult,
            history, owners, now, rowBudget)
            ? Create(original, authority, reserve, h1, history, owners, now, rowBudget) : null;

    internal static OrderPromotionCheckoutAggregateCandidate? Create(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionReserveAuthority? authority, OrderPromotionReserveReceipt? reserve, PromotionClaimAllocationsSnapshot? h1,
        OrderHistoricalFinancialSnapshot history, OrderPromotionCheckoutOwnerFacts owners, DateTimeOffset now, int rowBudget)
    {
        if (owners is null || owners.BuyerPartyId == Guid.Empty || !Text(owners.BuyerOwnerReference)
            || owners.Mode != OrderMode.OnlinePurchase || owners.Lines is null || owners.ShippingGroups is null
            || owners.SellerOrderNumbers is null || owners.NonShippableOrderLineIds is null
            || owners.NonShippableOrderLineIds.Count > 0 && !Text(owners.NonShippableOwnerReference)
            || authority is not null && authority.CustomerId != owners.BuyerPartyId || rowBudget <= 0)
            return null;
        var map = OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, now, rowBudget);
        if (map is null) return null;
        var frozen = OrderPromotionCheckoutHistoryBinding.FreezeOriginal(original, map, h1, history, rowBudget);
        if (frozen is null || owners.SellerOrderNumbers.Count != map.SellerOrderIds.Count
            || owners.Lines.Count != map.PaidLines.Count + map.Gifts.Count
            || owners.ShippingGroups.Count != frozen.Sellers.Sum(s => s.ShippingGroups.Count)) return null;
        try
        {
            var capture = original.Envelope.Capture;
            var binding = original.Envelope.Binding;
            var paid = map.PaidLines.ToDictionary(x => x.OrderLineId);
            var paidSources = capture.PaidLines.ToDictionary(x => x.CartLineId);
            var gifts = map.Gifts.ToDictionary(x => x.OrderLineId);
            var giftAwards = (h1?.Awards ?? []).Where(a => a.Gift is not null).ToDictionary(a => a.AwardOrdinal);
            var lineOwners = owners.Lines.ToDictionary(x => x.OrderLineId);
            var groupOwners = owners.ShippingGroups.ToDictionary(x => x.OrderShippingGroupId);
            var sourceGroups = capture.ShippingGroups.ToDictionary(g => g.Plan.ShippingGroupId);
            var originalGroups = map.ShippingGroups.ToDictionary(g => g.OrderShippingGroupId);
            var sellerByLine = new Dictionary<Guid, Guid>();
            var sellerOrders = new List<SellerOrder>(frozen.Sellers.Count);
            var materials = new List<OrderAcceptedV2ShippingMaterial>(owners.ShippingGroups.Count);
            var orderNumbers = new HashSet<string>(StringComparer.Ordinal);
            var giftIds = gifts.Keys.ToHashSet();
            foreach (var seller in frozen.Sellers)
            {
                if (!owners.SellerOrderNumbers.TryGetValue(seller.SellerOrderId, out var number)
                    || !Text(number) || number.Length > 64 || !orderNumbers.Add(number)) return null;
                var orderLines = new List<OrderLine>(seller.Lines.Count);
                foreach (var line in seller.Lines)
                {
                    if (!lineOwners.Remove(line.OrderLineId, out var owner) || owner.OfferId != line.OfferId
                        || owner.Quantity != line.Quantity || owner.VariantId == Guid.Empty || owner.ReferencePriceId == Guid.Empty
                        || owner.ReservationId != line.InventoryReservationId || owner.InventoryReceiptReference != line.InventoryReceiptReference
                        || !SameBundle(owner.Bundle, line.Bundle) || !Text(owner.PhysicalOwnerReference)
                        || !Text(owner.TaxOwnerReference)
                        || !OrderPromotionCheckoutHistoryProducer.TryProjectLineTax(line.Taxes, line.Kind == OrderHistoricalLineKind.GiftBundle, out var projectedTax)
                        || owner.Tax != projectedTax
                        || owner.DutyMinor != 0 || owner.TaxRate < 0 || !Text(owner.UnitCode) || !Text(owner.UnitDisplay)
                        || !Text(owner.ReturnPolicySource) || !Text(owner.ReturnPolicyLabel)
                        || !sellerByLine.TryAdd(line.OrderLineId, seller.SellerPartyId)) return null;
                    decimal unitPrice;
                    var isGift = gifts.TryGetValue(line.OrderLineId, out var gift);
                    var isBundle = line.Bundle is not null;
                    if (isGift)
                    {
                        var source = giftAwards[gift!.AwardOrdinal].Gift!;
                        // Gift reference price is identity only. No customer unit price or cost
                        // is derived from the frozen funding/valuation. Parent bundle has no hold.
                        if (owner.ReferencePriceId != source.PriceId) return null;
                        // For a fixed bundle the independently prepared reference variant is not itself a component.
                        // Finalizer binds it to actual original preparation; every actual component has its own hold.
                        if (source.Bundle is null && (source.Components.Count != 1
                            || source.Components[0].OfferId != source.ReferenceOfferId || owner.VariantId != source.Components[0].VariantId))
                            return null;
                        unitPrice = 0;
                    }
                    else
                    {
                        if (!paid.TryGetValue(line.OrderLineId, out var destination)) return null;
                        var source = paidSources[destination.CartLineId];
                        if (owner.ReferencePriceId != source.PriceId || owner.VariantId != source.CatalogVariantId
                            || owner.TaxRate != source.TaxRate) return null;
                        unitPrice = source.UnitAmount;
                    }
                    var q = line.Quantity;
                    var built = OrderLine.FromAcceptedV2(new(line.OrderLineId, seller.SellerOrderId, seller.SellerPartyId,
                        line.OfferId, owner.VariantId, owner.ReferencePriceId, isGift, isBundle,
                        q.UnitOfMeasureId, owner.UnitCode, owner.UnitDisplay, q.Scale, q.QuantityScaled, q.StepScaled,
                        unitPrice, binding.Currency, binding.CurrencyScale, line.OriginalMinor, line.DiscountMinor, line.NetMinor,
                        owner.Tax.RuleId, owner.Tax.Outcome, owner.TaxRate, owner.Tax.TaxMinor, owner.DutyMinor,
                        line.InventoryReservationId, owner.CategoryId, owner.IsReturnable, owner.ReturnWindowDays,
                        owner.ReturnPolicySource, owner.ReturnPolicyLabel, original.Envelope.CapturedAt));
                    if (!FitsLineStorage(built)) return null;
                    orderLines.Add(built);
                }
                var order = SellerOrder.Open(binding.Key.CheckoutId, seller.SellerPartyId, number, owners.Mode,
                    binding.Currency, orderLines, capture.OwnerRounding, binding.CurrencyScale);
                if (order.SellerOrderId != seller.SellerOrderId || !FitsSellerStorage(order)) return null;
                sellerOrders.Add(order);
                foreach (var group in seller.ShippingGroups)
                {
                    if (!groupOwners.Remove(group.OrderShippingGroupId, out var owner)
                        || owner.Plan is not { AcceptedEvidence: not null } plan || !Text(owner.ShippingOwnerReference)
                        || plan.ShippingGroupId != group.OrderShippingGroupId || group.SourceShippingGroupId != plan.ShippingGroupId
                        || plan.SellerPartyId != seller.SellerPartyId || plan.Currency != binding.Currency
                        || plan.MethodCode != group.MethodCode || owner.AcceptedQuoteVersion != group.AcceptedQuoteVersion
                        || plan.ShippingCharge != OrderAcceptedV2Amounts.Money(group.OriginalMinor, binding.CurrencyScale)
                        || !SameIds(owner.OrderLineIds, group.OrderLineIds) || !SameTaxes(owner.Taxes, group.Taxes)
                        || group.Taxes.Any(t => t.TaxMinor != 0)
                        || !Fits(plan.ShippingCharge, 18, 2)
                        || group.OrderLineIds.Any(giftIds.Contains) && !Text(owner.GiftMembershipOwnerReference)) return null;
                    // Original paid owner evidence is immutable. Additional gift membership must
                    // carry separate actual owner proof and never alter the original paid plan.
                    if (originalGroups.TryGetValue(group.OrderShippingGroupId, out var sourceMap)
                        && !SameOriginalPlan(plan, sourceGroups[sourceMap.SourceGroupId].Plan)) return null;
                    materials.Add(new(plan, group.OrderLineIds, group.NetMinor));
                }
            }
            if (lineOwners.Count != 0 || groupOwners.Count != 0) return null;
            var nonShippable = owners.NonShippableOrderLineIds.ToHashSet();
            if (nonShippable.Count != owners.NonShippableOrderLineIds.Count) return null;
            var originalNonShippable = capture.NonShippablePaidLineIds.ToHashSet();
            if (map.PaidLines.Any(l => nonShippable.Contains(l.OrderLineId) != originalNonShippable.Contains(l.CartLineId))) return null;
            var shipping = OrderAcceptedV2ShippingMaterializer.Materialize(binding.Key.CheckoutId, binding.Currency,
                binding.CurrencyScale, materials, sellerByLine, map.SellerOrderIds, owners.NonShippableOrderLineIds, now);
            if (!Fits(shipping.NetAmount, 18, 2)) return null;
            var delivery = capture.Delivery;
            if (!FitsDelivery(delivery)) return null;
            // The raw request key remains in immutable H0; this namespace is stable per the actual
            // checkout operation and cannot collide with another actor's arbitrary browser key.
            var checkout = CheckoutGroup.SubmitAcceptedV2(new(binding.Key.CheckoutId,
                $"promotion-v2:{binding.Key.OperationId:N}", binding.Key.CartId, owners.Mode, owners.BuyerPartyId,
                binding.ActorUserId, capture.Market, binding.Currency, capture.Channel, binding.CurrencyScale,
                capture.AcceptedPayableMinor, now, delivery.RecipientName, delivery.ContactMobile, delivery.ProvinceName,
                delivery.CityName, delivery.PostalAddress, delivery.PostalCode, delivery.CustomerNote ?? string.Empty,
                delivery.FirstName, delivery.LastName), sellerOrders, shipping);
            return new(checkout, frozen, original.Fingerprint);
        }
        catch (Exception ex) when (ex is ContractOperationException or OverflowException or ArgumentException
            or InvalidOperationException or JsonException or KeyNotFoundException)
        { return null; }
    }

    private static bool SameBundle(OrderHistoricalBundleBinding? left, OrderHistoricalBundleBinding? right) =>
        left is null ? right is null : right is not null && left.BundleId == right.BundleId
        && left.BundleRevision == right.BundleRevision && left.CompositionFingerprint == right.CompositionFingerprint
        && left.Components.OrderBy(x => x.ComponentId).SequenceEqual(right.Components.OrderBy(x => x.ComponentId));

    private static bool SameIds(IReadOnlyList<Guid> left, IReadOnlyList<Guid> right) =>
        left.Count == right.Count && left.ToHashSet().Count == left.Count
        && right.ToHashSet().Count == right.Count && left.ToHashSet().SetEquals(right);
    private static bool SameTaxes(IReadOnlyList<OrderHistoricalTaxSlice> left, IReadOnlyList<OrderHistoricalTaxSlice> right) =>
        left.Count == right.Count && left.OrderBy(t => t.TaxSliceId).SequenceEqual(right.OrderBy(t => t.TaxSliceId));
    private static bool SameOriginalPlan(OrderShippingGroupPlan left, OrderShippingGroupPlan right) =>
        JsonSerializer.SerializeToUtf8Bytes(left with { CartLineIds = left.CartLineIds.Order().ToArray() }, ShippingJson)
            .AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(right with { CartLineIds = right.CartLineIds.Order().ToArray() }, ShippingJson));

    // Current legacy projection columns cannot silently round a V2 amount/quantity. A future
    // approved schema expansion may admit other exact values; this candidate fails closed.
    private static bool Fits(decimal value, int precision, int scale)
    {
        var max = 1m;
        for (int i = 0; i < precision - scale; i++) max *= 10m;
        return value >= 0 && value < max && decimal.Round(value, scale) == value;
    }

    private static bool FitsLineStorage(OrderLine line) =>
        Fits(line.Quantity, 18, 6) && (line.QuantityStepSnapshot is not decimal step || Fits(step, 18, 6))
        && Fits(line.UnitPriceSnapshot, 19, 4) && Fits(line.LineTotalSnapshot, 19, 4)
        && Fits(line.TaxRateSnapshot, 19, 8) && Fits(line.TaxAmountSnapshot, 19, 4)
        && Fits(line.DutyAmountSnapshot, 19, 4) && Fits(line.TaxInclusiveSnapshot, 19, 4)
        && Fits(line.DiscountAmountSnapshot, 19, 4) && Fits(line.PostDiscountTaxExclusiveSnapshot, 19, 4)
        && AtMost(line.UnitCodeSnapshot, 32) && AtMost(line.UnitDisplaySnapshot, 64)
        && AtMost(line.ReturnPolicySourceSnapshot, 64) && AtMost(line.ReturnPolicyLabelSnapshot, 128);

    private static bool FitsSellerStorage(SellerOrder seller) =>
        Fits(seller.SubtotalSnapshot, 19, 4) && Fits(seller.DiscountSnapshot, 19, 4)
        && Fits(seller.TaxSnapshot, 19, 4) && Fits(seller.GrandTotalSnapshot, 19, 4)
        && Fits(seller.TotalQuantity, 18, 6) && Fits(seller.NetAmountBeforeTax, 19, 4)
        && Fits(seller.TotalDutyAmount, 19, 4) && Fits(seller.TotalTaxAndDutyAmount, 19, 4);

    private static bool FitsDelivery(Tooba.Order.Application.Checkout.Contracts.StorefrontPromotionCapturedDelivery delivery) =>
        AtMost(delivery.RecipientName, 128) && AtMost(delivery.FirstName, 64) && AtMost(delivery.LastName, 64)
        && AtMost(delivery.ContactMobile, 32) && AtMost(delivery.ProvinceName, 64) && AtMost(delivery.CityName, 64)
        && AtMost(delivery.PostalAddress, 512) && AtMost(delivery.PostalCode, 16)
        && AtMost(delivery.CustomerNote, CartShippingDraft.CustomerNoteMaxLength);
    private static bool Text(string? value) => !string.IsNullOrWhiteSpace(value);
    private static bool AtMost(string? value, int max) => value is null || value.Length <= max;
}
