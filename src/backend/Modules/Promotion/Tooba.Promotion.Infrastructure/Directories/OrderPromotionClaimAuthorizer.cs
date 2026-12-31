using Microsoft.Extensions.Configuration;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Promotion verifies the actual Order primary intent, independently resolving current commerce/store/actor.
/// It never computes an authorization digest solely from the caller's request.</summary>
internal sealed class OrderPromotionClaimAuthorizer(IEnumerable<IOrderPromotionReserveIntentReader> owners,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeCommerce,
    ICurrentAuthenticatedUser user, IClock clock, IConfiguration configuration) : IPromotionClaimAuthorizer
{
    // Stable, module-owned in-process principal. It is never provided by an HTTP caller.
    internal const string Principal = "order.checkout.accepted-promotion.v1";
    private static ContractOperationException Denied() => new(PromotionErrorCodes.CheckoutV2Unavailable);

    public async Task<PromotionClaimAuthorization> RequireReserveAsync(ReservePromotionClaimRequest input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var store = storeCommerce.Current;
        var actor = user.UserId;
        bool Current() => System.Transactions.Transaction.Current is null && actor is Guid id && id != Guid.Empty
            && user.IsAuthenticated && user.UserId == actor && ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, storeCommerce.Current) && context is not null && store is not null;
        if (!Current() || input is null || input.GuestSecret is not null)
            throw Denied();
        var budget = new CampaignRewardWorkBudget(CampaignRewardEvaluationSettings.FromConfiguration(configuration));
        var max = (int)Math.Min(int.MaxValue, Math.Min(budget.RemainingWork, budget.RemainingSnapshotBytes / 256));
        if (max <= 0) throw Denied();
        var request = PromotionCheckoutV2Validation.FreezeReserve(input, max);
        // The independent executor must enforce the same single-owner rule as the
        // full Claims V2 facade, including the direct Order accepted-reserve route.
        var providers = owners.Take(2).ToArray();
        if (providers.Length != 1) throw Denied();
        var fact = await providers[0].ReadAsync(new(request.OperationId, request.OrderIntentId, request.ClaimId,
            request.CheckoutId, request.CartId), token);
        if (!Current() || fact is null || fact.ActorUserId != actor || fact.CustomerId == Guid.Empty
            || fact.OperationId != request.OperationId || fact.IntentId != request.OrderIntentId
            || fact.ClaimId != request.ClaimId || fact.CheckoutId != request.CheckoutId || fact.CartId != request.CartId
            || fact.CartVersion != request.CartVersion || fact.IntentSchemaVersion != request.IntentSchemaVersion
            || fact.AcceptedPlanFingerprint != request.AcceptedPlanFingerprint || fact.PolicyVersion != request.PolicyVersion
            || fact.Material is not { Version: 1 or 2, Scope: not null, Selections: { Gifts: not null } choices } material
            || (material.Version == 2) != choices.ProtectedCouponReference.HasValue
            || choices.ProtectedCouponReference == Guid.Empty
            || choices.Gifts.Count > max || !CampaignCanonicalWriter.IsFingerprint(material.PolicyFingerprint)
            || !CampaignCanonicalWriter.IsFingerprint(material.PlanId) || material.Generation <= 0
            || material.Currency is not { Length: 3 } || !material.Currency.All(c => c is >= 'A' and <= 'Z')
            || material.CurrencyScale is < 0 or > 4 || choices.Payment is { } payment && payment.Currency != material.Currency
            || string.IsNullOrWhiteSpace(material.AcceptanceReference)
            || material.ValidFrom.Offset != TimeSpan.Zero || material.ValidUntil.Offset != TimeSpan.Zero
            || material.ValidFrom.UtcTicks % 10 != 0 || material.ValidUntil.UtcTicks % 10 != 0
            || material.ValidUntil <= material.ValidFrom) throw Denied();

        var s = material.Scope;
        if (s.Edition != context!.Edition.Edition.ToString()) throw Denied();
        var scope = new CampaignPolicyScope(s.DeploymentId, context.Edition.Edition, s.TenantId, s.StoreId, s.Market);
        if (!CampaignEconomicScopeAuthority.Matches(scope, context, store)) throw Denied();
        budget.ChargeWork(choices.Gifts.Count);
        budget.ChargePayload(256L * choices.Gifts.Count);
        if (choices.Gifts.Any(x => x is null)) throw Denied();
        var frozen = PromotionCheckoutV2Validation.FreezeReserve(new(fact.OperationId, fact.ClaimId,
            fact.CheckoutId, fact.IntentId, fact.CartId, fact.CartVersion, fact.IntentSchemaVersion,
            fact.AcceptedPlanFingerprint, fact.PolicyVersion,
            new(choices.Payment is { } p ? new(p.Currency, p.MethodId) : null, choices.ShippingSelectionRevision,
                choices.Gifts.Select(x => new CheckoutGiftSelection(x.CampaignId, x.RevisionId, x.TermsFingerprint,
                    x.BenefitId, x.RowId, x.EffectiveCommitmentId, x.CompositionFingerprint)).ToArray(), choices.ProtectedCouponReference)), max);
        var subject = new CampaignPlanSubject(fact.ActorUserId, fact.CustomerId, null);
        var expected = CampaignClaimIntentHash.Reserve(scope, Principal, subject, frozen, budget, token);
        var caller = CampaignClaimIntentHash.Reserve(scope, Principal, subject, request, budget, token);
        if (!string.Equals(expected, caller, StringComparison.Ordinal) || !Current()) throw Denied();

        var observed = clock.UtcNow.ToUniversalTime();
        var now = new DateTimeOffset(observed.UtcTicks - observed.UtcTicks % 10, TimeSpan.Zero);
        if (now < material.ValidFrom) throw Denied();
        bool replayOnly = fact.ReplayOnly || now >= material.ValidUntil;
        // Authorization lease is technical, not a commercial TTL. A fresh reserve never
        // outlives the independently accepted plan window; expired intents can only read receipts.
        var until = now.AddSeconds(30);
        if (!replayOnly && material.ValidUntil < until) until = material.ValidUntil;
        if (until <= now) throw Denied();
        return new(PromotionClaimOperation.Reserve, context, scope.StoreId, fact.OperationId, fact.CheckoutId,
            fact.ClaimId, fact.CartId, fact.IntentId, null, null, fact.ActorUserId, Principal,
            "order.accepted-promotion-intent:" + fact.IntentId.ToString("N"), now, until,
            new(fact.CustomerId, expected, material.PolicyFingerprint, material.PlanId, material.Generation,
                material.Currency, material.CurrencyScale, material.ValidFrom, material.ValidUntil, replayOnly, material.AcceptanceReference));
    }

    // Terminal transitions require Order's separate final-event/cancellation authority (S14-09).
    public Task<PromotionClaimAuthorization> RequireCommitAsync(CommitPromotionClaimRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        throw Denied();
    }

    public Task<PromotionClaimAuthorization> RequireReleaseAsync(ReleasePromotionClaimRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        throw Denied();
    }
}
