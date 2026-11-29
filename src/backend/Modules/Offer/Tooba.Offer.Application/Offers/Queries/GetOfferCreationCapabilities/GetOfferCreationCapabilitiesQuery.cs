using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Offer.Application.Offers.Policies;
using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Offer.Application.Offers.Queries.GetOfferCreationCapabilities;

/// <summary>Reads the authorized admin creation context; does not grant any mutation permission.</summary>
public sealed record GetOfferCreationCapabilitiesQuery : IRequest<Result<OfferCreationCapabilities>>;

/// <summary>Whether the current installation supports staging a Platform-fulfilled offered allocation.</summary>
public sealed record OfferCreationCapabilities(bool CanStagePlatformOfferedQuantity);

internal sealed class GetOfferCreationCapabilitiesHandler(ICurrentCommerceContext commerce)
    : IRequestHandler<GetOfferCreationCapabilitiesQuery, Result<OfferCreationCapabilities>>
{
    public Task<Result<OfferCreationCapabilities>> Handle(GetOfferCreationCapabilitiesQuery request, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success(new OfferCreationCapabilities(
            OfferCapabilityPolicy.CanEditOfferedQuantity(commerce, OfferFulfillmentResponsibility.Platform))));
}
