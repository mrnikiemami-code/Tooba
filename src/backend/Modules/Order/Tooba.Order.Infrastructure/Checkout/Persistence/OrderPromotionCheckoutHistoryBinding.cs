using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Original-creation H0/H1/H2 join. Caller must already possess independently verified
/// actual Order, Promotion, Tax, physical and Inventory owner evidence. Neither this pure join nor
/// the resulting hash establishes that authority, and it must never reconstruct missing old history.</summary>
internal static class OrderPromotionCheckoutHistoryBinding
{
    internal static OrderHistoricalFinancialSnapshot? FreezeOriginal(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionCheckoutMaterializationMap map, PromotionClaimAllocationsSnapshot? h1,
        OrderHistoricalFinancialSnapshot history, int rowBudget)
    {
        var binding = original.Envelope.Binding;
        var capture = original.Envelope.Capture;
        var identity = capture.Identity;
        if (history is null || !string.IsNullOrEmpty(history.SnapshotFingerprint) || history.Sellers is null
            || map.CheckoutId != binding.Key.CheckoutId || map.OriginalCaptureFingerprint != original.Fingerprint
            || history.CheckoutId != map.CheckoutId || history.CartId != binding.Key.CartId
            || history.CartVersion != binding.CartVersion || history.Scope != binding.Scope
            || history.AcceptanceReference != binding.AcceptanceReference || history.PayableFingerprint != binding.PayableFingerprint
            || history.Currency != binding.Currency || history.CurrencyScale != binding.CurrencyScale
            || history.PolicyVersion != identity.PolicyVersion || history.PolicyFingerprint != identity.PolicyFingerprint
            || history.PaymentMethodId != identity.PaymentMethodId || history.AcceptedAt != original.Envelope.CapturedAt
            || history.IsNoEligible != binding.IsNoEligible || history.Claim != map.Claim
            || history.IsNoEligible != (h1 is null) || history.Sellers.Count != map.SellerOrderIds.Count)
            return null;

        // Canonical complete-history validation first also bounds and validates every nested row.
        var frozen = OrderHistoricalFinancialIntegrity.CaptureAtCreation(history,
            map.SellerOrderIds.Values.ToArray(), capture.AcceptedPayableMinor, rowBudget);
        if (frozen is null) return null;
        try
        {
            var paid = map.PaidLines.ToDictionary(x => x.OrderLineId);
            var paidSources = capture.PaidLines.ToDictionary(x => x.CartLineId);
            var gifts = map.Gifts.ToDictionary(x => x.OrderLineId);
            var groupMaps = map.ShippingGroups.ToDictionary(x => x.OrderShippingGroupId);
            var groupSources = capture.ShippingGroups.ToDictionary(x => x.Plan.ShippingGroupId);
            var giftAwards = (h1?.Awards ?? []).Where(x => x.Gift is not null).ToDictionary(x => x.AwardOrdinal);
            var lines = new Dictionary<Guid, OrderHistoricalFinancialLine>();
            var giftIds = map.Gifts.Select(g => g.OrderLineId).ToHashSet();
            var nonShippableIds = capture.NonShippablePaidLineIds.ToHashSet();
            var seenSellers = new HashSet<Guid>();
            var seenShipSources = new HashSet<Guid>();
            var assigned = new HashSet<Guid>();
            foreach (var seller in frozen.Sellers)
            {
                if (!map.SellerOrderIds.TryGetValue(seller.SellerPartyId, out var id) || id != seller.SellerOrderId
                    || !seenSellers.Add(seller.SellerPartyId) || seller.OtherCharges.Count != 0) return null;
                foreach (var line in seller.Lines)
                {
                    if (!lines.TryAdd(line.OrderLineId, line)) return null;
                    if (paid.Remove(line.OrderLineId, out var destination))
                    {
                        var source = paidSources[destination.CartLineId];
                        if (seller.SellerOrderId != destination.SellerOrderId || line.CartLineId != source.CartLineId
                            || line.Kind is not (OrderHistoricalLineKind.PaidItem or OrderHistoricalLineKind.PaidBundle)
                            || line.OfferId != source.OfferId || line.PriceId != source.PriceId
                            || line.Quantity.Scale != source.QuantityPrecision
                            || line.Quantity.QuantityScaled != Scaled(source.Quantity, source.QuantityPrecision)
                            || line.OriginalMinor != source.OriginalMinor || line.NetMinor != source.NetMinor
                            || line.DiscountMinor != source.OriginalMinor - source.NetMinor
                            || line.Taxes.Count != 1 || line.Taxes[0].RuleId != source.TaxRuleId
                            || line.Taxes[0].Outcome != source.TaxOutcome || line.Taxes[0].TaxMinor != source.TaxMinor
                            || line.Taxes[0].TaxExclusiveMinor != source.NetMinor) return null;
                    }
                    else if (gifts.Remove(line.OrderLineId, out var giftDestination))
                    {
                        if (seller.SellerOrderId != giftDestination.SellerOrderId
                            || !giftAwards.TryGetValue(giftDestination.AwardOrdinal, out var award)
                            || !ExactGift(line, award)) return null;
                    }
                    else return null;
                }
                foreach (var group in seller.ShippingGroups)
                {
                    if (!seenShipSources.Add(group.SourceShippingGroupId)) return null;
                    if (groupMaps.Remove(group.OrderShippingGroupId, out var expected))
                    {
                        var source = groupSources[expected.SourceGroupId];
                        if (seller.SellerOrderId != expected.SellerOrderId || group.SourceShippingGroupId != expected.SourceGroupId
                            || group.MethodCode != source.Plan.MethodCode || group.OriginalMinor != source.OriginalMinor
                            || group.NetMinor != source.NetMinor || group.DiscountMinor != source.OriginalMinor - source.NetMinor
                            || !group.OrderLineIds.ToHashSet().IsSupersetOf(expected.OrderLineIds)) return null;
                    }
                    else if (group.OriginalMinor != 0 || group.NetMinor != 0 || group.DiscountMinor != 0
                        || group.OrderLineIds.Any(lineId => !giftIds.Contains(lineId))) return null;
                    foreach (var member in group.OrderLineIds)
                        if (!assigned.Add(member)) return null;
                }
            }
            if (paid.Count != 0 || gifts.Count != 0 || groupMaps.Count != 0) return null;
            // The original paid shippable/non-shippable allocation is unchanged. Gift membership
            // still requires separate actual Shipping owner evidence in the aggregate factory.
            foreach (var destination in map.PaidLines)
            {
                var nonShippable = nonShippableIds.Contains(destination.CartLineId);
                if (nonShippable == assigned.Contains(destination.OrderLineId)) return null;
            }
            if (h1 is not null && !ExactAwards(frozen, map, h1, lines, rowBudget)) return null;
            return frozen;
        }
        catch (Exception ex) when (ex is OverflowException or ArgumentException or KeyNotFoundException)
        { return null; }
    }

    private static bool ExactGift(OrderHistoricalFinancialLine line, PromotionClaimAwardAllocation award)
    {
        if (award.Gift is not { } source || line.Gift is not { } gift || line.CartLineId is not null
            || line.Kind != (source.Bundle is null ? OrderHistoricalLineKind.GiftItem : OrderHistoricalLineKind.GiftBundle)
            || line.OfferId != source.ReferenceOfferId || line.PriceId is Guid price && price != source.PriceId
            || line.Quantity.Scale != source.QuantityScale || line.Quantity.QuantityScaled != source.GrantedQuantityScaled
            || gift.AwardOrdinal != award.AwardOrdinal || gift.BenefitId != award.BenefitId
            || gift.GiftRowId != source.RowId || gift.OriginalCommitmentId != source.OriginalCommitmentId
            || gift.EffectiveCommitmentId != source.EffectiveCommitmentId || gift.SupplierPartyId != source.SupplierPartyId
            || gift.SupplierRequestId != source.SupplierRequestId || gift.AgreementId != source.AgreementId
            || gift.AgreementFingerprint != source.AgreementFingerprint || gift.ProposalVersion != source.ProposalVersion
            || gift.ValuationAuthority != source.Authority || gift.EconomicCostMinor != source.EconomicCostMinor)
            return false;
        if (source.Bundle is null)
            return line.Bundle is null && source.Components.Count == 1
                && SameComponentQuantity(line.Quantity, source.Components[0]);
        if (line.Bundle is not { } bundle || bundle.BundleId != source.Bundle.BundleId
            || bundle.BundleRevision != source.Bundle.BundleRevision || bundle.CompositionFingerprint != source.CompositionFingerprint
            || bundle.Components.Count != source.Components.Count) return false;
        var components = source.Components.ToDictionary(c => c.OfferId);
        return bundle.Components.All(c => components.TryGetValue(c.OfferId, out var actual)
            && c.VariantId == actual.VariantId && c.SupplierPartyId == actual.SupplierPartyId
            && SameComponentQuantity(c.Quantity, actual));
    }

    private static bool SameComponentQuantity(OrderHistoricalQuantity quantity, PromotionClaimGiftComponent component) =>
        quantity.UnitOfMeasureId == component.UnitOfMeasureId && quantity.Scale == component.QuantityScale
        && quantity.QuantityScaled == component.GrantedQuantityScaled && quantity.StepScaled == component.StepScaled;

    private static bool ExactAwards(OrderHistoricalFinancialSnapshot history, OrderPromotionCheckoutMaterializationMap map,
        PromotionClaimAllocationsSnapshot h1, IReadOnlyDictionary<Guid, OrderHistoricalFinancialLine> lines, int rowBudget)
    {
        var paid = map.PaidLines.ToDictionary(x => x.CartLineId);
        var groups = map.ShippingGroups.ToDictionary(x => x.SourceGroupId);
        var gifts = map.Gifts.ToDictionary(x => x.AwardOrdinal);
        var awards = h1.Awards.ToDictionary(a => a.AwardOrdinal);
        var portions = new Dictionary<(int Award, int Portion), PromotionClaimCostPortion>();
        var shares = new Dictionary<int, (int Award, PromotionClaimFundingShare Share)>();
        var rounds = new Dictionary<(int Award, Guid Allocation), PromotionClaimFundingRounding>();
        var intervals = new HashSet<(int Award, Guid Subject, Guid Seller, int Scale, long Offset, long Quantity)>();
        var usedIntervals = new HashSet<(int Award, int Portion, Guid Subject, int Scale, long Offset, long Quantity)>();
        long work = h1.Awards.Count;
        foreach (var award in h1.Awards)
        {
            work = checked(work + award.Portions.Count + award.FundingShares.Count + award.FundingRounding.Count
                + award.QuantitySlices.Count + award.PaidLines.Count);
            if (work > rowBudget) return false;
            foreach (var paidDetail in award.PaidLines)
            {
                if (!paid.TryGetValue(paidDetail.LineId, out var destination)
                    || !lines.TryGetValue(destination.OrderLineId, out var line)
                    || paidDetail.OfferId is Guid offer && line.OfferId != offer
                    || paidDetail.Bundle is { } bundle && (line.Bundle?.BundleId != bundle.BundleId
                        || line.Bundle?.BundleRevision != bundle.BundleRevision)) return false;
            }
            foreach (var q in award.QuantitySlices)
                intervals.Add((award.AwardOrdinal, q.SubjectId, q.SellerId, q.QuantityScale, q.OffsetScaled, q.QuantityScaled));
            for (var i = 0; i < award.Portions.Count; i++)
                if (award.Portions[i].AmountMinor > 0) portions.Add((award.AwardOrdinal, i), award.Portions[i]);
            foreach (var share in award.FundingShares) shares.Add(share.ShareOrdinal, (award.AwardOrdinal, share));
            foreach (var round in award.FundingRounding) rounds.Add((award.AwardOrdinal, round.AllocationId), round);
        }
        var totals = new Dictionary<(int Award, int Portion), long>();
        foreach (var seller in history.Sellers)
        {
            foreach (var slice in seller.AwardSlices)
            {
                var key = (slice.AwardOrdinal, slice.SourcePortionOrdinal);
                if (!portions.TryGetValue(key, out var portion) || !awards.TryGetValue(slice.AwardOrdinal, out var award)
                    || slice.BenefitId != award.BenefitId || slice.SourceAwardSnapshotHash != award.AwardSnapshotHash
                    || (int)slice.Dimension != (int)award.Dimension || portion.SellerId != seller.SellerPartyId
                    || slice.TierId != portion.TierId || slice.GiftRowId != portion.GiftRowId
                    || slice.BundleComponentId != portion.ComponentId) return false;
                Guid? subject;
                if (award.Dimension == PromotionClaimAllocationDimension.Merchandise)
                {
                    if (portion.LineId is not Guid source || !paid.TryGetValue(source, out var destination)
                        || slice.OrderLineId != destination.OrderLineId || slice.OrderShippingGroupId is not null
                        || portion.PriceId != lines[destination.OrderLineId].PriceId) return false;
                    subject = source;
                }
                else if (award.Dimension == PromotionClaimAllocationDimension.Shipping)
                {
                    if (portion.ShipmentGroupId is not Guid source || !groups.TryGetValue(source, out var destination)
                        || slice.OrderShippingGroupId != destination.OrderShippingGroupId || slice.OrderLineId is not null) return false;
                    subject = source;
                }
                else if (award.Dimension == PromotionClaimAllocationDimension.GiftCost)
                {
                    if (!gifts.TryGetValue(award.AwardOrdinal, out var destination) || portion.GiftRowId != destination.GiftRowId
                        || slice.OrderLineId != destination.OrderLineId || slice.OrderShippingGroupId is not null) return false;
                    subject = portion.GiftRowId;
                }
                else return false;
                if (slice.QuantityScale is int scale && (subject is not Guid sourceId || slice.OffsetScaled is not long offset
                    || slice.QuantityScaled is not long quantity || !intervals.Contains((award.AwardOrdinal, sourceId, seller.SellerPartyId, scale, offset, quantity))
                    || !usedIntervals.Add((award.AwardOrdinal, slice.SourcePortionOrdinal, sourceId, scale, offset, quantity)))) return false;
                totals[key] = checked(totals.GetValueOrDefault(key) + slice.AmountMinor);
            }
            foreach (var share in seller.FundingShares)
            {
                if (!shares.Remove(share.ShareOrdinal, out var expected) || expected.Award != share.AwardOrdinal
                    || !ExactShare(share, expected.Share)) return false;
            }
        }
        foreach (var round in history.FundingRounding)
            if (!rounds.Remove((round.AwardOrdinal, round.AllocationId), out var source)
                || source.AmountMinor != round.AmountMinor || source.ShareBps != round.ShareBps
                || source.RoundingResidualMinor != round.RoundingResidualMinor) return false;
        return shares.Count == 0 && rounds.Count == 0 && portions.All(p => totals.GetValueOrDefault(p.Key) == p.Value.AmountMinor);
    }

    private static bool ExactShare(OrderHistoricalFundingShare share, PromotionClaimFundingShare source) =>
        share.PlanId == source.PlanId && share.AllocationId == source.AllocationId && share.AllocationOrder == source.AllocationOrder
        && share.PartyType == source.PartyType && share.ProviderPartyId == source.ProviderPartyId
        && share.AttributedSellerId == source.AttributedSellerId && share.AmountMinor == source.AmountMinor
        && share.GiftRowId == source.GiftRowId && share.EffectiveCommitmentId == source.EffectiveCommitmentId
        && share.FrozenShareId == source.FrozenShareId && share.SourceShareSnapshotHash == source.ShareSnapshotHash
        && share.ReversalRoute.RevisionId == source.ReversalRoute.RevisionId && share.ReversalRoute.PlanId == source.ReversalRoute.PlanId
        && share.ReversalRoute.AllocationId == source.ReversalRoute.AllocationId
        && (int)share.ReversalRoute.Dimension == (int)source.ReversalRoute.Dimension
        && share.ReversalRoute.PartyType == source.ReversalRoute.PartyType
        && share.ReversalRoute.ProviderPartyId == source.ReversalRoute.ProviderPartyId
        && share.ReversalRoute.AttributedSellerId == source.ReversalRoute.AttributedSellerId
        && share.ReversalRoute.Reference == source.ReversalRoute.Reference && share.ReversalRoute.Version == source.ReversalRoute.Version
        && share.ReversalRoute.ValidFrom == source.ReversalRoute.ValidFrom && share.ReversalRoute.ValidUntil == source.ReversalRoute.ValidUntil;

    private static long Scaled(decimal quantity, int scale)
    {
        for (var i = 0; i < scale; i++) quantity *= 10m;
        return quantity == decimal.Truncate(quantity) ? checked((long)quantity) : -1;
    }
}
