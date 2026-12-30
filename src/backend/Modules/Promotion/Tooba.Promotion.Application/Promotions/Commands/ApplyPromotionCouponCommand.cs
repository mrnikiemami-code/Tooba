using System.Text.Json.Serialization;
using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Identity-only locator plus one secret input. Do not normalize, echo or persist the raw
/// code in transport/command diagnostics. Even malformed code attempts must reach the rate boundary.</summary>
public sealed record ApplyPromotionCouponCommand(Guid CartId, int ExpectedCartVersion,
    [property: JsonIgnore] string? Code) : IRequest<Result<PromotionCouponApplyReceipt>>
{
    public override string ToString() => nameof(ApplyPromotionCouponCommand);
}

public sealed class ApplyPromotionCouponCommandHandler(IPromotionCouponApplyOperation operation)
    : IRequestHandler<ApplyPromotionCouponCommand, Result<PromotionCouponApplyReceipt>>
{
    public Task<Result<PromotionCouponApplyReceipt>> Handle(ApplyPromotionCouponCommand request, CancellationToken token) =>
        operation.ApplyAsync(request.CartId, request.ExpectedCartVersion, request.Code, token);
}
