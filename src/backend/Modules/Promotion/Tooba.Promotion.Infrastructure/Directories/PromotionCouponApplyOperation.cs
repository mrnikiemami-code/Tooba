using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Product entry to the existing S14 protected owner. No alternate lookup, key, limiter,
/// campaign discovery or cart mutation. All owner denials for a valid locator have the same public result.</summary>
internal sealed class PromotionCouponApplyOperation(PromotionProtectedCouponUseCase protectedCoupons,
    ICurrentCommerceContext commerce, ICurrentStoreCommerceContext stores, ICurrentAuthenticatedUser user, IClock clock,
    CampaignRewardEvaluationSettings settings, ILogger<PromotionCouponApplyOperation> logger)
    : IPromotionCouponApplyOperation
{
    public async Task<Result<PromotionCouponApplyReceipt>> ApplyAsync(Guid cartId, int expectedCartVersion,
        string? code, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var context = commerce.Current;
        var store = stores.Current;
        var actor = user.UserId;
        var scope = CampaignEconomicScopeAuthority.Resolve(context, store);
        bool Current() => System.Transactions.Transaction.Current is null
            && scope is not null && user.IsAuthenticated && actor is Guid id && id != Guid.Empty
            && user.UserId == actor && ReferenceEquals(context, commerce.Current)
            && ReferenceEquals(store, stores.Current) && CampaignEconomicScopeAuthority.Matches(scope, context, store);
        if (cartId == Guid.Empty || expectedCartVersion <= 0)
            return Result.Failure<PromotionCouponApplyReceipt>(new SemanticError(PromotionErrorCodes.CheckoutV2Invalid));
        if (!Current() || scope is null) return Unavailable();

        try
        {
            var binding = await protectedCoupons.ValidateAsync(scope, cartId, expectedCartVersion, code,
                new CampaignRewardWorkBudget(settings), token);
            token.ThrowIfCancellationRequested();
            return Current() && binding is not null && binding.Reference != Guid.Empty && clock.UtcNow < binding.ValidUntil
                ? Result.Success(new PromotionCouponApplyReceipt(binding.Reference, binding.ValidUntil))
                : Unavailable();
        }
        catch (Exception ex)
        {
            token.ThrowIfCancellationRequested();
            // Never retain raw code, exception message, key, alias, protected reference or query data.
            logger.LogWarning("Promotion coupon apply unavailable: {FailureType}", ex.GetType().Name);
            return Unavailable();
        }
    }

    private static Result<PromotionCouponApplyReceipt> Unavailable() =>
        Result.Failure<PromotionCouponApplyReceipt>(new SemanticError(PromotionErrorCodes.CheckoutV2Unavailable));
}
