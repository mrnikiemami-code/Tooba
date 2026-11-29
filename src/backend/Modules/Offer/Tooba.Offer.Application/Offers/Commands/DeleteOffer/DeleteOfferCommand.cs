using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.BuildingBlocks.Results;
using Tooba.Offer.Application.Offers.Ports;
using Tooba.Offer.Contracts.Errors;

namespace Tooba.Offer.Application.Offers.Commands.DeleteOffer;

/// <summary>Internal deletion use case. Only a future authorized transport may supply seller/actor identity. No route is released before owner dependency proof.</summary>
public sealed record DeleteOfferCommand(Guid OfferId, Guid SellerPartyId, DateTimeOffset ExpectedVersion,
    Guid OperationId, Guid ActorUserId) : IRequest<Result<OfferDeletionReceipt>>;

public sealed record OfferDeletionReceipt(Guid OfferId, Guid OperationId, bool Replayed);

internal sealed class DeleteOfferHandler(IOfferDeletionStore store, IClock clock)
    : IRequestHandler<DeleteOfferCommand, Result<OfferDeletionReceipt>>
{
    public async Task<Result<OfferDeletionReceipt>> Handle(DeleteOfferCommand request, CancellationToken cancellationToken)
    {
        if (request.OfferId == Guid.Empty || request.SellerPartyId == Guid.Empty ||
            request.ActorUserId == Guid.Empty || request.OperationId == Guid.Empty ||
            request.ExpectedVersion == default)
            return Result.Failure<OfferDeletionReceipt>(new SemanticError(OfferErrorCodes.DeletionRequestInvalid));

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
