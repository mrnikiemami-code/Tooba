using System.Security.Cryptography;
using System.Text.Json;
using Tooba.Order.Contracts.FinancialLifecycle;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>
/// H2 schema-1 integrity codec for a COMPLETE Order-owned snapshot. This is not payment, tax,
/// Promotion or access authority. Capture only in the original Order transaction, after the
/// independent owner facts have been established. Never use capture to backfill a missing digest.
/// Primary read must supply the independently persisted full digest and exact checkout seller set.
/// Verify before returning any authorized seller subset. Payment/return status is deliberately
/// excluded from this immutable financial snapshot.
/// </summary>
internal static class OrderHistoricalFinancialIntegrity
{
    internal const int SchemaVersion = 1;

    /// <summary>Validates the bounded complete snapshot and produces its canonical original fingerprints.
    /// Caller owns the actual configured checkout row budget, not the incoming payload.</summary>
    internal static OrderHistoricalFinancialSnapshot? CaptureAtCreation(OrderHistoricalFinancialSnapshot history,
        IReadOnlyCollection<Guid> completeSellerOrderIds, long acceptedPayableMinor, int rowBudget)
    {
        if (history is null || history.Sellers is null || completeSellerOrderIds is null
            || acceptedPayableMinor < 0 || rowBudget <= 0 || history.Sellers.Count == 0 || history.Sellers.Count > rowBudget
            || completeSellerOrderIds.Count != history.Sellers.Count)
            return null;
        try
        {
            var remaining = rowBudget;
            if (history.SchemaVersion != SchemaVersion || !Id(history.CheckoutId) || !Id(history.CartId)
                || history.CartVersion < 0 || history.Scope is not { } scope || !Id(scope.StoreId)
                || !Text(scope.DeploymentId) || !Text(scope.Edition) || !Text(scope.Market)
                || !Text(history.AcceptanceReference) || !Hex(history.PayableFingerprint) || !Hex(history.PolicyFingerprint)
                || !Text(history.Currency) || history.CurrencyScale is < 0 or > 4 || history.PolicyVersion <= 0
                || !Id(history.PaymentMethodId) || history.AcceptedAt == default || history.AcceptedAt.Offset != TimeSpan.Zero
                || history.IsNoEligible != (history.Claim is null)
                || history.Claim is { } claim && (!Id(claim.ClaimId) || !Id(claim.OrderIntentId)
                    || !Id(claim.ReserveOperationId) || claim.OriginalReservedVersion <= 0
                    || !Hex(claim.AcceptedPlanFingerprint) || !Hex(claim.ClaimAllocationFingerprint)
                    || !Id(claim.CampaignId) || !Id(claim.RevisionId) || !Hex(claim.TermsFingerprint))
                || !Take(history.Sellers, ref remaining) || !Take(history.FundingRounding, ref remaining))
                return null;

            var expected = completeSellerOrderIds.ToHashSet();
            if (expected.Count != completeSellerOrderIds.Count || expected.Contains(Guid.Empty)) return null;
            var seenSellers = new HashSet<Guid>();
            var lineIds = new HashSet<Guid>();
            var groupIds = new HashSet<Guid>();
            var chargeIds = new HashSet<Guid>();
            var taxIds = new HashSet<Guid>();
            var sliceIds = new HashSet<Guid>();
            var shareOrdinals = new HashSet<int>();
            var awards = new Dictionary<int, (Guid Benefit, OrderHistoricalAwardDimension Dimension, string Hash, long Minor)>();
            var funding = new Dictionary<(int Award, Guid Allocation), long>();
            var sellers = new List<OrderHistoricalSellerFinancialSnapshot>(history.Sellers.Count);
            long checkoutPayable = 0;

            foreach (var seller in history.Sellers)
            {
                if (!expected.Contains(seller.SellerOrderId) || !seenSellers.Add(seller.SellerOrderId)
                    || !Id(seller.SellerPartyId) || seller.PayableMinor < 0
                    || !Take(seller.Lines, ref remaining) || seller.Lines.Count == 0
                    || !Take(seller.ShippingGroups, ref remaining) || !Take(seller.OtherCharges, ref remaining)
                    || !Take(seller.AwardSlices, ref remaining) || !Take(seller.FundingShares, ref remaining))
                    return null;
                var localLines = new Dictionary<Guid, OrderHistoricalFinancialLine>();
                var localGroups = new Dictionary<Guid, OrderHistoricalShippingCharge>();
                var localComponents = new Dictionary<Guid, HashSet<Guid>>();
                var lineDiscounts = new Dictionary<Guid, long>();
                var shipDiscounts = new Dictionary<Guid, long>();
                var giftCosts = new Dictionary<Guid, long>();
                long payable = 0;
                var lines = new List<OrderHistoricalFinancialLine>(seller.Lines.Count);
                foreach (var line in seller.Lines)
                {
                    var gift = line.Kind is OrderHistoricalLineKind.GiftItem or OrderHistoricalLineKind.GiftBundle;
                    var bundle = line.Kind is OrderHistoricalLineKind.PaidBundle or OrderHistoricalLineKind.GiftBundle;
                    if (!Id(line.OrderLineId) || !lineIds.Add(line.OrderLineId) || !Id(line.OfferId)
                        || line.Kind is not (OrderHistoricalLineKind.PaidItem or OrderHistoricalLineKind.PaidBundle
                            or OrderHistoricalLineKind.GiftItem or OrderHistoricalLineKind.GiftBundle)
                        || !ValidQuantity(line.Quantity) || !Reconciles(line.OriginalMinor, line.DiscountMinor, line.NetMinor)
                        || gift != (line.Gift is not null) || bundle != (line.Bundle is not null)
                        || !gift && (!Id(line.CartLineId) || !Id(line.PriceId))
                        || gift && (history.IsNoEligible || line.OriginalMinor != 0 || line.DiscountMinor != 0 || line.NetMinor != 0)
                        || !TryTax(line.Taxes, taxIds, ref remaining, out var tax))
                        return null;
                    if (line.Gift is { } g && (g.AwardOrdinal < 0 || !Id(g.BenefitId) || !Id(g.GiftRowId)
                        || !Id(g.OriginalCommitmentId) || !Id(g.EffectiveCommitmentId) || !Id(g.SupplierPartyId)
                        || g.EconomicCostMinor < 0 || !Text(g.ValuationAuthority))) return null;
                    OrderHistoricalBundleBinding? composition = null;
                    if (line.Bundle is { } b)
                    {
                        if (!Id(b.BundleId) || b.BundleRevision <= 0 || !Hex(b.CompositionFingerprint)
                            || !Take(b.Components, ref remaining) || b.Components.Count == 0
                            || line.InventoryReservationId is not null || line.InventoryReceiptReference is not null) return null;
                        var componentIds = new HashSet<Guid>();
                        foreach (var part in b.Components)
                            if (!Id(part.ComponentId) || !componentIds.Add(part.ComponentId) || !Id(part.OfferId)
                                || !Id(part.VariantId) || !Id(part.SupplierPartyId) || !ValidQuantity(part.Quantity)
                                || !Id(part.InventoryReservationId) || !Text(part.InventoryReceiptReference)) return null;
                        localComponents.Add(line.OrderLineId, componentIds);
                        composition = b with { Components = b.Components.OrderBy(x => x.ComponentId).ToArray() };
                    }
                    else if (!Id(line.InventoryReservationId) || !Text(line.InventoryReceiptReference)) return null;

                    payable = checked(payable + line.NetMinor + tax);
                    var normalized = line with { Bundle = composition, Taxes = line.Taxes.OrderBy(x => x.TaxSliceId).ToArray() };
                    localLines.Add(line.OrderLineId, normalized);
                    lines.Add(normalized);
                }
                var groups = new List<OrderHistoricalShippingCharge>(seller.ShippingGroups.Count);
                foreach (var group in seller.ShippingGroups)
                {
                    if (!Id(group.OrderShippingGroupId) || !groupIds.Add(group.OrderShippingGroupId)
                        || !Id(group.SourceShippingGroupId) || !Text(group.MethodCode) || !Text(group.AcceptedQuoteVersion)
                        || !Reconciles(group.OriginalMinor, group.DiscountMinor, group.NetMinor)
                        || !Take(group.OrderLineIds, ref remaining) || group.OrderLineIds.Count == 0
                        || group.OrderLineIds.Distinct().Count() != group.OrderLineIds.Count
                        || group.OrderLineIds.Any(id => !localLines.ContainsKey(id))
                        || !TryTax(group.Taxes, taxIds, ref remaining, out var tax))
                        return null;
                    payable = checked(payable + group.NetMinor + tax);
                    localGroups.Add(group.OrderShippingGroupId, group);
                    groups.Add(group with { OrderLineIds = group.OrderLineIds.Order().ToArray(),
                        Taxes = group.Taxes.OrderBy(x => x.TaxSliceId).ToArray() });
                }
                var charges = new List<OrderHistoricalOtherCharge>(seller.OtherCharges.Count);
                foreach (var charge in seller.OtherCharges)
                {
                    if (!Id(charge.ChargeId) || !chargeIds.Add(charge.ChargeId) || charge.AmountMinor < 0
                        || !Text(charge.OwnerReference) || !Text(charge.ChargeKind)
                        || !TryTax(charge.Taxes, taxIds, ref remaining, out var tax)) return null;
                    payable = checked(payable + charge.AmountMinor + tax);
                    charges.Add(charge with { Taxes = charge.Taxes.OrderBy(x => x.TaxSliceId).ToArray() });
                }
                if (payable != seller.PayableMinor) return null;
                checkoutPayable = checked(checkoutPayable + payable);

                foreach (var slice in seller.AwardSlices)
                {
                    if (history.IsNoEligible || !Id(slice.SliceId) || !sliceIds.Add(slice.SliceId)
                        || slice.AwardOrdinal < 0 || slice.SourcePortionOrdinal < 0 || !Id(slice.BenefitId)
                        || slice.AmountMinor <= 0 || !Hex(slice.SourceAwardSnapshotHash)
                        || (slice.QuantityScale is null) != (slice.OffsetScaled is null)
                        || (slice.QuantityScale is null) != (slice.QuantityScaled is null)
                        || slice.QuantityScale is < 0 or > 6 || slice.OffsetScaled is < 0 || slice.QuantityScaled is <= 0
                        || slice.BundleComponentId is Guid componentId && (!Id(componentId)
                            || slice.OrderLineId is not Guid componentLineId || !localComponents.TryGetValue(componentLineId, out var componentIds)
                            || !componentIds.Contains(componentId))) return null;
                    if (slice.Dimension == OrderHistoricalAwardDimension.Merchandise
                        && slice.OrderLineId is Guid lineId && localLines.TryGetValue(lineId, out var awardedLine)
                        && awardedLine.Gift is null && slice.OrderShippingGroupId is null && slice.GiftRowId is null)
                    {
                        Add(lineDiscounts, lineId, slice.AmountMinor);
                    }
                    else if (slice.Dimension == OrderHistoricalAwardDimension.Shipping
                        && slice.OrderShippingGroupId is Guid groupId && localGroups.ContainsKey(groupId)
                        && slice.OrderLineId is null && slice.GiftRowId is null)
                    {
                        Add(shipDiscounts, groupId, slice.AmountMinor);
                    }
                    else if (slice.Dimension == OrderHistoricalAwardDimension.GiftCost
                        && slice.OrderLineId is Guid giftId && localLines.TryGetValue(giftId, out var awardedGift)
                        && awardedGift.Gift is { } g && g.AwardOrdinal == slice.AwardOrdinal && g.BenefitId == slice.BenefitId
                        && g.GiftRowId == slice.GiftRowId && slice.OrderShippingGroupId is null)
                    {
                        Add(giftCosts, giftId, slice.AmountMinor);
                    }
                    else return null;
                    if (awards.TryGetValue(slice.AwardOrdinal, out var previous)
                        && (previous.Benefit != slice.BenefitId || previous.Dimension != slice.Dimension
                            || previous.Hash != slice.SourceAwardSnapshotHash)) return null;
                    awards[slice.AwardOrdinal] = (slice.BenefitId, slice.Dimension, slice.SourceAwardSnapshotHash,
                        checked(previous.Minor + slice.AmountMinor));
                }
                if (lines.Any(l => lineDiscounts.GetValueOrDefault(l.OrderLineId) != l.DiscountMinor
                        || giftCosts.GetValueOrDefault(l.OrderLineId) != (l.Gift?.EconomicCostMinor ?? 0))
                    || groups.Any(g => shipDiscounts.GetValueOrDefault(g.OrderShippingGroupId) != g.DiscountMinor))
                    return null;

                foreach (var share in seller.FundingShares)
                {
                    if (history.IsNoEligible || history.Claim is null || share.ShareOrdinal < 0 || !shareOrdinals.Add(share.ShareOrdinal)
                        || share.AwardOrdinal < 0 || !Id(share.PlanId) || !Id(share.AllocationId)
                        || share.AllocationOrder < 0 || share.AttributedSellerId != seller.SellerPartyId
                        || share.AmountMinor <= 0 || !Text(share.PartyType) || !Hex(share.SourceShareSnapshotHash)
                        || (share.PartyType == "platform" ? share.ProviderPartyId is not null : !Id(share.ProviderPartyId))
                        || share.ReversalRoute is not { } route || route.RevisionId != history.Claim.RevisionId
                        || route.PlanId != share.PlanId || route.AllocationId != share.AllocationId
                        || route.PartyType != share.PartyType || route.ProviderPartyId != share.ProviderPartyId
                        || route.AttributedSellerId != share.AttributedSellerId || !Text(route.Reference) || !Text(route.Version)
                        || route.ValidFrom >= route.ValidUntil) return null;
                    Add(funding, (share.AwardOrdinal, share.AllocationId), share.AmountMinor);
                }

                var canonical = seller with
                {
                    SellerSnapshotFingerprint = string.Empty,
                    Lines = lines.OrderBy(x => x.OrderLineId).ToArray(),
                    ShippingGroups = groups.OrderBy(x => x.OrderShippingGroupId).ToArray(),
                    OtherCharges = charges.OrderBy(x => x.ChargeId).ToArray(),
                    AwardSlices = seller.AwardSlices.OrderBy(x => x.AwardOrdinal).ThenBy(x => x.SourcePortionOrdinal)
                        .ThenBy(x => x.SliceId).ToArray(),
                    FundingShares = seller.FundingShares.OrderBy(x => x.ShareOrdinal).ToArray()
                };
                sellers.Add(canonical with { SellerSnapshotFingerprint = Digest("tooba.order.h2.seller.v1", canonical) });
            }
            if (!seenSellers.SetEquals(expected) || checkoutPayable != acceptedPayableMinor) return null;

            // Validate whole-checkout award/rounding reconciliation once. Individual seller reads may never
            // reconstruct these aggregate facts by summing the surviving seller subset.
            var awardFunding = new Dictionary<int, long>();
            foreach (var seller in sellers)
                foreach (var share in seller.FundingShares)
                {
                    if (!awards.TryGetValue(share.AwardOrdinal, out var award)
                        || award.Dimension != share.ReversalRoute.Dimension) return null;
                    Add(awardFunding, share.AwardOrdinal, share.AmountMinor);
                }
            var roundingKeys = new HashSet<(int, Guid)>();
            foreach (var round in history.FundingRounding)
            {
                var key = (round.AwardOrdinal, round.AllocationId);
                if (!awards.ContainsKey(round.AwardOrdinal) || !Id(round.AllocationId) || !roundingKeys.Add(key)
                    || round.ShareBps is < 0 or > 10000 || round.AmountMinor < 0
                    || funding.GetValueOrDefault(key) != round.AmountMinor) return null;
            }
            if (funding.Keys.Any(k => !roundingKeys.Contains(k))
                || awards.Any(a => awardFunding.GetValueOrDefault(a.Key) != a.Value.Minor)) return null;

            var normalizedHistory = history with
            {
                SnapshotFingerprint = string.Empty,
                Sellers = sellers.OrderBy(x => x.SellerOrderId).ToArray(),
                FundingRounding = history.FundingRounding.OrderBy(x => x.AwardOrdinal).ThenBy(x => x.AllocationId).ToArray()
            };
            return normalizedHistory with { SnapshotFingerprint = Digest("tooba.order.h2.checkout.v1", normalizedHistory) };
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    /// <summary>Recompute the canonical content against the ORIGINAL independently persisted digest and exact seller set.
    /// Never accepts a subset; authorization and primary identity must be established separately by the owning reader.</summary>
    internal static bool VerifyPersisted(OrderHistoricalFinancialSnapshot history, string originalSnapshotFingerprint,
        IReadOnlyCollection<Guid> completeSellerOrderIds, long acceptedPayableMinor, int rowBudget)
    {
        if (history is null || !Hex(originalSnapshotFingerprint)
            || history.SnapshotFingerprint != originalSnapshotFingerprint) return false;
        var canonical = CaptureAtCreation(history, completeSellerOrderIds, acceptedPayableMinor, rowBudget);
        if (canonical is null || canonical.SnapshotFingerprint != originalSnapshotFingerprint) return false;
        var digests = canonical.Sellers.ToDictionary(s => s.SellerOrderId, s => s.SellerSnapshotFingerprint);
        return history.Sellers.All(s => digests.TryGetValue(s.SellerOrderId, out var hash) && hash == s.SellerSnapshotFingerprint);
    }

    private static bool TryTax(IReadOnlyList<OrderHistoricalTaxSlice> rows, HashSet<Guid> seen, ref int remaining, out long total)
    {
        total = 0;
        if (!Take(rows, ref remaining) || rows.Count == 0) return false;
        foreach (var tax in rows)
        {
            if (!Id(tax.TaxSliceId) || !seen.Add(tax.TaxSliceId) || !Id(tax.RuleId) || !Text(tax.RuleVersion)
                || !Text(tax.PolicyReference) || tax.Outcome is not ("Taxable" or "Exempt" or "ZeroRated")
                || tax.TaxExclusiveMinor < 0 || tax.TaxMinor < 0
                || (tax.Outcome is "Exempt" or "ZeroRated") && tax.TaxMinor != 0) return false;
            total = checked(total + tax.TaxMinor);
        }
        return true;
    }

    private static bool Reconciles(long original, long discount, long net) =>
        original >= 0 && discount >= 0 && discount <= original && net == original - discount;
    private static bool ValidQuantity(OrderHistoricalQuantity quantity) =>
        quantity is not null && Id(quantity.UnitOfMeasureId) && quantity.Scale is >= 0 and <= 6
        && quantity.QuantityScaled > 0 && (quantity.StepScaled is null or > 0);
    private static bool Id(Guid? id) => id is Guid value && value != Guid.Empty;
    private static bool Text(string? text) => !string.IsNullOrWhiteSpace(text);
    private static bool Hex(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool Take<T>(IReadOnlyCollection<T>? values, ref int remaining)
    {
        if (values is null || values.Count > remaining) return false;
        remaining -= values.Count;
        return !values.Any(x => x is null);
    }
    private static void Add<TKey>(Dictionary<TKey, long> sums, TKey key, long amount) where TKey : notnull =>
        sums[key] = checked(sums.GetValueOrDefault(key) + amount);
    private static string Digest<T>(string purpose, T value) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { Purpose = purpose, Value = value }))).ToLowerInvariant();
}
