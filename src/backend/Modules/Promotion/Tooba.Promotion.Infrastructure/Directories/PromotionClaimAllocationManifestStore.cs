using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// H1 storage candidate, intentionally NOT installed in the EF model or called by
// the current reserve writer. A separate immutable row keeps the existing v1
// receipt bytes/schema and its immutable-finalization trigger unchanged.
// The H0 freeze must approve the table, FK to exact receipt and claim/member,
// INSERT-only/retention guards and migration before this seam is connected.
internal sealed class PromotionClaimAllocationManifestStore(PromotionDbContext db, PromotionReserveReceiptStore receipts)
{
    internal sealed class Stored
    {
        public Guid ClaimId { get; set; }
        public Guid CampaignId { get; set; }
        public string TrustedNamespace { get; set; } = "";
        public string PrincipalScope { get; set; } = "";
        public Guid ReserveOperationId { get; set; }
        public Guid ReservedEventId { get; set; }
        public int SchemaVersion { get; set; }
        public int RowCount { get; set; }
        public string Fingerprint { get; set; } = "";
        public DateTimeOffset CreatedAt { get; set; }
    }

    // Same exact owner/intent/accepted material, whether current v1 Reserved
    // or v2 Consumed. No lookup by bare receipt ID or caller-provided namespace.
    internal static bool MatchesClaim(PromotionReserveReceiptStore.Key key, PromotionClaimRow claim) =>
        claim.ClaimId == key.ClaimId && claim.ScopeFingerprint == key.Namespace
        && claim.ActorUserId == key.Subject.ActorUserId && claim.CustomerId == key.Subject.CustomerId
        && claim.GuestBinding is null && key.Subject.GuestBinding is null
        && claim.CartId == key.CartId && claim.CartVersion == key.CartVersion
        && claim.CheckoutId == key.CheckoutId && claim.OrderIntentId == key.OrderIntentId
        && claim.PlanId == key.PlanId && claim.AcceptedFingerprint == key.AcceptedFingerprint
        && claim.PolicyVersion == key.PolicyVersion && claim.PolicyFingerprint == key.PolicyFingerprint
        && claim.Generation == key.Generation && claim.Currency == key.Currency && claim.CurrencyScale == key.CurrencyScale
        && claim.AcceptedFrom == key.AcceptedFrom && claim.ExpiresAt == key.AcceptedUntil;

    private static bool MatchesReceipt(PromotionReserveReceiptStore.Key key, PromotionClaimReceipt receipt) =>
        receipt.OperationId == key.OperationId && receipt.ClaimId == key.ClaimId
        && receipt.EventId == key.ReservedEventId && receipt.RejectionCode is null
        && receipt.Claim is { Status: PromotionClaimStatus.Reserved, Version: 1 } original
        && original.ClaimId == key.ClaimId && original.CheckoutId == key.CheckoutId && original.ExpiresAt == key.AcceptedUntil;

    // Capture only the exact graph staged by the original positive reserve, using
    // the actual DB timestamp and deterministic event/receipt, never a later read.
    internal static Stored? Capture(PromotionReserveReceiptStore.Key key, PromotionClaimRow claim,
        PromotionClaimCampaignRow campaign, PromotionClaimReceipt receipt, IReadOnlyList<PromotionClaimAllocationRow> rows,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (key.ReplayOnly || !MatchesClaim(key, claim) || !MatchesReceipt(key, receipt)
            || !CampaignCanonicalWriter.IsFingerprint(key.Namespace)
            || !CampaignCanonicalWriter.IsFingerprint(key.Principal)
            || key.OperationId == Guid.Empty || key.ReservedEventId == Guid.Empty) return null;
        var manifest = PromotionClaimAllocationIntegrity.CaptureAtReserve(claim, campaign, receipt, rows, budget, token);
        return manifest is null ? null : new()
        {
            ClaimId = claim.ClaimId, CampaignId = campaign.CampaignId, TrustedNamespace = key.Namespace,
            PrincipalScope = key.Principal, ReserveOperationId = key.OperationId, ReservedEventId = key.ReservedEventId,
            SchemaVersion = manifest.SchemaVersion, RowCount = manifest.RowCount, Fingerprint = manifest.Fingerprint,
            CreatedAt = claim.CreatedAt
        };
    }

    internal static PromotionClaimAllocationManifest? ValidateStored(Stored? row, PromotionReserveReceiptStore.Key key,
        PromotionClaimRow claim, PromotionClaimCampaignRow campaign, PromotionClaimReceipt receipt)
    {
        if (!key.ReplayOnly || row is null || !MatchesClaim(key, claim) || !MatchesReceipt(key, receipt)
            || row.ClaimId != claim.ClaimId || row.CampaignId != campaign.CampaignId || campaign.ClaimId != claim.ClaimId
            || row.TrustedNamespace != key.Namespace || row.PrincipalScope != key.Principal
            || row.ReserveOperationId != receipt.OperationId || row.ReservedEventId != receipt.EventId
            || row.CreatedAt != claim.CreatedAt || row.SchemaVersion != 1 || row.RowCount <= 0
            || !CampaignCanonicalWriter.IsFingerprint(row.Fingerprint)) return null;
        return new(row.SchemaVersion, row.RowCount, row.Fingerprint);
    }

    // Future writer integration: after saving the exact staged claim/member/rows
    // (and before FinalizeAsync/COMMIT) invoke this once in the SAME reserve_effects
    // savepoint. False => rollback all effects; never recover by inserting later.
    // No ON CONFLICT, update, second transaction, or synthetic historic manifest.
    internal async Task<bool> StageReserveAsync(PromotionReserveReceiptStore.Lease lease,
        PromotionClaimRow claim, PromotionClaimCampaignRow campaign, PromotionClaimReceipt receipt,
        IReadOnlyList<PromotionClaimAllocationRow> rows, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var key = lease.Identity;
        var tx = db.Database.CurrentTransaction;
        if (tx is null || !ReferenceEquals(tx, lease.Transaction) || !receipts.Current(key)
            || tx.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted
            || db.ChangeTracker.HasChanges()) return false;
        // Already serialized, budget-bound original bytes; no owner I/O/repricing.
        var value = Capture(key, claim, campaign, receipt, rows, budget, token);
        if (value is null || value.RowCount == int.MaxValue) return false;
        int limit = value.RowCount + 1;
        budget.ChargeWork(limit);
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO promotion.promotion_claim_allocation_manifests
                (claim_id, campaign_id, trusted_namespace, principal_scope, reserve_operation_id,
                 reserved_event_id, schema_version, row_count, fingerprint, created_at)
            SELECT c.claim_id, m.campaign_id, r.trusted_namespace, r.principal_scope, r.operation_id,
                   {value.ReservedEventId}, {value.SchemaVersion}, {value.RowCount}, {value.Fingerprint}, c.created_at
            FROM promotion.promotion_claims c
            JOIN promotion.promotion_claim_campaigns m ON m.claim_id = c.claim_id
            JOIN promotion.promotion_operation_receipts r
              ON r.trusted_namespace = {key.Namespace} AND r.principal_scope = {key.Principal}
             AND r.operation_id = {key.OperationId}
            WHERE c.claim_id = {key.ClaimId} AND m.campaign_id = {campaign.CampaignId}
              AND c.scope_fingerprint = {key.Namespace} AND c.checkout_id = {key.CheckoutId}
              AND c.cart_id = {key.CartId} AND c.order_intent_id = {key.OrderIntentId}
              AND c.actor_user_id = {key.Subject.ActorUserId} AND c.customer_id = {key.Subject.CustomerId}
              AND c.guest_binding IS NULL AND c.status = 'reserved' AND c.version = 1
              AND c.cart_version = {key.CartVersion} AND c.plan_id = {key.PlanId}
              AND c.accepted_fingerprint = {key.AcceptedFingerprint} AND c.policy_version = {key.PolicyVersion}
              AND c.policy_fingerprint = {key.PolicyFingerprint} AND c.generation = {key.Generation}
              AND c.currency = {key.Currency} AND c.currency_scale = {key.CurrencyScale}
              AND c.accepted_from = {key.AcceptedFrom}
              AND m.revision_id = {campaign.RevisionId} AND m.commercial_revision = {campaign.CommercialRevision}
              AND m.publication_version = {campaign.PublicationVersion} AND m.epoch = {campaign.Epoch}
              AND m.terms_fingerprint = {campaign.TermsFingerprint} AND m.payload_hash = {campaign.PayloadHash}
              AND m.policy_version = {campaign.PolicyVersion} AND m.policy_fingerprint = {campaign.PolicyFingerprint}
              AND m.evidence_hash = {campaign.EvidenceHash}
              AND m.window_from = {key.AcceptedFrom} AND m.window_until = {key.AcceptedUntil}
              AND c.created_at = {value.CreatedAt} AND c.expires_at = {key.AcceptedUntil}
              AND m.order_id IS NULL AND r.kind = 'reserve' AND r.intent_hash = {key.Intent}
              AND r.result_code = 'pending' AND r.receipt_schema = 1
              AND clock_timestamp() < c.expires_at AND NOT pg_is_in_recovery()
              AND (SELECT count(*) FROM (
                   SELECT 1 FROM promotion.promotion_claim_allocations a
                   WHERE a.claim_id = c.claim_id LIMIT {limit}) bounded) = {value.RowCount}
            """, token);
        return inserted == 1 && receipts.Current(key) && ReferenceEquals(tx, db.Database.CurrentTransaction);
    }

    // Only the owning primary snapshot reader calls this, after exact authenticated
    // receipt and claim checks. Missing table (before migration) or missing row
    // provides no H1 evidence. The returned shape contains no payload bytes.
    internal Task<Stored[]> ReadAsync(Guid claimId, CancellationToken token) =>
        db.Database.SqlQuery<Stored>($"""
            SELECT claim_id AS "ClaimId", campaign_id AS "CampaignId", trusted_namespace AS "TrustedNamespace",
                   principal_scope AS "PrincipalScope", reserve_operation_id AS "ReserveOperationId",
                   reserved_event_id AS "ReservedEventId", schema_version AS "SchemaVersion",
                   row_count AS "RowCount", fingerprint AS "Fingerprint", created_at AS "CreatedAt"
            FROM promotion.promotion_claim_allocation_manifests
            WHERE claim_id = {claimId} AND NOT pg_is_in_recovery()
              AND octet_length(trusted_namespace) = 64 AND octet_length(principal_scope) = 64
              AND octet_length(fingerprint) = 64
            LIMIT 2
            """).ToArrayAsync(token);
}
