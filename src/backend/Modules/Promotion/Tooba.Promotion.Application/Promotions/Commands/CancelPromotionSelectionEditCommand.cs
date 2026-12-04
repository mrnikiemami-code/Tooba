using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

public sealed record CancelPromotionSelectionEditCommand(PromotionMembershipScope Scope, Guid SessionId,
    long ExpectedSessionRevision) : IRequest<Result<PromotionSelectionEditSessionSnapshot>>;

public sealed class CancelPromotionSelectionEditCommandHandler(IPromotionConditionMembershipStore store)
    : IRequestHandler<CancelPromotionSelectionEditCommand, Result<PromotionSelectionEditSessionSnapshot>>
{
    public Task<Result<PromotionSelectionEditSessionSnapshot>> Handle(CancelPromotionSelectionEditCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.CancelEditAsync(r.Scope, r.SessionId, r.ExpectedSessionRevision, token));
}
