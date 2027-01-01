using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tooba.Tax.Contracts.Ports;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Domain.Aggregates;
using Tooba.Order.Domain.Checkout;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Internal Order-primary original H2 writer and exact buyer-operation recovery read.
/// The writer STAGES one snapshot beside the actual Added checkout in the caller's local Order
/// transaction; no independent SaveChanges/commit, upsert, history repair, payment or provider call.
/// No DI registration or cross-owner read authorization until actual H0/H1/H2 and owner policy freeze.</summary>
internal sealed class OrderHistoricalFinancialSnapshotStore(OrderDbContext db, ICurrentCommerceContext commerce,
    ICurrentAuthenticatedUser user, IDatabaseConnectionResolver database, ICurrentStoreCommerceContext stores)
{
    private bool Owns(OriginalOrderPromotionCheckoutCapture original)
    {
        var b = original.Envelope.Binding;
        return user.IsAuthenticated && user.UserId == b.ActorUserId && b.ActorUserId != Guid.Empty
            && System.Transactions.Transaction.Current is null && db.Database.IsNpgsql()
            && OrderPromotionIntentScopeAuthority.Matches(b.Scope, commerce.Current, stores.Current)
            && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
                StringComparison.Ordinal);
    }

    /// <summary>Call only in the actual original Order transaction, after adding the exact new
    /// aggregate and before the single owner SaveChanges. A failed/unknown commit is recovered
    /// by original key, not by regenerating H2 or minting another checkout identity.</summary>
    internal async Task<bool> StageOriginalAsync(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionCheckoutAggregateCandidate candidate, TaxCheckoutEvidence taxEvidence, int maxBytes, int rowBudget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (original is null || candidate is null || !Owns(original) || maxBytes <= 0 || rowBudget <= 0
            || db.Database.CurrentTransaction is not { } transaction
            || db.Entry(candidate.Checkout).State != EntityState.Added
            || candidate.OriginalCaptureFingerprint != original.Fingerprint
            || !MatchesCheckout(original, candidate.Checkout, candidate.History)) return false;
        var context = commerce.Current;
        var store = stores.Current;
        bool Current() => Owns(original) && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && ReferenceEquals(transaction, db.Database.CurrentTransaction)
            && db.Entry(candidate.Checkout).State == EntityState.Added;
        var b = original.Envelope.Binding;
        var key = b.Key;
        if (db.HistoricalFinancialSnapshots.Local.Any(x => x.CheckoutId == key.CheckoutId || x.OperationId == key.OperationId))
            return false;
        var encoded = OrderHistoricalFinancialSnapshotCodec.Encode(candidate.History,
            candidate.Checkout.SellerOrders.Select(s => s.SellerOrderId).ToArray(),
            original.Envelope.Capture.AcceptedPayableMinor, maxBytes, rowBudget);
        if (encoded is null || !Current() || !OrderPromotionCheckoutTaxEvidenceProducer.MatchesHistory(original, candidate.History, taxEvidence)) return false;
        var taxPayload = JsonSerializer.Serialize(taxEvidence);
        if (Encoding.UTF8.GetByteCount(taxPayload) > maxBytes) return false;

        // Recheck the independently read original H0 on the SAME primary/local transaction.
        // Immutable payload fingerprint and exact key/actor/scope must match. No race-dependent update.
        var exact = await db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN NOT pg_is_in_recovery() AND EXISTS (
                SELECT 1 FROM "order".promotion_checkout_captures
                WHERE operation_id = {key.OperationId} AND intent_id = {key.IntentId}
                    AND claim_id = {key.ClaimId} AND checkout_id = {key.CheckoutId} AND cart_id = {key.CartId}
                    AND actor_user_id = {b.ActorUserId} AND store_id = {b.Scope.StoreId}
                    AND cart_version = {b.CartVersion} AND schema_version = {original.Envelope.SchemaVersion}
                    AND acceptance_reference = {b.AcceptanceReference} AND payable_fingerprint = {b.PayableFingerprint}
                    AND payload_fingerprint = {original.Fingerprint}
            ) THEN 1 ELSE 0 END AS "Value"
            """).SingleAsync(token);
        if (exact != 1 || !Current() || !MatchesCheckout(original, candidate.Checkout, candidate.History)) return false;
        db.HistoricalFinancialSnapshots.Add(OrderHistoricalFinancialSnapshotRow.Create(key.CheckoutId, key.OperationId,
            key.CartId, b.ActorUserId, b.Scope.StoreId, candidate.History.SchemaVersion,
            original.Envelope.Capture.AcceptedPayableMinor, original.Fingerprint, candidate.History.SnapshotFingerprint,
            encoded.PayloadFingerprint, encoded.Payload, candidate.History.AcceptedAt.UtcDateTime.Ticks,
            taxPayload, TaxPayloadDigest(taxPayload), taxEvidence.EvidenceFingerprint));
        return true; // only staged; not a committed receipt and never permission for payment.
    }

    /// <summary>Recover the original H2 for a verified buyer H0 operation from Order primary only.
    /// Exact real checkout existence and complete seller membership are independently established.
    /// Null is unavailable/unknown, not legacy, zero-payable, converted-cart or no debit proof.</summary>
    internal async Task<OrderHistoricalFinancialSnapshot?> ReadOwnedOriginalAsync(OriginalOrderPromotionCheckoutCapture original,
        int maxBytes, int rowBudget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (original is null || !Owns(original) || maxBytes <= 0 || rowBudget is <= 0 or int.MaxValue
            || db.Database.CurrentTransaction is not null || db.ChangeTracker.Entries().Any()) return null;
        var context = commerce.Current;
        var store = stores.Current;
        bool Current() => Owns(original) && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && db.Database.CurrentTransaction is null && !db.ChangeTracker.Entries().Any();
        var b = original.Envelope.Binding;
        var key = b.Key;
        // Bounded indexed read; independently require the exact real checkout and original H0
        // on the primary. No missing or other actor's row can masquerade as verified V2 history.
        var row = await db.HistoricalFinancialSnapshots.FromSqlInterpolated($"""
            SELECT h.* FROM "order".historical_financial_snapshots h
            WHERE h.checkout_id = {key.CheckoutId} AND h.operation_id = {key.OperationId}
                AND h.cart_id = {key.CartId} AND h.actor_user_id = {b.ActorUserId} AND h.store_id = {b.Scope.StoreId}
                AND h.original_capture_fingerprint = {original.Fingerprint} AND NOT pg_is_in_recovery()
                AND octet_length(h.payload) <= {maxBytes}
                AND octet_length(h.tax_evidence_payload) <= {maxBytes}
                AND EXISTS (SELECT 1 FROM "order".checkouts c
                    WHERE c.checkout_id = h.checkout_id AND c.cart_id = h.cart_id AND c.placed_by_user_id = h.actor_user_id
                        AND c.currency = {b.Currency} AND c.market = {b.Scope.Market})
                AND EXISTS (SELECT 1 FROM "order".promotion_checkout_captures o
                    WHERE o.operation_id = h.operation_id AND o.checkout_id = h.checkout_id AND o.cart_id = h.cart_id
                        AND o.actor_user_id = h.actor_user_id AND o.store_id = h.store_id
                        AND o.payload_fingerprint = h.original_capture_fingerprint)
            """).AsNoTracking().SingleOrDefaultAsync(token);
        if (!Current() || row is null || row.SchemaVersion != OrderHistoricalFinancialIntegrity.SchemaVersion
            || row.AcceptedPayableMinor != original.Envelope.Capture.AcceptedPayableMinor
            || row.AcceptedAtUtcTicks != original.Envelope.CapturedAt.UtcDateTime.Ticks) return null;
        // A separate bounded indexed seller identity read; never load the Cartesian checkout graph
        // or derive the authoritative seller set from the history being validated.
        var ids = await db.SellerOrders.FromSqlInterpolated($"""
            SELECT * FROM "order".seller_orders WHERE checkout_id = {key.CheckoutId} AND NOT pg_is_in_recovery()
            """).AsNoTracking().Select(x => x.SellerOrderId).Take(rowBudget + 1).ToListAsync(token);
        if (!Current() || ids.Count == 0 || ids.Count > rowBudget) return null;
        var history = OrderHistoricalFinancialSnapshotCodec.Decode(row.Payload, row.PayloadFingerprint,
            row.SnapshotFingerprint, ids, original.Envelope.Capture.AcceptedPayableMinor, maxBytes, rowBudget);
        return history is not null && MatchesHeader(original, history)
            && DecodeTax(original, history, row, maxBytes) is not null ? history : null;
    }

    internal static TaxCheckoutEvidence? DecodeTax(OriginalOrderPromotionCheckoutCapture original,
        OrderHistoricalFinancialSnapshot history, OrderHistoricalFinancialSnapshotRow row, int maxBytes)
    {
        if (row.TaxEvidencePayload is not { } payload || Encoding.UTF8.GetByteCount(payload) > maxBytes
            || row.TaxEvidencePayloadFingerprint != TaxPayloadDigest(payload)) return null;
        try
        {
            var evidence = JsonSerializer.Deserialize<TaxCheckoutEvidence>(payload);
            return evidence is not null && evidence.EvidenceFingerprint == row.TaxOwnerEvidenceFingerprint
                && OrderPromotionCheckoutTaxEvidenceProducer.MatchesHistory(original, history, evidence) ? evidence : null;
        }
        catch (JsonException) { return null; }
    }

    private static string TaxPayloadDigest(string payload) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();


    private static bool MatchesHeader(OriginalOrderPromotionCheckoutCapture original, OrderHistoricalFinancialSnapshot history)
    {
        var b = original.Envelope.Binding;
        var identity = original.Envelope.Capture.Identity;
        return history.CheckoutId == b.Key.CheckoutId && history.CartId == b.Key.CartId
            && history.CartVersion == b.CartVersion && history.Scope == b.Scope
            && history.AcceptanceReference == b.AcceptanceReference && history.PayableFingerprint == b.PayableFingerprint
            && history.Currency == b.Currency && history.CurrencyScale == b.CurrencyScale
            && history.PolicyVersion == identity.PolicyVersion && history.PolicyFingerprint == identity.PolicyFingerprint
            && history.PaymentMethodId == identity.PaymentMethodId && history.AcceptedAt == original.Envelope.CapturedAt
            && history.IsNoEligible == b.IsNoEligible && (history.IsNoEligible ? history.Claim is null
                : history.Claim is { } claim && claim.ClaimId == b.Key.ClaimId && claim.OrderIntentId == b.Key.IntentId
                    && claim.ReserveOperationId == b.Key.OperationId);
    }

    /// <summary>Verify original immutable projection against actual Added entities, not a caller
    /// seller list or current price. No later payment/fulfillment status is embedded in H2.</summary>
    internal static bool MatchesCheckout(OriginalOrderPromotionCheckoutCapture original, CheckoutGroup checkout,
        OrderHistoricalFinancialSnapshot history)
    {
        if (checkout is null || history is null || !MatchesHeader(original, history)) return false;
        var b = original.Envelope.Binding;
        var capture = original.Envelope.Capture;
        if (checkout.CheckoutId != b.Key.CheckoutId || checkout.CartId != b.Key.CartId
            || checkout.PlacedByUserId != b.ActorUserId || checkout.Market != b.Scope.Market || checkout.Currency != b.Currency
            || checkout.IdempotencyKey != $"promotion-v2:{b.Key.OperationId:N}" || checkout.Channel != capture.Channel
            || checkout.SellerOrders.Count != history.Sellers.Count) return false;
        try
        {
            var sellers = checkout.SellerOrders.ToDictionary(s => s.SellerOrderId);
            var groups = checkout.ShippingGroups.ToDictionary(g => g.ShippingGroupId);
            decimal shipping = 0, total = 0;
            foreach (var seller in history.Sellers)
            {
                if (!sellers.Remove(seller.SellerOrderId, out var actual) || actual.SellerPartyId != seller.SellerPartyId
                    || actual.CheckoutId != checkout.CheckoutId || actual.Currency != b.Currency
                    || actual.Lines.Count != seller.Lines.Count) return false;
                var lines = actual.Lines.ToDictionary(l => l.LineId);
                decimal sellerShipping = 0, sellerLineNet = 0, sellerTax = 0, sellerOriginal = 0, sellerDiscount = 0;
                foreach (var line in seller.Lines)
                {
                    if (!lines.Remove(line.OrderLineId, out var actualLine) || actualLine.SellerOrderId != seller.SellerOrderId
                        || actualLine.SellerPartyId != seller.SellerPartyId || actualLine.Currency != b.Currency
                        || actualLine.OfferId != line.OfferId || line.PriceId is Guid price && actualLine.PriceId != price
                        || actualLine.Quantity != OrderAcceptedV2Amounts.Quantity(line.Quantity.QuantityScaled, line.Quantity.Scale)
                        || actualLine.UnitOfMeasureIdSnapshot != line.Quantity.UnitOfMeasureId
                        || actualLine.QuantityDecimalPlacesSnapshot != line.Quantity.Scale
                        || actualLine.QuantityStepSnapshot != (line.Quantity.StepScaled is long step
                            ? OrderAcceptedV2Amounts.Quantity(step, line.Quantity.Scale) : (decimal?)null)
                        || actualLine.ReservationId != line.InventoryReservationId
                        || !OrderPromotionCheckoutHistoryProducer.TryProjectLineTax(line.Taxes, line.Kind == OrderHistoricalLineKind.GiftBundle, out var projectedTax)
                        || projectedTax is null || actualLine.TaxRuleIdSnapshot != projectedTax.RuleId
                        || actualLine.TaxOutcomeSnapshot != projectedTax.Outcome
                        || actualLine.DutyAmountSnapshot != 0 || !actualLine.TaxExclusive) return false;
                    var gross = OrderAcceptedV2Amounts.Money(line.OriginalMinor, b.CurrencyScale);
                    var discount = OrderAcceptedV2Amounts.Money(line.DiscountMinor, b.CurrencyScale);
                    var net = OrderAcceptedV2Amounts.Money(line.NetMinor, b.CurrencyScale);
                    var tax = OrderAcceptedV2Amounts.Money(line.Taxes.Sum(x => x.TaxMinor), b.CurrencyScale);
                    if (actualLine.LineTotalSnapshot != gross || actualLine.PreDiscountTaxExclusiveSnapshot != gross
                        || actualLine.DiscountAmountSnapshot != discount || actualLine.PostDiscountTaxExclusiveSnapshot != net
                        || actualLine.TaxAmountSnapshot != tax || actualLine.TaxInclusiveSnapshot != checked(net + tax)) return false;
                    sellerOriginal += gross; sellerDiscount += discount; sellerLineNet += net; sellerTax += tax;
                }
                foreach (var group in seller.ShippingGroups)
                {
                    if (!groups.Remove(group.OrderShippingGroupId, out var actualGroup)
                        || actualGroup.CheckoutId != checkout.CheckoutId || actualGroup.SellerOrderId != seller.SellerOrderId
                        || actualGroup.SellerPartyId != seller.SellerPartyId || actualGroup.Currency != b.Currency
                        || actualGroup.MethodCode != group.MethodCode || actualGroup.AcceptedEvidence is null
                        || actualGroup.ShippingChargeSnapshot != OrderAcceptedV2Amounts.Money(group.OriginalMinor, b.CurrencyScale)
                        || actualGroup.Lines.Count != group.OrderLineIds.Count
                        || !actualGroup.Lines.Select(l => l.OrderLineId).ToHashSet().SetEquals(group.OrderLineIds)
                        || group.Taxes.Any(t => t.TaxMinor != 0)) return false;
                    sellerShipping += OrderAcceptedV2Amounts.Money(group.NetMinor, b.CurrencyScale);
                }
                var sellerPayable = checked(sellerLineNet + sellerTax + sellerShipping);
                if (lines.Count != 0 || seller.OtherCharges.Count != 0 || actual.SubtotalSnapshot != sellerOriginal
                    || actual.DiscountSnapshot != sellerDiscount || actual.NetAmountBeforeTax != sellerLineNet
                    || actual.TaxSnapshot != sellerTax || actual.GrandTotalSnapshot != sellerLineNet + sellerTax
                    || sellerPayable != OrderAcceptedV2Amounts.Money(seller.PayableMinor, b.CurrencyScale)) return false;
                shipping += sellerShipping;
                total += sellerPayable;
            }
            return sellers.Count == 0 && groups.Count == 0 && checkout.ShippingAmount == shipping
                && total == OrderAcceptedV2Amounts.Money(capture.AcceptedPayableMinor, b.CurrencyScale);
        }
        catch (Exception ex) when (ex is ArgumentException or OverflowException or ContractOperationException)
        { return false; }
    }
}
