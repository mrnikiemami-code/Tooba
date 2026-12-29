using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Internal typed owner-use-case boundary for the S14-09 terminal protocol.
/// In-process only; real Order lifecycle providers remain independently required.
/// No caller-supplied proof/scope, and no new public transport.</summary>
internal sealed class PromotionTerminalClaimUseCases(PromotionTerminalExecutor executor, PromotionClaimRecoveryReader reader,
    CampaignRewardEvaluationSettings settings) : IPromotionTerminalClaimOperations
{
    public async Task<Result<PromotionClaimReceipt>> CommitAsync(CommitPromotionClaimRequest input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try { PromotionCheckoutV2Validation.RequireCommit(input); }
        catch (ContractOperationException) { return Fail<PromotionClaimReceipt>(PromotionErrorCodes.CheckoutV2Invalid); }
        return Map(await executor.ExecuteAsync(PromotionTerminalCommand.From(input), new(settings), token));
    }

    public async Task<Result<PromotionClaimReceipt>> ReleaseAsync(ReleasePromotionClaimRequest input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try { PromotionCheckoutV2Validation.RequireRelease(input); }
        catch (ContractOperationException) { return Fail<PromotionClaimReceipt>(PromotionErrorCodes.CheckoutV2Invalid); }
        return Map(await executor.ExecuteAsync(PromotionTerminalCommand.From(input), new(settings), token));
    }

    public async Task<Result<PromotionClaimReadResult>> GetAsync(GetPromotionClaimRequest input, CancellationToken token)
    {
        var result = await reader.ReadAsync(input, new(settings), token);
        return result.ErrorCode is null && result.Value is not null ? Result.Success(result.Value)
            : Fail<PromotionClaimReadResult>(result.ErrorCode ?? PromotionErrorCodes.CheckoutV2Unavailable);
    }

    // A late commit can have a durable Expired receipt and still be a command failure.
    // Recover the immutable receipt explicitly via Get; never report order success.
    private static Result<PromotionClaimReceipt> Map(PromotionTerminalWriteResult result) =>
        result.ErrorCode is null && result.Receipt is { RejectionCode: null, Claim: not null } receipt
            ? Result.Success(receipt) : Fail<PromotionClaimReceipt>(result.ErrorCode ?? PromotionErrorCodes.CheckoutV2Unavailable);

    private static Result<T> Fail<T>(string code) => Result.Failure<T>(new SemanticError(code));
}
