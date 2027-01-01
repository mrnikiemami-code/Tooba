using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Inventory.Contracts.Checkout;
using Tooba.Inventory.Contracts.Errors;
using Tooba.Inventory.Domain.Aggregates;
using Tooba.Inventory.Domain.ValueObjects;
using Tooba.Inventory.Infrastructure.Persistence;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;

namespace Tooba.Inventory.Infrastructure.Directories;

public sealed partial class InventoryDirectory
{
    /// <summary>Candidate owning transaction, deliberately internal and not registered as a public
    /// port. Caller must first independently prove the exact primary H0/H1, authenticated actor,
    /// commerce, original cart-to-operation fence and (if present) original Cart hold bindings.
    /// Do not call from the legacy checkout path. The maps are not authentication credentials.
    /// No foreign-module mutation, no payment, no ambient transaction, no fallback.</summary>
    internal async Task<PromotionCheckoutStockResult> ReservePromotionCheckoutStockAsync(
        PromotionCheckoutStockRequest request, int maximumRows, int maximumPoolRows,
        IReadOnlyDictionary<Guid, Guid> verifiedOriginalCartHolds,
        IOfferGiftEligibilityLookup capabilityLookup, IOfferBundleLookup bundleLookup,
        ICatalogCheckoutLookup catalogLookup, CancellationToken cancellationToken)
    {
        var vector = PromotionCheckoutStockPlanner.Capture(request, maximumRows);
        if (vector is null || maximumPoolRows <= 0 || maximumPoolRows == int.MaxValue
            || maximumRows == int.MaxValue || !HasIsolatedPromotionStockContext())
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        request = vector.Request;
        var originalHolds = vector.Obligations.Where(x => x.Component.ExistingReservationId.HasValue)
            .ToArray();
        if (verifiedOriginalCartHolds is null || originalHolds.Length != verifiedOriginalCartHolds.Count
            || originalHolds.Any(x => x.CartLineId is not { } cart
                || !verifiedOriginalCartHolds.TryGetValue(cart, out var id)
                || id != x.Component.ExistingReservationId))
            return StockResult(PromotionCheckoutStockOutcome.Conflict);

        await _guard.EnsureCanMutateAsync(cancellationToken);
        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
            if (!await IsPromotionStockPrimaryAsync(_db, cancellationToken))
                return StockResult(PromotionCheckoutStockOutcome.Unknown);
            // Cart before operation; reusable reservation rows before offer locks, matching
            // Release/Consume and the existing hold reclaimer's order.
            await LockPromotionStockKeyAsync($"inventory.promotion-stock.cart:{request.CartId:N}", cancellationToken);
            await LockPromotionStockKeyAsync($"inventory.promotion-stock.operation:{request.OperationId:N}", cancellationToken);
            var prior = await ReadPromotionStockRecordAsync(request.OperationId, cancellationToken);
            if (prior is not null)
                return await ProjectPromotionStockReceiptAsync(_db, request, vector, prior, maximumRows, transaction, cancellationToken);
            if (await _db.Set<PromotionCheckoutStockReceiptRecord>().AsNoTracking()
                .AnyAsync(x => x.CartId == request.CartId || x.CheckoutId == request.CheckoutId, cancellationToken))
                return StockResult(PromotionCheckoutStockOutcome.Conflict);

            // Read only owner capability, native quantity policy and immutable composition.
            // The accepted economics and effective gift authority come from the proved H0/H1,
            // never from today's sale price or a new Promotion evaluation.
            var facts = await ReadPromotionStockFactsAsync(request, vector, capabilityLookup,
                bundleLookup, catalogLookup, cancellationToken);
            if (facts is null)
                return StockResult(PromotionCheckoutStockOutcome.NoEffect);
            var reuseIds = originalHolds.Select(x => x.Component.ExistingReservationId!.Value).Order().ToArray();
            var connection = _db.Database.GetDbConnection();
            var dbTransaction = transaction.GetDbTransaction();
            if (reuseIds.Length > 0)
            {
                var locked = await LockLiveHeldReservationIdsAsync(connection, dbTransaction, reuseIds, cancellationToken);
                if (locked.Count != reuseIds.Length
                    || await _db.Set<PromotionCheckoutStockHoldRecord>().AsNoTracking()
                        .AnyAsync(x => reuseIds.Contains(x.ReservationId), cancellationToken))
                    return StockResult(PromotionCheckoutStockOutcome.Conflict);
            }
            var offerIds = facts.Keys.Order().ToArray();
            foreach (var offerId in offerIds)
                await LockOfferAllocationAsync(offerId, cancellationToken);
            var now = await ReadDatabaseNowUtcAsync(connection, dbTransaction, cancellationToken);
            if (request.ExpiresAt <= now)
                return StockResult(PromotionCheckoutStockOutcome.NoEffect);

            // Same owner tables and locks as legacy direct reservations, including platform
            // allocation. Read bounded actual positions once, not per component or per location.
            var rows = await (from p in _db.Positions.AsNoTracking()
                    join l in _db.Locations.AsNoTracking() on p.LocationId equals l.LocationId
                    where offerIds.Contains(p.OfferId) && l.Status == InventoryLocationStatus.Active
                    orderby p.StockItemId
                    select new { Position = p, Location = l })
                .Take(maximumPoolRows + 1).ToListAsync(cancellationToken);
            if (rows.Count > maximumPoolRows)
                return StockResult(PromotionCheckoutStockOutcome.NoEffect);
            var eligible = rows.Where(x => facts.TryGetValue(x.Position.OfferId, out var offer)
                && x.Position.CatalogVariantId == offer.CatalogVariantId
                && IsLocationEligible(x.Location, offer)).ToDictionary(x => x.Position.StockItemId);
            var pools = eligible.Values.Select(x => new PromotionCheckoutStockPlanner.Pool(
                x.Position.StockItemId, x.Position.OfferId, x.Position.CatalogVariantId,
                x.Position.Available)).ToArray();
            var allocations = await _db.OfferAllocations.AsNoTracking().Where(x => offerIds.Contains(x.OfferId))
                .ToDictionaryAsync(x => x.OfferId, cancellationToken);
            var caps = new Dictionary<Guid, decimal>();
            foreach (var offerId in offerIds)
            {
                if (allocations.TryGetValue(offerId, out var allocation))
                    caps.Add(offerId, allocation.Quantity - allocation.Held);
                else if (facts[offerId].FulfillmentResponsibility == OfferFulfillmentResponsibility.Platform
                    && _commerce?.Current?.Edition.Edition == ToobaEdition.Marketplace)
                    return StockResult(PromotionCheckoutStockOutcome.NoEffect);
                else
                    caps.Add(offerId, decimal.MaxValue);
            }
            var existing = await _db.Reservations.AsNoTracking().Where(x => reuseIds.Contains(x.ReservationId))
                .ToDictionaryAsync(x => x.ReservationId, cancellationToken);
            var reusedStockIds = new Dictionary<Guid, Guid>();
            foreach (var obligation in originalHolds)
            {
                var component = obligation.Component;
                var id = component.ExistingReservationId!.Value;
                if (!existing.TryGetValue(id, out var hold) || hold.Status != StockReservationStatus.Held
                    || hold.Purpose != StockReservationPurpose.NewSale || hold.Quantity != component.Quantity
                    || (hold.ExpiresAt is { } expiry && expiry < request.ExpiresAt)
                    || !eligible.TryGetValue(hold.StockItemId, out var stock)
                    || stock.Position.OfferId != component.OfferId
                    || stock.Position.CatalogVariantId != component.VariantId)
                    return StockResult(PromotionCheckoutStockOutcome.Conflict);
                reusedStockIds.Add(id, hold.StockItemId);
            }
            foreach (var group in existing.Values.GroupBy(x => x.StockItemId))
                if (!eligible.TryGetValue(group.Key, out var stock)
                    || group.Sum(x => x.Quantity) > stock.Position.Reserved)
                    return StockResult(PromotionCheckoutStockOutcome.Conflict);
            foreach (var group in originalHolds.GroupBy(x => x.Component.OfferId))
                if (allocations.TryGetValue(group.Key, out var allocation)
                    && group.Sum(x => x.Component.Quantity) > allocation.Held)
                    return StockResult(PromotionCheckoutStockOutcome.Conflict);

            var plan = PromotionCheckoutStockPlanner.Allocate(vector, pools, caps, reusedStockIds);
            if (plan is null)
                return StockResult(PromotionCheckoutStockOutcome.NoEffect);
            var acquired = plan.Where(x => !x.ReusedReservationId.HasValue).ToArray();

            // Guarded grouped SQL updates remain authoritative even if some existing writer did
            // not honor advisory locks. One local transaction rolls back ANY incomplete vector.
            foreach (var group in acquired.GroupBy(x => x.Obligation.Component.OfferId).OrderBy(x => x.Key))
            {
                if (!allocations.ContainsKey(group.Key))
                    continue;
                var offerId = group.Key;
                var quantity = group.Sum(x => x.Obligation.Component.Quantity);
                var revision = _ids.NewId();
                if (await _db.OfferAllocations.Where(x => x.OfferId == offerId && x.Quantity - x.Held >= quantity)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Held, x => x.Held + quantity)
                        .SetProperty(x => x.Revision, revision).SetProperty(x => x.UpdatedAt, now), cancellationToken) != 1)
                    return StockResult(PromotionCheckoutStockOutcome.NoEffect);
            }
            var touched = acquired.GroupBy(x => x.StockItemId).OrderBy(x => x.Key).ToArray();
            foreach (var group in touched)
            {
                var stockId = group.Key;
                var quantity = group.Sum(x => x.Obligation.Component.Quantity);
                if (await _db.Positions.Where(x => x.StockItemId == stockId && x.OnHand - x.Reserved >= quantity)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Reserved, x => x.Reserved + quantity)
                        .SetProperty(x => x.UpdatedAt, now), cancellationToken) != 1)
                    return StockResult(PromotionCheckoutStockOutcome.NoEffect);
            }

            var touchedIds = touched.Select(x => x.Key).ToArray();
            var positions = await _db.Positions.Where(x => touchedIds.Contains(x.StockItemId))
                .ToDictionaryAsync(x => x.StockItemId, cancellationToken);
            var holds = new List<PromotionCheckoutStockHold>(plan.Count);
            foreach (var assignment in plan)
            {
                var obligation = assignment.Obligation;
                var component = obligation.Component;
                var reservationId = assignment.ReusedReservationId ?? _ids.NewId();
                if (!assignment.ReusedReservationId.HasValue)
                {
                    var key = $"promotion-v2-stock:{request.OperationId:N}:{obligation.LineId:N}:{component.ComponentId?.ToString("N") ?? "direct"}";
                    var reference = $"promotion-v2-stock:{request.CartId:N}:{request.CheckoutId:N}";
                    var hold = StockReservation.Hold(reservationId, assignment.StockItemId,
                        component.Quantity, reference, key, now, request.ExpiresAt, StockReservationPurpose.NewSale);
                    _db.Reservations.Add(hold);
                    positions[assignment.StockItemId].RecordReserved(reservationId, component.Quantity);
                }
                holds.Add(new PromotionCheckoutStockHold(obligation.LineId, component.ComponentId,
                    obligation.SellerPartyId, component.OfferId, component.VariantId,
                    component.UnitOfMeasureId, component.Quantity, assignment.StockItemId,
                    reservationId, assignment.ReusedReservationId.HasValue));
            }
            foreach (var position in positions.Values)
                position.SyncQuantities(position.OnHand, position.Reserved, now);
            var receipt = new PromotionCheckoutStockReceipt(request.OperationId, request.CheckoutId,
                request.CartId, vector.Fingerprint, now, holds);
            _db.Set<PromotionCheckoutStockReceiptRecord>().Add(new PromotionCheckoutStockReceiptRecord
            {
                OperationId = request.OperationId, CheckoutId = request.CheckoutId, CartId = request.CartId,
                ActorUserId = request.ActorUserId, ScopeFingerprint = request.ScopeFingerprint,
                RequestFingerprint = vector.Fingerprint, ReceiptFingerprint = PromotionStockReceiptFingerprint(receipt),
                HoldCount = holds.Count, RecordedAt = now,
            });
            _db.Set<PromotionCheckoutStockHoldRecord>().AddRange(holds.Select(x => new PromotionCheckoutStockHoldRecord
            {
                OperationId = request.OperationId, ReservationId = x.ReservationId, OrderLineId = x.OrderLineId,
                ComponentId = x.ComponentId, SellerPartyId = x.SellerPartyId, OfferId = x.OfferId,
                VariantId = x.VariantId, UnitOfMeasureId = x.UnitOfMeasureId, Quantity = x.Quantity,
                StockItemId = x.StockItemId, Reused = x.Reused,
            }));
            await _db.SaveChangesAsync(cancellationToken);
            if (await ReadDatabaseNowUtcAsync(connection, dbTransaction, cancellationToken) >= request.ExpiresAt)
                return StockResult(PromotionCheckoutStockOutcome.NoEffect);
            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            // The context was proven empty on entry. Never leak rolled-back Added rows into
            // a later SaveChanges. An exception / lost commit response stays UNKNOWN to caller.
            _db.ChangeTracker.Clear();
        }

        // A staged row or successful SQL count is NOT proof. Independently reread the original
        // committed journal and current hold state in a fresh Inventory primary transaction.
        return await ReadPromotionCheckoutStockAsync(request, maximumRows, cancellationToken);
    }

    internal async Task<PromotionCheckoutStockResult> ReadPromotionCheckoutStockAsync(
        PromotionCheckoutStockRequest request, int maximumRows, CancellationToken cancellationToken)
    {
        var vector = PromotionCheckoutStockPlanner.Capture(request, maximumRows);
        if (vector is null || maximumRows == int.MaxValue || !HasIsolatedPromotionStockContext())
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        request = vector.Request;
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        if (!await IsPromotionStockPrimaryAsync(_db, cancellationToken))
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        var prior = await ReadPromotionStockRecordAsync(request.OperationId, cancellationToken);
        // Missing receipt alone is never positive proof of absence/no effect.
        return prior is null ? StockResult(PromotionCheckoutStockOutcome.Unknown)
            : await ProjectPromotionStockReceiptAsync(_db, request, vector, prior, maximumRows, transaction, cancellationToken);
    }

    private bool HasIsolatedPromotionStockContext() => _db.Database.IsNpgsql() && _commerce?.Current is not null
        && _db.Database.CurrentTransaction is null && System.Transactions.Transaction.Current is null
        && !_db.ChangeTracker.Entries().Any();

    private Task<int> LockPromotionStockKeyAsync(string key, CancellationToken cancellationToken) =>
        _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({key}, 0))", cancellationToken);

    private Task<PromotionCheckoutStockReceiptRecord?> ReadPromotionStockRecordAsync(Guid operationId,
        CancellationToken cancellationToken) => _db.Set<PromotionCheckoutStockReceiptRecord>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.OperationId == operationId, cancellationToken);

    private static PromotionCheckoutStockResult StockResult(PromotionCheckoutStockOutcome outcome,
        PromotionCheckoutStockReceipt? receipt = null) => new(outcome, receipt);

    private async Task<IReadOnlyDictionary<Guid, OfferReference>?> ReadPromotionStockFactsAsync(
        PromotionCheckoutStockRequest request, PromotionCheckoutStockPlanner.Vector vector,
        IOfferGiftEligibilityLookup capabilityLookup, IOfferBundleLookup bundleLookup,
        ICatalogCheckoutLookup catalogLookup, CancellationToken cancellationToken)
    {
        var ids = vector.Obligations.Select(x => x.Component.OfferId).Distinct().ToArray();
        var variants = vector.Obligations.Select(x => x.Component.VariantId).Distinct().ToArray();
        var capabilities = await capabilityLookup.GetOfferFactsBatchAsync(ids, cancellationToken);
        var policies = await catalogLookup.GetEffectiveQuantityPoliciesForVariantIdsAsync(variants, cancellationToken);
        if (capabilities is null || policies is null)
            return null;
        var channel = _commerce?.Current?.Edition.Edition switch
        {
            ToobaEdition.SingleStore => SalesChannel.Direct,
            ToobaEdition.Marketplace => SalesChannel.Marketplace,
            _ => (SalesChannel?)null,
        };
        if (channel is null)
            return null;
        var result = new Dictionary<Guid, OfferReference>();
        foreach (var obligation in vector.Obligations)
        {
            var c = obligation.Component;
            if (!capabilities.TryGetValue(c.OfferId, out var fact) || fact.Identity.OfferId != c.OfferId
                || fact.Identity.CatalogVariantId != c.VariantId || fact.Identity.SellerPartyId != obligation.SellerPartyId
                || fact.Identity.Status != OfferStatus.Active || fact.Identity.Channel != channel
                || fact.Capability.OfferId != c.OfferId || !fact.Capability.Exists
                || (obligation.GiftRowId.HasValue
                    ? !fact.Capability.GiftCapable || !fact.Capability.EligibleForGift
                    : !fact.Capability.SaleCapable)
                || !policies.TryGetValue(c.VariantId, out var policy)
                || policy.UnitOfMeasureId != c.UnitOfMeasureId || policy.DecimalPlaces != c.QuantityScale
                || policy.Step != c.QuantityStep || policy.RoundingMode != c.RoundingMode)
                return null;
            result[c.OfferId] = fact.Identity;
        }
        var bundleLines = request.Lines.Where(x => x.BundleId.HasValue).ToArray();
        if (bundleLines.Length == 0)
            return result;
        var keys = bundleLines.Select(x => new BundleRevisionKey(x.BundleId!.Value, x.BundleRevision!.Value))
            .Distinct().ToArray();
        var definitions = await bundleLookup.FindBundlesBatchAsync(keys, cancellationToken);
        foreach (var line in bundleLines)
        {
            var key = new BundleRevisionKey(line.BundleId!.Value, line.BundleRevision!.Value);
            if (!definitions.TryGetValue(key, out var definition) || definition.BundleId != key.BundleId
                || definition.BundleRevision != key.BundleRevision || definition.SellerPartyId != line.SellerPartyId
                || definition.CompositionMode != BundleCompositionMode.FixedAllOf || !definition.IsPublishable
                || definition.CompositionFingerprint != line.CompositionFingerprint
                || definition.Components.Count != line.Components.Count)
                return null;
            var components = line.Components.ToDictionary(x => x.OfferId);
            var seen = new HashSet<Guid>();
            foreach (var original in definition.Components)
                if (!seen.Add(original.OfferId) || original.SellerPartyId != line.SellerPartyId
                    || original.Quantity <= 0 || !components.TryGetValue(original.OfferId, out var component)
                    || original.Quantity * line.Quantity != component.Quantity)
                    return null;
        }
        return result;
    }

    private static async Task<PromotionCheckoutStockResult> ProjectPromotionStockReceiptAsync(
        InventoryDbContext db, PromotionCheckoutStockRequest request, PromotionCheckoutStockPlanner.Vector vector,
        PromotionCheckoutStockReceiptRecord row, int maximumRows, IDbContextTransaction transaction,
        CancellationToken cancellationToken)
    {
        if (row.CheckoutId != request.CheckoutId || row.CartId != request.CartId
            || row.ActorUserId != request.ActorUserId || row.ScopeFingerprint != request.ScopeFingerprint
            || row.RequestFingerprint != vector.Fingerprint)
            return StockResult(PromotionCheckoutStockOutcome.Conflict);
        if (row.HoldCount <= 0 || row.HoldCount > maximumRows || row.HoldCount != vector.Obligations.Count)
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        var records = await db.Set<PromotionCheckoutStockHoldRecord>().AsNoTracking()
            .Where(x => x.OperationId == row.OperationId).Take(row.HoldCount + 1).ToArrayAsync(cancellationToken);
        if (records.Length != row.HoldCount)
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        var expected = vector.Obligations.ToDictionary(x => (x.LineId, x.Component.ComponentId));
        var holds = new List<PromotionCheckoutStockHold>(records.Length);
        foreach (var record in records)
        {
            if (!expected.Remove((record.OrderLineId, record.ComponentId), out var obligation)
                || record.ReservationId == Guid.Empty || record.StockItemId == Guid.Empty
                || record.SellerPartyId != obligation.SellerPartyId || record.OfferId != obligation.Component.OfferId
                || record.VariantId != obligation.Component.VariantId || record.UnitOfMeasureId != obligation.Component.UnitOfMeasureId
                || record.Quantity != obligation.Component.Quantity
                || record.Reused != obligation.Component.ExistingReservationId.HasValue
                || (record.Reused && record.ReservationId != obligation.Component.ExistingReservationId))
                return StockResult(PromotionCheckoutStockOutcome.Unknown);
            holds.Add(new PromotionCheckoutStockHold(record.OrderLineId, record.ComponentId,
                record.SellerPartyId, record.OfferId, record.VariantId, record.UnitOfMeasureId,
                record.Quantity, record.StockItemId, record.ReservationId, record.Reused));
        }
        if (expected.Count != 0)
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        var receipt = new PromotionCheckoutStockReceipt(row.OperationId, row.CheckoutId, row.CartId,
            row.RequestFingerprint, row.RecordedAt, holds.OrderBy(x => x.OrderLineId).ThenBy(x => x.ComponentId).ToArray());
        if (PromotionStockReceiptFingerprint(receipt) != row.ReceiptFingerprint)
            return StockResult(PromotionCheckoutStockOutcome.Unknown);

        // One owner query samples current state; immutable original receipt is retained even if
        // a later release/consume/expiry occurs. It is not a lease or proof of future liveness.
        var ids = holds.Select(x => x.ReservationId).ToArray();
        var state = await (from r in db.Reservations.AsNoTracking()
                join p in db.Positions.AsNoTracking() on r.StockItemId equals p.StockItemId
                where ids.Contains(r.ReservationId)
                select new { Reservation = r, Position = p })
            .ToDictionaryAsync(x => x.Reservation.ReservationId, cancellationToken);
        var now = await ReadDatabaseNowUtcAsync(db.Database.GetDbConnection(), transaction.GetDbTransaction(), cancellationToken);
        if (state.Count != holds.Count || holds.Any(x => !state.TryGetValue(x.ReservationId, out var s)
            || s.Reservation.StockItemId != x.StockItemId || s.Position.OfferId != x.OfferId
            || s.Position.CatalogVariantId != x.VariantId))
            return StockResult(PromotionCheckoutStockOutcome.Unknown);
        var live = request.ExpiresAt > now && holds.All(x =>
        {
            var s = state[x.ReservationId].Reservation;
            return s.Status == StockReservationStatus.Held && s.Quantity == x.Quantity
                && s.Purpose == StockReservationPurpose.NewSale
                && (s.ExpiresAt is null || s.ExpiresAt >= request.ExpiresAt);
        });
        return StockResult(live ? PromotionCheckoutStockOutcome.Live : PromotionCheckoutStockOutcome.Historical, receipt);
    }

    private static string PromotionStockReceiptFingerprint(PromotionCheckoutStockReceipt receipt)
    {
        // Normalize native decimal textual representation across numeric(18,6) roundtrip.
        var canonical = new
        {
            receipt.OperationId, receipt.CheckoutId, receipt.CartId, receipt.RequestFingerprint,
            RecordedAtUtcTicks = receipt.RecordedAt.UtcDateTime.Ticks,
            Holds = receipt.Holds.OrderBy(x => x.OrderLineId).ThenBy(x => x.ComponentId).Select(x => new
            {
                x.OrderLineId, x.ComponentId, x.SellerPartyId, x.OfferId, x.VariantId, x.UnitOfMeasureId,
                Quantity = x.Quantity.ToString("G29", CultureInfo.InvariantCulture), x.StockItemId,
                x.ReservationId, x.Reused,
            }),
        };
        var payload = JsonSerializer.Serialize(canonical);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("inventory.promotion-checkout.stock-receipt.v1:" + payload)));
    }
}
