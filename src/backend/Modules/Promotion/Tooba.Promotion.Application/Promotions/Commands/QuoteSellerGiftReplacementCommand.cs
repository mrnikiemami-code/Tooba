using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Revalidates and quotes one replacement of the authenticated seller's gift row.</summary>
public sealed record QuoteSellerGiftReplacementCommand(Guid SellerPartyId, Guid RequestId, Guid GiftRowId,
    string ProposedRowKind, Guid ProposedReferenceOfferId, Guid? ProposedBundleId, long? ProposedBundleRevision)
    : IRequest<Result<SellerGiftReplacementQuoteView>>;

/// <summary>Invokes the owning read-only quote operation against current owner facts.</summary>
public sealed class QuoteSellerGiftReplacementCommandHandler(ICampaignParticipationStore store)
    : IRequestHandler<QuoteSellerGiftReplacementCommand, Result<SellerGiftReplacementQuoteView>>
{
    /// <inheritdoc />
    public Task<Result<SellerGiftReplacementQuoteView>> Handle(QuoteSellerGiftReplacementCommand r,
        CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.QuoteGiftReplacementAsync(r.SellerPartyId, r.RequestId,
            r.GiftRowId, r.ProposedRowKind, r.ProposedReferenceOfferId, r.ProposedBundleId,
            r.ProposedBundleRevision, token));
}
