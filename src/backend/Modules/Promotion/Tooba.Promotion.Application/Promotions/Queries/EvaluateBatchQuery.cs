using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>ارزیابی داخلی کارت‌های مستقل با نتیجه کمینه V2.</summary>
public sealed record EvaluateBatchQuery(CardAssessmentRequest Input) : IRequest<Result<CardBatchAssessment>>;

/// <summary>اعتبارسنجی، خواندن دسته‌ای و کنترل تطابق خروجی با درخواست اصلی.</summary>
public sealed class EvaluateBatchQueryHandler(ICampaignCardAssessmentReader reader, ICurrentAuthenticatedUser user)
    : IRequestHandler<EvaluateBatchQuery, Result<CardBatchAssessment>>
{
    /// <inheritdoc />
    public Task<Result<CardBatchAssessment>> Handle(EvaluateBatchQuery request, CancellationToken token) =>
        PromotionOperation.ExecuteAsync<CardBatchAssessment>(async () =>
        {
            token.ThrowIfCancellationRequested();
            var authenticated = user.IsAuthenticated;
            var buyer = user.UserId;
            if (request.Input?.OfferIds is not { Count: >= 1 and <= 40 } input)
                throw InvalidRequest();
            if (authenticated != buyer.HasValue || buyer == Guid.Empty) throw Unavailable();

            // Freeze the caller's list before any await. Result order belongs to this snapshot.
            var ids = input.Take(41).ToArray();
            if (ids.Length is < 1 or > 40 || ids.Contains(Guid.Empty) || ids.Distinct().Count() != ids.Length)
                throw InvalidRequest();

            var read = await reader.ReadForAssessmentAsync(Array.AsReadOnly(ids), buyer, token);
            token.ThrowIfCancellationRequested();
            if (authenticated != user.IsAuthenticated || buyer != user.UserId) throw Unavailable();
            if (read.ResourceLimited)
                return new CardBatchAssessment(true, []);
            if (read.Preview is not { } preview || preview.Cards.Count != ids.Length
                || string.IsNullOrWhiteSpace(preview.Market) || string.IsNullOrWhiteSpace(preview.Channel)
                || preview.Currency is not { Length: 3 } || preview.Currency.Any(c => c is < 'A' or > 'Z'))
                return Incomplete(ids);

            var requested = ids.ToHashSet();
            var byId = new Dictionary<Guid, CampaignCardEligibility>();
            foreach (var card in preview.Cards)
            {
                token.ThrowIfCancellationRequested();
                if (card is null || !requested.Contains(card.OfferId) || !byId.TryAdd(card.OfferId, card))
                    return Incomplete(ids);
            }

            var result = ids.Select(id => new CardAssessment(id, Assess(byId[id], preview.Currency, token))).ToArray();
            return new CardBatchAssessment(false, Array.AsReadOnly(result));
        });

    private static ContractOperationException InvalidRequest() =>
        new(PromotionErrorCodes.CheckoutV2Invalid);

    private static ContractOperationException Unavailable() =>
        new(PromotionErrorCodes.CheckoutV2Unavailable);

    private static CardBatchAssessment Incomplete(Guid[] ids) =>
        new(false, Array.AsReadOnly(ids.Select(id => new CardAssessment(id, CardAssessmentStatus.IncompleteFacts)).ToArray()));

    private static CardAssessmentStatus Assess(CampaignCardEligibility card, string currency, CancellationToken token)
    {
        if (card.Reason is not null || card.Decisions is null) return CardAssessmentStatus.IncompleteFacts;
        var revisions = new HashSet<Guid>();
        var positive = false;
        foreach (var decision in card.Decisions)
        {
            token.ThrowIfCancellationRequested();
            if (decision is null || decision.RevisionId == Guid.Empty || decision.CampaignId == Guid.Empty
                || decision.CampaignRevision <= 0 || !revisions.Add(decision.RevisionId)
                || decision.Currency != currency || string.IsNullOrWhiteSpace(decision.TermsFingerprint)
                || decision.Eligible is null)
                return CardAssessmentStatus.IncompleteFacts;
            positive |= decision.Eligible == true;
        }
        // Positive eligibility is only a diagnostic card match, never a cart quote.
        return positive ? CardAssessmentStatus.PolicyBlocked : CardAssessmentStatus.NoEligible;
    }
}
