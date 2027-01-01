using Tooba.BuildingBlocks;
using Tooba.Inventory.Contracts.Checkout;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Offer.Contracts.ReturnPolicy;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Enums;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Tax.Contracts.Ports;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Independently read actual buyer party and gift placement; one exact original paid shipment
/// group or separately proved non-shippable status per gift. Not an authorization inferred from H1.</summary>
internal sealed record OrderPromotionGiftPlacement(Guid OrderLineId, Guid? OriginalShippingGroupId,
    string OwnerReference);
internal sealed record OrderPromotionPlacementEvidence(Guid CheckoutId, Guid OperationId, Guid ActorUserId,
    string OriginalCaptureFingerprint, Guid BuyerPartyId, string BuyerOwnerReference,
    IReadOnlyList<OrderPromotionGiftPlacement> Gifts);

/// <summary>Owner implementation must prove buyer for NoEligible and original exact gift membership
/// without changing accepted carrier/quote money. Missing implementation denies these forms.</summary>
internal interface IOrderPromotionPlacementEvidenceReader
{
    Task<OrderPromotionPlacementEvidence?> ReadAsync(OriginalOrderPromotionCheckoutCapture original,
        PromotionClaimAllocationsSnapshot? h1, CancellationToken token);
}

/// <summary>Actual physical facts from original stock preparation/owner receipt and actual Offer
/// reference/return rules. Never reads current Pricing. Original paid shipping authority is H0.
/// Gift shipping and negative buyer identity use the independent owner seam, not invented defaults.</summary>
internal sealed class OrderPromotionCheckoutOwnerFactsProducer(IOfferGiftEligibilityLookup offers,
    IReturnPolicyResolver returns, IOrderPromotionPlacementEvidenceReader placement)
{
    internal async Task<OrderPromotionCheckoutOwnerFacts?> ReadAsync(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionReserveAuthority? authority, OrderPromotionReserveReceipt? reserve, PromotionClaimAllocationsSnapshot? h1,
        OrderPromotionStockReservationFact stock, TaxCheckoutEvidence tax, DateTimeOffset now, int rowBudget, CancellationToken token)
    {
        var map = OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, now, rowBudget);
        if (map is null || stock?.Original is not { } prepared || stock.Stock.Outcome != PromotionCheckoutStockOutcome.Live
            || stock.Stock.Receipt is not { } receipt || tax is null) return null;
        var b = original.Envelope.Binding;
        var c = original.Envelope.Capture;
        var request = prepared.Stock;
        if (request.OriginalCaptureFingerprint != original.Fingerprint || request.CheckoutId != b.Key.CheckoutId
            || request.OperationId != b.Key.OperationId || request.CartId != b.Key.CartId || request.ExpiresAt <= now
            || request.ClaimAllocationFingerprint != h1?.SnapshotFingerprint || receipt.OperationId != request.OperationId
            || receipt.CheckoutId != request.CheckoutId || receipt.CartId != request.CartId || receipt.RecordedAt > now
            || request.Lines.Count > rowBudget || receipt.Holds.Count > rowBudget) return null;
        try
        {
            // Positive buyer identity is already independently checked by the S14 reserve authority.
            // A negative quote does not carry that fact; obtain a real buyer owner proof.
            OrderPromotionPlacementEvidence? extra = null;
            if (authority is null || map.Gifts.Count > 0)
            {
                extra = await placement.ReadAsync(original, h1, token);
                if (extra is null || extra.CheckoutId != b.Key.CheckoutId || extra.OperationId != b.Key.OperationId
                    || extra.ActorUserId != b.ActorUserId || extra.OriginalCaptureFingerprint != original.Fingerprint
                    || extra.BuyerPartyId == Guid.Empty || string.IsNullOrWhiteSpace(extra.BuyerOwnerReference)
                    || extra.Gifts.Count != map.Gifts.Count || authority is not null && extra.BuyerPartyId != authority.CustomerId)
                    return null;
            }
            var buyer = authority?.CustomerId ?? extra!.BuyerPartyId;
            var buyerReference = extra?.BuyerOwnerReference ?? $"s14:{authority!.AcceptedPlanFingerprint}";
            if (buyer == Guid.Empty) return null;
            var offerIds = request.Lines.Select(x => x.ReferenceOfferId).Distinct().ToArray();
            var currentOffers = await offers.GetOfferFactsBatchAsync(offerIds, token);
            if (currentOffers is null || currentOffers.Count != offerIds.Length) return null;
            var referenceFacts = prepared.Lines.ToDictionary(x => x.OrderLineId);
            var holds = receipt.Holds.ToDictionary(x => (x.OrderLineId, x.ComponentId));
            var paid = c.PaidLines.ToDictionary(x => x.CartLineId);
            var giftByRow = (h1?.Awards ?? []).Where(x => x.Gift is not null).ToDictionary(x => x.Gift!.RowId, x => x.Gift!);
            var taxRows = tax.Slices.GroupBy(x => (x.Source.Kind, x.Source.SubjectId)).ToDictionary(x => x.Key, x => x.ToArray());
            var reference = $"inventory-promotion-v2:{receipt.OperationId:N}:{receipt.RequestFingerprint}";
            var result = new List<OrderPromotionLineOwnerFacts>();
            foreach (var line in request.Lines)
            {
                if (!referenceFacts.Remove(line.OrderLineId, out var fact)
                    || !currentOffers.TryGetValue(line.ReferenceOfferId, out var current) || current.Identity is not { } offer
                    || offer.OfferId != line.ReferenceOfferId || offer.CatalogVariantId != fact.ReferenceVariantId
                    || offer.SellerPartyId != line.SellerPartyId || offer.Status != OfferStatus.Active || offer.Channel != c.Channel)
                    return null;
                var q = fact.QuantityPolicy;
                var native = Quantity(q.UnitOfMeasureId, q.DecimalPlaces, line.Quantity, q.Step);
                var isGift = line.GiftRowId.HasValue;
                if ((line.CartLineId.HasValue ? 1 : 0) + (isGift ? 1 : 0) != 1) return null;
                var source = line.CartLineId ?? line.GiftRowId!.Value;
                var price = isGift ? giftByRow[source].PriceId : paid[source].PriceId;
                var kind = isGift ? TaxCheckoutSliceKind.GiftComponent : TaxCheckoutSliceKind.PaidLine;
                if (!taxRows.Remove((kind, source), out var exactTax) || exactTax.Any(t => t.Source.SellerPartyId != line.SellerPartyId))
                    return null;
                var historical = exactTax.Select(t => OrderPromotionCheckoutTaxEvidenceProducer.ToHistorical(b.Key.CheckoutId, tax, t)).ToArray();
                if (!OrderPromotionCheckoutHistoryProducer.TryProjectLineTax(historical, isGift && line.BundleId.HasValue, out var projected)
                    || projected is null || exactTax.Select(t => t.Rule.ConfiguredRate).Distinct().Count() != 1) return null;
                var policy = returns.ResolveForCheckout(offer.ReturnPolicyChoice, offer.CustomReturnWindowDays);
                if (string.IsNullOrWhiteSpace(policy.Source) || string.IsNullOrWhiteSpace(policy.LabelFa)) return null;
                Guid? directHold = null;
                OrderHistoricalBundleBinding? bundle = null;
                var components = new List<OrderHistoricalBundleComponent>();
                foreach (var part in line.Components)
                {
                    if (!holds.Remove((line.OrderLineId, part.ComponentId), out var hold) || hold.ReservationId == Guid.Empty
                        || hold.StockItemId == Guid.Empty || hold.SellerPartyId != line.SellerPartyId || hold.OfferId != part.OfferId
                        || hold.VariantId != part.VariantId || hold.UnitOfMeasureId != part.UnitOfMeasureId || hold.Quantity != part.Quantity
                        || hold.Reused != part.ExistingReservationId.HasValue
                        || hold.Reused && hold.ReservationId != part.ExistingReservationId) return null;
                    if (part.ComponentId is Guid component)
                        components.Add(new(component, part.OfferId, part.VariantId, line.SellerPartyId,
                            Quantity(part.UnitOfMeasureId, part.QuantityScale, part.Quantity, part.QuantityStep), hold.ReservationId, reference));
                    else
                    {
                        if (directHold.HasValue) return null;
                        directHold = hold.ReservationId;
                    }
                }
                if (line.BundleId is Guid bundleId && line.BundleRevision is long revision && line.CompositionFingerprint is { } composition)
                {
                    if (directHold.HasValue || components.Count != line.Components.Count || components.Count == 0) return null;
                    bundle = new(bundleId, revision, composition, components);
                }
                else if (!directHold.HasValue || components.Count != 0 || line.Components.Count != 1) return null;
                result.Add(new(line.OrderLineId, line.ReferenceOfferId, fact.ReferenceVariantId, price, native, q.UnitCode,
                    q.UnitDisplayName, fact.CategoryId, policy.IsReturnable, policy.WindowDays, policy.Source, policy.LabelFa,
                    projected, exactTax[0].Rule.ConfiguredRate, 0, tax.EvidenceFingerprint,
                    directHold, directHold.HasValue ? reference : null, bundle, $"h0-stock-preparation:{original.Fingerprint}"));
            }
            if (referenceFacts.Count != 0 || holds.Count != 0) return null;

            var groupSources = c.ShippingGroups.ToDictionary(x => x.Plan.ShippingGroupId);
            var giftPlacement = (extra?.Gifts ?? []).ToDictionary(x => x.OrderLineId);
            var additions = new Dictionary<Guid, List<OrderPromotionGiftPlacement>>();
            var originalNonshippable = c.NonShippablePaidLineIds.ToHashSet();
            var nonshippable = map.PaidLines.Where(x => originalNonshippable.Contains(x.CartLineId))
                .Select(x => x.OrderLineId).ToList();
            var nonshippableProofs = new List<string>();
            foreach (var gift in map.Gifts)
            {
                if (!giftPlacement.Remove(gift.OrderLineId, out var member) || string.IsNullOrWhiteSpace(member.OwnerReference)) return null;
                if (member.OriginalShippingGroupId is Guid group)
                {
                    if (!groupSources.TryGetValue(group, out var source) || source.Plan.SellerPartyId != gift.SupplierPartyId) return null;
                    if (!additions.TryGetValue(group, out var rows)) additions.Add(group, rows = []);
                    rows.Add(member);
                }
                else { nonshippable.Add(gift.OrderLineId); nonshippableProofs.Add(member.OwnerReference); }
            }
            if (giftPlacement.Count != 0) return null;
            var ship = new List<OrderPromotionShippingOwnerFacts>();
            foreach (var group in map.ShippingGroups)
            {
                var plan = groupSources[group.SourceGroupId].Plan;
                if (plan.AcceptedEvidence is not { } e || !taxRows.Remove((TaxCheckoutSliceKind.ShipmentGroup, group.SourceGroupId), out var taxGroup))
                    return null;
                var version = $"{e.SnapshotId:N}:{e.SourceRevision}:{e.SelectionVersion}";
                var plus = additions.GetValueOrDefault(group.SourceGroupId) ?? [];
                var members = group.OrderLineIds.Concat(plus.Select(x => x.OrderLineId)).Order().ToArray();
                var giftReference = plus.Count == 0 ? null : string.Join("|", plus.Select(x => x.OwnerReference).Order(StringComparer.Ordinal));
                ship.Add(new(group.OrderShippingGroupId, plan, members, version,
                    taxGroup.Select(t => OrderPromotionCheckoutTaxEvidenceProducer.ToHistorical(b.Key.CheckoutId, tax, t)).ToArray(),
                    $"shipping-capture:{version}", giftReference));
            }
            if (taxRows.Count != 0) return null;
            var numbers = map.SellerOrderIds.Values.Order().Select((id, i) =>
                (id, Number: CheckoutDirectory.BuildOrderNumber(now, i + 1))).ToDictionary(x => x.id, x => x.Number);
            return new(buyer, buyerReference, OrderMode.OnlinePurchase, numbers, result, ship, nonshippable,
                $"h0:{original.Fingerprint}:{string.Join("|", nonshippableProofs.Order(StringComparer.Ordinal))}");
        }
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException
            or InvalidOperationException or KeyNotFoundException) { return null; }
    }

    private static OrderHistoricalQuantity Quantity(Guid unit, int scale, decimal value, decimal? step)
    {
        if (unit == Guid.Empty || scale is < 0 or > 6 || value <= 0) throw new ArgumentException("order.v2.native_quantity");
        long Scaled(decimal amount)
        {
            for (var i = 0; i < scale; i++) amount *= 10;
            if (amount != decimal.Truncate(amount)) throw new ArgumentException("order.v2.native_quantity");
            return checked((long)amount);
        }
        return new(unit, scale, Scaled(value), step.HasValue ? Scaled(step.Value) : null);
    }
}
