using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

// The independent owner explicitly signs one CURRENT snapshot per scope. This
// catalogue is deliberately not a set of speculative rules or a client input.
internal sealed record PromotionOwnerPolicyDocument(string Purpose, string ScopeFingerprint,
    CampaignPolicyScope Scope, long Version, string ApprovalReference, DateTimeOffset EffectiveFrom,
    DateTimeOffset EffectiveTo, CampaignCompositionRules Rules, string Fingerprint);

internal sealed class PromotionOwnerPolicyCatalog(PromotionOwnerApprovalProjection projection,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores, IClock clock,
    ILogger<PromotionOwnerPolicyCatalog> logger)
{
    internal async Task<CampaignCompositionPolicySnapshot?> ReadCurrentAsync(CampaignPolicyScope scope,
        CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        var context = commerce.Current;
        var store = stores.Current;
        bool Current() => System.Transactions.Transaction.Current is null
            && ReferenceEquals(context, commerce.Current) && ReferenceEquals(store, stores.Current)
            && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (!Current()) return null;
        try
        {
            var ns = CampaignEconomicPublicationPolicy.ScopeHash(scope, budget, ct);
            var signed = await projection.ReadAsync<PromotionOwnerPolicyDocument>(ns, "policy", budget, ct);
            return Current() ? Materialize(signed, scope, ns, clock.UtcNow, budget, ct) : null;
        }
        catch (CampaignCompositionBudgetExceededException) { throw; }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            logger.LogWarning("Promotion owner policy unavailable: {FailureType}", ex.GetType().Name);
            return null;
        }
    }

    internal static CampaignCompositionPolicySnapshot? Materialize(PromotionOwnerPolicyDocument? signed,
        CampaignPolicyScope scope, string ns, DateTimeOffset now, CampaignRewardWorkBudget budget, CancellationToken ct)
    {
        if (signed is null || signed.Purpose != "policy" || signed.ScopeFingerprint != ns || signed.Scope != scope
            || !CampaignCanonicalWriter.IsFingerprint(signed.Fingerprint) || signed.Version <= 0
            || !PromotionOwnerApprovalProjection.Window(signed.ApprovalReference, signed.EffectiveFrom, signed.EffectiveTo, now)
            || signed.Rules is null || !CampaignCompositionSelectionPolicy.AllowsEconomicExecution(signed.Rules)) return null;
        try
        {
            var policy = CampaignCompositionPolicySnapshotFactory.Create(signed.Version, scope, signed.ApprovalReference,
                signed.EffectiveFrom, signed.EffectiveTo, signed.Rules, budget, ct);
            return policy.Fingerprint == signed.Fingerprint ? policy : null;
        }
        catch (CampaignCompositionBudgetExceededException) { throw; }
        // Expected structural/canonical validation failures are a denial, not a provider fault.
        catch (Exception ex) when (ex is ContractOperationException or ArgumentException or OverflowException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }
}
