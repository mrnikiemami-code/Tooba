using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Replaces the whole draft condition tree in one revision-serialized operation.</summary>
public sealed record ReplacePromotionConditionTreeCommand(PromotionMembershipScope Scope, Guid VersionId,
    long ExpectedRevision, PromotionConditionReplacementInput Input)
    : IRequest<Result<PromotionConditionTreeSnapshot>>;

public sealed class ReplacePromotionConditionTreeCommandHandler(IPromotionConditionTreeStore store)
    : IRequestHandler<ReplacePromotionConditionTreeCommand, Result<PromotionConditionTreeSnapshot>>
{
    public Task<Result<PromotionConditionTreeSnapshot>> Handle(ReplacePromotionConditionTreeCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (r.Scope.PromotionId == Guid.Empty || r.Scope.SellerPartyId == Guid.Empty
                || r.VersionId == Guid.Empty || r.ExpectedRevision < 1 || r.Input?.Root is null
                || string.IsNullOrWhiteSpace(r.Input.Locale))
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return await store.ReplaceAsync(r.Scope, r.VersionId, r.ExpectedRevision, r.Input, token);
        });
}
