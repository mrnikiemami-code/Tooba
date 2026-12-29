using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

internal enum ReserveReceiptDisposition { Missing, Acquired, Replay, Conflict, Unavailable }

// Internal only, after real owner authorization. No service registration or endpoint;
// in particular, the current authorizer has no verified guest binding producer.
internal sealed class PromotionReserveReceiptStore(PromotionDbContext db, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce, IClock clock)
{
    internal sealed record Key(CampaignPolicyScope Scope, CommerceContext Context, StoreCommerceContext Store,
        string Namespace, string Principal, string Intent, Guid OperationId, Guid ClaimId, Guid CheckoutId,
        Guid CartId, int CartVersion, Guid OrderIntentId, string AcceptedFingerprint, long PolicyVersion,
        CampaignPlanSubject Subject, DateTimeOffset ValidFrom, DateTimeOffset ValidUntil);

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
        if (scope is null || proof is null || subject is null || request is null || budget is null
            || !CampaignEconomicScopeAuthority.Matches(scope, context, store)
            || !ReferenceEquals(proof.Commerce, context) || proof.StoreId != scope.StoreId
            || proof.Operation != PromotionClaimOperation.Reserve || proof.OperationId != request.OperationId
            || proof.CheckoutId != request.CheckoutId || proof.ClaimId != request.ClaimId
            || proof.CartId != request.CartId || proof.OrderIntentId != request.OrderIntentId
            || proof.OrderId.HasValue || proof.OrderEventId.HasValue || proof.ValidFrom > now || proof.ValidUntil <= now
            || request.OperationId == Guid.Empty || subject.ActorUserId is not Guid actor || actor == Guid.Empty
            || proof.ActorUserId != actor || subject.GuestBinding.HasValue || subject.CustomerId == Guid.Empty
            || request.GuestSecret is not null || string.IsNullOrWhiteSpace(proof.ServicePrincipalReference)
            || string.IsNullOrWhiteSpace(proof.AuthorityReference)) return null;
        // The stable server principal and subject—not an operation ID or a raw secret—scope replay.
        using var writer = new CampaignCanonicalWriter("tooba.promotion.reserve-receipt-principal.v1", budget, token);
        writer.Scope(scope); writer.Text(proof.ServicePrincipalReference);
        CampaignPlanFingerprint.WriteSubject(writer, subject);
        var principal = writer.Complete();
        var intent = CampaignClaimIntentHash.Reserve(scope, proof.ServicePrincipalReference, subject, request, budget, token);
        return new(scope, context, store, CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, token),
            principal, intent, request.OperationId, request.ClaimId, request.CheckoutId, request.CartId,
            request.CartVersion, request.OrderIntentId, request.AcceptedPlanFingerprint, request.PolicyVersion,
            subject, proof.ValidFrom, proof.ValidUntil);
    }

    private bool Current(Key k)
    {
        var now = clock.UtcNow;
        return k is not null && db.Database.IsNpgsql()
            && ReferenceEquals(k.Context, commerce.Current) && ReferenceEquals(k.Store, storeCommerce.Current)
            && CampaignEconomicScopeAuthority.Matches(k.Scope, k.Context, k.Store)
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

    // Invoked only after genuine owner proof and fresh accepted-plan revalidation, before
    // taking generation/state/claim/bucket locks. Unique-key conflict waits for the first
    // transaction; if it committed, reread the exact immutable receipt. No new intent is run.
    internal async Task<ReceiptResult> AcquireAsync(Key key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var tx = db.Database.CurrentTransaction;
        if (!Current(key) || tx is null || tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted
            || db.ChangeTracker.HasChanges()) return new(ReserveReceiptDisposition.Unavailable);
        const string pendingPayload = "{}";
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotion.promotion_operation_receipts
                (trusted_namespace, principal_scope, operation_id, kind, intent_hash,
                 result_code, receipt_schema, result_payload, committed_at)
            SELECT {key.Namespace}, {key.Principal}, {key.OperationId}, 'reserve', {key.Intent},
                   'pending', 1, {pendingPayload}, clock_timestamp()
            WHERE clock_timestamp() >= {key.ValidFrom} AND clock_timestamp() < {key.ValidUntil}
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

    private Task<PromotionOperationReceiptRow?> FindAsync(Key key, CancellationToken token) =>
        db.Set<PromotionOperationReceiptRow>().AsNoTracking().SingleOrDefaultAsync(r =>
            r.TrustedNamespace == key.Namespace && r.PrincipalScope == key.Principal && r.OperationId == key.OperationId, token);

    private static ReceiptResult Classify(Key key, PromotionOperationReceiptRow? row)
    {
        if (row is null) return new(ReserveReceiptDisposition.Missing);
        if (row.Kind != "reserve" || row.IntentHash != key.Intent
            || row.ClaimId.HasValue && row.ClaimId != key.ClaimId)
            return new(ReserveReceiptDisposition.Conflict);
        if (row.ResultCode == "pending" || row.ReceiptSchema != 1 || string.IsNullOrWhiteSpace(row.ResultPayload))
            return new(ReserveReceiptDisposition.Unavailable);
        return new(ReserveReceiptDisposition.Replay, row);
    }
}
