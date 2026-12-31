using System.Data;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// H1 query candidate. The owner adapter binds the exact receipt key before opening
// this local snapshot. All reads are scoped, bounded and primary-only; no EF tracking,
// locks for economic execution, external RPC, write, reprice or fallback to live facts.
// The manifest store schema and registration remain gated by the H0 freeze.
internal sealed class PromotionClaimAllocationPrimaryReader(PromotionDbContext db, PromotionReserveReceiptStore receipts)
{
    internal sealed class PayloadBound
    {
        public long RowCount { get; set; }
        public long ByteCount { get; set; }
    }

    internal static bool WithinReadBudget(PromotionClaimAllocationManifest manifest, CampaignRewardWorkBudget budget)
    {
        if (manifest is not { SchemaVersion: 1, RowCount: > 0 and < int.MaxValue }
            || !CampaignCanonicalWriter.IsFingerprint(manifest.Fingerprint)) return false;
        // Bound materialization overhead before asking for bytes; this is the
        // existing shared technical budget, never a new commercial quantity cap.
        return manifest.RowCount + 1L <= budget.RemainingWork
            && 256L * (manifest.RowCount + 1L) <= budget.RemainingSnapshotBytes;
    }

    internal async Task<PromotionClaimAllocationsSnapshot?> ReadAsync(PromotionReserveReceiptStore.Key key,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!key.ReplayOnly || !receipts.Current(key) || !db.Database.IsNpgsql()
            || db.Database.CurrentTransaction is not null || db.ChangeTracker.Entries().Any()) return null;

        // Multiple bounded reads share ONE MVCC snapshot. In ReadCommitted a
        // simultaneous terminal transition could split claim and member state.
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);
        await db.Database.ExecuteSqlRawAsync("SET TRANSACTION READ ONLY", token);
        bool Current() => receipts.Current(key) && ReferenceEquals(tx, db.Database.CurrentTransaction);
        if (!Current()) return null;
        var storedReceipts = await db.Set<PromotionOperationReceiptRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_operation_receipts
            WHERE trusted_namespace = {key.Namespace} AND principal_scope = {key.Principal}
              AND operation_id = {key.OperationId} AND NOT pg_is_in_recovery()
              AND octet_length(result_payload) BETWEEN 1 AND 4096
            LIMIT 2
            """).AsNoTracking().ToArrayAsync(token);
        if (storedReceipts.Length != 1 || !Current()
            || PromotionReserveReceiptStore.Decode(key, storedReceipts[0]) is not { RejectionCode: null,
                Claim: { Status: PromotionClaimStatus.Reserved, Version: 1 } } original) return null;
        budget.ChargePayload(4096);
        var claimRows = await db.Set<PromotionClaimRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_claims
            WHERE claim_id = {key.ClaimId} AND scope_fingerprint = {key.Namespace}
              AND checkout_id = {key.CheckoutId} AND cart_id = {key.CartId} AND order_intent_id = {key.OrderIntentId}
              AND actor_user_id = {key.Subject.ActorUserId} AND customer_id = {key.Subject.CustomerId}
              AND guest_binding IS NULL AND NOT pg_is_in_recovery()
            LIMIT 2
            """).AsNoTracking().ToArrayAsync(token);
        if (claimRows.Length != 1 || !Current()) return null;
        var claim = claimRows[0];
        if (storedReceipts[0].CommittedAt < claim.CreatedAt || !PromotionClaimAllocationManifestStore.MatchesClaim(key, claim)
            || claim is not ({ Status: "reserved", Version: 1 } or { Status: "consumed", Version: 2 })) return null;
        var members = await db.Set<PromotionClaimCampaignRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_claim_campaigns
            WHERE claim_id = {key.ClaimId} AND NOT pg_is_in_recovery()
            LIMIT 2
            """).AsNoTracking().ToArrayAsync(token);
        if (members.Length != 1 || !Current()) return null; // never choose a member or resurrect multi-campaign
        var member = members[0];
        var manifests = await new PromotionClaimAllocationManifestStore(db, receipts).ReadAsync(key.ClaimId, token);
        if (manifests.Length != 1 || !Current()
            || PromotionClaimAllocationManifestStore.ValidateStored(manifests[0], key, claim, member, original) is not { } manifest
            || !WithinReadBudget(manifest, budget)) return null;

        var limit = checked(manifest.RowCount + 1);
        // Inspect count and UTF-8 byte length at the database BEFORE transferring
        // snapshot text, including one extra row to detect a changed complete set.
        // The claim-leading PK bounds this lookup; do not filter out a stray campaign.
        var sizes = await db.Database.SqlQuery<PayloadBound>($"""
            SELECT count(*) AS "RowCount", COALESCE(sum(octet_length(b.snapshot)::bigint), 0)::bigint AS "ByteCount"
            FROM (SELECT snapshot FROM promotion.promotion_claim_allocations
                  WHERE claim_id = {key.ClaimId} AND NOT pg_is_in_recovery()
                  ORDER BY campaign_id, ordinal LIMIT {limit}) b
            """).ToArrayAsync(token);
        if (sizes.Length != 1 || !Current() || sizes[0].RowCount != manifest.RowCount
            || sizes[0].ByteCount <= 0) return null;
        var size = sizes[0].ByteCount;
        budget.ChargeWork(limit);
        budget.ChargePayload(checked(size + 256L * limit));
        var allocations = await db.Set<PromotionClaimAllocationRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_claim_allocations
            WHERE claim_id = {key.ClaimId} AND NOT pg_is_in_recovery()
            ORDER BY campaign_id, ordinal LIMIT {limit}
            """).AsNoTracking().ToArrayAsync(token);
        if (allocations.Length != manifest.RowCount || !Current()) return null;
        // Evaluate freshness against the database clock, not the transaction start.
        var times = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).ToArrayAsync(token);
        if (times.Length != 1 || !Current()) return null;
        var typed = PromotionClaimAllocationDetailReader.ProjectVerified(manifest, claim, member, original,
            allocations, times[0], budget, token);
        if (typed is null || !Current()) return null;
        // The projection is historical evidence only. A reserved snapshot must
        // still be live when handed back; no new grant/terminal authority follows.
        var end = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).ToArrayAsync(token);
        if (end.Length != 1 || !Current() || end[0] < times[0]
            || typed.CurrentClaim.Status == PromotionClaimStatus.Reserved && end[0] >= typed.CurrentClaim.ExpiresAt)
            return null;
        await tx.RollbackAsync(token); // close the read-only snapshot, never commit effects
        return receipts.Current(key) ? typed : null;
    }
}
