using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

public sealed record ComparePromotionShadowQuery(ComparePromotionShadowRequest Input)
    : IRequest<Result<PromotionShadowAssessment>>
{
    public override string ToString() => nameof(ComparePromotionShadowQuery);
}

public sealed class ComparePromotionShadowQueryHandler(IEnumerable<IPromotionShadowComparisonReader> readers)
    : IRequestHandler<ComparePromotionShadowQuery, Result<PromotionShadowAssessment>>
{
    public Task<Result<PromotionShadowAssessment>> Handle(ComparePromotionShadowQuery request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var providers = readers.Take(2).ToArray();
        return providers.Length == 1 ? providers[0].CompareAsync(request.Input, token)
            : Task.FromResult(Result.Success(new PromotionShadowAssessment(PromotionShadowStatus.NotComparable,
                PromotionShadowReason.MissingVerifiedFacts)));
    }
}
