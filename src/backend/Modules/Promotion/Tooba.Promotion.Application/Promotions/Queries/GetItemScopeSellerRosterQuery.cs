using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Authorized read-only participation query.</summary>
public sealed record GetItemScopeSellerRosterQuery(PromotionItemScopeSellerRosterRequest Request) : IRequest<Result<PromotionItemScopeSellerRosterResult>>;

/// <summary>Executes the owning read without mutating campaign state.</summary>
public sealed class GetItemScopeSellerRosterQueryHandler(IPromotionItemScopeResolver store)
    : IRequestHandler<GetItemScopeSellerRosterQuery, Result<PromotionItemScopeSellerRosterResult>>
{
    /// <inheritdoc />
    public Task<Result<PromotionItemScopeSellerRosterResult>> Handle(GetItemScopeSellerRosterQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.QuerySellerRosterAsync(r.Request, token));
}
