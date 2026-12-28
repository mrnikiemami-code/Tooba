using MediatR;
using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Errors;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Adapters;

internal sealed class PromotionEvaluationV2Adapter(ISender sender) : IPromotionEvaluationV2
{
    public async Task<Result<CheckoutAssessment>> AssessCartAsync(CheckoutAssessmentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new EvaluateCheckoutQuery(request), cancellationToken);
        if (result.IsSuccess || result.Errors.Count != 1) return result;
        return result.FirstError.Code switch
        {
            // Avoid distinguishing an existing inaccessible cart from a missing cart.
            CartErrorCodes.Missing or CartErrorCodes.AccessDenied or CartErrorCodes.GuestInvalid
                or CartErrorCodes.AuthenticationRequired or CartErrorCodes.Expired =>
                Result.Failure<CheckoutAssessment>(new SemanticError(PromotionErrorCodes.CheckoutV2Unavailable)),
            CartErrorCodes.VersionConflict =>
                Result.Success(new CheckoutAssessment(CheckoutAssessmentStatus.RepriceRequired)),
            _ => result
        };
    }

    public Task<Result<CardBatchAssessment>> AssessCardsAsync(CardAssessmentRequest request,
        CancellationToken cancellationToken) =>
        sender.Send(new EvaluateBatchQuery(request), cancellationToken);
}
