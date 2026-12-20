using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Authorized read-only participation query.</summary>
public sealed record ListSellerParticipationInboxQuery(Guid SellerPartyId, string? Status, int Page, int PageSize) : IRequest<Result<SellerParticipationInboxPage>>;

/// <summary>Executes the owning read without mutating campaign state.</summary>
public sealed class ListSellerParticipationInboxQueryHandler(ICampaignParticipationStore store)
    : IRequestHandler<ListSellerParticipationInboxQuery, Result<SellerParticipationInboxPage>>
{
    /// <inheritdoc />
    public Task<Result<SellerParticipationInboxPage>> Handle(ListSellerParticipationInboxQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ListForSellerAsync(r.SellerPartyId, r.Status, r.Page, r.PageSize, token));
}
