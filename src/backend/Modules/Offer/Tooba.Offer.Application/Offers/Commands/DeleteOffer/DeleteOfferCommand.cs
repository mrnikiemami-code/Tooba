using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.BuildingBlocks.Results;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Inventory.Contracts.Availability;
using Tooba.Offer.Application.Offers.Ports;
using Tooba.Offer.Contracts.Errors;
using Tooba.Order.Contracts.Fulfillment;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Contracts.Checkout;
using Tooba.Tax.Contracts.Ports;

namespace Tooba.Offer.Application.Offers.Commands.DeleteOffer;

/// <summary>Internal deletion use case. Only an authorized transport may supply seller/actor identity.</summary>
public sealed record DeleteOfferCommand(Guid OfferId, Guid SellerPartyId, DateTimeOffset ExpectedVersion,
    Guid OperationId, Guid ActorUserId) : IRequest<Result<OfferDeletionReceipt>>;

/// <summary>Durable outcome of one physical delete or exact replay.</summary>
/// <param name="OfferId">Deleted Offer identity.</param>
/// <param name="OperationId">Idempotency operation identity.</param>
/// <param name="Replayed">True when the same operation/revision was already applied.</param>
public sealed record OfferDeletionReceipt(Guid OfferId, Guid OperationId, bool Replayed);

internal sealed class DeleteOfferHandler(
    IOfferDeletionStore store,
    IClock clock,
    IOfferStore offers,
    ICartOfferUsageReader cartUsage,
    IOfferOrderReferenceReader orders,
    IOfferPriceReferenceReader prices,
    IOfferInventoryReferenceReader inventory,
    IOfferPromotionReferenceReader promotions,
    IOfferTaxReferenceReader taxes,
    ICatalogBundleOfferReferenceReader bundles)
    : IRequestHandler<DeleteOfferCommand, Result<OfferDeletionReceipt>>
{
    public async Task<Result<OfferDeletionReceipt>> Handle(DeleteOfferCommand request, CancellationToken cancellationToken)
    {
        if (request.OfferId == Guid.Empty || request.SellerPartyId == Guid.Empty ||
            request.ActorUserId == Guid.Empty || request.OperationId == Guid.Empty ||
            request.ExpectedVersion == default)
            return Result.Failure<OfferDeletionReceipt>(new SemanticError(OfferErrorCodes.DeletionRequestInvalid));

        // Check owner before any dependency lookup to avoid cross-seller existence disclosure.
        // Missing live rows are handled only by the atomic owner-scoped receipt kernel.
        var offer = await offers.GetByIdAsync(request.OfferId, cancellationToken);
        if (offer is not null)
        {
            if (offer.SellerPartyId != request.SellerPartyId)
                return Result.Failure<OfferDeletionReceipt>(new SemanticError(OfferErrorCodes.NotFound));
            if (await cartUsage.HasObservedUsageAsync(request.OfferId, cancellationToken) ||
                await orders.HasOrderReferenceAsync(request.OfferId, cancellationToken) ||
                await prices.HasPriceReferenceAsync(request.OfferId, cancellationToken) ||
                await inventory.HasInventoryReferenceAsync(request.OfferId, cancellationToken) ||
                await promotions.HasPromotionReferenceAsync(request.OfferId, cancellationToken) ||
                await taxes.HasTaxReferenceAsync(request.OfferId, cancellationToken) ||
                await bundles.HasBundleOfferReferenceAsync(request.OfferId, cancellationToken))
                return Result.Failure<OfferDeletionReceipt>(new SemanticError(OfferErrorCodes.DeletionProtected));
        }

        var outcome = await store.TryDeleteAsync(request.OfferId, request.SellerPartyId,
            request.ExpectedVersion, request.OperationId, request.ActorUserId, clock.UtcNow, cancellationToken);
        return outcome switch
        {
            OfferDeletionOutcome.Deleted or OfferDeletionOutcome.Replayed =>
                Result.Success(new OfferDeletionReceipt(request.OfferId, request.OperationId, outcome == OfferDeletionOutcome.Replayed)),
            OfferDeletionOutcome.NotFound => Result.Failure<OfferDeletionReceipt>(new SemanticError(OfferErrorCodes.NotFound)),
            OfferDeletionOutcome.Conflict => Result.Failure<OfferDeletionReceipt>(new SemanticError(FoundationErrorCodes.ConcurrencyConflict)),
            OfferDeletionOutcome.Protected => Result.Failure<OfferDeletionReceipt>(new SemanticError(OfferErrorCodes.DeletionProtected)),
            _ => Result.Failure<OfferDeletionReceipt>(new SemanticError(OfferErrorCodes.DeletionHistoryUnknown)),
        };
    }
}
