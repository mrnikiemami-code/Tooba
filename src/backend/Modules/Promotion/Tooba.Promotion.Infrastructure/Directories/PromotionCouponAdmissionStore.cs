using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Npgsql;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// Only point/index reads, no legacy raw code query or history enumeration.
// The caller verifies authorization + rate before invoking any code-key lookup.
internal sealed class PromotionCouponAdmissionStore(PromotionDbContext db)
{
    internal sealed class AliasRow
    {
        public int KeyVersion { get; set; }
        public Guid TokenId { get; set; }
        public string ScopeFingerprint { get; set; } = "";
    }
    internal sealed class CurrentToken
    {
        public Guid TokenId { get; set; }
        public DateTimeOffset AdmissionUntil { get; set; }
    }

    internal static bool SafeContext(PromotionDbContext db) => db.Database.IsNpgsql()
        && !db.GetService<ILoggingOptions>().IsSensitiveDataLoggingEnabled
        && !new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString()).IncludeErrorDetail;

    internal async Task<DateTimeOffset?> PrimaryNowAsync(CancellationToken ct)
    {
        var times = await db.Database.SqlQuery<DateTimeOffset>($"""
            SELECT clock_timestamp() AS "Value" WHERE NOT pg_is_in_recovery()
            """).ToArrayAsync(ct);
        return times.Length == 1 ? times[0] : null;
    }

    internal async Task<bool> RotationMatchesAsync(string ns, PromotionCouponKeyLease keys, bool exclusive,
        CancellationToken ct)
    {
        // A lookup uses one metadata row; a writer locks the generation before
        // resolving BOTH active aliases and before inserting only the current alias.
        FormattableString query = exclusive ? (FormattableString)$"""
            SELECT * FROM promotion.promotion_coupon_rotation WHERE scope_fingerprint={ns} FOR UPDATE
            """ : (FormattableString)$"""
            SELECT * FROM promotion.promotion_coupon_rotation WHERE scope_fingerprint={ns} FOR SHARE
            """;
        var row = await db.Set<PromotionCouponRotationRow>().FromSqlInterpolated(query).AsNoTracking().SingleOrDefaultAsync(ct);
        return row is not null && row.Generation == keys.Generation && row.CurrentKeyVersion == keys.CurrentVersion
            && row.PreviousKeyVersion == keys.PreviousVersion && row.PreviousUntil == keys.PreviousUntil;
    }

    internal async Task<(Guid? TokenId, bool Ambiguous)> LookupAsync(string ns,
        IReadOnlyList<PromotionCouponLookupAlias> aliases, CancellationToken ct)
    {
        if (aliases.Count is < 1 or > 2 || !SafeContext(db)) return (null, true);
        var a = aliases[0];
        var b = aliases.Count == 2 ? aliases[1] : a;
        var aDigest = a.Digest.ToArray(); var bDigest = b.Digest.ToArray();
        try
        {
            // Two composite PK seeks in one bounded query (same tuple if no previous key).
            // Do not exclude other scopes silently: a wrong-scope collision denies everything.
            var rows = await db.Database.SqlQuery<AliasRow>($"""
                SELECT l.key_version AS "KeyVersion", l.token_id AS "TokenId", t.scope_fingerprint AS "ScopeFingerprint"
                FROM promotion.promotion_coupon_lookup l
                JOIN promotion.promotion_coupon_tokens t ON t.token_id=l.token_id
                WHERE (l.key_version={a.KeyVersion} AND l.digest={aDigest})
                   OR (l.key_version={b.KeyVersion} AND l.digest={bDigest})
                LIMIT 3
                """).ToArrayAsync(ct);
            if (rows.Any(x => x.ScopeFingerprint != ns)) return (null, true);
            var id = PromotionCouponLookupKeys.ResolveUnique(aliases,
                rows.Select(x => new PromotionCouponAliasMatch(x.KeyVersion, x.TokenId)).ToArray());
            return (id, rows.Length > 0 && !id.HasValue);
        }
        finally
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(aDigest);
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(bDigest);
        }
    }

    internal async Task<(PromotionCouponTokenRow Token, DateTimeOffset AdmissionUntil)?> ReadCurrentAsync(
        string ns, CampaignPolicyScope scope, CampaignPolicyIdentity policy, Guid id, DateTimeOffset now, CancellationToken ct)
    {
        var rows = await db.Database.SqlQuery<CurrentToken>($"""
            SELECT t.token_id AS "TokenId", s.admission_valid_until AS "AdmissionUntil"
            FROM promotion.promotion_coupon_tokens t
            JOIN promotion.campaign_publications p ON p.campaign_id=t.campaign_id AND p.revision_id=t.revision_id
            JOIN promotion.campaign_execution_state s ON s.campaign_id=t.campaign_id AND s.current_revision_id=t.revision_id
            JOIN promotion.commercial_campaigns c ON c.campaign_id=t.campaign_id
            JOIN promotion.campaign_contract_revisions r ON r.revision_id=t.revision_id AND r.campaign_id=t.campaign_id
            JOIN promotion.campaign_limits l ON l.revision_id=t.revision_id AND l.claim_policy='code'
            JOIN promotion.campaign_economic_admission_proofs a ON a.campaign_id=s.campaign_id AND a.epoch=s.epoch
            WHERE t.token_id={id} AND t.scope_fingerprint={ns} AND p.scope_fingerprint={ns}
                AND p.deployment_id={scope.DeploymentId} AND p.edition={scope.Edition.ToString()}
                AND p.tenant_id IS NOT DISTINCT FROM {scope.TenantId} AND p.store_id={scope.StoreId} AND p.market={scope.Market}
                AND t.policy_version={policy.Version} AND t.policy_fingerprint={policy.Fingerprint}
                AND p.policy_version=t.policy_version AND p.policy_fingerprint=t.policy_fingerprint
                AND t.commercial_revision=s.commercial_revision AND c.revision=s.commercial_revision
                AND s.admission_open AND s.admission_valid_until>{now} AND s.updated_at<={now}
                AND a.revision_id=t.revision_id AND a.commercial_revision=t.commercial_revision
                AND a.evidence_hash=s.admission_evidence_hash AND a.valid_until=s.admission_valid_until
                AND r.lifecycle='active' AND r.effective_from<={now} AND (r.effective_to IS NULL OR r.effective_to>{now})
                AND t.revoked_at IS NULL AND t.valid_from<={now} AND t.valid_until>{now}
                AND t.version<9223372036854775807 AND t.reserved_uses::numeric+t.spent_uses::numeric<9223372036854775807
                AND (t.use_limit IS NULL OR t.reserved_uses::numeric+t.spent_uses::numeric<t.use_limit)
                AND NOT EXISTS (SELECT 1 FROM promotion.promotion_reconciliation_stops x WHERE x.scope_fingerprint={ns})
                AND NOT EXISTS (SELECT 1 FROM promotion.campaign_economic_policy_revocations v
                    WHERE v.scope_fingerprint={ns} AND v.policy_version=t.policy_version AND v.policy_fingerprint=t.policy_fingerprint)
                AND NOT pg_is_in_recovery()
            LIMIT 2
            """).ToArrayAsync(ct);
        if (rows.Length != 1) return null;
        var t = await db.Set<PromotionCouponTokenRow>().AsNoTracking().SingleOrDefaultAsync(x => x.TokenId == id, ct);
        if (t is null || t.ScopeFingerprint != ns || t.PolicyVersion != policy.Version || t.PolicyFingerprint != policy.Fingerprint
            || !Usable(t, scope, now)) return null;
        return (t, rows[0].AdmissionUntil);
    }

    internal static bool Usable(PromotionCouponTokenRow t, CampaignPolicyScope scope, DateTimeOffset now) =>
        CampaignCouponTokenPolicy.HasValidShape(PromotionCouponClaimLedger.Facts(t, scope))
        && t.RevokedAt is null && t.ValidFrom <= now && now < t.ValidUntil
        && CampaignCouponTokenPolicy.HasReserveHeadroom(t.Version, t.Reserved) && t.Reserved + t.Spent < long.MaxValue
        && (t.UseLimit is null || t.Reserved + t.Spent < t.UseLimit);
    internal static bool SubjectMatches(PromotionCouponTokenRow t, CampaignPlanSubject subject) =>
        t.Access == (int)CampaignCouponAccess.Public
        || (t.ActorUserId == subject.ActorUserId && t.CustomerId == subject.CustomerId && t.GuestBinding == subject.GuestBinding);

    // Exact reference-only diagnostic under the caller's read snapshot. No code alias,
    // quota mutation, binding creation, or acceptance header is manufactured.
    internal async Task<CampaignCouponBinding?> ReadCurrentReferenceAsync(string ns, CampaignPolicyScope scope,
        CampaignPlanSubject subject, CampaignPolicyIdentity policy, Guid cart, int version, Guid reference,
        DateTimeOffset now, CancellationToken ct)
    {
        if (reference == Guid.Empty || !SafeContext(db) || db.Database.CurrentTransaction is null) return null;
        var row = await FindBindingAsync(subject, cart, version, reference, ct);
        if (row is null || row.ValidFrom > now || row.ValidUntil <= now) return null;
        var current = await ReadCurrentAsync(ns, scope, policy, row.TokenId, now, ct);
        if (current is not { } found || !SubjectMatches(found.Token, subject)
            || row.ValidFrom < found.Token.ValidFrom || row.ValidUntil > found.Token.ValidUntil
            || row.ValidUntil > found.AdmissionUntil) return null;
        return PromotionCouponClaimLedger.Binding(found.Token, row, scope);
    }

    private Task<PromotionCouponBindingRow?> FindBindingAsync(CampaignPlanSubject subject, Guid cart,
        int version, Guid reference, CancellationToken ct) =>
        db.Set<PromotionCouponBindingRow>().AsNoTracking().SingleOrDefaultAsync(x =>
            x.ReferenceId == reference && x.CartId == cart && x.CartVersion == version
            && x.ActorUserId == subject.ActorUserId && x.CustomerId == subject.CustomerId
            && x.GuestBinding == subject.GuestBinding, ct);

    // Used by the accepted-plan reader, not the raw-code operation. This is a
    // pre-transaction proof; the writer independently locks/revalidates M2.
    internal async Task<CampaignCouponBinding?> ReadBindingAsync(CampaignPlanHeader header, Guid reference,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        if (reference == Guid.Empty || !SafeContext(db) || db.Database.CurrentTransaction is not null) return null;
        var ns = CampaignEconomicPublicationPolicy.ScopeHash(header.Scope, budget, ct);
        var now = await PrimaryNowAsync(ct);
        if (now is null || now < header.AcceptedFrom || now >= header.AcceptedUntil) return null;
        var row = await FindBindingAsync(header.Subject, header.CartId, header.CartVersion, reference, ct);
        if (row is null || row.ValidFrom > header.AcceptedFrom || header.AcceptedUntil > row.ValidUntil) return null;
        var current = await ReadCurrentAsync(ns, header.Scope, header.Policy, row.TokenId, now.Value, ct);
        if (current is not { } found || !SubjectMatches(found.Token, header.Subject)
            || row.ValidFrom < found.Token.ValidFrom || row.ValidUntil > found.Token.ValidUntil
            || header.AcceptedUntil > found.AdmissionUntil) return null;
        return PromotionCouponClaimLedger.Binding(found.Token, row, header.Scope);
    }
}
