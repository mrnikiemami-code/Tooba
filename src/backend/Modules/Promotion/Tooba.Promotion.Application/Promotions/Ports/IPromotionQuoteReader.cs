using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Read the authoritative complete cart proposal without any economic mutation.</summary>
public sealed record PromotionQuoteReadResult(PromotionQuoteOutcome Outcome, PromotionShadowAssessment Shadow);

public interface IPromotionQuoteReader
{
    Task<PromotionQuoteOutcome> QuoteAsync(CheckoutAssessmentRequest input, CancellationToken token);
    Task<PromotionQuoteReadResult> QuoteWithShadowAsync(CheckoutAssessmentRequest input, CancellationToken token);
}
