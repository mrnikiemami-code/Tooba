using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Creates an incomplete, non-executable child rule; never attaches an existing rule.</summary>
public sealed record AppendPromotionCampaignRuleCommand(PromotionCampaignScope Scope, string Name,
    long ExpectedCampaignRevision) : IRequest<Result<PromotionCampaignRuleReceipt>>;

public sealed class AppendPromotionCampaignRuleCommandHandler(IPromotionCampaignDraftStore store)
    : IRequestHandler<AppendPromotionCampaignRuleCommand, Result<PromotionCampaignRuleReceipt>>
{
    public Task<Result<PromotionCampaignRuleReceipt>> Handle(AppendPromotionCampaignRuleCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (r.Scope.CampaignId == Guid.Empty || r.Scope.CallerSellerId == Guid.Empty
                || string.IsNullOrWhiteSpace(r.Name) || r.Name.Trim().Length > 256 || r.ExpectedCampaignRevision < 1)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return await store.AppendRuleAsync(r.Scope, r.Name.Trim(), r.ExpectedCampaignRevision, token);
        });
}
