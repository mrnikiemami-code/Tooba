using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Cart.Contracts.Errors;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Adapters;

internal sealed class PromotionQuoteV2Adapter(ISender sender) : IPromotionQuoteV2
{
    public async Task<Result<PromotionQuoteOutcome>> QuoteCartAsync(CheckoutAssessmentRequest request, CancellationToken token)
    {
        var result = await sender.Send(new QuotePromotionCartQuery(request), token);
        if (result.IsSuccess || result.Errors.Count != 1) return result;
        return result.FirstError.Code switch
        {
            CartErrorCodes.Missing or CartErrorCodes.AccessDenied or CartErrorCodes.GuestInvalid
                or CartErrorCodes.AuthenticationRequired or CartErrorCodes.Expired =>
                Result.Failure<PromotionQuoteOutcome>(new SemanticError(PromotionErrorCodes.CheckoutV2Unavailable)),
            CartErrorCodes.VersionConflict => Result.Success(PromotionQuoteOutcome.Reprice()),
            _ => result
        };
    }
}
