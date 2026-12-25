using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Application.Promotions.Queries;

/// <summary>Authorized persisted recipient roster for an exact current confirmed revision.</summary>
public sealed record GetCampaignParticipationRosterQuery(PromotionCampaignScope Scope, long Revision,
    int Page, string? Search) : IRequest<Result<CampaignParticipationRosterPage>>;

/// <summary>Uses Party contracts for bounded lookup; Promotion owns recipient filtering and paging.</summary>
public sealed class GetCampaignParticipationRosterQueryHandler(ICampaignParticipationStore store, ICampaignParticipationRosterDirectory parties)
    : IRequestHandler<GetCampaignParticipationRosterQuery, Result<CampaignParticipationRosterPage>>
{
    private const int SearchTake = 2000;

    /// <inheritdoc />
    public Task<Result<CampaignParticipationRosterPage>> Handle(GetCampaignParticipationRosterQuery r, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            var term = (r.Search ?? "").Trim();
            if (r.Revision < 1 || r.Page is < 1 or > 100000 || term.Length > 64)
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            IReadOnlyCollection<Guid>? matches = null;
            if (term.Length != 0)
            {
                var ids = await parties.SearchIdsByDisplayNameAsync(term, SearchTake, token);
                if (ids.Count >= SearchTake || ids.Contains(Guid.Empty))
                    throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
                matches = ids.Distinct().ToArray();
            }

            var page = await store.GetRosterAsync(r.Scope, r.Revision, r.Page, matches, token);
            if (page.Rows.Count == 0) return page;
            var names = await parties.GetDisplayNamesAsync(page.Rows.Select(x => x.SellerPartyId).ToArray(), token);
            return page with
            {
                Rows = page.Rows.Select(row => row with
                {
                    DisplayName = string.IsNullOrWhiteSpace(names.GetValueOrDefault(row.SellerPartyId))
                        ? null : names[row.SellerPartyId],
                }).ToArray(),
            };
        });
}
