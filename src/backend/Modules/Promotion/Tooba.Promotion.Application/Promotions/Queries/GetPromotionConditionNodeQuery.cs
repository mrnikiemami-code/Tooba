using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Reads a single draft condition node with its typed operands.</summary>
public sealed record GetPromotionConditionNodeQuery(PromotionMembershipScope Scope, Guid VersionId, Guid NodeId)
    : IRequest<Result<PromotionConditionNodeView>>;

public sealed class GetPromotionConditionNodeQueryHandler(IPromotionConditionTreeStore store)
    : IRequestHandler<GetPromotionConditionNodeQuery, Result<PromotionConditionNodeView>>
{
    public Task<Result<PromotionConditionNodeView>> Handle(GetPromotionConditionNodeQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (r.Scope.PromotionId == Guid.Empty || r.Scope.SellerPartyId == Guid.Empty
                || r.VersionId == Guid.Empty || r.NodeId == Guid.Empty)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return await store.ReadNodeAsync(r.Scope, r.VersionId, r.NodeId, token);
        });
}
