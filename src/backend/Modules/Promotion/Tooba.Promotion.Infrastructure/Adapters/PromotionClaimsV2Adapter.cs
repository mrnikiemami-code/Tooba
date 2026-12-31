using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Infrastructure.Adapters;

/// <summary>In-process contract only; no endpoint or activation switch.</summary>
internal sealed class PromotionClaimsV2Adapter(ISender sender) : IPromotionClaimsV2
{
    public Task<Result<PromotionClaimReceipt>> ReserveAsync(ReservePromotionClaimRequest request, CancellationToken token) =>
        sender.Send(new ReservePromotionClaimCommand(request), token);

    public Task<Result<PromotionClaimReceipt>> CommitAsync(CommitPromotionClaimRequest request, CancellationToken token) =>
        sender.Send(new CommitPromotionClaimCommand(request), token);

    public Task<Result<PromotionClaimReceipt>> ReleaseAsync(ReleasePromotionClaimRequest request, CancellationToken token) =>
        sender.Send(new ReleasePromotionClaimCommand(request), token);

    public Task<Result<PromotionClaimReadResult>> GetAsync(GetPromotionClaimRequest request, CancellationToken token) =>
        sender.Send(new GetPromotionClaimQuery(request), token);
}
