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
/// <summary>Reads only configured market codes for the resolved store, never other tenants.</summary>
public sealed record GetAllowedMarketReferencesQuery(string? Search, int Page, int PageSize, string[]? IncludeCodes)
    : IRequest<Result<AllowedMarketReferencePage>>;
public sealed record AllowedMarketReferenceRow(string Id, string Label);
public sealed record AllowedMarketReferencePage(IReadOnlyList<AllowedMarketReferenceRow> Items, int TotalCount);
public sealed class GetAllowedMarketReferencesHandler(ICurrentStoreCommerceContext commerce)
    : IRequestHandler<GetAllowedMarketReferencesQuery, Result<AllowedMarketReferencePage>>
{
    public Task<Result<AllowedMarketReferencePage>> Handle(GetAllowedMarketReferencesQuery request, CancellationToken token)
    {
        if (request.Page is < 1 or > 100000 || request.PageSize is < 1 or > 20
            || request.Search?.Length > 200
            || (request.IncludeCodes is { } codes && (codes.Length is < 1 or > 20
                || codes.Length > request.PageSize || request.Page != 1
                || !string.IsNullOrWhiteSpace(request.Search)
                || codes.Any(c => string.IsNullOrWhiteSpace(c) || c.Length > 16))))
            return Task.FromResult(Result.Failure<AllowedMarketReferencePage>(new SemanticError(OfferErrorCodes.ReferenceRequestInvalid)));

        var current = commerce.Current;
        var market = current?.Market;
        if (string.IsNullOrWhiteSpace(market))
            return Task.FromResult(Result.Failure<AllowedMarketReferencePage>(new SemanticError(OfferErrorCodes.EffectiveMarketUnavailable)));
        IReadOnlyList<string> allowed = current!.AllowedMarkets ?? [market];
        if (allowed.Count == 0 || allowed.Count > 200 || !allowed.Contains(market, StringComparer.Ordinal)
            || allowed.Any(c => string.IsNullOrWhiteSpace(c) || c.Length > 16)
            || allowed.Distinct(StringComparer.Ordinal).Count() != allowed.Count)
            return Task.FromResult(Result.Failure<AllowedMarketReferencePage>(new SemanticError(OfferErrorCodes.EffectiveMarketUnavailable)));

        IEnumerable<string> query = allowed;
        if (request.IncludeCodes is { } requested)
            query = query.Where(c => requested.Contains(c, StringComparer.Ordinal));
        else if (!string.IsNullOrWhiteSpace(request.Search))
            query = query.Where(c => c.Contains(request.Search.Trim(), StringComparison.OrdinalIgnoreCase));
        var matches = query.OrderBy(c => c, StringComparer.Ordinal).ToArray();
        var rows = matches.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)
            .Select(c => new AllowedMarketReferenceRow(c, c)).ToArray();
        return Task.FromResult(Result.Success(new AllowedMarketReferencePage(rows, matches.Length)));
    }
}

public sealed record GetOfferReferencesQuery(Guid[] Ids, string Locale, Guid? SellerPartyId = null) : IRequest<Result<GridPageResponse<SellerOfferListItem>>>;
public sealed class GetOfferReferencesHandler(IOfferListQueryPort reader, OfferReadModelComposer composer)
    : IRequestHandler<GetOfferReferencesQuery, Result<GridPageResponse<SellerOfferListItem>>>
{
    public async Task<Result<GridPageResponse<SellerOfferListItem>>> Handle(GetOfferReferencesQuery request, CancellationToken token)
    {
        if (request.Ids.Length is < 1 or > 20 || request.Ids.Any(id => id == Guid.Empty) || request.SellerPartyId == Guid.Empty)
            return Result.Failure<GridPageResponse<SellerOfferListItem>>(new SemanticError(OfferErrorCodes.ReferenceRequestInvalid));
        var page = await reader.QueryAsync(new OfferListCriteria(request.SellerPartyId, null, null, 1, 20, null, false, request.Ids), token);
        return Result.Success(new GridPageResponse<SellerOfferListItem>(
            await composer.ListAsync(page.Items, token, request.Locale), page.Page, page.PageSize, page.TotalCount));
    }
}
