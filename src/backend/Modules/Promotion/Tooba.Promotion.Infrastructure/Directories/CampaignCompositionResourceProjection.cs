using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

// Observed paid-line/group bounds, not invariant claims and not stock capacity.
// A component uses package ordinals, never a second line or independently available stock.
internal static class CampaignCompositionResourceProjection
{
    internal static IReadOnlyList<CampaignCompositionResourceSeed>? Project(
        IReadOnlyList<CampaignCompositionPaidInput> lines, IReadOnlyList<CampaignCompositionShippingGroup> groups,
        CampaignRewardWorkBudget budget, CancellationToken token)
    {
        var output = new List<CampaignCompositionResourceSeed>();
        budget.ChargeWork((long)lines.Count + groups.Count);
        foreach (var line in lines)
        {
            token.ThrowIfCancellationRequested();
            var p = line.Purchase;
            var facts = line.OwnerFacts;
            if (facts is null || facts.LineId != p.LineId) return null;
            var key = new CampaignCompositionResourceKey(CampaignCompositionResourceKind.PaidLine,
                p.SellerId, p.LineId, p.BundleId, p.BundleRevision);
            if (p.BundleId is Guid bundle)
            {
                if (bundle == Guid.Empty || p.BundleRevision is not > 0 || p.OfferId is not null
                    || p.BundleCompositionFingerprint is not { Length: 64 } fp
                    || !fp.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')
                    || !CampaignQuantity.TryToScaled(p.Quantity, 0, out var count)
                    || facts.Components is not { Count: > 0 } components) return null;
                Add(key, 0, count, []);
                budget.ChargeWork(components.Count);
                CampaignCompositionPartitionProjection.ChargeSort(components.Count, budget);
                var seen = new HashSet<Guid>();
                foreach (var component in components.OrderBy(c => c.OfferId))
                {
                    token.ThrowIfCancellationRequested();
                    if (component.OfferId == Guid.Empty || !seen.Add(component.OfferId) || component.UnitsPerBundle <= 0
                        || component.Offer is not { SaleCapable: true } offer || offer.OfferId != component.OfferId
                        || offer.SellerId != p.SellerId) return null;
                    Add(key with { Kind = CampaignCompositionResourceKind.PaidBundleComponent,
                        ComponentOfferId = component.OfferId }, 0, count, []);
                }
            }
            else
            {
                if (p.BundleRevision is not null || p.BundleCompositionFingerprint is not null
                    || p.OfferId is not Guid offerId || offerId == Guid.Empty
                    || p.VariantId is not Guid variant || variant == Guid.Empty
                    || facts.Offer is not { SaleCapable: true } offer || offer.OfferId != offerId
                    || offer.VariantId != variant || offer.SellerId != p.SellerId
                    || facts.Quantity is not { } quantity || quantity.UnitOfMeasureId == Guid.Empty
                    || !CampaignQuantity.TryToScaled(p.Quantity, quantity.DecimalPlaces, out var units)) return null;
                Add(key, quantity.DecimalPlaces, units, []);
            }
        }
        foreach (var group in groups)
        {
            token.ThrowIfCancellationRequested();
            Add(new(CampaignCompositionResourceKind.ShipmentGroup, group.SellerId, group.GroupId),
                0, 1, group.LineIds);
        }
        return CampaignCompositionPartitionProjection.Freeze(output);

        void Add(CampaignCompositionResourceKey key, int scale, long units, IReadOnlyList<Guid> members)
        {
            budget.ChargeWork(1);
            budget.ChargePayload(112L + 16L * members.Count);
            output.Add(new(key, scale, units, members));
        }
    }
}
