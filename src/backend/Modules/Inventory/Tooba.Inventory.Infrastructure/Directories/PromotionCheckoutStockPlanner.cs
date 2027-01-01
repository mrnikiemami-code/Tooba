using System.Security.Cryptography;
using System.Text.Json;
using Tooba.Inventory.Contracts.Checkout;

namespace Tooba.Inventory.Infrastructure.Directories;

/// <summary>Bounded, deterministic, stock-only plan; never a receipt. Owner transaction
/// supplies currently locked eligible pools, offer-wide caps and independently verified reused
/// holds. No price, campaign evaluation, foreign I/O, rounding or parent bundle stock.</summary>
internal static class PromotionCheckoutStockPlanner
{
    internal sealed record Obligation(Guid LineId, Guid? CartLineId, Guid? GiftRowId,
        Guid SellerPartyId, PromotionCheckoutStockComponent Component);
    internal sealed record Pool(Guid StockItemId, Guid OfferId, Guid VariantId, decimal Available);
    internal sealed record Assignment(Obligation Obligation, Guid StockItemId, Guid? ReusedReservationId);
    internal sealed record Vector(string Fingerprint, PromotionCheckoutStockRequest Request, IReadOnlyList<Obligation> Obligations);

    internal static Vector? Capture(PromotionCheckoutStockRequest request, int maximumRows)
    {
        if (request is null || maximumRows <= 0 || request.OperationId == Guid.Empty
            || request.CheckoutId == Guid.Empty || request.CartId == Guid.Empty || request.CartVersion < 0
            || request.ActorUserId == Guid.Empty || !Fingerprint(request.ScopeFingerprint)
            || !Fingerprint(request.OriginalCaptureFingerprint)
            || (request.ClaimAllocationFingerprint is { } claim && !Fingerprint(claim))
            || request.ExpiresAt.Offset != TimeSpan.Zero || request.Lines is null
            || request.Lines.Count == 0 || request.Lines.Count > maximumRows)
            return null;

        var lineIds = new HashSet<Guid>();
        var sourcePaid = new HashSet<Guid>();
        var sourceGift = new HashSet<Guid>();
        var reused = new HashSet<Guid>();
        var obligations = new List<Obligation>();
        var lines = new List<PromotionCheckoutStockLine>();
        foreach (var line in request.Lines)
        {
            if (line is null || line.OrderLineId == Guid.Empty || !lineIds.Add(line.OrderLineId)
                || line.SellerPartyId == Guid.Empty || line.ReferenceOfferId == Guid.Empty
                || !Representable(line.Quantity)
                || (line.CartLineId.HasValue == line.GiftRowId.HasValue)
                || (line.CartLineId is { } cart && (cart == Guid.Empty || !sourcePaid.Add(cart)))
                || (line.GiftRowId is { } gift && (gift == Guid.Empty || !sourceGift.Add(gift)
                    || request.ClaimAllocationFingerprint is null))
                || line.Components is null || line.Components.Count == 0
                || line.Components.Count > maximumRows - obligations.Count)
                return null;

            var bundle = line.BundleId.HasValue;
            if (bundle ? line.BundleId == Guid.Empty || line.BundleRevision is not > 0
                    || !Fingerprint(line.CompositionFingerprint) || decimal.Truncate(line.Quantity) != line.Quantity
                : line.BundleRevision.HasValue || line.CompositionFingerprint is not null || line.Components.Count != 1)
                return null;

            var componentIds = new HashSet<Guid>();
            var offers = new HashSet<Guid>();
            foreach (var component in line.Components)
            {
                if (component is null || component.OfferId == Guid.Empty || !offers.Add(component.OfferId)
                    || component.VariantId == Guid.Empty || component.UnitOfMeasureId == Guid.Empty
                    || !Representable(component.Quantity) || component.QuantityScale is < 0 or > 6
                    || decimal.Round(component.Quantity, component.QuantityScale) != component.Quantity
                    || !Enum.IsDefined(component.RoundingMode)
                    || (component.QuantityStep is { } step && (!Representable(step)
                        || decimal.Round(step, component.QuantityScale) != step || component.Quantity % step != 0))
                    || (bundle ? component.ComponentId is not { } id || id == Guid.Empty
                        || !componentIds.Add(id) || component.OfferId == line.ReferenceOfferId
                        : component.ComponentId.HasValue || component.OfferId != line.ReferenceOfferId
                        || component.Quantity != line.Quantity)
                    || (component.ExistingReservationId is { } hold && (hold == Guid.Empty
                        || bundle || line.GiftRowId.HasValue || !reused.Add(hold))))
                    return null;
                obligations.Add(new Obligation(line.OrderLineId, line.CartLineId, line.GiftRowId,
                    line.SellerPartyId, component));
            }

            lines.Add(line with { Components = line.Components.OrderBy(x => x.ComponentId)
                .ThenBy(x => x.OfferId).ToArray() });
        }

        // Canonical request ordering only; the independently captured H0/H1 digests remain authorities.
        var canonical = request with { Lines = lines.OrderBy(x => x.OrderLineId).ToArray() };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(canonical);
        var purpose = System.Text.Encoding.UTF8.GetBytes("inventory.promotion-checkout.stock-vector.v1:");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(purpose);
        hash.AppendData(bytes);
        return new Vector(Convert.ToHexString(hash.GetHashAndReset()), canonical, obligations.ToArray());
    }

    /// <summary>Plan all new quantities against the SAME remaining stock and offer cap;
    /// a reused hold is already counted in Reserved/Held and is never credited twice.
    /// Deterministic largest-first single-position assignment honors the existing one-hold-per
    /// physical obligation model. No splitting across positions or guessed fulfillment location.</summary>
    internal static IReadOnlyList<Assignment>? Allocate(Vector vector, IReadOnlyList<Pool> pools,
        IReadOnlyDictionary<Guid, decimal> offerCaps,
        IReadOnlyDictionary<Guid, Guid> verifiedReusedStocks)
    {
        var assignments = new List<Assignment>(vector.Obligations.Count);
        var poolMap = new Dictionary<Guid, Pool>();
        foreach (var pool in pools)
            if (pool.StockItemId == Guid.Empty || pool.OfferId == Guid.Empty || pool.VariantId == Guid.Empty
                || pool.Available < 0 || !poolMap.TryAdd(pool.StockItemId, pool))
                return null;

        var pending = vector.Obligations.Where(x => x.Component.ExistingReservationId is null)
            .GroupBy(x => x.Component.OfferId).ToArray();
        foreach (var obligation in vector.Obligations.Where(x => x.Component.ExistingReservationId.HasValue))
        {
            var component = obligation.Component;
            var reservationId = component.ExistingReservationId!.Value;
            if (!verifiedReusedStocks.TryGetValue(reservationId, out var stockId)
                || !poolMap.TryGetValue(stockId, out var pool)
                || pool.OfferId != component.OfferId || pool.VariantId != component.VariantId)
                return null;
            assignments.Add(new Assignment(obligation, stockId, reservationId));
        }
        if (assignments.Count != verifiedReusedStocks.Count)
            return null;

        var byOffer = pools.GroupBy(x => x.OfferId).ToDictionary(x => x.Key, x => x.ToArray());
        foreach (var group in pending.OrderBy(x => x.Key))
        {
            if (!offerCaps.TryGetValue(group.Key, out var cap) || cap < 0
                || !byOffer.TryGetValue(group.Key, out var available))
                return null;
            // One Offer has exactly one Catalog variant. Do not share invalid mixed identities.
            var variants = group.Select(x => x.Component.VariantId).Distinct().ToArray();
            if (variants.Length != 1 || available.Any(x => x.VariantId != variants[0]))
                return null;
            var queue = new PriorityQueue<Pool, (decimal, Guid)>();
            foreach (var pool in available)
                queue.Enqueue(pool, (-pool.Available, pool.StockItemId));
            foreach (var obligation in group.OrderByDescending(x => x.Component.Quantity)
                .ThenBy(x => x.LineId).ThenBy(x => x.Component.ComponentId))
            {
                var quantity = obligation.Component.Quantity;
                if (quantity > cap || !queue.TryDequeue(out var pool, out _) || pool.Available < quantity)
                    return null;
                cap -= quantity;
                assignments.Add(new Assignment(obligation, pool.StockItemId, null));
                var updated = pool with { Available = pool.Available - quantity };
                queue.Enqueue(updated, (-updated.Available, updated.StockItemId));
            }
        }
        return assignments.Count == vector.Obligations.Count
            ? assignments.OrderBy(x => x.Obligation.LineId).ThenBy(x => x.Obligation.Component.ComponentId).ToArray()
            : null;
    }

    private static bool Fingerprint(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 128;
    // Inventory persists native quantities as numeric(18,6). Reject, never round or truncate.
    private static bool Representable(decimal value) => value > 0 && value < 1_000_000_000_000m
        && decimal.Round(value, 6) == value;
}
