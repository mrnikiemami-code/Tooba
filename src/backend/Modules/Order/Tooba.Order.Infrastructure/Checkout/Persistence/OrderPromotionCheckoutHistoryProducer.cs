using Tooba.Order.Application.Checkout.Process;
using System.Security.Cryptography;
using System.Text;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Tax.Contracts.Ports;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Build the original H2 draft from actual H0/H1 and the independently obtained physical,
/// stock, buyer, Tax and Shipping owner facts. No arbitrary current money or missing-fact fallback.
/// The finalizer freezes/validates the whole vector again under the actual Cart/stock/S14 fences.</summary>
internal static class OrderPromotionCheckoutHistoryProducer
{
    internal static OrderHistoricalFinancialSnapshot? Build(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionReserveAuthority? authority, OrderPromotionReserveReceipt? reserve, PromotionClaimAllocationsSnapshot? h1,
        OrderPromotionCheckoutOwnerFacts owners, TaxCheckoutEvidence tax, DateTimeOffset now, int rowBudget)
    {
        var map = OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, now, rowBudget);
        if (map is null || owners is null || tax is null || owners.Lines.Count != map.PaidLines.Count + map.Gifts.Count
            || owners.ShippingGroups.Count != map.ShippingGroups.Count || rowBudget <= 0) return null;
        try
        {
            var b = original.Envelope.Binding;
            var c = original.Envelope.Capture;
            var taxRows = tax.Slices.GroupBy(x => (x.Source.Kind, x.Source.SubjectId)).ToDictionary(x => x.Key, x => x.ToArray());
            var lines = map.SellerOrderIds.Keys.ToDictionary(x => x, _ => new List<OrderHistoricalFinancialLine>());
            var shipping = map.SellerOrderIds.Keys.ToDictionary(x => x, _ => new List<OrderHistoricalShippingCharge>());
            var slices = map.SellerOrderIds.Keys.ToDictionary(x => x, _ => new List<OrderHistoricalAwardSlice>());
            var shares = map.SellerOrderIds.Keys.ToDictionary(x => x, _ => new List<OrderHistoricalFundingShare>());
            var rounding = new List<OrderHistoricalFundingRounding>();
            var paid = map.PaidLines.ToDictionary(x => x.CartLineId);
            var paidSources = c.PaidLines.ToDictionary(x => x.CartLineId);
            var groups = map.ShippingGroups.ToDictionary(x => x.SourceGroupId);
            var groupSources = c.ShippingGroups.ToDictionary(x => x.Plan.ShippingGroupId);
            var gifts = map.Gifts.ToDictionary(x => x.AwardOrdinal);
            var giftAwards = (h1?.Awards ?? []).Where(x => x.Gift is not null).ToDictionary(x => x.AwardOrdinal);
            var lineFacts = owners.Lines.ToDictionary(x => x.OrderLineId);
            var shippingFacts = owners.ShippingGroups.ToDictionary(x => x.OrderShippingGroupId);
            var left = rowBudget;
            bool TakeTax(TaxCheckoutSliceKind kind, Guid source, Guid seller, out OrderHistoricalTaxSlice[] result)
            {
                result = [];
                if (!taxRows.Remove((kind, source), out var values) || values.Length > left
                    || values.Any(x => x.Source.SellerPartyId != seller)) return false;
                left -= values.Length;
                result = values.Select(x => OrderPromotionCheckoutTaxEvidenceProducer.ToHistorical(b.Key.CheckoutId, tax, x)).ToArray();
                return true;
            }
            foreach (var destination in map.PaidLines)
            {
                if (--left < 0 || !lineFacts.Remove(destination.OrderLineId, out var owner)) return null;
                var source = paidSources[destination.CartLineId];
                if (!TakeTax(TaxCheckoutSliceKind.PaidLine, source.CartLineId, source.SellerPartyId, out var evidence)
                    || evidence.Length != 1 || owner.Tax != evidence[0] || owner.OfferId != source.OfferId) return null;
                lines[source.SellerPartyId].Add(new(destination.OrderLineId, destination.CartLineId, source.OfferId, source.PriceId,
                    owner.Bundle is null ? OrderHistoricalLineKind.PaidItem : OrderHistoricalLineKind.PaidBundle,
                    owner.Quantity, source.OriginalMinor, checked(source.OriginalMinor - source.NetMinor), source.NetMinor,
                    evidence, null, owner.Bundle, owner.ReservationId, owner.InventoryReceiptReference));
            }
            foreach (var destination in map.Gifts)
            {
                if (--left < 0 || !lineFacts.Remove(destination.OrderLineId, out var owner)) return null;
                var award = giftAwards[destination.AwardOrdinal];
                var gift = award.Gift!;
                if (!TakeTax(TaxCheckoutSliceKind.GiftComponent, gift.RowId, gift.SupplierPartyId, out var evidence)
                    || !TryProjectLineTax(evidence, gift.Bundle is not null, out var projected) || owner.Tax != projected || owner.OfferId != gift.ReferenceOfferId) return null;
                // H2 retains every original classified component. The legacy line projection is admitted
                // only when its one rule exactly represents all zero-consideration component rules.
                var binding = new OrderHistoricalGiftBinding(award.AwardOrdinal, award.BenefitId, gift.RowId,
                    gift.OriginalCommitmentId, gift.EffectiveCommitmentId, gift.SupplierPartyId, gift.SupplierRequestId,
                    gift.AgreementId, gift.AgreementFingerprint, gift.ProposalVersion, gift.Authority, gift.EconomicCostMinor);
                lines[gift.SupplierPartyId].Add(new(destination.OrderLineId, null, gift.ReferenceOfferId, gift.PriceId,
                    gift.Bundle is null ? OrderHistoricalLineKind.GiftItem : OrderHistoricalLineKind.GiftBundle,
                    owner.Quantity, 0, 0, 0, evidence, binding, owner.Bundle, owner.ReservationId, owner.InventoryReceiptReference));
            }
            foreach (var destination in map.ShippingGroups)
            {
                if (--left < 0 || !shippingFacts.Remove(destination.OrderShippingGroupId, out var owner)) return null;
                var source = groupSources[destination.SourceGroupId];
                if (!TakeTax(TaxCheckoutSliceKind.ShipmentGroup, source.Plan.ShippingGroupId, destination.SellerPartyId, out var evidence)
                    || !owner.Taxes.OrderBy(x => x.TaxSliceId).SequenceEqual(evidence.OrderBy(x => x.TaxSliceId))) return null;
                shipping[destination.SellerPartyId].Add(new(destination.OrderShippingGroupId, destination.SourceGroupId,
                    source.Plan.MethodCode, owner.AcceptedQuoteVersion, source.OriginalMinor,
                    checked(source.OriginalMinor - source.NetMinor), source.NetMinor, owner.OrderLineIds, evidence));
            }
            if (lineFacts.Count != 0 || shippingFacts.Count != 0 || taxRows.Count != 0) return null;

            foreach (var award in h1?.Awards ?? [])
            {
                var work = (long)award.Portions.Count + award.QuantitySlices.Count + award.FundingShares.Count + award.FundingRounding.Count;
                if (work > left) return null;
                left -= (int)work;
                // Attach a quantity interval only if the original exact portion identifies a unique interval.
                // The authoritative complete native resource vector remains H1. Ambiguous intervals are
                // not redistributed to fabricated monetary slices; deny until the H1/H2 freeze defines it.
                var qty = award.QuantitySlices.GroupBy(x => (x.SellerId, x.SubjectId, x.ComponentOfferId))
                    .ToDictionary(x => x.Key, x => x.Select(q => (q.QuantityScale, q.OffsetScaled, q.QuantityScaled)).Distinct().ToArray());
                for (int i = 0; i < award.Portions.Count; i++)
                {
                    var portion = award.Portions[i];
                    if (portion.AmountMinor <= 0) continue;
                    Guid? orderLine = null, orderGroup = null;
                    Guid subject;
                    switch (award.Dimension)
                    {
                        case PromotionClaimAllocationDimension.Merchandise:
                            if (portion.LineId is not Guid line || !paid.TryGetValue(line, out var dest)) return null;
                            subject = line; orderLine = dest.OrderLineId;
                            break;
                        case PromotionClaimAllocationDimension.Shipping:
                            if (portion.ShipmentGroupId is not Guid group || !groups.TryGetValue(group, out var g)) return null;
                            subject = group; orderGroup = g.OrderShippingGroupId;
                            break;
                        case PromotionClaimAllocationDimension.GiftCost:
                            if (!gifts.TryGetValue(award.AwardOrdinal, out var gift) || portion.GiftRowId != gift.GiftRowId) return null;
                            subject = gift.GiftRowId; orderLine = gift.OrderLineId;
                            break;
                        default: return null;
                    }
                    int? scale = null; long? offset = null, quantity = null;
                    if (qty.TryGetValue((portion.SellerId, subject, portion.ComponentId), out var intervals))
                    {
                        if (intervals.Length != 1) return null;
                        (scale, offset, quantity) = intervals[0];
                    }
                    var id = StableId(b.Key.CheckoutId, award.AwardOrdinal, i);
                    slices[portion.SellerId].Add(new(id, award.AwardOrdinal, i, award.BenefitId,
                        (OrderHistoricalAwardDimension)award.Dimension, orderLine, orderGroup, portion.ComponentId, portion.GiftRowId,
                        portion.TierId, scale, offset, quantity, portion.AmountMinor, award.AwardSnapshotHash));
                }
                foreach (var row in award.FundingShares)
                {
                    var route = row.ReversalRoute;
                    shares[row.AttributedSellerId].Add(new(row.ShareOrdinal, award.AwardOrdinal, row.PlanId, row.AllocationId,
                        row.AllocationOrder, row.PartyType, row.ProviderPartyId, row.AttributedSellerId, row.AmountMinor,
                        row.GiftRowId, row.EffectiveCommitmentId, row.FrozenShareId, row.ShareSnapshotHash,
                        new(route.RevisionId, route.PlanId, route.AllocationId, (OrderHistoricalAwardDimension)route.Dimension,
                            route.PartyType, route.ProviderPartyId, route.AttributedSellerId, route.Reference, route.Version,
                            route.ValidFrom, route.ValidUntil)));
                }
                foreach (var round in award.FundingRounding)
                    rounding.Add(new(award.AwardOrdinal, round.AllocationId, round.ShareBps, round.AmountMinor, round.RoundingResidualMinor));
            }

            var sellers = map.SellerOrderIds.OrderBy(x => x.Key).Select(row =>
            {
                var party = row.Key;
                var total = checked(lines[party].Sum(x => x.NetMinor) + lines[party].SelectMany(x => x.Taxes).Sum(x => x.TaxMinor)
                    + shipping[party].Sum(x => x.NetMinor) + shipping[party].SelectMany(x => x.Taxes).Sum(x => x.TaxMinor));
                return new OrderHistoricalSellerFinancialSnapshot(row.Value, party, string.Empty, total,
                    lines[party], shipping[party], [], slices[party], shares[party]);
            }).ToArray();
            if (c.Identity.PaymentMethodId is not Guid method) return null;
            var draft = new OrderHistoricalFinancialSnapshot(OrderHistoricalFinancialIntegrity.SchemaVersion, b.Key.CheckoutId,
                b.Key.CartId, b.CartVersion, b.Scope, b.AcceptanceReference, b.PayableFingerprint, string.Empty,
                b.Currency, b.CurrencyScale, c.Identity.PolicyVersion, c.Identity.PolicyFingerprint, method,
                original.Envelope.CapturedAt, b.IsNoEligible, map.Claim, sellers, rounding);
            // Compute/validate the candidate fingerprint without persisting or finalizing; the actual
            // finalizer independently freezes this draft and proves the exact live owner stock receipt.
            return OrderPromotionCheckoutTaxEvidenceProducer.MatchesHistory(original, draft, tax)
                && OrderPromotionCheckoutHistoryBinding.FreezeOriginal(original, map, h1, draft, rowBudget) is not null
                ? draft : null;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or KeyNotFoundException or OverflowException)
        { return null; }
    }

    internal static bool TryProjectLineTax(IReadOnlyList<OrderHistoricalTaxSlice> taxes, bool giftBundle,
        out OrderHistoricalTaxSlice? projected)
    {
        projected = null;
        if (taxes is null || taxes.Count == 0) return false;
        var first = taxes.OrderBy(x => x.TaxSliceId).First();
        if (taxes.Count > 1 && (!giftBundle || taxes.Any(x => x.TaxMinor != 0 || x.TaxExclusiveMinor != 0
            || (x with { TaxSliceId = first.TaxSliceId }) != first))) return false;
        projected = first; return true;
    }

    private static Guid StableId(Guid checkoutId, int award, int portion) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes($"order-v2-award:{checkoutId:N}:{award}:{portion}")).AsSpan(0, 16));
}
