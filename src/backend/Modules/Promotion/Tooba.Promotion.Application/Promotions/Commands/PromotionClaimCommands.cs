using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Protected in-process owner command; the operation validates and freezes before access.</summary>
public sealed record ReservePromotionClaimCommand(ReservePromotionClaimRequest Input)
    : IRequest<Result<PromotionClaimReceipt>>
{
    public override string ToString() => nameof(ReservePromotionClaimCommand);
}

public sealed class ReservePromotionClaimCommandHandler(IPromotionReserveClaimOperation operation)
    : IRequestHandler<ReservePromotionClaimCommand, Result<PromotionClaimReceipt>>
{
    public Task<Result<PromotionClaimReceipt>> Handle(ReservePromotionClaimCommand request, CancellationToken token) =>
        operation.ReserveAsync(request.Input, token);
}

public sealed record CommitPromotionClaimCommand(CommitPromotionClaimRequest Input)
    : IRequest<Result<PromotionClaimReceipt>>
{
    public override string ToString() => nameof(CommitPromotionClaimCommand);
}

public sealed class CommitPromotionClaimCommandHandler(IPromotionTerminalClaimOperations operation)
    : IRequestHandler<CommitPromotionClaimCommand, Result<PromotionClaimReceipt>>
{
    public Task<Result<PromotionClaimReceipt>> Handle(CommitPromotionClaimCommand request, CancellationToken token) =>
        operation.CommitAsync(request.Input, token);
}

public sealed record ReleasePromotionClaimCommand(ReleasePromotionClaimRequest Input)
    : IRequest<Result<PromotionClaimReceipt>>
{
    public override string ToString() => nameof(ReleasePromotionClaimCommand);
}

public sealed class ReleasePromotionClaimCommandHandler(IPromotionTerminalClaimOperations operation)
    : IRequestHandler<ReleasePromotionClaimCommand, Result<PromotionClaimReceipt>>
{
    public Task<Result<PromotionClaimReceipt>> Handle(ReleasePromotionClaimCommand request, CancellationToken token) =>
        operation.ReleaseAsync(request.Input, token);
}
