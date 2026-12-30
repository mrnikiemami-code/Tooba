using System.Data;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Persistence;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Shared primary-database limit before any code-key read or lookup. The only
/// decisions are owner-approved ceilings and fail-closed technical resource limits.</summary>
internal sealed class PromotionCouponAttemptRateBoundary(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, CampaignRewardEvaluationSettings settings,
    ILogger<PromotionCouponAttemptRateBoundary> logger) : IPromotionCouponAttemptRateBoundary
{
    public async Task<bool> TryRecordAsync(PromotionCouponAccessProof proof, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var store = stores.Current;
        var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null && user.IsAuthenticated
            && actor is Guid id && id != Guid.Empty && user.UserId == actor
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && proof is not null && CampaignEconomicScopeAuthority.Matches(proof.Scope, context, store);
        if (!Current() || !proof.Matches(proof.Scope, actor!.Value, proof.CartId, proof.CartVersion)
            || proof.RateApproval is not { } approval || !approval.Matches(proof)
            || proof.Subject.CustomerId is not Guid customer || customer == Guid.Empty) return false;
        var from = new[] { proof.ValidFrom, proof.Policy.EffectiveFrom, approval.ValidFrom }.Max();
        var until = new[] { proof.ValidUntil, proof.Policy.EffectiveTo, approval.ValidUntil }.Min();
        if (from >= until || from.Offset != TimeSpan.Zero || until.Offset != TimeSpan.Zero
            || from.UtcTicks % 10 != 0 || until.UtcTicks % 10 != 0) return false;

        try
        {
            var scope = CampaignEconomicPublicationPolicy.ScopeHash(proof.Scope, new CampaignRewardWorkBudget(settings), ct);
            // The financial customer identity is stable across actor/cart changes. Do not
            // persist it or the network binding itself; the latter is already owner-keyed.
            var subject = Fingerprint("subject", customer.ToString("N"));
            var network = Fingerprint("network", proof.VerifiedNetworkBinding);
            var policy = Fingerprint("policy", approval.Reference);
            await using var db = new PromotionDbContext(options);
            if (!Current() || !PromotionCouponAdmissionStore.SafeContext(db)
                || db.Database.CurrentTransaction is not null ||
                !string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
                    StringComparison.Ordinal)) return false;

            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            // Technical limits only. A timeout denies lookup; no retry storm or local fallback.
            await db.Database.ExecuteSqlRawAsync("SET LOCAL lock_timeout = '250ms'; SET LOCAL statement_timeout = '2s';", ct);
            var outcomes = await db.Database.SqlQuery<bool>($"""
                SELECT promotion.record_coupon_attempt({scope},{subject},{network},{approval.Version},
                    {policy},{approval.WindowSeconds},{approval.ScopeLimit},{approval.SubjectLimit},
                    {approval.NetworkLimit},{from},{until},{approval.NetworkKeyFingerprint}) AS "Value"
                """).ToArrayAsync(ct);
            if (!Current() || outcomes.Length != 1) return false;
            // Even a denial can persist a monotonic policy version/rolled window. No
            // approval is returned until the independent rate transaction commits.
            await tx.CommitAsync(ct);
            return Current() && outcomes[0];
        }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            logger.LogWarning("Protected coupon rate boundary unavailable: {FailureType}", ex.GetType().Name);
            return false;
        }
    }

    private static string Fingerprint(string dimension, string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("tooba.coupon.rate.v1:" + dimension + ":" + value))).ToLowerInvariant();
}
