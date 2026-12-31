using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Explicit protected coupon admission command; not part of quote reads.</summary>
public interface IPromotionCouponApplyOperation
{
    Task<Result<PromotionCouponApplyReceipt>> ApplyAsync(Guid cartId, int expectedCartVersion, string? code,
        CancellationToken token);
}
