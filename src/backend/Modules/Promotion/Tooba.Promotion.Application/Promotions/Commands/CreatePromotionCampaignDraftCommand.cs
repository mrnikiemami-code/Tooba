using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Internal campaign creation; owner must already be authorized by the caller boundary.</summary>
public sealed record CreatePromotionCampaignDraftCommand(Guid? AuthorizedOwnerSellerId, string Name,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo, Guid? CreationId = null) : IRequest<Result<PromotionCampaignDraft>>;

public sealed class CreatePromotionCampaignDraftCommandHandler(IPromotionCampaignDraftStore store)
    : IRequestHandler<CreatePromotionCampaignDraftCommand, Result<PromotionCampaignDraft>>
{
    public Task<Result<PromotionCampaignDraft>> Handle(CreatePromotionCampaignDraftCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (r.AuthorizedOwnerSellerId == Guid.Empty || string.IsNullOrWhiteSpace(r.Name)
                || r.Name.Trim().Length > 256 || r.EffectiveTo <= r.EffectiveFrom || r.CreationId == Guid.Empty)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return await store.CreateAsync(r.AuthorizedOwnerSellerId, r.Name.Trim(),
                r.EffectiveFrom.ToUniversalTime(), r.EffectiveTo?.ToUniversalTime(), token, r.CreationId);
        });
}
