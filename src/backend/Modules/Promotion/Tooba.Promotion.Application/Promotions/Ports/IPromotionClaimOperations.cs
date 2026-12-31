using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Owner-scoped reserve orchestration. No caller supplies namespace, proof or economics.</summary>
public interface IPromotionReserveClaimOperation
{
    Task<Result<PromotionClaimReceipt>> ReserveAsync(ReservePromotionClaimRequest request, CancellationToken token);
}

/// <summary>Independent terminal/recovery operations; never use reserve acceptance as lifecycle authority.</summary>
public interface IPromotionTerminalClaimOperations
{
    Task<Result<PromotionClaimReceipt>> CommitAsync(CommitPromotionClaimRequest request, CancellationToken token);
    Task<Result<PromotionClaimReceipt>> ReleaseAsync(ReleasePromotionClaimRequest request, CancellationToken token);
    Task<Result<PromotionClaimReadResult>> GetAsync(GetPromotionClaimRequest request, CancellationToken token);
}
