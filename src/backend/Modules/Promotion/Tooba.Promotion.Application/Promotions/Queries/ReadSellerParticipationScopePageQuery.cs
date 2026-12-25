using MediatR;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Bounded authored member page for an authorized seller's exact participation letter.</summary>
public sealed record ReadSellerParticipationScopePageQuery(Guid SellerPartyId, Guid RequestId, Guid RevisionId,
    string TermsFingerprint, string Kind, Guid SelectionSetId, long SetRevision, int MemberCount, int Page)
    : IRequest<Result<SellerParticipationScopePage>>;

/// <summary>Executes the owning read, with no mutation or cross-module persistence access.</summary>
public sealed class ReadSellerParticipationScopePageQueryHandler(ICampaignParticipationStore store)
    : IRequestHandler<ReadSellerParticipationScopePageQuery, Result<SellerParticipationScopePage>>
{
    /// <inheritdoc />
    public Task<Result<SellerParticipationScopePage>> Handle(ReadSellerParticipationScopePageQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(() => store.ReadScopePageAsync(r.SellerPartyId, r.RequestId, r.RevisionId,
            r.TermsFingerprint, r.Kind, r.SelectionSetId, r.SetRevision, r.MemberCount, r.Page, token));
}
