using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Offer.Application.Offers.Policies;

/// <summary>Shared projection of inventory capability; actual commands still enforce authorization and owner policy.</summary>
internal static class OfferCapabilityPolicy
{
    internal static bool CanEditOfferedQuantity(ICurrentCommerceContext? commerce, OfferFulfillmentResponsibility? responsibility) =>
        commerce?.Current is { Edition.Edition: ToobaEdition.Marketplace, Tenant: null }
        && responsibility == OfferFulfillmentResponsibility.Platform;
}
