using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Commands;

public sealed record BeginPromotionSelectionEditCommand(PromotionMembershipScope Scope, Guid VersionId,
    Guid SelectionSetId, long ExpectedVersionRevision, long ExpectedSetRevision)
    : IRequest<Result<PromotionSelectionEditSessionSnapshot>>;

public sealed class BeginPromotionSelectionEditCommandHandler(IPromotionConditionMembershipStore store)
    : IRequestHandler<BeginPromotionSelectionEditCommand, Result<PromotionSelectionEditSessionSnapshot>>
{
    public Task<Result<PromotionSelectionEditSessionSnapshot>> Handle(BeginPromotionSelectionEditCommand r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.BeginEditAsync(r.Scope, r.VersionId, r.SelectionSetId,
            r.ExpectedVersionRevision, r.ExpectedSetRevision, token));
}
