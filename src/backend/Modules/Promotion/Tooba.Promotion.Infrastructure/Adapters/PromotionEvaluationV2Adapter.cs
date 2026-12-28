using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Infrastructure.Adapters;

internal sealed class PromotionEvaluationV2Adapter(ISender sender) : IPromotionEvaluationV2
{
    public Task<Result<CheckoutAssessment>> AssessCartAsync(CheckoutAssessmentRequest request,
        CancellationToken cancellationToken) =>
        sender.Send(new EvaluateCheckoutQuery(request), cancellationToken);

    public Task<Result<CardBatchAssessment>> AssessCardsAsync(CardAssessmentRequest request,
        CancellationToken cancellationToken) =>
        sender.Send(new EvaluateBatchQuery(request), cancellationToken);
}
