using System.Data;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

internal enum ReserveReceiptDisposition { Missing, Acquired, Replay, Conflict, Unavailable }

// Internal only, after real owner authorization. No service registration or endpoint;
// in particular, the current authorizer has no verified guest binding producer.
internal sealed class PromotionReserveReceiptStore(PromotionDbContext db, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce, ICurrentAuthenticatedUser user, IClock clock)
{
    internal sealed record Key(CampaignPolicyScope Scope, CommerceContext Context, StoreCommerceContext Store,
        string Namespace, string Principal, string Intent, Guid OperationId, Guid ClaimId, Guid CheckoutId, Guid ReservedEventId,
        Guid CartId, int CartVersion, Guid OrderIntentId, string AcceptedFingerprint, long PolicyVersion,
        CampaignPlanSubject Subject, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil,
        string PolicyFingerprint, string PlanId, long Generation, string Currency, int CurrencyScale,
        DateTimeOffset AcceptedFrom, DateTimeOffset AcceptedUntil, bool ReplayOnly);

    // Only AcquireAsync returns a valid lease for a freshly inserted pending receipt in
    // the same transaction. It cannot survive commit: the deferred DB trigger rejects pending.
    internal sealed record Lease(Key Identity, IDbContextTransaction Transaction);
    internal sealed record ReceiptResult(ReserveReceiptDisposition Disposition,
        PromotionOperationReceiptRow? Stored = null, Lease? Acquisition = null);

    internal Key? Bind(CampaignPolicyScope scope, PromotionClaimAuthorization proof, CampaignPlanSubject subject,
        ReservePromotionClaimRequest request, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var store = storeCommerce.Current;
        var now = clock.UtcNow;
        if (System.Transactions.Transaction.Current is not null
            || scope is null || proof is null || subject is null || request is null || budget is null
            || !CampaignEconomicScopeAuthority.Matches(scope, context, store)
            || !ReferenceEquals(proof.Commerce, context) || proof.StoreId != scope.StoreId
            || proof.Operation != PromotionClaimOperation.Reserve || proof.OperationId != request.OperationId
            || proof.CheckoutId != request.CheckoutId || proof.ClaimId != request.ClaimId
            || proof.CartId != request.CartId || proof.OrderIntentId != request.OrderIntentId
            || proof.OrderId.HasValue || proof.OrderEventId.HasValue || proof.ValidFrom > now || proof.ValidUntil <= now
            || proof.ValidFrom.Offset != TimeSpan.Zero || proof.ValidUntil.Offset != TimeSpan.Zero
            || proof.ValidFrom.UtcTicks % 10 != 0 || proof.ValidUntil.UtcTicks % 10 != 0
            || request.OperationId == Guid.Empty || subject.ActorUserId is not Guid actor || actor == Guid.Empty
            || !user.IsAuthenticated || user.UserId != actor || proof.ActorUserId != actor
            || subject.GuestBinding.HasValue || subject.CustomerId == Guid.Empty
            || proof.ReserveBinding is not { } ownerBinding || ownerBinding.CustomerId != subject.CustomerId
            || ownerBinding.CustomerId is not Guid buyer || buyer == Guid.Empty
            || !CampaignCanonicalWriter.IsFingerprint(ownerBinding.PolicyFingerprint)
            || !CampaignCanonicalWriter.IsFingerprint(ownerBinding.PlanId) || ownerBinding.Generation <= 0
            || ownerBinding.Currency is not { Length: 3 } || !ownerBinding.Currency.All(c => c is >= 'A' and <= 'Z')
            || ownerBinding.CurrencyScale is < 0 or > 4
            || ownerBinding.AcceptedFrom.Offset != TimeSpan.Zero || ownerBinding.AcceptedUntil.Offset != TimeSpan.Zero
            || ownerBinding.AcceptedFrom.UtcTicks % 10 != 0 || ownerBinding.AcceptedUntil.UtcTicks % 10 != 0
            || ownerBinding.AcceptedUntil <= ownerBinding.AcceptedFrom || ownerBinding.AcceptedFrom > now
            || !ownerBinding.ReplayOnly && (ownerBinding.AcceptedUntil <= now || proof.ValidUntil > ownerBinding.AcceptedUntil)
            || request.GuestSecret is not null || request.Selections?.ProtectedCouponReference is not null
            || string.IsNullOrWhiteSpace(proof.ServicePrincipalReference)
            || string.IsNullOrWhiteSpace(proof.AuthorityReference)) return null;
        // The owner must attest the whole normalized intent, including market, cart version,
        // accepted plan/policy and all choices. Actor ownership alone cannot scope a receipt.
        var intent = CampaignClaimIntentHash.Reserve(scope, proof.ServicePrincipalReference, subject, request, budget, token);
        if (!string.Equals(ownerBinding.IntentHash, intent, StringComparison.Ordinal)) return null;
        // The stable server principal and subject—not an operation ID or a raw secret—scope replay.
        using var writer = new CampaignCanonicalWriter("tooba.promotion.reserve-receipt-principal.v1", budget, token);
        writer.Scope(scope); writer.Text(proof.ServicePrincipalReference);
        CampaignPlanFingerprint.WriteSubject(writer, subject);
        var principal = writer.Complete();
        var namespaceHash = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, token);
        // Same canonical event identity on first write and every authorized replay.
        using var eventHash = new CampaignCanonicalWriter("tooba.promotion.claim.reserved-event.v1", budget, token);
        eventHash.Text(namespaceHash); eventHash.Id(request.ClaimId); eventHash.Id(request.OperationId); eventHash.Number(1);
        var eventId = Guid.ParseExact(eventHash.Complete()[..32], "N");
        if (eventId == Guid.Empty) return null;
        return new(scope, context, store, namespaceHash,
            principal, intent, request.OperationId, request.ClaimId, request.CheckoutId, eventId, request.CartId,
            request.CartVersion, request.OrderIntentId, request.AcceptedPlanFingerprint, request.PolicyVersion,
            subject, proof.ValidFrom, proof.ValidUntil, ownerBinding.PolicyFingerprint, ownerBinding.PlanId, ownerBinding.Generation, ownerBinding.Currency,
            ownerBinding.CurrencyScale, ownerBinding.AcceptedFrom, ownerBinding.AcceptedUntil, ownerBinding.ReplayOnly);
    }

    private bool Current(Key k)
    {
        var now = clock.UtcNow;
        return System.Transactions.Transaction.Current is null && k is not null && db.Database.IsNpgsql()
            && ReferenceEquals(k.Context, commerce.Current) && ReferenceEquals(k.Store, storeCommerce.Current)
            && CampaignEconomicScopeAuthority.Matches(k.Scope, k.Context, k.Store)
            && user.IsAuthenticated && user.UserId == k.Subject.ActorUserId
            && k.ValidFrom <= now && now < k.ValidUntil;
    }

    // Same operation/same intent replay is checked before any time-dependent re-evaluation.
    // No read writes a receipt or changes capacity. The final owner handler must validate its
    // stored receipt payload and return the original outcome (never recompute or replay a grant).
    internal async Task<ReceiptResult> LookupAsync(Key key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Current(key) || db.Database.CurrentTransaction is not null) return new(ReserveReceiptDisposition.Unavailable);
        var row = await FindAsync(key, token);
        return Current(key) ? Classify(key, row) : new(ReserveReceiptDisposition.Unavailable);
    }

    // A failed/unknown commit is never re-executed by the server in the same invocation.
    // Read only a finalized exact receipt on the authoritative primary. The primary
    // predicate is in the lookup itself; a replica or missing row proves nothing.
    internal async Task<ReceiptResult> LookupPrimaryAsync(Key key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!Current(key) || db.Database.CurrentTransaction is not null) return new(ReserveReceiptDisposition.Unavailable);
        var row = await db.Set<PromotionOperationReceiptRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_operation_receipts
            WHERE trusted_namespace = {key.Namespace} AND principal_scope = {key.Principal}
                AND operation_id = {key.OperationId} AND NOT pg_is_in_recovery()
            """).AsNoTracking().SingleOrDefaultAsync(token);
        return Current(key) ? Classify(key, row) : new(ReserveReceiptDisposition.Unavailable);
    }

    // Invoked only after genuine owner proof and fresh accepted-plan revalidation, before
    // taking generation/state/claim/bucket locks. Unique-key conflict waits for the first
    // transaction; if it committed, reread the exact immutable receipt. No new intent is run.
    internal async Task<ReceiptResult> AcquireAsync(Key key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var tx = db.Database.CurrentTransaction;
        if (key.ReplayOnly || !Current(key) || tx is null || tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted
            || db.ChangeTracker.HasChanges()) return new(ReserveReceiptDisposition.Unavailable);
        const string pendingPayload = "{}";
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH stamp AS MATERIALIZED (SELECT clock_timestamp() AS checked_at)
            INSERT INTO promotion.promotion_operation_receipts
                (trusted_namespace, principal_scope, operation_id, kind, intent_hash,
                 result_code, receipt_schema, result_payload, committed_at)
            SELECT {key.Namespace}, {key.Principal}, {key.OperationId}, 'reserve', {key.Intent},
                   'pending', 1, {pendingPayload}, stamp.checked_at FROM stamp
            WHERE stamp.checked_at >= {key.ValidFrom} AND stamp.checked_at < {key.ValidUntil}
            ON CONFLICT (trusted_namespace, principal_scope, operation_id) DO NOTHING
            """, token);
        if (!Current(key) || !ReferenceEquals(tx, db.Database.CurrentTransaction))
            return new(ReserveReceiptDisposition.Unavailable);
        if (inserted == 1) return new(ReserveReceiptDisposition.Acquired, Acquisition: new(key, tx));
        if (inserted != 0) return new(ReserveReceiptDisposition.Unavailable);
        var prior = await FindAsync(key, token);
        return prior is not null && Current(key) && ReferenceEquals(tx, db.Database.CurrentTransaction)
            ? Classify(key, prior) : new(ReserveReceiptDisposition.Unavailable);
    }

    private static readonly JsonSerializerOptions ReceiptJson = new(JsonSerializerDefaults.Web)
    {
        MaxDepth = 12, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    // Decode only the immutable receipt from the exact verified operation. An expired
    // original reservation remains its original response; this is not a current-state read.
    internal static PromotionClaimReceipt? Decode(Key key, PromotionOperationReceiptRow row)
    {
        if (Classify(key, row).Disposition != ReserveReceiptDisposition.Replay || row.ResultPayload.Length > 4096)
            return null;
        try
        {
            var result = JsonSerializer.Deserialize<PromotionClaimReceipt>(row.ResultPayload, ReceiptJson);
            if (!ValidResult(key, result)) return null;
            return row.ResultCode == (result!.RejectionCode ?? "reserved")
                && row.ClaimId == result.Claim?.ClaimId && row.ResultVersion == result.Claim?.Version
                && row.CommittedAt.Offset == TimeSpan.Zero && row.CommittedAt.UtcTicks % 10 == 0
                && (result.Claim is null || row.CommittedAt < result.Claim.ExpiresAt)
                ? result : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool ValidResult(Key key, PromotionClaimReceipt? result)
    {
        if (result is null || result.OperationId != key.OperationId || result.ClaimId != key.ClaimId) return false;
        if (result.RejectionCode is not null)
            return result.Claim is null && result.EventId is null && result.RejectionCode is
                PromotionErrorCodes.CheckoutV2Stale or PromotionErrorCodes.CheckoutV2Capacity or PromotionErrorCodes.CheckoutV2Conflict;
        return result.Claim is { Status: PromotionClaimStatus.Reserved, Version: 1 } claim
            && claim.ClaimId == key.ClaimId && claim.CheckoutId == key.CheckoutId
            && claim.ExpiresAt.Offset == TimeSpan.Zero && claim.ExpiresAt.UtcTicks % 10 == 0
            && result.EventId == key.ReservedEventId;
    }

    // This is called only after every successful economic row/outbox has been saved in
    // the same transaction, or after an effect-free/rolled-back deterministic rejection.
    // The row cannot be finalized twice, changed after finalization or committed pending.
    internal async Task<bool> FinalizeAsync(Lease lease, PromotionClaimReceipt receipt, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var key = lease.Identity;
        if (!Current(key) || !ReferenceEquals(lease.Transaction, db.Database.CurrentTransaction)
            || !ValidResult(key, receipt) || db.ChangeTracker.HasChanges()) return false;
        var payload = JsonSerializer.Serialize(receipt, ReceiptJson);
        if (payload.Length > 4096) return false;
        var resultCode = receipt.RejectionCode ?? "reserved";
        var claimId = receipt.Claim?.ClaimId;
        var version = receipt.Claim?.Version;
        // Even a wait in SaveChanges must not extend an accepted window. For rejection
        // there is no hold; only still-valid authorization is required.
        var expiresAt = receipt.Claim?.ExpiresAt ?? key.ValidUntil;
        var updated = await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH stamp AS MATERIALIZED (SELECT clock_timestamp() AS checked_at)
            UPDATE promotion.promotion_operation_receipts
            SET result_code = {resultCode}, claim_id = {claimId}, result_version = {version},
                result_payload = {payload}, committed_at = stamp.checked_at
            FROM stamp
            WHERE trusted_namespace = {key.Namespace} AND principal_scope = {key.Principal}
                AND operation_id = {key.OperationId} AND kind = 'reserve' AND intent_hash = {key.Intent}
                AND result_code = 'pending' AND receipt_schema = 1
                AND stamp.checked_at >= {key.ValidFrom} AND stamp.checked_at < {key.ValidUntil}
                AND stamp.checked_at < {expiresAt}
            """, token);
        return updated == 1 && Current(key) && ReferenceEquals(lease.Transaction, db.Database.CurrentTransaction);
    }

    private Task<PromotionOperationReceiptRow?> FindAsync(Key key, CancellationToken token) =>
        db.Set<PromotionOperationReceiptRow>().AsNoTracking().SingleOrDefaultAsync(r =>
            r.TrustedNamespace == key.Namespace && r.PrincipalScope == key.Principal && r.OperationId == key.OperationId, token);

    private static ReceiptResult Classify(Key key, PromotionOperationReceiptRow? row)
    {
        if (row is null) return new(ReserveReceiptDisposition.Missing);
        if (row.TrustedNamespace != key.Namespace || row.PrincipalScope != key.Principal
            || row.OperationId != key.OperationId) return new(ReserveReceiptDisposition.Unavailable);
        if (row.Kind != "reserve" || row.IntentHash != key.Intent
            || row.ClaimId.HasValue && row.ClaimId != key.ClaimId)
            return new(ReserveReceiptDisposition.Conflict);
        if (row.ResultCode == "pending" || row.ReceiptSchema != 1 || string.IsNullOrWhiteSpace(row.ResultPayload))
            return new(ReserveReceiptDisposition.Unavailable);
        return new(ReserveReceiptDisposition.Replay, row);
    }
}
