using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Internal administrative operations only. All owner/key I/O is outside row
// locks. Shared generation -> exclusive scope rotation -> token; rotation
// bootstrap uses exclusive generation because the rotation row may not exist.
// Revocation is monotone and held obligations remain terminally settleable.
internal sealed partial class PromotionCouponAdministration(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, IEnumerable<IPromotionCouponAdministrationAuthority> authorities,
    IEnumerable<IPromotionCouponKeyAuthority> keyAuthority, IEnumerable<ICampaignExecutionGateVerifier> verifiers,
    PromotionCouponAdministratorPermission permission, ILogger<PromotionCouponAdministration> logger,
    PromotionOwnerGateCatalog? ownerGates = null)
{
    private sealed record Invocation(CommerceContext Commerce, StoreCommerceContext Store, Guid Actor, CampaignPolicyScope Scope);

    private Invocation? Bind(CampaignPolicyScope scope)
    {
        if (commerce.Current is not { } context || stores.Current is not { } store
            || user.UserId is not Guid actor || actor == Guid.Empty) return null;
        var invocation = new Invocation(context, store, actor, scope);
        return Current(invocation) ? invocation : null;
    }

    private bool Current(Invocation x) => System.Transactions.Transaction.Current is null && user.IsAuthenticated
        && user.UserId == x.Actor && ReferenceEquals(commerce.Current, x.Commerce)
        && ReferenceEquals(stores.Current, x.Store) && CampaignEconomicScopeAuthority.Matches(x.Scope, x.Commerce, x.Store);

    private bool Safe(PromotionDbContext db, Invocation x) => Current(x) && PromotionCouponAdmissionStore.SafeContext(db)
        && string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database), StringComparison.Ordinal);

    private static T? One<T>(IEnumerable<T> values) where T : class
    {
        var selected = values.Take(2).ToArray();
        return selected.Length == 1 ? selected[0] : null;
    }
    private static bool Window(string reference, DateTimeOffset from, DateTimeOffset until, DateTimeOffset now) =>
        reference is { Length: > 0 and <= 256 } && !string.IsNullOrWhiteSpace(reference)
        && from.UtcTicks % 10 == 0 && until.UtcTicks % 10 == 0 && from <= now && now < until;

    private static async Task<bool> GenerationAsync(PromotionDbContext db, bool exclusive, CancellationToken ct)
    {
        FormattableString query = exclusive ? (FormattableString)$"""
            SELECT version AS "Value" FROM promotion.promotion_generation WHERE id=1 AND NOT pg_is_in_recovery() FOR UPDATE
            """ : (FormattableString)$"""
            SELECT version AS "Value" FROM promotion.promotion_generation WHERE id=1 AND NOT pg_is_in_recovery() FOR SHARE
            """;
        return (await db.Database.SqlQuery<long>(query).ToArrayAsync(ct)) is [> 0];
    }

    // Stable token id comes from the owner. A retry can never reset counters.
    // At most two alias seeks are performed before the current-only insertion.
    internal async Task<bool> IssueAsync(CampaignCouponTokenFacts requested, string? raw,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!CampaignCouponTokenPolicy.HasValidShape(requested) || requested.Revoked || requested.Version != 1
            || requested.Reserved != 0 || requested.Spent != 0 || requested.AssignedSubject?.GuestBinding is not null
            || budget is null || Bind(requested.Scope) is not { } invocation
            || One(authorities) is not { } owner || One(keyAuthority) is not { } keyReader) return false;
        try
        {
            if (!await permission.AllowsAsync(invocation.Actor, budget, ct) || !Current(invocation)) return false;
            var ns = CampaignEconomicPublicationPolicy.ScopeHash(requested.Scope, budget, ct);
            using var keys = await keyReader.ReadAsync(requested.Scope, ct);
            if (keys is null || !Current(invocation)) return false;
            await using var db = new PromotionDbContext(options);
            if (!Safe(db, invocation)) return false;
            var reader = new PromotionCouponAdmissionStore(db);
            var observed = await reader.PrimaryNowAsync(ct);
            if (observed is null) return false;
            var aliases = keys.Aliases(ns, raw, observed.Value);
            if (aliases is null) return false;
            var approval = await owner.AuthorizeIssueAsync(invocation.Actor, requested, keys.Generation, aliases[0], ct);
            if (approval is null || approval.Token != requested || approval.RotationGeneration != keys.Generation
                || approval.CurrentKeyVersion != keys.CurrentVersion || !approval.CodeIdentityVerified
                || !Window(approval.ProofReference, approval.ValidFrom, approval.ValidUntil, observed.Value)
                || approval.Policy is null || !approval.Policy.IsCurrent(requested.Policy, requested.Scope, observed.Value)
                || !CampaignCompositionSelectionPolicy.AllowsEconomicExecution(approval.Policy.Rules)
                || requested.ValidUntil > approval.Policy.EffectiveTo || !Current(invocation)) return false;
            var gates = await PromotionOwnerGateCatalog.EvaluateAsync(ownerGates,
                new(requested.CampaignId, requested.RevisionId, requested.CommercialRevision, requested.Scope,
                    requested.Policy, observed.Value), approval.Policy, PromotionProtectedCouponUseCase.RequiredGates,
                verifiers, budget, ct);
            if (gates is not { AllSatisfied: true } || !Current(invocation)
                || !await permission.AllowsAsync(invocation.Actor, budget, ct) || !Current(invocation)) return false;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", ct);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", ct);
            if (!await GenerationAsync(db, false, ct) || !await reader.RotationMatchesAsync(ns, keys, true, ct)
                || !Current(invocation)) return false;
            var now = await reader.PrimaryNowAsync(ct);
            if (now is null || !Window(approval.ProofReference, approval.ValidFrom, approval.ValidUntil, now.Value)
                || !approval.Policy.IsCurrent(requested.Policy, requested.Scope, now.Value)
                || gates.Decisions.Any(x => x.EffectiveFrom > now.Value || x.EffectiveTo <= now.Value)
                || requested.ValidUntil <= now.Value
                || keys.PreviousUntil is { } grace && observed.Value < grace && now.Value >= grace
                || !await PublicationAsync(db, requested, ns, now.Value, ct)) return false;
            var match = await reader.LookupAsync(ns, aliases, ct);
            if (match.Ambiguous || match.TokenId.HasValue && match.TokenId != requested.TokenId) return false;
            // Lock existing token only after the per-scope rotation fence. No token/bucket
            // lock is held while asking the owner to approve a code or obtain keys.
            var existing = await db.Set<PromotionCouponTokenRow>().FromSqlInterpolated($"""
                SELECT * FROM promotion.promotion_coupon_tokens WHERE token_id={requested.TokenId} FOR UPDATE
                """).AsNoTracking().SingleOrDefaultAsync(ct);
            if (existing is null)
            {
                if (match.TokenId is not null || !approval.ZeroOpeningObligationVerified) return false;
                db.Add(new PromotionCouponTokenRow
                {
                    TokenId = requested.TokenId, ScopeFingerprint = ns, CampaignId = requested.CampaignId,
                    RevisionId = requested.RevisionId, CommercialRevision = requested.CommercialRevision,
                    PolicyVersion = requested.Policy.Version, PolicyFingerprint = requested.Policy.Fingerprint,
                    Access = (int)requested.Access, ActorUserId = requested.AssignedSubject?.ActorUserId,
                    CustomerId = requested.AssignedSubject?.CustomerId, GuestBinding = requested.AssignedSubject?.GuestBinding,
                    Quota = (int)requested.Quota, UseLimit = requested.Limit, Reuse = (int)requested.Reuse,
                    IssuedAt = now.Value, ValidFrom = requested.ValidFrom, ValidUntil = requested.ValidUntil,
                    Version = 1
                });
                if (await db.SaveChangesAsync(ct) != 1) return false;
            }
            else
            {
                // Existing id requires one of the submitted active aliases; no arbitrary
                // reassignment (including attempts after grace). Immutable facts must match.
                if (existing.ScopeFingerprint != ns || existing.RevokedAt is not null || match.TokenId != requested.TokenId
                    || (PromotionCouponClaimLedger.Facts(existing, requested.Scope) with { Reserved = 0, Spent = 0, Version = 1 }) != requested)
                    return false;
                var current = await reader.LookupAsync(ns, [aliases[0]], ct);
                if (current.Ambiguous || current.TokenId.HasValue && current.TokenId != requested.TokenId) return false;
                if (current.TokenId == requested.TokenId)
                {
                    await tx.CommitAsync(ct); return Current(invocation); // idempotent retry, no balance reset
                }
            }
            var digest = aliases[0].Digest.ToArray();
            try
            {
                db.Add(new PromotionCouponLookupRow { KeyVersion = keys.CurrentVersion, Digest = digest,
                    TokenId = requested.TokenId, RotationGeneration = keys.Generation, CreatedAt = now.Value });
                if (await db.SaveChangesAsync(ct) != 1 || !Current(invocation)) return false;
                await tx.CommitAsync(ct);
                return Current(invocation);
            }
            finally { System.Security.Cryptography.CryptographicOperations.ZeroMemory(digest); }
        }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            // No exception text or request/coupon material may reach logs.
            logger.LogWarning("Promotion coupon issuance unresolved: {FailureType}", ex.GetType().Name);
            return false;
        }
    }

    private static Task<bool> PublicationAsync(PromotionDbContext db, CampaignCouponTokenFacts t, string ns,
        DateTimeOffset now, CancellationToken ct) => db.Database.SqlQuery<bool>($"""
        SELECT EXISTS (
            SELECT 1 FROM promotion.campaign_publications p
            JOIN promotion.campaign_execution_state s ON s.campaign_id=p.campaign_id AND s.current_revision_id=p.revision_id
            JOIN promotion.commercial_campaigns c ON c.campaign_id=p.campaign_id
            JOIN promotion.campaign_contract_revisions r ON r.revision_id=p.revision_id AND r.campaign_id=p.campaign_id
            JOIN promotion.campaign_limits l ON l.revision_id=p.revision_id AND l.claim_policy='code'
            JOIN promotion.campaign_economic_admission_proofs a ON a.campaign_id=s.campaign_id AND a.epoch=s.epoch
            WHERE p.campaign_id={t.CampaignId} AND p.revision_id={t.RevisionId} AND p.scope_fingerprint={ns}
              AND p.deployment_id={t.Scope.DeploymentId} AND p.edition={t.Scope.Edition.ToString()}
              AND p.tenant_id IS NOT DISTINCT FROM {t.Scope.TenantId} AND p.store_id={t.Scope.StoreId} AND p.market={t.Scope.Market}
              AND p.policy_version={t.Policy.Version} AND p.policy_fingerprint={t.Policy.Fingerprint}
              AND s.commercial_revision={t.CommercialRevision} AND c.revision=s.commercial_revision
              AND s.admission_open AND s.admission_valid_until>{now} AND s.updated_at<={now}
              AND a.revision_id=p.revision_id AND a.commercial_revision=s.commercial_revision
              AND a.evidence_hash=s.admission_evidence_hash AND a.valid_until=s.admission_valid_until
              AND r.lifecycle='active' AND r.effective_from<={now} AND (r.effective_to IS NULL OR r.effective_to>{now})
              AND NOT EXISTS (SELECT 1 FROM promotion.promotion_reconciliation_stops x WHERE x.scope_fingerprint={ns})
              AND NOT EXISTS (SELECT 1 FROM promotion.campaign_economic_policy_revocations v
                WHERE v.scope_fingerprint={ns} AND v.policy_version=p.policy_version AND v.policy_fingerprint=p.policy_fingerprint)
        ) AS "Value"
        """).SingleAsync(ct);
}
