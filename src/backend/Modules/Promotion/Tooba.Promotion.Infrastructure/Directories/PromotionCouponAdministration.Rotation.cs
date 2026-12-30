using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class PromotionCouponAdministration
{
    // The owner must pre-provision managed keys for the proposed generation.
    // During the handover any mismatching generation denies validation. Only
    // metadata is persisted; there is no implicit grace or configuration key.
    internal async Task<bool> RotateAsync(PromotionCouponRotationChange change,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (change is null || change.ExpectedGeneration < 0 || change.ExpectedGeneration == long.MaxValue
            || change.Generation != change.ExpectedGeneration + 1 || change.CurrentVersion <= 0
            || change.PreviousVersion.HasValue != change.PreviousUntil.HasValue || change.PreviousVersion is <= 0
            || change.PreviousVersion >= change.CurrentVersion || budget is null
            || Bind(change.Scope) is not { } invocation || One(authorities) is not { } owner
            || One(keyAuthority) is not { } keyReader) return false;
        try
        {
            if (!await permission.AllowsAsync(invocation.Actor, budget, ct) || !Current(invocation)) return false;
            var approved = await owner.AuthorizeRotationAsync(invocation.Actor, change, ct);
            using var keys = await keyReader.ReadAsync(change.Scope, ct);
            if (!Current(invocation) || approved is null || approved.Change != change || !approved.ContinuityVerified
                || keys is null || keys.Generation != change.Generation || keys.CurrentVersion != change.CurrentVersion
                || keys.PreviousVersion != change.PreviousVersion || keys.PreviousUntil != change.PreviousUntil
                || !await permission.AllowsAsync(invocation.Actor, budget, ct) || !Current(invocation)) return false;
            var ns = CampaignEconomicPublicationPolicy.ScopeHash(change.Scope, budget, ct);
            await using var db = new PromotionDbContext(options);
            if (!Safe(db, invocation)) return false;
            var reader = new PromotionCouponAdmissionStore(db);
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", ct);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", ct);
            // Only bootstrap needs exclusive generation (missing scope row). Existing
            // rotation uses shared generation and an exclusive per-scope row; other
            // scopes and normal claim reserves are not blocked by its coverage query.
            if (!await GenerationAsync(db, change.ExpectedGeneration == 0, ct) || !Current(invocation)) return false;
            var old = await db.Set<PromotionCouponRotationRow>().FromSqlInterpolated($"""
                SELECT * FROM promotion.promotion_coupon_rotation WHERE scope_fingerprint={ns} FOR UPDATE
                """).AsNoTracking().SingleOrDefaultAsync(ct);
            var clock = await reader.PrimaryNowAsync(ct);
            if (clock is null || !Window(approved.ProofReference, approved.ValidFrom, approved.ValidUntil, clock.Value)
                || !keys.HasUsableKeys(clock.Value) || !CanRotate(change, approved, old, clock.Value)) return false;
            if (old is not null && old.PreviousUntil is not null)
            {
                // Before dropping a previous key, all still-valid nonrevoked tokens
                // must have a current alias. Old codes cannot be reconstructed by
                // reading plaintext. The scope/token index bounds this to the owner
                // namespace; admin-only timeout fails closed, no checkout scan.
                var complete = await db.Database.SqlQuery<bool>($"""
                    SELECT NOT EXISTS (
                        SELECT 1 FROM promotion.promotion_coupon_tokens t
                        WHERE t.scope_fingerprint={ns} AND t.revoked_at IS NULL AND t.valid_until>{clock.Value}
                            AND NOT EXISTS (SELECT 1 FROM promotion.promotion_coupon_lookup l
                                WHERE l.token_id=t.token_id AND l.key_version={old.CurrentKeyVersion})
                    ) AS "Value"
                    """).SingleAsync(ct);
                if (!complete) return false;
            }
            int rows;
            if (old is null)
                rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO promotion.promotion_coupon_rotation
                        (scope_fingerprint,generation,current_key_version,previous_key_version,previous_until,updated_at)
                    VALUES ({ns},{change.Generation},{change.CurrentVersion},NULL,NULL,{clock.Value})
                    """, ct);
            else
                rows = await db.Database.ExecuteSqlInterpolatedAsync($"""
                    UPDATE promotion.promotion_coupon_rotation SET generation={change.Generation},
                        current_key_version={change.CurrentVersion},previous_key_version={change.PreviousVersion},
                        previous_until={change.PreviousUntil},updated_at={clock.Value}
                    WHERE scope_fingerprint={ns} AND generation={change.ExpectedGeneration}
                    """, ct);
            if (rows != 1 || !Current(invocation)) return false;
            await tx.CommitAsync(ct); return Current(invocation);
        }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            logger.LogWarning("Promotion coupon rotation unresolved: {FailureType}", ex.GetType().Name);
            return false;
        }
    }

    internal static bool CanRotate(PromotionCouponRotationChange change, PromotionCouponRotationApproval approval,
        PromotionCouponRotationRow? old, DateTimeOffset now)
    {
        if (change is null || approval is null || approval.Change != change || !approval.ContinuityVerified
            || change.ExpectedGeneration < 0 || change.ExpectedGeneration == long.MaxValue
            || change.Generation != change.ExpectedGeneration + 1 || change.CurrentVersion <= 0
            || change.PreviousVersion.HasValue != change.PreviousUntil.HasValue) return false;
        if (old is null) return change.ExpectedGeneration == 0 && change.PreviousVersion is null;
        if (old.Generation != change.ExpectedGeneration || old.UpdatedAt > now
            || old.PreviousUntil is { } oldGrace && oldGrace > now) return false;
        if (change.CurrentVersion == old.CurrentKeyVersion)
            return old.PreviousUntil is not null && change.PreviousVersion is null;
        return change.CurrentVersion > old.CurrentKeyVersion && change.PreviousVersion == old.CurrentKeyVersion
            && change.PreviousUntil is { } until && until > now && until.UtcTicks % 10 == 0
            && approval.MaximumGraceSeconds > 0
            && (until - now).Ticks <= (Int128)approval.MaximumGraceSeconds * TimeSpan.TicksPerSecond;
    }

    // An approved revocation never removes token/alias/reference/redemption evidence
    // and does not change held/spent counters. Terminal operations retain their
    // frozen reuse choice and remain available after revocation.
    internal async Task<bool> RevokeAsync(CampaignPolicyScope scope, Guid tokenId,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (tokenId == Guid.Empty || budget is null || Bind(scope) is not { } invocation
            || One(authorities) is not { } owner) return false;
        try
        {
            if (!await permission.AllowsAsync(invocation.Actor, budget, ct) || !Current(invocation)) return false;
            var approved = await owner.AuthorizeRevocationAsync(invocation.Actor, scope, tokenId, ct);
            if (approved is null || approved.Scope != scope || approved.Actor != invocation.Actor
                || approved.TokenId != tokenId || !Current(invocation)
                || !await permission.AllowsAsync(invocation.Actor, budget, ct) || !Current(invocation)) return false;
            var ns = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, ct);
            await using var db = new PromotionDbContext(options);
            if (!Safe(db, invocation)) return false;
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '2s'", ct);
            await db.Database.ExecuteSqlRawAsync("SET LOCAL statement_timeout = '5s'", ct);
            if (!await GenerationAsync(db, false, ct) || !Current(invocation)) return false;
            var row = await db.Set<PromotionCouponTokenRow>().FromSqlInterpolated($"""
                SELECT * FROM promotion.promotion_coupon_tokens WHERE scope_fingerprint={ns} AND token_id={tokenId} FOR UPDATE
                """).AsNoTracking().SingleOrDefaultAsync(ct);
            var now = await new PromotionCouponAdmissionStore(db).PrimaryNowAsync(ct);
            if (row is null || !CampaignCouponTokenPolicy.HasValidShape(PromotionCouponClaimLedger.Facts(row, scope))
                || now is null || !Window(approved.ProofReference, approved.ValidFrom, approved.ValidUntil, now.Value)
                || !Current(invocation)) return false;
            if (row.RevokedAt is not null) { await tx.CommitAsync(ct); return Current(invocation); }
            if (!CampaignCouponTokenPolicy.HasRevocationHeadroom(row.Version, row.Reserved)) return false;
            var changed = await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE promotion.promotion_coupon_tokens SET revoked_at={now.Value},version=version+1
                WHERE token_id={tokenId} AND scope_fingerprint={ns} AND version={row.Version} AND revoked_at IS NULL
                """, ct);
            if (changed != 1 || !Current(invocation)) return false;
            await tx.CommitAsync(ct); return Current(invocation);
        }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            logger.LogWarning("Promotion coupon revocation unresolved: {FailureType}", ex.GetType().Name);
            return false;
        }
    }
}
