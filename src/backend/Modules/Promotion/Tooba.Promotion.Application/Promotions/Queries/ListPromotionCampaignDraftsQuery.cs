using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Bounded draft list for an exact owner already admitted by the HTTP boundary. Null means platform only.</summary>
public sealed record ListPromotionCampaignDraftsQuery(Guid? AuthorizedOwnerSellerId, int Page, int PageSize,
    bool SellerOwnedOnly = false)
    : IRequest<Result<PromotionCampaignDraftPage>>;

public sealed class ListPromotionCampaignDraftsQueryHandler(IPromotionCampaignDraftStore store)
    : IRequestHandler<ListPromotionCampaignDraftsQuery, Result<PromotionCampaignDraftPage>>
{
    public Task<Result<PromotionCampaignDraftPage>> Handle(ListPromotionCampaignDraftsQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (r.AuthorizedOwnerSellerId == Guid.Empty || r.Page is < 1 or > 100000 || r.PageSize is < 1 or > 20
                || r.SellerOwnedOnly && r.AuthorizedOwnerSellerId is not null)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            return r.SellerOwnedOnly
                ? await store.ListSellerOwnedAsync(r.Page, r.PageSize, token)
                : await store.ListAsync(r.AuthorizedOwnerSellerId, r.Page, r.PageSize, token);
        });
}
