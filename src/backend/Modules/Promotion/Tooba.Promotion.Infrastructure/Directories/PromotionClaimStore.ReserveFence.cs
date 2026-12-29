using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// A local row-lock preparation, not a claim writer, proof producer or a service registration.
// The eventual owner-authorized writer must hold its exact operation-receipt lock FIRST,
// retain this same transaction and commit header/member/award/share/demand/movement/receipt/outbox
// together. It must never expose a successful reserve from this preparation alone.
internal sealed partial class PromotionClaimStore(PromotionDbContext db, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce)
{
    internal sealed record ReserveFence(CampaignClaimDomainResult Domain, DateTimeOffset DatabaseNow,
        IReadOnlyList<PromotionCapacityRow> LockedRows, IReadOnlyList<ReservePublication> Publications);

    // EF scalar projection from the exact publication/state/proof/definition join under locks.
    internal sealed class ReservePublication
    {
        public Guid CampaignId { get; set; }
        public Guid RevisionId { get; set; }
        public long CommercialRevision { get; set; }
        public long PublicationVersion { get; set; }
        public long Epoch { get; set; }
        public string TermsFingerprint { get; set; } = "";
        public string PayloadHash { get; set; } = "";
        public string EvidenceHash { get; set; } = "";
        public DateTimeOffset ValidUntil { get; set; }
        public DateTimeOffset UpdatedAt { get; set; }
        public long DefinitionVersion { get; set; }
        public CampaignAcceptedLocalPublication ToLocalVersion() => new(CampaignId, RevisionId, CommercialRevision,
            TermsFingerprint, PayloadHash, PublicationVersion, Epoch);
    }

    private static ReserveFence Rejected(CampaignClaimDomainOutcome outcome) =>
        new(new(outcome), default, [], []);

    // All rows (including nonwinning and unlimited buckets) are locked in a fixed order and
    // compared against the exact freshly revalidated local fence. Nothing is inserted here:
    // a missing row requires owner-confirmed initialization, never a guessed zero balance.
    internal async Task<ReserveFence?> LockReserveAsync(PromotionReserveReceiptStore.Lease acquisition, CampaignAcceptedPlanReceipt receipt,
        CampaignCompositionPolicySnapshot policy, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var transaction = db.Database.CurrentTransaction;
        var context = commerce.Current;
        var store = storeCommerce.Current;
        if (acquisition is null || acquisition.Identity.ClaimId == Guid.Empty || receipt is not { Revalidated: true }
            || receipt.Winner.CandidateIds is not { Count: 1 }
            || policy is null || !CampaignCompositionSelectionPolicy.AllowsEconomicExecution(policy.Rules)
            || budget is null || !db.Database.IsNpgsql() || transaction is null
            || transaction.GetDbTransaction().IsolationLevel != IsolationLevel.ReadCommitted
            || db.ChangeTracker.HasChanges()) return null;
        var h = receipt.Header;
        var key = acquisition.Identity;
        var claimId = key.ClaimId;
        if (!ReferenceEquals(acquisition.Transaction, transaction) || !ReferenceEquals(key.Context, context)
            || !ReferenceEquals(key.Store, store) || key.Scope != h.Scope || key.Subject != h.Subject
            || key.CartId != h.CartId || key.CartVersion != h.CartVersion || key.CheckoutId != h.CheckoutId
            || key.OrderIntentId != h.OrderIntentId || key.AcceptedFingerprint != receipt.Hashes.PlanFingerprint
            || key.PolicyVersion != h.Policy.Version) return null;
        var expected = receipt.LocalFence;
        // The current M1 lane cannot prove Marketplace platform/consent-based participation.
        if (expected.Consents is not { Count: 0 } || expected.Publications is not { Count: > 0 }
            || expected.Buckets is not { Count: > 0 } || expected.Scope != h.Scope
            || expected.Generation != h.Generation || expected.Policy != h.Policy
            || policy.Identity != h.Policy || policy.Scope != h.Scope
            || !CampaignEconomicScopeAuthority.Matches(h.Scope, context, store)) return null;
        bool SameScope() => ReferenceEquals(transaction, db.Database.CurrentTransaction)
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, storeCommerce.Current)
            && CampaignEconomicScopeAuthority.Matches(h.Scope, context, store);
        budget.ChargeWork((long)expected.Publications.Count + expected.Buckets.Count);
        budget.ChargePayload(128L * expected.Publications.Count + 128L * expected.Buckets.Count);
        var publications = new Dictionary<Guid, CampaignAcceptedLocalPublication>();
        var revisions = new HashSet<Guid>();
        foreach (var p in expected.Publications)
        {
            token.ThrowIfCancellationRequested();
            if (p is null || p.CampaignId == Guid.Empty || p.RevisionId == Guid.Empty
                || !publications.TryAdd(p.CampaignId, p) || !revisions.Add(p.RevisionId)) return null;
        }
        var winner = receipt.Winner.CandidateIds[0];
        if (!publications.TryGetValue(winner.CampaignId, out var selected) || selected.RevisionId != winner.RevisionId)
            return null;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var b in expected.Buckets)
        {
            token.ThrowIfCancellationRequested();
            if (b is null || !CampaignCapacityBucketKey.Matches(b.Identity, b.BucketKey, b.Scale)
                || !publications.ContainsKey(b.Identity.CampaignId) || !keys.Add(b.BucketKey)) return null;
            budget.ChargePayload(4L * b.BucketKey.Length);
        }
        var campaignIds = publications.Keys.ToArray();
        var bucketKeys = keys.ToArray();
        var hash = CampaignEconomicPublicationPolicy.ScopeHash(h.Scope, budget, token);
        // Shared generation is compatible with other reserves. Authoring/revocation require
        // the existing exclusive generation fence; no exclusive global lock for a reserve.
        var generation = await db.Database.SqlQuery<long>($"""
            SELECT version AS "Value" FROM promotion.promotion_generation WHERE id = 1 FOR SHARE
            """).ToArrayAsync(token);
        if (generation.Length != 1 || !SameScope()) return null;
        if (generation[0] != expected.Generation) return Rejected(CampaignClaimDomainOutcome.RepriceRequired);
        var edition = h.Scope.Edition.ToString();
        var marketplace = h.Scope.Edition == ToobaEdition.Marketplace;
        // Lock commercial/state rows in stable campaign order. Everything else in the join
        // is immutable under the generation fence. No reward payload or proof JSON is loaded.
        var current = await db.Database.SqlQuery<ReservePublication>($"""
            SELECT s.campaign_id AS "CampaignId", p.revision_id AS "RevisionId",
                   s.commercial_revision AS "CommercialRevision", p.publication_version AS "PublicationVersion",
                   s.epoch AS "Epoch", p.terms_fingerprint AS "TermsFingerprint", p.payload_hash AS "PayloadHash",
                   proof.evidence_hash AS "EvidenceHash", proof.valid_until AS "ValidUntil",
                   s.updated_at AS "UpdatedAt", d.definition_version AS "DefinitionVersion"
            FROM promotion.campaign_execution_state s
            JOIN promotion.commercial_campaigns c ON c.campaign_id = s.campaign_id
            JOIN promotion.campaign_publications p ON p.campaign_id = s.campaign_id AND p.revision_id = s.current_revision_id
            JOIN promotion.campaign_economic_admission_proofs proof ON proof.campaign_id = s.campaign_id AND proof.epoch = s.epoch
            JOIN promotion.campaign_capacity_definitions d ON d.campaign_id = s.campaign_id
            WHERE s.campaign_id = ANY({campaignIds}) AND s.admission_open
              AND s.commercial_revision = c.revision AND proof.revision_id = p.revision_id
              AND proof.commercial_revision = s.commercial_revision AND proof.evidence_hash = s.admission_evidence_hash
              AND proof.valid_until = s.admission_valid_until AND d.definition_hash = p.capacity_definition_hash
              AND p.scope_fingerprint = {hash} AND p.deployment_id = {h.Scope.DeploymentId}
              AND p.edition = {edition} AND p.tenant_id IS NOT DISTINCT FROM {h.Scope.TenantId}
              AND p.store_id = {h.Scope.StoreId} AND p.market = {h.Scope.Market}
              AND p.policy_version = {policy.Version} AND p.policy_fingerprint = {policy.Fingerprint}
              AND p.currency = {h.Currency} AND p.currency_scale = {h.CurrencyScale}
              AND d.currency = p.currency AND d.currency_scale = p.currency_scale
              AND (NOT {marketplace} OR c.seller_party_id IS NOT NULL)
              AND NOT EXISTS (SELECT 1 FROM promotion.campaign_economic_policy_revocations r
                  WHERE r.scope_fingerprint = p.scope_fingerprint AND r.policy_version = p.policy_version
                    AND r.policy_fingerprint = p.policy_fingerprint)
            ORDER BY s.campaign_id FOR SHARE OF c, s
            """).ToArrayAsync(token);
        if (!SameScope()) return null;
        if (current.Length != publications.Count) return Rejected(CampaignClaimDomainOutcome.RepriceRequired);
        var definitions = new Dictionary<Guid, long>();
        foreach (var row in current)
        {
            token.ThrowIfCancellationRequested();
            if (!publications.TryGetValue(row.CampaignId, out var prior) || row.ToLocalVersion() != prior
                || row.DefinitionVersion <= 0 || !CampaignCanonicalWriter.IsFingerprint(row.EvidenceHash)
                || !definitions.TryAdd(row.CampaignId, row.DefinitionVersion)) return null;
        }
        // Claim/checkout uniqueness is checked before bucket locks. A concurrent absent-row
        // race is still arbitrated by the existing unique indexes in the future atomic writer.
        var collisions = await db.Database.SqlQuery<Guid>($"""
            SELECT claim_id AS "Value" FROM promotion.promotion_claims
            WHERE claim_id = {claimId} OR (status IN ('reserved','consumed')
                AND (checkout_id = {h.CheckoutId} OR order_intent_id = {h.OrderIntentId}))
            ORDER BY claim_id FOR UPDATE
            """).ToArrayAsync(token);
        if (!SameScope()) return null;
        if (collisions.Length != 0) return Rejected(CampaignClaimDomainOutcome.Conflict);
        var rows = await db.Set<PromotionCapacityRow>().FromSqlInterpolated($"""
            SELECT * FROM promotion.promotion_capacity
            WHERE campaign_id = ANY({campaignIds}) AND bucket_key = ANY({bucketKeys})
            ORDER BY bucket_key COLLATE "C" FOR UPDATE
            """).AsNoTracking().ToArrayAsync(token);
        if (rows.Length != keys.Count || !SameScope()) return null;
        // clock_timestamp(), not transaction-start time: lock wait must not extend the acceptance window.
        var times = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value"
            """).ToArrayAsync(token);
        if (times.Length != 1 || !SameScope()) return null;
        var now = times[0];
        if (now < key.ValidFrom || now >= key.ValidUntil) return null;
        if (!policy.IsCurrent(expected.Policy, expected.Scope, now)
            || current.Any(x => x.ValidUntil <= now || x.ValidUntil < h.AcceptedUntil || x.UpdatedAt > now))
            return Rejected(CampaignClaimDomainOutcome.RepriceRequired);
        var actualBuckets = new List<CampaignAcceptedLocalBucket>(rows.Length);
        var balances = new List<CampaignClaimBucketBalance>(rows.Length);
        foreach (var row in rows)
        {
            token.ThrowIfCancellationRequested();
            if (!definitions.TryGetValue(row.CampaignId, out var version) || row.DefinitionVersion != version
                || !keys.Remove(row.BucketKey)) return null;
            var identity = new CampaignSelectedMovementIdentity((CampaignSelectedMovementKind)row.Kind,
                row.CampaignId, row.Currency, row.FunderRole, row.ProviderId, row.CustomerId, row.Period, row.WindowStart);
            var balance = new CampaignClaimBucketBalance(row.BucketKey, identity, row.Scale, row.LimitMode,
                row.EffectiveLimitUnits, row.Reserved, row.Consumed, row.Version);
            if (!CampaignClaimLifecycle.TryAvailable(balance, out var available)) return null;
            actualBuckets.Add(new(row.BucketKey, identity, row.Version, row.LimitMode, row.EffectiveLimitUnits,
                available, row.Scale, row.WindowEnd));
            balances.Add(balance);
        }
        var actual = new CampaignAcceptedLocalVersions(h.Scope, generation[0], h.Policy,
            current.Select(x => x.ToLocalVersion()).ToArray(), actualBuckets, []);
        var domain = CampaignClaimLifecycle.Reserve(claimId, receipt, actual, balances, now, budget, token);
        return SameScope() ? new(domain, now, rows, current) : null;
    }
}
