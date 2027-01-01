using Tooba.Order.Application.Checkout.Process;
using System.Security.Cryptography;
using System.Text;
using Tooba.Order.Application.Storefront.Services;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Tax.Contracts.Ports;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Only the Tax owner's actual D02 result may produce original H2 tax material. Complete H0
/// paid/shipping and validated H1 components/funding form the request. No current quote, invented policy,
/// inferred zero/exemption, or allocation of economic cost. Read-only before the local Order commit.</summary>
internal sealed class OrderPromotionCheckoutTaxEvidenceProducer(ITaxCheckoutEvidenceCalculator tax)
{
    internal async Task<TaxCheckoutEvidence?> CalculateAsync(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionReserveAuthority? authority, OrderPromotionReserveReceipt? reserve, PromotionClaimAllocationsSnapshot? h1,
        DateTimeOffset now, int rowBudget, CancellationToken token)
    {
        var request = BuildRequest(original, authority, reserve, h1, now, rowBudget);
        if (request is null) return null;
        var result = await tax.CalculateAsync(request, token);
        return result.Status == TaxPaidLineEvidenceStatus.Calculated && result.Evidence is { } evidence
            && MatchesRequest(original, request, evidence) ? evidence : null;
    }

    internal static TaxCheckoutEvidenceRequest? BuildRequest(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionReserveAuthority? authority, OrderPromotionReserveReceipt? reserve, PromotionClaimAllocationsSnapshot? h1,
        DateTimeOffset now, int rowBudget)
    {
        if (OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, now, rowBudget) is null)
            return null;
        var b = original.Envelope.Binding;
        var c = original.Envelope.Capture;
        var plan = h1?.AcceptedPlanFingerprint ?? b.ProposalMaterialFingerprint;
        // NoEligible has no claim. The actual original material fingerprint may be used; never invent a plan
        // when its existing identity cannot meet the Tax owner contract.
        if (!Hex(plan)) return null;
        try
        {
            var slices = new List<TaxCheckoutBasisSlice>();
            var funding = TaxCheckoutFundingPresence.None;
            foreach (var line in c.PaidLines)
                slices.Add(new(TaxCheckoutSliceKind.PaidLine, line.CartLineId, line.SellerPartyId, line.OfferId, line.PriceId,
                    null, null, null, null, $"h0:{original.Fingerprint}:paid:{line.CartLineId:N}",
                    line.OriginalMinor, checked(line.OriginalMinor - line.NetMinor), line.NetMinor));
            foreach (var group in c.ShippingGroups)
                slices.Add(new(TaxCheckoutSliceKind.ShipmentGroup, group.Plan.ShippingGroupId, group.Plan.SellerPartyId,
                    null, null, null, null, null, null, $"h0:{original.Fingerprint}:shipping:{group.Plan.ShippingGroupId:N}",
                    group.OriginalMinor, checked(group.OriginalMinor - group.NetMinor), group.NetMinor));
            foreach (var award in h1?.Awards ?? [])
            {
                // Only actual funded buyer discounts affect the funding gate; gift economics are separate.
                if (award.Dimension is PromotionClaimAllocationDimension.Merchandise or PromotionClaimAllocationDimension.Shipping)
                    foreach (var share in award.FundingShares)
                    {
                        if (share.AmountMinor <= 0) continue;
                        if (share.PartyType == "seller" && share.ProviderPartyId == share.AttributedSellerId)
                            continue;
                        if (share.PartyType is not ("seller" or "platform" or "partner")) return null;
                        funding = TaxCheckoutFundingPresence.ThirdParty;
                    }
                if (award.Gift is not { } gift) continue;
                if (gift.Components.Count > rowBudget - slices.Count) return null;
                foreach (var component in gift.Components)
                {
                    // H1 does not freeze a component-level allocation of economic cost. Pass none;
                    // AllocatedEconomicCost policy correctly denies. A ZeroConsideration owner policy
                    // may independently classify each actual component. No reference Offer proxy.
                    slices.Add(new(TaxCheckoutSliceKind.GiftComponent, gift.RowId, component.SupplierPartyId,
                        component.OfferId, null, gift.EffectiveCommitmentId, component.VariantId,
                        component.GrantedQuantityScaled, component.QuantityScale,
                        $"h1:{h1!.SnapshotFingerprint}:{award.AwardOrdinal}:{gift.RowId:N}:{component.OfferId:N}",
                        0, 0, 0, gift.EconomicCostMinor));
                }
            }
            if (slices.Count is < 1 || slices.Count > rowBudget) return null;
            var ordered = slices.OrderBy(x => x.Kind).ThenBy(x => x.SubjectId).ThenBy(x => x.OfferId).ToArray();
            return new(b.Key.CheckoutId, b.Scope.StoreId, b.Key.CartId, b.CartVersion, plan,
                b.PayableFingerprint, StorefrontCheckoutService.StorefrontTaxJurisdiction, c.Market,
                b.Currency, b.CurrencyScale, original.Envelope.CapturedAt, b.QuoteValidUntil, funding, true, ordered);
        }
        catch (OverflowException) { return null; }
    }

    internal static bool MatchesRequest(OriginalOrderPromotionCheckoutCapture original, TaxCheckoutEvidenceRequest request,
        TaxCheckoutEvidence e)
    {
        if (e is null || e.SchemaVersion != 1 || e.Source is null || e.Policy is null || e.Slices is null
            || !Hex(e.EvidenceFingerprint) || !Hex(e.PolicyFingerprint) || e.Scope is null
            || e.Scope.DeploymentId != original.Envelope.Binding.Scope.DeploymentId
            || e.Scope.Edition.ToString() != original.Envelope.Binding.Scope.Edition
            || e.Scope.TenantId != original.Envelope.Binding.Scope.TenantId
            || e.Policy.Scope != e.Scope || e.Policy.StoreId != request.StoreId
            || e.Policy.Currency != request.Currency || e.Policy.CurrencyScale != request.CurrencyScale
            || e.Policy.Jurisdiction != request.Jurisdiction || e.Policy.Market != request.Market
            || e.Policy.PolicyId == Guid.Empty || e.Policy.Version <= 0 || string.IsNullOrWhiteSpace(e.Policy.ApprovalReference)
            || (e.Source with { Slices = Array.Empty<TaxCheckoutBasisSlice>() }) != (request with { Slices = Array.Empty<TaxCheckoutBasisSlice>() })
            || e.Source.Slices is null || !e.Source.Slices.SequenceEqual(request.Slices) || e.Slices.Count != request.Slices.Count)
            return false;
        try
        {
            var sourcePaid = original.Envelope.Capture.PaidLines.ToDictionary(x => x.CartLineId);
            long paidTax = 0, giftTax = 0;
            for (int i = 0; i < request.Slices.Count; i++)
            {
                var expected = request.Slices[i];
                var row = e.Slices[i];
                if (row is null || row.Source != expected || row.Rule is null || row.Rule.RuleId == Guid.Empty || !Hex(row.RuleFingerprint)
                    || row.TaxableBasisMinor < 0 || row.TaxMinor < 0
                    || row.InclusiveMinor != checked(row.TaxableBasisMinor + row.TaxMinor)) return false;
                if (expected.Kind == TaxCheckoutSliceKind.PaidLine)
                {
                    var paid = sourcePaid[expected.SubjectId];
                    if (row.TaxableBasisMinor != paid.NetMinor || row.TaxMinor != paid.TaxMinor
                        || row.Rule.RuleId != paid.TaxRuleId || row.Rule.Outcome.ToString() != paid.TaxOutcome
                        || row.Rule.ConfiguredRate != paid.TaxRate) return false;
                    paidTax = checked(paidTax + row.TaxMinor);
                }
                else if (expected.Kind == TaxCheckoutSliceKind.ShipmentGroup)
                {
                    // Current accepted H0 payable and actual aggregate do not include shipment tax.
                    // Any nonzero actual result requires re-acceptance/schema support, not a hidden zero.
                    if (row.TaxableBasisMinor != expected.NetMinor || row.TaxMinor != 0) return false;
                    paidTax = checked(paidTax + row.TaxMinor);
                }
                else
                {
                    // Actual economic gift tax remains separate from buyer consideration. Current H2
                    // cannot carry a positive economic tax slice, so fail closed instead of charging the buyer.
                    if (row.TaxableBasisMinor != 0 || row.TaxMinor != 0) return false;
                    giftTax = checked(giftTax + row.TaxMinor);
                }
            }
            return paidTax == e.CustomerTaxMinor && giftTax == e.GiftEconomicTaxMinor
                && checked(request.Slices.Sum(x => x.NetMinor) + paidTax) == original.Envelope.Capture.AcceptedPayableMinor;
        }
        catch (Exception ex) when (ex is OverflowException or ArgumentException or KeyNotFoundException) { return false; }
    }

    internal static OrderHistoricalTaxSlice ToHistorical(Guid checkoutId, TaxCheckoutEvidence evidence, TaxCheckoutSliceEvidence row)
    {
        var key = $"order-v2-tax:{checkoutId:N}:{(int)row.Source.Kind}:{row.Source.SubjectId:N}:{row.Source.OfferId:N}";
        var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0, 16));
        return new(id, row.Rule.RuleId, row.RuleFingerprint, $"tax-d02:{evidence.Policy.PolicyId:N}:{evidence.Policy.Version}:{evidence.PolicyFingerprint}",
            row.Rule.Outcome.ToString(), row.TaxableBasisMinor, row.TaxMinor);
    }

    internal static bool MatchesHistory(OriginalOrderPromotionCheckoutCapture original,
        OrderHistoricalFinancialSnapshot history, TaxCheckoutEvidence evidence)
    {
        if (history is null || history.Sellers is null || evidence?.Source is null || evidence.Source.Slices is null || history.CheckoutId != evidence.Source.CheckoutId
            || history.Scope.StoreId != evidence.Source.StoreId || history.CartId != evidence.Source.CartId
            || history.CartVersion != evidence.Source.CartVersion || history.PayableFingerprint != evidence.Source.AcceptedPayableFingerprint
            || history.Currency != evidence.Source.Currency || history.CurrencyScale != evidence.Source.CurrencyScale
            || history.AcceptedAt != evidence.Source.At
            || evidence.Source.AcceptedPlanFingerprint != (history.Claim?.AcceptedPlanFingerprint ?? original.Envelope.Binding.ProposalMaterialFingerprint)
            || !MatchesRequest(original, evidence.Source, evidence)) return false;
        try
        {
            var rows = evidence.Slices.GroupBy(x => (x.Source.Kind, x.Source.SubjectId)).ToDictionary(x => x.Key, x => x.ToArray());
            bool Take(TaxCheckoutSliceKind kind, Guid source, Guid seller, IReadOnlyList<OrderHistoricalTaxSlice> actual)
            {
                return rows.Remove((kind, source), out var expected) && expected.All(x => x.Source.SellerPartyId == seller)
                    && actual.OrderBy(x => x.TaxSliceId).SequenceEqual(expected.Select(x => ToHistorical(history.CheckoutId, evidence, x))
                        .OrderBy(x => x.TaxSliceId));
            }
            foreach (var seller in history.Sellers)
            {
                if (seller.OtherCharges.Count != 0) return false;
                foreach (var line in seller.Lines)
                    if (line.Gift is { } gift ? !Take(TaxCheckoutSliceKind.GiftComponent, gift.GiftRowId, seller.SellerPartyId, line.Taxes)
                        : line.CartLineId is not Guid cart || !Take(TaxCheckoutSliceKind.PaidLine, cart, seller.SellerPartyId, line.Taxes)) return false;
                foreach (var group in seller.ShippingGroups)
                    if (!Take(TaxCheckoutSliceKind.ShipmentGroup, group.SourceShippingGroupId, seller.SellerPartyId, group.Taxes)) return false;
            }
            return rows.Count == 0;
        }
        catch (Exception ex) when (ex is OverflowException or ArgumentException or KeyNotFoundException) { return false; }
    }

    private static bool Hex(string? value) => value is { Length: 64 }
        && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
