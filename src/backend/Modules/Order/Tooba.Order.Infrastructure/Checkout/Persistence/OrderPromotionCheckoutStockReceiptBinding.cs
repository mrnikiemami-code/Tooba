using Tooba.Inventory.Contracts.Checkout;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Inverse binding of actual committed Inventory readback to complete H2 physical
/// obligations. Caller must obtain stock result from the real authorized Inventory primary,
/// never construct it from H2 or an accepted plan. A historical/unknown receipt cannot create
/// an order. This does not prove future liveness or Cart conversion.</summary>
internal static class OrderPromotionCheckoutStockReceiptBinding
{
    internal static bool Matches(OriginalOrderPromotionCheckoutCapture original,
        PromotionClaimAllocationsSnapshot? h1, PromotionCheckoutStockRequest request,
        PromotionCheckoutStockResult stock, OrderHistoricalFinancialSnapshot history,
        OrderPromotionCheckoutOwnerFacts owners, DateTimeOffset now, int rowBudget)
    {
        if (original?.Envelope is not { Binding: not null, Capture: not null } envelope
            || request is null || stock?.Outcome != PromotionCheckoutStockOutcome.Live || stock.Receipt is not { } receipt
            || history is null || owners is null || rowBudget <= 0 || request.Lines is null || receipt.Holds is null
            || request.Lines.Count > rowBudget || receipt.Holds.Count > rowBudget || owners.Lines.Count > rowBudget
            || history.Sellers.Count > rowBudget)
            return false;
        var key = envelope.Binding.Key;
        if (request.OperationId != key.OperationId || request.CheckoutId != key.CheckoutId
            || request.CartId != key.CartId || request.CartVersion != envelope.Binding.CartVersion
            || request.ActorUserId != envelope.Binding.ActorUserId || request.OriginalCaptureFingerprint != original.Fingerprint
            || request.ClaimAllocationFingerprint != h1?.SnapshotFingerprint
            || h1 is not null && request.ScopeFingerprint != h1.ScopeFingerprint
            || string.IsNullOrWhiteSpace(request.ScopeFingerprint)
            || receipt.OperationId != request.OperationId || receipt.CheckoutId != request.CheckoutId
            || receipt.CartId != request.CartId || receipt.RecordedAt < envelope.CapturedAt
            || receipt.RecordedAt > now || request.ExpiresAt <= now || !Hex(receipt.RequestFingerprint)
            || history.CheckoutId != key.CheckoutId || history.CartId != key.CartId)
            return false;
        try
        {
            var reference = $"inventory-promotion-v2:{receipt.OperationId:N}:{receipt.RequestFingerprint}";
            var expected = request.Lines.ToDictionary(x => x.OrderLineId);
            var holds = receipt.Holds.ToDictionary(x => (x.OrderLineId, x.ComponentId));
            if (receipt.Holds.Any(x => x.ReservationId == Guid.Empty || x.StockItemId == Guid.Empty)
                || receipt.Holds.Select(x => x.ReservationId).Distinct().Count() != receipt.Holds.Count)
                return false;
            var lineOwners = owners.Lines.ToDictionary(x => x.OrderLineId);
            var sourcePaid = envelope.Capture.PaidLines.ToDictionary(x => x.CartLineId);
            var sourceGifts = (h1?.Awards ?? []).Where(x => x.Gift is not null).ToDictionary(x => x.AwardOrdinal);
            var paidBundleEvidence = new Dictionary<Guid, (Guid Id, long Revision, string Fingerprint)>();
            if (h1 is not null)
            {
                var remainingEvidence = rowBudget;
                foreach (var award in h1.Awards)
                {
                    if (remainingEvidence-- <= 0 || award.PaidLines.Count > remainingEvidence)
                        return false;
                    remainingEvidence -= award.PaidLines.Count;
                    if (award.EconomicBundle is not { } economic)
                        continue;
                    foreach (var detail in award.PaidLines)
                    {
                        if (detail.Bundle is not { } bundle || bundle != economic.Bundle)
                            continue;
                        var candidate = (bundle.BundleId, bundle.BundleRevision, economic.CompositionFingerprint);
                        if (paidBundleEvidence.TryGetValue(detail.LineId, out var previous) && previous != candidate)
                            return false;
                        paidBundleEvidence[detail.LineId] = candidate;
                    }
                }
            }

            var remaining = rowBudget;
            foreach (var seller in history.Sellers)
            foreach (var line in seller.Lines)
            {
                if (remaining-- <= 0 || !expected.Remove(line.OrderLineId, out var supplied)
                    || !lineOwners.Remove(line.OrderLineId, out var owner)
                    || supplied.SellerPartyId != seller.SellerPartyId || supplied.ReferenceOfferId != line.OfferId
                    || !MatchQuantity(line.Quantity, supplied.Quantity) || supplied.CartLineId != line.CartLineId
                    || supplied.GiftRowId != line.Gift?.GiftRowId || supplied.Components is null
                    || supplied.Components.Count > remaining)
                    return false;
                remaining -= supplied.Components.Count;
                if (line.CartLineId is { } cartLineId)
                {
                    if (!sourcePaid.Remove(cartLineId, out var paid) || paid.SellerPartyId != seller.SellerPartyId
                        || paid.OfferId != line.OfferId || paid.CatalogVariantId != owner.VariantId
                        || paid.Quantity != supplied.Quantity || paid.QuantityPrecision != line.Quantity.Scale)
                        return false;
                    // H0 v2 has no standalone physical paid-bundle composition. Admit only the
                    // exact original economic-bundle evidence; do not infer from today's Offer.
                    if (line.Bundle is { } paidBundle && (paid.ExistingReservationId.HasValue
                        || !paidBundleEvidence.TryGetValue(cartLineId, out var originalBundle)
                        || originalBundle != (paidBundle.BundleId, paidBundle.BundleRevision, paidBundle.CompositionFingerprint)))
                        return false;
                    if (line.Bundle is null && (supplied.Components.Count != 1
                        || supplied.Components[0].ExistingReservationId != paid.ExistingReservationId))
                        return false;
                }
                else if (line.Gift is not { } gift || !sourceGifts.Remove(gift.AwardOrdinal, out var award)
                    || award.Gift is not { } source || source.RowId != gift.GiftRowId
                    || source.SupplierPartyId != seller.SellerPartyId || source.ReferenceOfferId != line.OfferId
                    || source.Components.Count != supplied.Components.Count
                    || source.QuantityScale != line.Quantity.Scale || source.GrantedQuantityScaled != line.Quantity.QuantityScaled
                    || source.Bundle?.BundleId != supplied.BundleId || source.Bundle?.BundleRevision != supplied.BundleRevision
                    || source.CompositionFingerprint != supplied.CompositionFingerprint
                    || !ExactGiftComponents(source, supplied))
                    return false;

                if (line.Bundle is not { } bundleBinding)
                {
                    if (supplied.BundleId.HasValue || supplied.BundleRevision.HasValue || supplied.CompositionFingerprint is not null
                        || supplied.Components.Count != 1 || supplied.Components[0].ComponentId.HasValue
                        || supplied.Components[0].OfferId != line.OfferId || supplied.Components[0].VariantId != owner.VariantId
                        || !MatchComponent(line.Quantity, supplied.Components[0])
                        || line.InventoryReceiptReference != reference || line.InventoryReservationId is not { } reservationId
                        || !TakeHold(supplied, supplied.Components[0], reservationId, holds))
                        return false;
                }
                else
                {
                    if (line.InventoryReservationId is not null || line.InventoryReceiptReference is not null
                        || supplied.BundleId != bundleBinding.BundleId || supplied.BundleRevision != bundleBinding.BundleRevision
                        || supplied.CompositionFingerprint != bundleBinding.CompositionFingerprint
                        || supplied.Components.Count != bundleBinding.Components.Count)
                        return false;
                    var components = supplied.Components.ToDictionary(x => x.ComponentId ?? Guid.Empty);
                    foreach (var component in bundleBinding.Components)
                        if (component.ComponentId == Guid.Empty || !components.Remove(component.ComponentId, out var suppliedComponent)
                            || suppliedComponent.ExistingReservationId.HasValue
                            || suppliedComponent.OfferId != component.OfferId || suppliedComponent.VariantId != component.VariantId
                            || component.SupplierPartyId != seller.SellerPartyId
                            || !MatchComponent(component.Quantity, suppliedComponent)
                            || component.InventoryReceiptReference != reference
                            || !TakeHold(supplied, suppliedComponent, component.InventoryReservationId, holds))
                            return false;
                    if (components.Count != 0)
                        return false;
                }
            }
            return expected.Count == 0 && holds.Count == 0 && lineOwners.Count == 0
                && sourcePaid.Count == 0 && sourceGifts.Count == 0;
        }
        catch (ArgumentException) { return false; }
        catch (OverflowException) { return false; }
    }

    private static bool ExactGiftComponents(PromotionClaimGiftAllocation original, PromotionCheckoutStockLine supplied)
    {
        var components = original.Components.ToDictionary(x => x.OfferId);
        foreach (var component in supplied.Components)
        {
            if (component.ExistingReservationId.HasValue || !components.Remove(component.OfferId, out var source)
                || source.VariantId != component.VariantId || source.SupplierPartyId != supplied.SellerPartyId
                || source.UnitOfMeasureId != component.UnitOfMeasureId || source.QuantityScale != component.QuantityScale
                || source.RoundingMode != component.RoundingMode.ToString()
                || !MatchComponent(new OrderHistoricalQuantity(source.UnitOfMeasureId, source.QuantityScale,
                    source.GrantedQuantityScaled, source.StepScaled), component))
                return false;
        }
        return components.Count == 0;
    }

    private static bool TakeHold(PromotionCheckoutStockLine line, PromotionCheckoutStockComponent component, Guid reservationId,
        Dictionary<(Guid, Guid?), PromotionCheckoutStockHold> holds) =>
        holds.Remove((line.OrderLineId, component.ComponentId), out var hold)
        && hold.ReservationId == reservationId && hold.SellerPartyId == line.SellerPartyId
        && hold.OfferId == component.OfferId && hold.VariantId == component.VariantId
        && hold.UnitOfMeasureId == component.UnitOfMeasureId && hold.Quantity == component.Quantity
        && hold.Reused == component.ExistingReservationId.HasValue
        && (!hold.Reused || component.ExistingReservationId == hold.ReservationId);

    private static bool MatchComponent(OrderHistoricalQuantity quantity, PromotionCheckoutStockComponent component) =>
        quantity.UnitOfMeasureId == component.UnitOfMeasureId && quantity.Scale == component.QuantityScale
        && MatchQuantity(quantity, component.Quantity)
        && SteppedAmount(quantity.StepScaled, quantity.Scale) == component.QuantityStep;

    private static bool MatchQuantity(OrderHistoricalQuantity quantity, decimal amount) =>
        quantity is not null && quantity.UnitOfMeasureId != Guid.Empty && quantity.QuantityScaled > 0
        && quantity.Scale is >= 0 and <= 6 && amount == SteppedAmount(quantity.QuantityScaled, quantity.Scale);

    private static decimal? SteppedAmount(long? scaled, int scale)
    {
        if (!scaled.HasValue || scale is < 0 or > 6)
            return null;
        decimal factor = 1;
        for (var i = 0; i < scale; i++)
            factor *= 10m;
        return scaled.Value / factor;
    }

    private static bool Hex(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
