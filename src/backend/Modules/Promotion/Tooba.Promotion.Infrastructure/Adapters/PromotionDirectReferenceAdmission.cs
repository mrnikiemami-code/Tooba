using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Party.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;

namespace Tooba.Promotion.Infrastructure.Adapters;

/// <summary>Direct membership admission, using owner contracts and bounded batches only.</summary>
internal sealed class PromotionDirectReferenceAdmission(
    ICatalogReferenceLookup catalog, ISellerReferenceLookup sellers, IOfferLookupGateway offers)
    : IPromotionDirectReferenceAdmission
{
/// <summary>Promotion infrastructure public member.</summary>
    public async Task RequireEligibleAsync(string fact, string locale, Guid? sellerPartyId,
        IReadOnlyCollection<Guid> ids, CancellationToken token)
    {
        if (!PromotionConditionNode.IsTargetFact(fact) || string.IsNullOrWhiteSpace(locale)
            || locale.Length > 32 || sellerPartyId == Guid.Empty || ids is null || ids.Count > 200
            || ids.Any(x => x == Guid.Empty) || ids.Distinct().Count() != ids.Count)
            Reject();

        if (fact == "seller_party_id" && sellerPartyId is Guid seller && ids.Any(id => id != seller))
            Reject();

        foreach (var batch in ids.Chunk(20))
        {
            token.ThrowIfCancellationRequested();
            IReadOnlyCollection<Guid> found;
            if (fact == "offer_id")
            {
                var rows = await offers.FindOffersBatchAsync(batch, token);
                found = rows.Values.Where(row => row.Status != OfferStatus.Archived
                    && (sellerPartyId is null || row.SellerPartyId == sellerPartyId))
                    .Select(row => row.OfferId).ToArray();
            }
            else if (fact == "seller_party_id")
            {
                found = RequireSuccess(await sellers.ResolveAsync(batch, token));
            }
            else
            {
                var kind = fact switch
                {
                    "product_id" => "product",
                    "variant_id" => "variant",
                    "brand_id" => "brand",
                    "category_id" => "category",
                    _ => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation)
                };
                found = RequireSuccess(await catalog.ResolveAsync(kind, locale, batch, token));
            }
            if (found.Count != batch.Length || !batch.ToHashSet().SetEquals(found))
                Reject();
        }
    }

    private static IReadOnlyList<Guid> RequireSuccess(Result<IReadOnlyList<Guid>> result) =>
        result.IsSuccess ? result.Value : throw new SemanticException(result.FirstError);

    private static void Reject() => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
}
