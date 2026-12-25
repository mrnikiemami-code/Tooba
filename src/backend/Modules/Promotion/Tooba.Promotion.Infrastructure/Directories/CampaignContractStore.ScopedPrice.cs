using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    // Exact current owner facts are admitted inside the same transaction as the Items tree and economic rows.
    // Confirm verifies the existing binding, never replaces it.
    private async Task<CampaignContractDocument> RequireScopedPriceMatrixAsync(CommercialCampaign campaign,
        CampaignContractDocument document, bool confirming, CancellationToken token)
    {
        foreach (var benefit in document.Benefits)
            CampaignScopedPriceMatrix.RequireShape(benefit, requireBinding: confirming);
        if (!document.Benefits.Any(x => x.SetPriceScopeMode == "items")) return document;

        var scope = await BuildPersistedScopeAsync(campaign, token, expectedCurrency: document.Currency,
            forceMatrixScope: true);
        var proof = await scopeResolver.ReadScopedPriceOffersAsync(campaign.SellerPartyId, campaign.Market,
            document.Currency, new(scope.Spec, scope.DirectBatches, scope.StoredSelector,
                scope.StoredSelector is null ? null : new StoredScopeProbe(db, scope.Groups)), token);
        // Typed bundle membership is not yet persisted in the Items tree/target rows.
        // Never silently admit an Offer-only subset of a mixed proof during the migration.
        if (proof.Bundles is { Count: > 0 }) throw ScopeRejected();
        var benefits = new List<BenefitInput>(document.Benefits.Count);
        foreach (var benefit in document.Benefits)
        {
            if (benefit.SetPriceScopeMode is null)
            {
                benefits.Add(benefit);
                continue;
            }
            var binding = CampaignScopedPriceMatrix.RequireExactTargets(proof.Complete, proof.Offers,
                benefit.SetPriceTargets, campaign.Market, document.Currency, campaign.SellerPartyId);
            if (benefit.SetPriceScopeBinding is not null && benefit.SetPriceScopeBinding != binding)
                throw ScopeRejected();
            benefits.Add(benefit with { SetPriceScopeBinding = binding });
        }
        return confirming ? document : document with { Benefits = benefits };
    }
}
