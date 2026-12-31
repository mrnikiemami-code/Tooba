using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Exact durable original owner capture. Not a reserve receipt, payment or execution permission.</summary>
internal sealed record OriginalOrderPromotionCheckoutCapture(OrderPromotionCheckoutCaptureEnvelope Envelope,
    string Fingerprint)
{
    public override string ToString() => nameof(OriginalOrderPromotionCheckoutCapture);
}

internal enum OrderPromotionCheckoutCaptureOutcome
{
    Unavailable = 0,
    Stored = 1,
    Replayed = 2,
    Conflict = 3
}

internal sealed record OrderPromotionCheckoutCaptureWriteResult(OrderPromotionCheckoutCaptureOutcome Outcome,
    OriginalOrderPromotionCheckoutCapture? Original);

/// <summary>
/// S16 H0 primary-only original capture store. The explicit owning command must call this with the
/// server-generated exact S15 binding and the actual same-pass quote capture, BEFORE reserve. This
/// store alone does not authorize acceptance or execution. No ambient transaction, no external owner
/// call, no upsert/replacement, no quote re-evaluation and no fallback to another checkout.
/// Not registered as a continuation; owner command and lifecycle integration remain separate.
/// </summary>
internal sealed class OrderPromotionCheckoutCaptureStore(OrderDbContext db, ICurrentCommerceContext commerce,
    ICurrentAuthenticatedUser user, IDatabaseConnectionResolver database, ICurrentStoreCommerceContext stores, IClock clock)
{
    private bool Independent(Guid actor) => actor != Guid.Empty && user.IsAuthenticated && user.UserId == actor
        && commerce.Current is not null && stores.Current?.MerchandisingStoreId is Guid storeId && storeId != Guid.Empty
        && System.Transactions.Transaction.Current is null && db.Database.IsNpgsql()
        && db.Database.CurrentTransaction is null && !db.ChangeTracker.Entries().Any()
        && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
            StringComparison.Ordinal);

    /// <summary>Recovery of the original exact actor/store/key only. Null is unavailable or not found,
    /// never an affirmative no-effect/no-reserve proof, and cannot permit a recovery-only request to create.</summary>
    internal async Task<OriginalOrderPromotionCheckoutCapture?> ReadOwnedAsync(OrderPromotionReserveLookup key,
        Guid actor, int maxBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Independent(actor) || !ValidKey(key) || maxBytes <= 0) return null;
        var context = commerce.Current;
        var store = stores.Current;
        // Bounded indexed primary query; do not materialize oversized/corrupt payloads.
        var row = await db.PromotionCheckoutCaptures.FromSqlInterpolated($"""
            SELECT * FROM "order".promotion_checkout_captures
            WHERE operation_id = {key.OperationId} AND intent_id = {key.IntentId}
                AND claim_id = {key.ClaimId} AND checkout_id = {key.CheckoutId} AND cart_id = {key.CartId}
                AND actor_user_id = {actor} AND store_id = {store!.MerchandisingStoreId}
                AND octet_length(payload) <= {maxBytes} AND NOT pg_is_in_recovery()
            """).AsNoTracking().SingleOrDefaultAsync(token);
        if (!Independent(actor) || !ReferenceEquals(context, commerce.Current) || !ReferenceEquals(store, stores.Current)
            || row is null || row.SchemaVersion != OrderPromotionCheckoutCaptureCodec.SchemaVersion)
            return null;
        var envelope = OrderPromotionCheckoutCaptureCodec.Decode(row.Payload, row.PayloadFingerprint, maxBytes);
        if (envelope is null || envelope.Binding.Key != key
            || envelope.Binding.ActorUserId != row.ActorUserId || row.ActorUserId != actor
            || envelope.Binding.Scope.StoreId != row.StoreId || envelope.Binding.CartVersion != row.CartVersion
            || envelope.Binding.AcceptanceReference != row.AcceptanceReference
            || envelope.Binding.PayableFingerprint != row.PayableFingerprint
            || envelope.CapturedAt.UtcDateTime.Ticks != row.CapturedAtUtcTicks
            || !OrderPromotionIntentScopeAuthority.Matches(envelope.Binding.Scope, context, store))
            return null;
        return new(envelope, row.PayloadFingerprint);
    }

    /// <summary>Positive proof of primary absence only. A corrupt, oversized or foreign-key collision,
    /// an old S14 accepted intent without H0, or a replica never permits fresh quote/admission.
    /// No payload is read by this bounded indexed existence probe.</summary>
    internal async Task<bool> ProveAbsentAsync(OrderPromotionReserveLookup key, Guid actor, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Independent(actor) || !ValidKey(key)) return false;
        var context = commerce.Current;
        var store = stores.Current;
        var storeId = store!.MerchandisingStoreId;
        var absent = await db.Database.SqlQuery<int>($"""
            SELECT CASE WHEN pg_is_in_recovery() THEN 0
                WHEN EXISTS (
                    SELECT 1 FROM "order".promotion_checkout_captures
                    WHERE operation_id = {key.OperationId}
                        OR (store_id = {storeId} AND actor_user_id = {actor} AND cart_id = {key.CartId})
                ) OR EXISTS (
                    SELECT 1 FROM "order".accepted_promotion_intents WHERE operation_id = {key.OperationId}
                ) THEN 0 ELSE 1 END AS "Value"
            """).SingleAsync(token);
        return absent == 1 && Independent(actor) && ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, stores.Current);
    }

    /// <summary>One original immutable insert (no external I/O). Call only for a fresh exact accepted request,
    /// not recovery-only. maxBytes is a trusted owner-configured limit. Duplicate exact material replays the
    /// original timestamp/receipt; changed material conflicts. Unknown commit/exception requires exact recovery.</summary>
    internal async Task<OrderPromotionCheckoutCaptureWriteResult> TryStoreOriginalAsync(
        OrderPromotionCheckoutAcceptanceBinding binding, StorefrontPromotionAcceptanceQuoteCapture capture,
        int maxBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var unavailable = new OrderPromotionCheckoutCaptureWriteResult(OrderPromotionCheckoutCaptureOutcome.Unavailable, null);
        if (binding is null || capture is null || !ValidKey(binding.Key) || !Independent(binding.ActorUserId)
            || maxBytes <= 0) return unavailable;
        var actor = binding.ActorUserId;
        var context = commerce.Current;
        var store = stores.Current;
        bool Current() => Independent(actor) && ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, stores.Current) && OrderPromotionIntentScopeAuthority.Matches(binding.Scope, context, store);
        if (!Current()) return unavailable;

        var key = binding.Key;
        var prior = await ReadOwnedAsync(key, actor, maxBytes, token);
        if (!Current()) return unavailable;
        if (prior is not null)
            return CompareOriginal(prior, binding, capture, maxBytes);

        // Null is not absence: independently prove the primary has no existing H0/S14 operation.
        if (!await ProveAbsentAsync(key, actor, token))
        {
            // An exact concurrent writer may have committed between the two reads. Recover
            // its original once; other-key/corrupt/replica outcomes still fail closed.
            if (!Current()) return unavailable;
            var concurrent = await ReadOwnedAsync(key, actor, maxBytes, token);
            return Current() && concurrent is not null
                ? CompareOriginal(concurrent, binding, capture, maxBytes) : unavailable;
        }
        if (!Current()) return unavailable;

        var envelope = new OrderPromotionCheckoutCaptureEnvelope(OrderPromotionCheckoutCaptureCodec.SchemaVersion,
            binding, capture, clock.UtcNow.ToUniversalTime());
        var encoded = OrderPromotionCheckoutCaptureCodec.Encode(envelope, maxBytes);
        if (encoded is null || !Current() || clock.UtcNow >= binding.QuoteValidUntil
            || capture.CartExpiresAt is { } expiry && clock.UtcNow >= expiry)
            return unavailable;

        // The unique operation, checkout, intent, claim and actor/store/cart keys are the atomic arbiters.
        // A losing insert never changes the original capture or mints another identity.
        var deadline = capture.CartExpiresAt is { } cartDeadline && cartDeadline < binding.QuoteValidUntil
            ? cartDeadline : binding.QuoteValidUntil;
        foreach (var group in capture.ShippingGroups)
            if (group.Plan.AcceptedEvidence?.CarrierQuote is { } carrier && carrier.FreshUntilUtc < deadline)
                deadline = carrier.FreshUntilUtc;
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "order".promotion_checkout_captures
                (operation_id,intent_id,claim_id,checkout_id,cart_id,actor_user_id,store_id,cart_version,
                 schema_version,acceptance_reference,payable_fingerprint,payload_fingerprint,payload,captured_at_utc_ticks)
            SELECT {key.OperationId},{key.IntentId},{key.ClaimId},{key.CheckoutId},{key.CartId},{actor},
                {binding.Scope.StoreId},{binding.CartVersion},{envelope.SchemaVersion},{binding.AcceptanceReference},
                {binding.PayableFingerprint},{encoded.Fingerprint},{encoded.Payload},{envelope.CapturedAt.UtcDateTime.Ticks}
            WHERE NOT pg_is_in_recovery() AND clock_timestamp() < {deadline}
            ON CONFLICT DO NOTHING
            """, token);
        if (!Current() || inserted is not (0 or 1)) return unavailable;

        // Always read independently from the primary, including after a lost insert race. No partial
        // "stored" success from the command row count, and no exposure of another key/actor winner.
        var winner = await ReadOwnedAsync(key, actor, maxBytes, token);
        if (!Current() || winner is null) return unavailable;
        if (inserted == 1)
            return winner.Fingerprint == encoded.Fingerprint
                ? new(OrderPromotionCheckoutCaptureOutcome.Stored, winner) : unavailable;
        return CompareOriginal(winner, binding, capture, maxBytes);
    }

    /// <summary>Same original timestamp, exact content comparison (not a new proof or persisted fingerprint).
    /// Calling this with changed accepted material never mutates the existing row.</summary>
    internal static OrderPromotionCheckoutCaptureWriteResult CompareOriginal(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionCheckoutAcceptanceBinding binding, StorefrontPromotionAcceptanceQuoteCapture capture, int maxBytes)
    {
        var candidate = OrderPromotionCheckoutCaptureCodec.Encode(new(OrderPromotionCheckoutCaptureCodec.SchemaVersion,
            binding, capture, original.Envelope.CapturedAt), maxBytes);
        return candidate is not null && candidate.Fingerprint == original.Fingerprint
            ? new(OrderPromotionCheckoutCaptureOutcome.Replayed, original) : new(OrderPromotionCheckoutCaptureOutcome.Conflict, null);
    }

    private static bool ValidKey(OrderPromotionReserveLookup key) => key is not null
        && key.OperationId != Guid.Empty && key.IntentId != Guid.Empty && key.ClaimId != Guid.Empty
        && key.CheckoutId != Guid.Empty && key.CartId != Guid.Empty;
}
