using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    // Exact current owner facts are admitted inside the same transaction as the Items tree and economic rows.
    // Confirm verifies the existing binding, never replaces it.
    private async Task<CampaignContractDocument> RequireScopedPriceMatrixAsync(CommercialCampaign campaign,
        CampaignContractDocument document, bool confirming, CancellationToken token, PersistedScope? typedScope = null)
    {
        foreach (var benefit in document.Benefits)
            CampaignScopedPriceMatrix.RequireShape(benefit, requireBinding: confirming);
        if (!document.Benefits.Any(x => x.SetPriceScopeMode == "items"))
        {
            if (typedScope?.BundleRevisions is { Count: > 0 }) throw ScopeRejected();
            return document;
        }

        var scope = await BuildPersistedScopeAsync(campaign, token, expectedCurrency: document.Currency,
            forceMatrixScope: true);
        var proof = await scopeResolver.ReadScopedPriceOffersAsync(campaign.SellerPartyId, campaign.Market,
            document.Currency, new(scope.Spec, scope.DirectBatches, scope.StoredSelector,
                scope.StoredSelector is null ? null : new StoredScopeProbe(db, scope.Groups), scope.BundleRevisions), token);
        // The exact proof must come exclusively from the persisted Items tree.
        // No matrix row or client-supplied key can enlarge or replace this persisted membership.
        var benefits = new List<BenefitInput>(document.Benefits.Count);
        foreach (var benefit in document.Benefits)
        {
            if (benefit.SetPriceScopeMode is null)
            {
                benefits.Add(benefit);
                continue;
            }
            var binding = CampaignScopedPriceMatrix.RequireExactTargets(proof.Complete, proof.Offers,
                benefit.SetPriceTargets, campaign.Market, document.Currency, campaign.SellerPartyId, proof.Bundles);
            if (benefit.SetPriceScopeBinding is not null && benefit.SetPriceScopeBinding != binding)
                throw ScopeRejected();
            benefits.Add(benefit with { SetPriceScopeBinding = binding });
        }
        return confirming ? document : document with { Benefits = benefits };
    }
}
