using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Reads one bounded page for an authorized draft scope.</summary>
public sealed record ReadPromotionMembershipQuery(PromotionMembershipScope Scope, Guid VersionId, Guid SelectionSetId,
    Guid? AfterReferenceId, int PageSize) : IRequest<Result<PromotionMembershipPage>>;

public sealed class ReadPromotionMembershipQueryHandler(IPromotionConditionMembershipStore store)
    : IRequestHandler<ReadPromotionMembershipQuery, Result<PromotionMembershipPage>>
{
    public Task<Result<PromotionMembershipPage>> Handle(ReadPromotionMembershipQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ReadPageAsync(r.Scope, r.VersionId, r.SelectionSetId, r.AfterReferenceId, r.PageSize, token));
}

/// <summary>Probes only the currently displayed candidate identities.</summary>
public sealed record ProbePromotionMembershipQuery(PromotionMembershipScope Scope, Guid VersionId, Guid SelectionSetId,
    Guid[] Ids) : IRequest<Result<PromotionMembershipPage>>;

public sealed class ProbePromotionMembershipQueryHandler(IPromotionConditionMembershipStore store)
    : IRequestHandler<ProbePromotionMembershipQuery, Result<PromotionMembershipPage>>
{
    public Task<Result<PromotionMembershipPage>> Handle(ProbePromotionMembershipQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ProbeAsync(r.Scope, r.VersionId, r.SelectionSetId, r.Ids, token));
}
