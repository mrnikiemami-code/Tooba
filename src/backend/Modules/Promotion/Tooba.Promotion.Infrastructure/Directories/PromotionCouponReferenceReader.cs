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

internal interface IPromotionCouponReferenceReader
{
    Task<CampaignCouponBinding?> ReadAsync(Guid actor, Guid cart, int version, Guid reference,
        CampaignRewardWorkBudget budget, CancellationToken token);
}

// Read-only routing of an already-issued opaque reference. The protected raw-code
// operation is still the ONLY way to issue it (shared limiter and managed keys).
// Rechecking an opaque reference is not a raw-code attempt and never creates a new one.
internal sealed class PromotionCouponReferenceReader(DbContextOptions<PromotionDbContext> options,
    IDatabaseConnectionResolver database, ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores,
    ICurrentAuthenticatedUser user, IClock clock, IEnumerable<IPromotionCouponAccessAuthority> authorities,
    IEnumerable<ICampaignExecutionGateVerifier> verifiers, CampaignAuthenticatedCartFence cartFence,
    ILogger<PromotionCouponReferenceReader> logger, PromotionOwnerGateCatalog? ownerGates = null) : IPromotionCouponReferenceReader
{
    public async Task<CampaignCouponBinding?> ReadAsync(Guid actor, Guid cart, int version, Guid reference,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var store = stores.Current;
        var scope = CampaignEconomicScopeAuthority.Resolve(context, store);
        if (scope is null || store is null) return null;
        bool Current() => System.Transactions.Transaction.Current is null && actor != Guid.Empty
            && user.IsAuthenticated && user.UserId == actor && ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, stores.Current) && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (!Current() || reference == Guid.Empty || cart == Guid.Empty || version <= 0) return null;
        var sources = authorities.Take(2).ToArray();
        if (sources.Length != 1) return null;
        try
        {
            budget.ChargeWork(16);
            budget.ChargePayload(2048);
            var proof = await sources[0].VerifyAsync(scope, actor, cart, version, token);
            if (!Current() || proof is null || !proof.Matches(scope, actor, cart, version)) return null;
            var cartProof = await cartFence.ReadAsync(scope, store.SalesChannel, actor, cart, version, budget, token);
            if (cartProof is null || !Current()) return null;
            var ns = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, token);
            await using var db = new PromotionDbContext(options);
            if (!Current() || !PromotionCouponAdmissionStore.SafeContext(db)
                || !string.Equals(db.Database.GetConnectionString(), ToobaNpgsql.ResolveForContext(commerce, database),
                    StringComparison.Ordinal)) return null;
            var reader = new PromotionCouponAdmissionStore(db);
            DateTimeOffset checkedAt;
            CampaignCouponBinding? binding;
            await using (var read = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token))
            {
                var now = await reader.PrimaryNowAsync(token);
                if (now is null || now.Value < cartProof.CheckedAt || now.Value >= cartProof.ExpiresAt
                    || !Current() || !proof.IsCurrentAt(now.Value)) return null;
                checkedAt = now.Value;
                binding = await reader.ReadCurrentReferenceAsync(ns, scope, proof.Subject, proof.Policy.Identity,
                    cart, version, reference, checkedAt, token);
                if (binding is null || binding.ValidUntil > cartProof.ExpiresAt || !Current()) return null;
                await read.CommitAsync(token);
            }
            // External gate verifiers run outside SQL snapshots, under the same work budget.
            var verified = await PromotionOwnerGateCatalog.EvaluateAsync(ownerGates,
                new(binding.CampaignId, binding.RevisionId, binding.CommercialRevision, scope, binding.Policy, checkedAt),
                proof.Policy, PromotionProtectedCouponUseCase.RequiredGates, verifiers, budget, token);
            token.ThrowIfCancellationRequested();
            var completedAt = clock.UtcNow;
            // External verifiers may outlive the read transaction's proof window.
            // Do not return a reference that expired during their work.
            return Current() && completedAt >= checkedAt && completedAt < cartProof.ExpiresAt
                && binding.ValidFrom <= completedAt && completedAt < binding.ValidUntil && proof.IsCurrentAt(completedAt)
                && verified is { AllSatisfied: true }
                && verified.Decisions.All(g => g.EffectiveFrom <= checkedAt && g.EffectiveTo > completedAt) ? binding : null;
        }
        catch (CampaignCompositionBudgetExceededException) { throw; }
        catch (Exception ex)
        {
            token.ThrowIfCancellationRequested();
            logger.LogWarning("Promotion coupon reference unavailable: {FailureType}", ex.GetType().Name);
            return null;
        }
    }
}
