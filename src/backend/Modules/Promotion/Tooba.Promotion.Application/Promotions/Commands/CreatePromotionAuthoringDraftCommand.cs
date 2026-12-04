using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Commands;

/// <summary>Internal identity creation; not an HTTP body or publishing command.</summary>
public sealed record CreatePromotionAuthoringDraftCommand(Guid? AuthorizedSellerId, string Name,
    DateTimeOffset EffectiveFrom, DateTimeOffset? EffectiveTo) : IRequest<Result<PromotionAuthoringDraft>>;

public sealed class CreatePromotionAuthoringDraftCommandHandler(IPromotionAuthoringDraftStore store)
    : IRequestHandler<CreatePromotionAuthoringDraftCommand, Result<PromotionAuthoringDraft>>
{
    public Task<Result<PromotionAuthoringDraft>> Handle(CreatePromotionAuthoringDraftCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (r.AuthorizedSellerId == Guid.Empty || string.IsNullOrWhiteSpace(r.Name)
                || r.Name.Trim().Length > 256 || r.EffectiveTo <= r.EffectiveFrom)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return await store.CreateAsync(r.AuthorizedSellerId, r.Name.Trim(),
                r.EffectiveFrom.ToUniversalTime(), r.EffectiveTo?.ToUniversalTime(), token);
        });
}
