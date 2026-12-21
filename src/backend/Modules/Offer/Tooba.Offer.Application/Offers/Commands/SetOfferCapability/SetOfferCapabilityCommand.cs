using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Offer.Application.Offers.History;
using Tooba.Offer.Application.Offers.Ports;
using Tooba.Offer.Application.Offers.ReadModels;
using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Offer.Application.Offers.Commands.SetOfferCapability;

/// <summary>Sets the independent sale/gift capability facts of a seller-owned offer.</summary>
public sealed record SetOfferCapabilityCommand(
    Guid OfferId,
    Guid SellerPartyId,
    bool SaleCapable,
    bool GiftCapable,
    Guid? ActorUserId = null) : IRequest<Result<SellerOfferDetailPage>>;

internal sealed class SetOfferCapabilityHandler(
    IOfferStore store,
    IClock clock,
    IIdGenerator ids,
    IOfferHistoryWriter history,
    OfferReadModelComposer readModels) : IRequestHandler<SetOfferCapabilityCommand, Result<SellerOfferDetailPage>>
{
    public async Task<Result<SellerOfferDetailPage>> Handle(SetOfferCapabilityCommand request, CancellationToken cancellationToken)
    {
        var offer = await store.GetByIdAsync(request.OfferId, cancellationToken);
        if (offer is null || offer.SellerPartyId != request.SellerPartyId)
            return OfferReadModelComposer.NotFound<SellerOfferDetailPage>();
        var previous = OfferHistorySummaries.Capability(offer);
        var capability = offer.SetGiftCapability(request.SaleCapable, request.GiftCapable, clock.UtcNow);
        if (capability.IsFailure)
            return Result.Failure<SellerOfferDetailPage>(capability.Errors);
        await history.AppendAsync(
            OfferHistorySummaries.CreateEntry(
                ids.NewId(),
                offer.OfferId,
                clock.UtcNow,
                OfferHistorySummaries.CommercialChanged,
                OfferHistorySummaries.CommercialChanged,
                previous,
                OfferHistorySummaries.Capability(offer),
                request.ActorUserId),
            cancellationToken);
        await store.SaveChangesAsync(cancellationToken);
        return Result.Success(await readModels.DetailAsync(offer, cancellationToken));
    }
}
