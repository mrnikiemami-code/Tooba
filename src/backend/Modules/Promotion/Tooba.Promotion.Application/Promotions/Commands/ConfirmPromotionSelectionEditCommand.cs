using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

public sealed record ConfirmPromotionSelectionEditCommand(PromotionMembershipScope Scope, Guid SessionId,
    long ExpectedSessionRevision) : IRequest<Result<PromotionMembershipReceipt>>;

public sealed class ConfirmPromotionSelectionEditCommandHandler(IPromotionConditionMembershipStore store)
    : IRequestHandler<ConfirmPromotionSelectionEditCommand, Result<PromotionMembershipReceipt>>
{
    public Task<Result<PromotionMembershipReceipt>> Handle(ConfirmPromotionSelectionEditCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ConfirmEditAsync(r.Scope, r.SessionId, r.ExpectedSessionRevision, token));
}
