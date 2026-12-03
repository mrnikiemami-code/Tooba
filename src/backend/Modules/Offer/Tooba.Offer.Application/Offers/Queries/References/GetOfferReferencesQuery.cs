using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Grid;
using Tooba.Offer.Application.Offers.Ports;
using Tooba.Offer.Application.Offers.ReadModels;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Errors;
using Tooba.StoreContext.Contracts.Current;

#pragma warning disable CS1591
namespace Tooba.Offer.Application.Offers.Queries.References;

public sealed record GetEffectiveMarketQuery : IRequest<Result<IReadOnlyList<string>>>;
public sealed class GetEffectiveMarketHandler(ICurrentStoreCommerceContext commerce)
    : IRequestHandler<GetEffectiveMarketQuery, Result<IReadOnlyList<string>>>
{
    public Task<Result<IReadOnlyList<string>>> Handle(GetEffectiveMarketQuery request, CancellationToken token)
    {
        var market = commerce.Current?.Market;
        if (string.IsNullOrWhiteSpace(market))
            return Task.FromResult(Result.Failure<IReadOnlyList<string>>(new SemanticError(OfferErrorCodes.EffectiveMarketUnavailable)));
        return Task.FromResult(Result.Success<IReadOnlyList<string>>([market]));
    }
}
public sealed record GetOfferReferencesQuery(Guid[] Ids, string Locale) : IRequest<Result<GridPageResponse<SellerOfferListItem>>>;
public sealed class GetOfferReferencesHandler(IOfferListQueryPort reader, OfferReadModelComposer composer)
    : IRequestHandler<GetOfferReferencesQuery, Result<GridPageResponse<SellerOfferListItem>>>
{
    public async Task<Result<GridPageResponse<SellerOfferListItem>>> Handle(GetOfferReferencesQuery request, CancellationToken token)
    {
        if (request.Ids.Length is < 1 or > 20 || request.Ids.Any(id => id == Guid.Empty))
            return Result.Failure<GridPageResponse<SellerOfferListItem>>(new SemanticError(OfferErrorCodes.ReferenceRequestInvalid));
        var page = await reader.QueryAsync(new OfferListCriteria(null, null, null, 1, 20, null, false, request.Ids), token);
        return Result.Success(new GridPageResponse<SellerOfferListItem>(
            await composer.ListAsync(page.Items, token, request.Locale), page.Page, page.PageSize, page.TotalCount));
    }
}
