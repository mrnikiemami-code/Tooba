using System.Data;
using System.Security.Cryptography;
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

/// <summary>Protected server-side coupon entry point, not a public transport/generator.
/// Exact owner proof and shared rate acquisition precede the single alias lookup.
/// No financial write, receipt, raw code persistence, or alternate campaign fallback.</summary>
internal sealed class PromotionProtectedCouponUseCase(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, IEnumerable<IPromotionCouponAccessAuthority> access,
    IEnumerable<IPromotionCouponAttemptRateBoundary> rate, IEnumerable<IPromotionCouponKeyAuthority> keyAuthority,
    IEnumerable<ICampaignExecutionGateVerifier> verifiers, CampaignAuthenticatedCartFence cartFence,
    ILogger<PromotionProtectedCouponUseCase> logger, PromotionOwnerGateCatalog? ownerGates = null)
{
    internal static readonly string[] RequiredGates = ["GATE-COUPON-CODE-POLICY", "GATE-COUPON-ORDERING-EXCLUSIVITY"];

    internal async Task<PromotionCouponReference?> ValidateAsync(CampaignPolicyScope scope, Guid cart, int version,
        string? raw, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var context = commerce.Current; var store = stores.Current; var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null && user.IsAuthenticated
            && actor is Guid id && id != Guid.Empty && user.UserId == actor
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (!Current() || cart == Guid.Empty || version <= 0 || budget is null) return null;
        var authorities = access.Take(2).ToArray(); var limiters = rate.Take(2).ToArray(); var keyReaders = keyAuthority.Take(2).ToArray();
        if (authorities.Length != 1 || limiters.Length != 1 || keyReaders.Length != 1) return null;
        try
        {
            var proof = await authorities[0].VerifyAsync(scope, actor!.Value, cart, version, ct);
            if (!Current() || proof is null || !proof.Matches(scope, actor!.Value, cart, version)) return null;
            // First verify the exact primary Cart owner, independently of the signed
            // economic subject. Then charge even malformed/unknown codes, before any
            // code-key read or coupon lookup. The final Cart recheck remains below.
            var cartProof = await cartFence.ReadAsync(scope, store?.SalesChannel, actor!.Value, cart, version, budget, ct);
            if (cartProof is null || !proof.IsCurrentAt(cartProof.CheckedAt) || !Current()) return null;
            if (!await limiters[0].TryRecordAsync(proof, ct) || !Current()) return null;
            budget.ChargeWork(16); budget.ChargePayload(2048);
            using var keys = await keyReaders[0].ReadAsync(scope, ct);
            if (keys is null || !Current()) return null;
            var ns = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, ct);
            await using var db = new PromotionDbContext(options);
            if (!Current() || !PromotionCouponAdmissionStore.SafeContext(db)
                || !string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
                    StringComparison.Ordinal)) return null;
            var reader = new PromotionCouponAdmissionStore(db);
            PromotionCouponTokenRow found;
            DateTimeOffset checkedAt;
            await using (var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct))
            {
                var now = await reader.PrimaryNowAsync(ct);
                if (now is null || now.Value < cartProof.CheckedAt || now.Value >= cartProof.ExpiresAt
                    || !proof.IsCurrentAt(now.Value) || !Current()
                    || !await reader.RotationMatchesAsync(ns, keys, false, ct)) return null;
                checkedAt = now.Value;
                var aliases = keys.Aliases(ns, raw, checkedAt);
                if (aliases is null) return null;
                var match = await reader.LookupAsync(ns, aliases, ct);
                if (match.Ambiguous)
                {
                    logger.LogWarning("Promotion coupon lookup integrity mismatch.");
                    return null;
                }
                if (match.TokenId is not Guid id || !Current()) return null;
                var result = await reader.ReadCurrentAsync(ns, scope, proof.Policy.Identity, id, checkedAt, ct);
                if (result is not { } row || !PromotionCouponAdmissionStore.SubjectMatches(row.Token, proof.Subject)) return null;
                found = row.Token;
                await tx.CommitAsync(ct);
            }
            // Gate-specific owner verifiers are outside database locks. No default or
            // implicit exclusivity approval; absent verifiers give no binding.
            var gates = await PromotionOwnerGateCatalog.EvaluateAsync(ownerGates,
                new(found.CampaignId, found.RevisionId, found.CommercialRevision, scope, proof.Policy.Identity, checkedAt),
                proof.Policy, RequiredGates, verifiers, budget, ct);
            if (gates is not { AllSatisfied: true } || !Current()) return null;

            // No cross-module owner read while holding a Promotion lock.
            var latestCart = await cartFence.ReadAsync(scope, store?.SalesChannel, actor!.Value, cart, version, budget, ct);
            if (latestCart is null || latestCart.CheckedAt < cartProof.CheckedAt || !Current()) return null;
            await using var write = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, ct);
            // Generation -> rotation (no owner I/O while locked). Token quota is
            // intentionally NOT reserved here; reserve has its own exclusive token lock.
            var generation = await db.Database.SqlQuery<long>($"""
                SELECT version AS "Value" FROM promotion.promotion_generation WHERE id=1 FOR SHARE
                """).SingleOrDefaultAsync(ct);
            if (generation <= 0 || !Current() || !await reader.RotationMatchesAsync(ns, keys, false, ct)) return null;
            var at = await reader.PrimaryNowAsync(ct);
            if (at is null || at.Value < latestCart.CheckedAt || at.Value >= latestCart.ExpiresAt
                || !proof.IsCurrentAt(at.Value) || !Current()) return null;
            // Expiring previous-key grace between lookup and binding must not grant
            // access on a retired alias; conservatively deny and ask for a new attempt.
            if (keys.PreviousUntil is { } grace && checkedAt < grace && at.Value >= grace) return null;
            var fresh = await reader.ReadCurrentAsync(ns, scope, proof.Policy.Identity, found.TokenId, at.Value, ct);
            if (fresh is not { } current || current.Token.CampaignId != found.CampaignId
                || current.Token.RevisionId != found.RevisionId || current.Token.CommercialRevision != found.CommercialRevision
                || !PromotionCouponAdmissionStore.SubjectMatches(current.Token, proof.Subject)) return null;
            var until = new[] { current.Token.ValidUntil, current.AdmissionUntil, proof.ValidUntil, proof.Policy.EffectiveTo,
                    cartProof.ExpiresAt, latestCart.ExpiresAt }
                .Concat(gates.Decisions.Select(g => g.EffectiveTo ?? at.Value)).Min();
            if (gates.Decisions.Any(g => g.EffectiveFrom > at.Value || g.EffectiveTo <= at.Value)
                || until <= at.Value) return null;
            if ((Int128)proof.MaximumBindingSeconds * TimeSpan.TicksPerSecond < (until - at.Value).Ticks)
                until = at.Value.AddSeconds(proof.MaximumBindingSeconds);
            // A capability-like opaque reference needs cryptographic randomness, not a time-ordered entity ID.
            var reference = new Guid(RandomNumberGenerator.GetBytes(16));
            if (reference == Guid.Empty || !Current()) return null;
            db.Add(new PromotionCouponBindingRow
            {
                ReferenceId = reference, TokenId = current.Token.TokenId, ActorUserId = proof.Subject.ActorUserId,
                CustomerId = proof.Subject.CustomerId, GuestBinding = proof.Subject.GuestBinding,
                CartId = cart, CartVersion = version, ValidFrom = at.Value, ValidUntil = until
            });
            if (await db.SaveChangesAsync(ct) != 1 || !Current()) return null;
            await write.CommitAsync(ct);
            return Current() ? new(reference, until) : null;
        }
        catch (Exception ex) // No raw input, digest, query parameter or owner exception text crosses the boundary.
        {
            ct.ThrowIfCancellationRequested();
            logger.LogWarning("Promotion coupon validation unavailable: {FailureType}", ex.GetType().Name);
            return null;
        }
    }
}
