using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Persistence;
using Tooba.Persistence;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

internal enum OrderPromotionStockPreparationStatus { Unknown, Absent, Original, Conflict }
internal sealed record OrderPromotionStockPreparationResult(OrderPromotionStockPreparationStatus Status,
    OrderPromotionStockPreparation? Preparation);

/// <summary>Durable original physical vector BEFORE Inventory write; exact scoped primary
/// read only on replay, no current owner-policy read, replacement deadline, price or repair.</summary>
internal sealed class OrderPromotionStockPreparationStore(OrderDbContext db,
    ICurrentCommerceContext commerce, ICurrentAuthenticatedUser user, IDatabaseConnectionResolver database,
    ICurrentStoreCommerceContext stores, OrderPromotionStockPreparationProducer producer)
{
    private static readonly JsonSerializerOptions Json = new()
    { MaxDepth = 32, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    private static OrderPromotionStockPreparationResult Result(OrderPromotionStockPreparationStatus status,
        OrderPromotionStockPreparation? preparation = null) => new(status, preparation);

    internal async Task<OrderPromotionStockPreparationResult> ReadAsync(
        OriginalOrderPromotionCheckoutCapture original, int maxBytes, int rowBudget, CancellationToken token)
    {
        if (!Owns(original, independent: true) || maxBytes <= 0 || rowBudget is <= 0 or int.MaxValue)
            return Result(OrderPromotionStockPreparationStatus.Unknown);
        if (!await ExactCaptureAsync(original, token))
            return Result(OrderPromotionStockPreparationStatus.Unknown);
        var b = original.Envelope.Binding; var key = b.Key;
        var row = await db.Set<OrderPromotionStockPreparationRow>().FromSqlInterpolated($"""
            SELECT * FROM "order".promotion_stock_preparations
            WHERE operation_id={key.OperationId} AND checkout_id={key.CheckoutId} AND cart_id={key.CartId}
                AND actor_user_id={b.ActorUserId} AND store_id={b.Scope.StoreId}
                AND original_capture_fingerprint={original.Fingerprint} AND octet_length(payload)<={maxBytes}
                AND NOT pg_is_in_recovery()
            """).AsNoTracking().SingleOrDefaultAsync(token);
        if (!Owns(original, independent: true)) return Result(OrderPromotionStockPreparationStatus.Unknown);
        if (row is null)
        {
            // Separate bounded indexed presence proof. A corrupt/oversized/foreign row is
            // UNKNOWN/Conflict, not absence. Concurrent insert is serialized on write.
            if (await db.Set<OrderPromotionStockPreparationRow>().AsNoTracking()
                .AnyAsync(x => x.OperationId == key.OperationId || x.CheckoutId == key.CheckoutId || x.CartId == key.CartId, token))
                return Result(OrderPromotionStockPreparationStatus.Conflict);
            return await ExactCaptureAsync(original, token) && Owns(original, independent: true)
                ? Result(OrderPromotionStockPreparationStatus.Absent) : Result(OrderPromotionStockPreparationStatus.Unknown);
        }
        var payload = Decode(original, row, maxBytes, rowBudget);
        return payload is null ? Result(OrderPromotionStockPreparationStatus.Unknown)
            : Result(OrderPromotionStockPreparationStatus.Original, payload);
    }

    /// <summary>Fresh explicit continuation only. A strict recovery-only caller must ONLY
    /// ReadAsync. Original authority/H1 already obtained from actual primary owners.</summary>
    internal async Task<OrderPromotionStockPreparationResult> PrepareNewAsync(
        OriginalOrderPromotionCheckoutCapture original, OrderPromotionReserveAuthority? authority,
        OrderPromotionReserveReceipt? reserve, PromotionClaimAllocationsSnapshot? h1,
        int maxBytes, int rowBudget, CancellationToken token)
    {
        var prior = await ReadAsync(original, maxBytes, rowBudget, token);
        if (prior.Status != OrderPromotionStockPreparationStatus.Absent) return prior;
        var now = await DbNowAsync(token);
        var proposed = now == default ? null : await producer.PrepareAsync(original, authority, reserve, h1, now, rowBudget, token);
        if (proposed is null || !Owns(original, independent: true) || !Valid(original, proposed, rowBudget))
            return Result(OrderPromotionStockPreparationStatus.Unknown);
        var payload = JsonSerializer.Serialize(proposed, Json);
        var bytes = Encoding.UTF8.GetBytes(payload);
        if (bytes.Length > maxBytes) return Result(OrderPromotionStockPreparationStatus.Unknown);
        var digest = Digest(bytes);
        var b = original.Envelope.Binding; var key = b.Key;
        await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token))
        {
            var lockKey = $"order.promotion-checkout.cart:{key.CartId:N}";
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", token);
            var lockedNow = await DbNowAsync(token);
            if (lockedNow == default || !Owns(original, independent: false) || !await ExactCaptureAsync(original, token)
                || OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, lockedNow, rowBudget) is null
                || lockedNow >= proposed.Stock.ExpiresAt)
                return Result(OrderPromotionStockPreparationStatus.Unknown);
            // Recheck actual owning S14 intent under its row lock before persisting a proposal.
            if (!b.IsNoEligible)
            {
                var intent = await db.AcceptedPromotionIntents.FromSqlInterpolated($"""
                    SELECT * FROM "order".accepted_promotion_intents
                    WHERE operation_id={key.OperationId} AND intent_id={key.IntentId} AND claim_id={key.ClaimId}
                        AND checkout_id={key.CheckoutId} AND cart_id={key.CartId} AND actor_user_id={b.ActorUserId}
                        AND store_id={b.Scope.StoreId} AND NOT pg_is_in_recovery()
                    FOR UPDATE
                    """).AsNoTracking().SingleOrDefaultAsync(token);
                if (intent is null || intent.Status != "Reserved" || intent.PromotionLifecycleFencedAt is null
                    || intent.PromotionCheckoutCreatedAt is not null || intent.PromotionExpiryBarrierAt is not null
                    || intent.PromotionCancelledAt is not null || intent.AcceptedPlanFingerprint != authority?.AcceptedPlanFingerprint
                    || AcceptedPromotionIntentMaterialCodec.Decode(intent) is not { } material
                    || AcceptedPromotionIntentMaterialCodec.ReadOriginalReservedReceipt(intent, material) != reserve)
                    return Result(OrderPromotionStockPreparationStatus.Unknown);
            }
            else if (await db.AcceptedPromotionIntents.AsNoTracking().AnyAsync(x => x.CartId == key.CartId
                || x.CheckoutId == key.CheckoutId || x.OperationId == key.OperationId, token))
                return Result(OrderPromotionStockPreparationStatus.Conflict);
            if (await db.Checkouts.AsNoTracking().AnyAsync(x => x.CheckoutId == key.CheckoutId || x.CartId == key.CartId, token))
                return Result(OrderPromotionStockPreparationStatus.Conflict);
            // A concurrent exact origin may have won. Never overwrite or adopt caller-supplied
            // material; return its independently decoded original below, never the staged proposal.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "order".promotion_stock_preparations
                    (operation_id,checkout_id,cart_id,actor_user_id,store_id,original_capture_fingerprint,
                     payload_fingerprint,payload,prepared_at_utc_ticks)
                SELECT {key.OperationId},{key.CheckoutId},{key.CartId},{b.ActorUserId},{b.Scope.StoreId},{original.Fingerprint},
                    {digest},{payload},{proposed.PreparedAt.UtcDateTime.Ticks} WHERE NOT pg_is_in_recovery()
                ON CONFLICT DO NOTHING
                """, token);
            await tx.CommitAsync(token);
        }
        return await ReadAsync(original, maxBytes, rowBudget, token);
    }

    private bool Owns(OriginalOrderPromotionCheckoutCapture original, bool independent) =>
        original?.Envelope.Binding is { } b && user.IsAuthenticated && user.UserId == b.ActorUserId
        && System.Transactions.Transaction.Current is null && db.Database.IsNpgsql()
        && (!independent || db.Database.CurrentTransaction is null && !db.ChangeTracker.Entries().Any())
        && OrderPromotionIntentScopeAuthority.Matches(b.Scope, commerce.Current, stores.Current)
        && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);

    private Task<bool> ExactCaptureAsync(OriginalOrderPromotionCheckoutCapture original, CancellationToken token)
    {
        var b = original.Envelope.Binding; var key = b.Key;
        return db.Database.SqlQuery<bool>($"""
            SELECT NOT pg_is_in_recovery() AND EXISTS (
                SELECT 1 FROM "order".promotion_checkout_captures WHERE operation_id={key.OperationId}
                    AND checkout_id={key.CheckoutId} AND cart_id={key.CartId} AND intent_id={key.IntentId}
                    AND claim_id={key.ClaimId} AND actor_user_id={b.ActorUserId} AND store_id={b.Scope.StoreId}
                    AND payload_fingerprint={original.Fingerprint} AND schema_version={original.Envelope.SchemaVersion}
                    AND cart_version={b.CartVersion}) AS "Value"
            """).SingleAsync(token);
    }

    private Task<DateTimeOffset> DbNowAsync(CancellationToken token) =>
        db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).SingleOrDefaultAsync(token);

    private static string Digest(byte[] bytes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes("order.promotion-stock-preparation.v1:"));
        hash.AppendData(bytes);
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static OrderPromotionStockPreparation? Decode(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionStockPreparationRow row, int maxBytes, int rowBudget)
    {
        try
        {
            var bytes = Encoding.UTF8.GetBytes(row.Payload);
            if (bytes.Length > maxBytes || Digest(bytes) != row.PayloadFingerprint) return null;
            var plan = JsonSerializer.Deserialize<OrderPromotionStockPreparation>(bytes, Json);
            return plan is not null && plan.PreparedAt.UtcDateTime.Ticks == row.PreparedAtUtcTicks
                && Valid(original, plan, rowBudget) ? plan : null;
        }
        catch (Exception e) when (e is JsonException or ArgumentException or OverflowException or NotSupportedException)
        { return null; }
    }

    internal static bool Valid(OriginalOrderPromotionCheckoutCapture original, OrderPromotionStockPreparation plan, int rowBudget)
    {
        var b = original.Envelope.Binding;
        if (plan.SchemaVersion != 1 || plan.PreparedAt < original.Envelope.CapturedAt || plan.PreparedAt >= b.QuoteValidUntil
            || plan.PreparedAt.Offset != TimeSpan.Zero || plan.Stock is not { } s || plan.CyclePolicy is not { } policy
            || policy.InitialHoldMinutes <= 0 || policy.RetryHoldMinutes <= 0 || policy.MaxCycles <= 0
            || string.IsNullOrWhiteSpace(policy.Source) || s.ExpiresAt != plan.PreparedAt.AddMinutes(policy.InitialHoldMinutes)
            || s.OperationId != b.Key.OperationId || s.CheckoutId != b.Key.CheckoutId || s.CartId != b.Key.CartId
            || s.CartVersion != b.CartVersion || s.ActorUserId != b.ActorUserId
            || s.OriginalCaptureFingerprint != original.Fingerprint || string.IsNullOrWhiteSpace(s.ScopeFingerprint)
            || (b.IsNoEligible != (s.ClaimAllocationFingerprint is null)) || s.Lines is null || plan.Lines is null
            || s.Lines.Count == 0 || s.Lines.Count > rowBudget || plan.Lines.Count != s.Lines.Count) return false;
        var ids = new HashSet<Guid>();
        long total = 0;
        foreach (var line in s.Lines)
            if (line is null || line.OrderLineId == Guid.Empty || !ids.Add(line.OrderLineId)
                || line.Components is null || line.Components.Count == 0 || (total += line.Components.Count) > rowBudget)
                return false;
        return plan.Lines.All(x => x is not null && x.ReferenceVariantId != Guid.Empty && x.QuantityPolicy is not null
            && ids.Remove(x.OrderLineId)) && ids.Count == 0;
    }
}
