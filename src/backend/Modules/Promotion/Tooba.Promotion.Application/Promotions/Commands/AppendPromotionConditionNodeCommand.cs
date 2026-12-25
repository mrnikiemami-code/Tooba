using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Appends a group or a typed predicate to the current working version, not a published rule.</summary>
public sealed record AppendPromotionConditionNodeCommand(PromotionMembershipScope Scope, Guid VersionId,
    Guid ParentId, long ExpectedRevision, PromotionConditionNodeInput Input)
    : IRequest<Result<PromotionConditionNodeReceipt>>;

public sealed class AppendPromotionConditionNodeCommandHandler(IPromotionConditionTreeStore store)
    : IRequestHandler<AppendPromotionConditionNodeCommand, Result<PromotionConditionNodeReceipt>>
{
    public Task<Result<PromotionConditionNodeReceipt>> Handle(AppendPromotionConditionNodeCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (r.Scope.PromotionId == Guid.Empty || r.Scope.SellerPartyId == Guid.Empty
                || r.VersionId == Guid.Empty || r.ParentId == Guid.Empty || r.ExpectedRevision < 1 || r.Input is null)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            // A standalone append cannot prove the full eligible product population.
            if (r.Input.ProductQuantities is not null || r.Input.SalePrice is not null)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            if (r.Input.QualifyingQuantity is { } qualifying)
            {
                if (r.Input.GroupOperator is not null || r.Input.TargetFact is not null || r.Input.ComparisonOperator is not null
                    || r.Input.IncludeDescendants || r.Input.Scalar is not null || r.Input.ReferenceSet is not null)
                    throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
                qualifying.RequireValid();
            }
            if (r.Input.ReferenceSet is { } refs)
            {
                if (r.Input.GroupOperator is not null || r.Input.TargetFact is not null || r.Input.ComparisonOperator is not null
                    || r.Input.IncludeDescendants || r.Input.Scalar is not null)
                    throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
                refs.RequireValid();
            }
            if (r.Input.Scalar is { } scalar)
            {
                if (r.Input.GroupOperator is not null || r.Input.TargetFact is not null
                    || r.Input.ComparisonOperator is not null || r.Input.IncludeDescendants)
                    throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
                scalar.RequireValid();
            }
            return await store.AppendAsync(r.Scope, r.VersionId, r.ParentId, r.ExpectedRevision, r.Input, token);
        });
}
