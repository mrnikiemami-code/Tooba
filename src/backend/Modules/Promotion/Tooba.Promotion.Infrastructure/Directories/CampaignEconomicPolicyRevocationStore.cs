using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// Only an authenticated policy-owner verifier may produce this server-internal notice.
// No endpoint, user-supplied policy, owner claim, or approval is introduced by this deny path.
internal sealed record CampaignEconomicPolicyRevocation(CampaignPolicyScope Scope, CampaignPolicyIdentity Policy,
    string ProofReference, DateTimeOffset RevokedAt);

internal sealed class CampaignEconomicPolicyRevocationStore(PromotionDbContext db, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeCommerce, IClock clock)
{
    internal static Task<bool> IsRevokedAsync(PromotionDbContext db, string scopeHash, CampaignPolicyIdentity policy,
        CancellationToken token) =>
        db.Set<CampaignEconomicPolicyRevocationRow>().AsNoTracking().AnyAsync(r =>
            r.ScopeFingerprint == scopeHash && r.PolicyVersion == policy.Version
            && r.PolicyFingerprint == policy.Fingerprint, token);

    // A local permanent deny fence, not a policy owner or permission verifier. Real owner
    // event/command integration must authenticate the notice before calling. No foreign RPC.
    internal async Task<bool> RevokeAsync(CampaignEconomicPolicyRevocation notice,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var store = storeCommerce.Current;
        var now = Canonical(clock.UtcNow);
        var policy = notice?.Policy;
        if (notice is null || policy is null || policy.Version <= 0
            || !CampaignCanonicalWriter.IsFingerprint(policy.Fingerprint)
            || string.IsNullOrWhiteSpace(notice.ProofReference) || notice.RevokedAt > now
            || notice.RevokedAt.UtcTicks % 10 != 0 || budget is null
            || !CampaignEconomicScopeAuthority.Matches(notice.Scope, context, store)
            || !db.Database.IsNpgsql() || db.Database.CurrentTransaction is not null || db.ChangeTracker.HasChanges())
            return false;
        budget.ChargePayload(4L * notice.ProofReference.Length);
        var scopeHash = CampaignEconomicPublicationPolicy.ScopeHash(notice.Scope, budget, token);
        bool SameScope() => ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, storeCommerce.Current)
            && CampaignEconomicScopeAuthority.Matches(notice.Scope, context, store);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, token);
            var generation = await db.Set<CampaignEconomicGenerationRow>().FromSqlRaw("""
                SELECT * FROM promotion.promotion_generation WHERE id = 1 FOR UPDATE NOWAIT
                """).AsNoTracking().ToArrayAsync(token);
            if (generation.Length != 1 || !SameScope()) return false;
            // A committed redelivery never changes generation, emits an event, or reopens anything.
            if (await IsRevokedAsync(db, scopeHash, policy, token))
            {
                if (!SameScope()) return false;
                await tx.CommitAsync(token);
                return true;
            }
            db.Add(new CampaignEconomicPolicyRevocationRow
            {
                ScopeFingerprint = scopeHash, PolicyVersion = policy.Version, PolicyFingerprint = policy.Fingerprint,
                ProofReference = notice.ProofReference, RevokedAt = notice.RevokedAt
            });
            await db.SaveChangesAsync(token);
            // Database insertion atomically closes all matching admissions and emits their outbox events.
            if (!SameScope()) return false;
            await tx.CommitAsync(token);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.SerializationFailure
                or PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.LockNotAvailable } }
            || ex is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.LockNotAvailable })
        {
            throw new ContractOperationException(PromotionErrorCodes.AuthoringRevisionConflict);
        }
        finally { db.ChangeTracker.Clear(); }
    }

    private static DateTimeOffset Canonical(DateTimeOffset value) =>
        new(value.UtcTicks - value.UtcTicks % 10, TimeSpan.Zero);
}
