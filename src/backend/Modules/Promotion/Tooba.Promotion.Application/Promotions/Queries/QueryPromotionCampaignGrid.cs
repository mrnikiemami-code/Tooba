using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Grid;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Queries;

public sealed record QueryPromotionCampaignGrid(Guid? AuthorizedOwnerSellerId, bool SellerOwnedOnly,
    GridQueryRequest Query, string Culture) : IRequest<Result<PromotionCampaignDraftPage>>;

public sealed class QueryPromotionCampaignGridHandler(IPromotionCampaignGridReader reader)
    : IRequestHandler<QueryPromotionCampaignGrid, Result<PromotionCampaignDraftPage>>
{
    public Task<Result<PromotionCampaignDraftPage>> Handle(QueryPromotionCampaignGrid request, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            if (request.AuthorizedOwnerSellerId == Guid.Empty ||
                request.SellerOwnedOnly && request.AuthorizedOwnerSellerId is not null ||
                string.IsNullOrWhiteSpace(request.Culture) || request.Culture.Length > 32)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            var query = PromotionCampaignGridPolicy.Normalize(request.Query);
            return await reader.QueryAsync(request.AuthorizedOwnerSellerId, request.SellerOwnedOnly,
                query, request.Culture.Trim(), token);
        });
}
