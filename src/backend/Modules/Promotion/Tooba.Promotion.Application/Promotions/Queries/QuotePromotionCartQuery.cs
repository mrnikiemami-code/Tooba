using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Internal cart-wide read, never an acceptance or reserve command.</summary>
public sealed record QuotePromotionCartQuery(CheckoutAssessmentRequest Input) : IRequest<Result<PromotionQuoteOutcome>>
{
    public override string ToString() => nameof(QuotePromotionCartQuery);
}

public sealed class QuotePromotionCartQueryHandler(IEnumerable<IPromotionQuoteReader> readers)
    : IRequestHandler<QuotePromotionCartQuery, Result<PromotionQuoteOutcome>>
{
    public Task<Result<PromotionQuoteOutcome>> Handle(QuotePromotionCartQuery request, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            token.ThrowIfCancellationRequested();
            var providers = readers.Take(2).ToArray();
            return providers.Length == 1 ? await providers[0].QuoteAsync(request.Input, token)
                : PromotionQuoteOutcome.Incomplete();
        });
}
