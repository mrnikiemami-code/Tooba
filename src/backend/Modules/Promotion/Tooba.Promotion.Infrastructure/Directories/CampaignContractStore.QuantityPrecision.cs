using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    private async Task RequireTierQuantityPrecisionAsync(CommercialCampaign campaign,
        CampaignContractDocument document, CancellationToken token)
    {
        var declared = document.Benefits.Where(x => x.Form == "tiered" && x.TierBasis == "quantity")
            .Select(x => (int)(x.QuantityPrecision ?? 0))
            .Concat(document.Benefits.SelectMany(b => b.Caps).Where(c => c.Unit == "quantity")
                .Select(c => (int)(c.QuantityPrecision ?? 0))).DefaultIfEmpty().Max();
        // Integer-only authoring does not assert a fractional owner capability.
        if (declared == 0) return;
        if (declared is < 0 or > CampaignQuantity.MaximumPrecision) throw ScopeRejected();
        var scope = await BuildPersistedScopeAsync(campaign, token, expectedCurrency: document.Currency,
            forceMatrixScope: true);
        var maximum = await scopeResolver.ReadQuantityPrecisionAsync(campaign.SellerPartyId, campaign.Market,
            document.Currency, new(scope.Spec, scope.DirectBatches, scope.StoredSelector,
                scope.StoredSelector is null ? null : new StoredScopeProbe(db, scope.Groups)), token);
        if (maximum is null || declared > maximum.Value) throw ScopeRejected();
    }
}
