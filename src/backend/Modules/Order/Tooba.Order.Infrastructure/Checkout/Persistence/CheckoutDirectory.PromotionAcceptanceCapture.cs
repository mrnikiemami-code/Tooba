using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Cart.Contracts;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Checkout.Process;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

public sealed partial class CheckoutDirectory : IStorefrontPromotionAcceptanceQuoteCaptureReader
{
    /// <inheritdoc />
    public async Task<Result<StorefrontPromotionAcceptanceQuoteCaptureResult>> ReadAcceptanceQuoteAsync(Guid cartId,
        CartAccess access, StorefrontPromotionQuoteInput input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // Same authorized Cart reader as S15; never introduce a guest-to-financial-actor fallback.
        if (access.UserId is not Guid actor || actor == Guid.Empty || System.Transactions.Transaction.Current is not null)
            throw new ContractOperationException("checkout.rejected");
        StorefrontPromotionAcceptanceQuoteCapture? capture = null;
        var result = await QuotePromotionV2CoreAsync(cartId, access, input, token,
            onAcceptanceCapture: value => capture = value);
        if (result.IsFailure)
            return Result.Failure<StorefrontPromotionAcceptanceQuoteCaptureResult>(result.Errors);
        // The callback is only published after the FINAL cart/selected shipping revision and TTL checks.
        // Keep customer quote and internal capture distinct; no capture can establish acceptance authority.
        return Result.Success(new StorefrontPromotionAcceptanceQuoteCaptureResult(result.Value, capture));
    }

    /// <summary>
    /// Joins the exact source rows from the already verified quote pass into H0 transfer material.
    /// No new Pricing, Promotion, Tax, Shipping, Inventory or Payment call; no recomputation of
    /// discounts or rounding. O(n) identity joins, plus existing stable row ordering.
    /// </summary>
    internal static StorefrontPromotionAcceptanceQuoteCapture? CreateAcceptanceQuoteCapture(CartSnapshot cart,
        Guid actor, OrderQuoteOwnerCapture owner, PromotionPayableBasis basis,
        IReadOnlyList<PromotionPayableTaxRow> taxRows, PromotionPayableSelection selection,
        StorefrontPromotionCapturedDelivery delivery, StorefrontPromotionPayableView payable)
    {
        var identity = basis.Identity;
        if (actor == Guid.Empty || cart.AccessKind != CartAccessKind.Authenticated || cart.OwnerUserId != actor
            || cart.Status != CartStatus.Active || string.IsNullOrWhiteSpace(cart.Market)
            || cart.CartId != identity.CartId || cart.Version != identity.CartVersion
            || owner.CartId != identity.CartId || owner.CartVersion != identity.CartVersion
            || owner.Currency != identity.Currency || owner.CurrencyScale != identity.CurrencyScale
            || owner.ShippingSelectionRevision != identity.ShippingSelectionRevision || owner.AwaitingShipping
            || identity.ShippingSelectionRevision is not long revision || revision <= 0
            || identity.PaymentMethodId is not Guid method || method == Guid.Empty || owner.PaymentMethodId != method
            || owner.OwnerRounding is not { } rounding || !Enum.IsDefined(rounding)
            || payable.ValidUntil != identity.ValidUntil || string.IsNullOrWhiteSpace(payable.Fingerprint)
            || basis.IsNoEligible && selection.GiftSelections.Count != 0
            || delivery.CountryId != selection.CountryId || delivery.AreaId != selection.AreaId
            || delivery.CityId != selection.CityId || delivery.ServiceAreaId != selection.ServiceAreaId
            || delivery.SavedAddressId != selection.SavedAddressId
            || identity.CurrencyScale is < 0 or > 4
            || cart.Lines.Count != owner.Lines.Count || cart.Lines.Count != basis.Lines.Count
            || cart.Lines.Count != taxRows.Count || cart.Lines.Count == 0
            || basis.ShippingGroups.Count != owner.ShippingGroups.Count
            || basis.ShippingGroups.Count != selection.ShippingGroups.Count)
            return null;

        // Do not accidentally turn a duplicated/missing key into accepted material.
        var cartLines = IndexAcceptanceRows(cart.Lines, x => x.LineId);
        var capturedLines = IndexAcceptanceRows(owner.Lines, x => x.LineId);
        var taxes = IndexAcceptanceRows(taxRows, x => x.LineId);
        var ownerGroups = IndexAcceptanceRows(owner.ShippingGroups, x => x.GroupId);
        var plans = IndexAcceptanceRows(selection.ShippingGroups, x => x.ShippingGroupId);
        if (cartLines is null || capturedLines is null || taxes is null || ownerGroups is null || plans is null)
            return null;

        var lines = new List<StorefrontPromotionCapturedPaidLine>(basis.Lines.Count);
        var seenLines = new HashSet<Guid>();
        var groups = new List<StorefrontPromotionCapturedShippingGroup>(basis.ShippingGroups.Count);
        var assigned = new HashSet<Guid>();
        var seenGroups = new HashSet<Guid>();
        long net = 0, taxTotal = 0, shippingNet = 0;
        var factor = 1m;
        for (var place = 0; place < identity.CurrencyScale; place++) factor *= 10m;

        try
        {
            foreach (var allocation in basis.Lines)
            {
                if (!seenLines.Add(allocation.LineId) || !cartLines.TryGetValue(allocation.LineId, out var cartLine)
                    || !capturedLines.TryGetValue(allocation.LineId, out var paid)
                    || !taxes.TryGetValue(allocation.LineId, out var tax)
                    || allocation.PriceId == Guid.Empty || cartLine.SellerPartyId == Guid.Empty
                    || cartLine.PriceId != allocation.PriceId || paid.PriceId != allocation.PriceId
                    || paid.SellerId != cartLine.SellerPartyId || cartLine.Quantity != paid.Quantity
                    || cartLine.Quantity <= 0 || paid.QuantityPrecision is < 0 or > 6
                    || cartLine.QuotedAmount is not decimal unit || unit < 0 || cartLine.QuotedCurrency != identity.Currency
                    || !cartLine.QuotedTaxExclusive || cartLine.CatalogVariantId == Guid.Empty || cartLine.OfferId == Guid.Empty
                    || allocation.OriginalMinor < 0 || allocation.RemainingMinor < 0
                    || allocation.RemainingMinor > allocation.OriginalMinor
                    || (basis.IsNoEligible && allocation.RemainingMinor != allocation.OriginalMinor)
                    || tax.RuleId == Guid.Empty || tax.Outcome is not ("Taxable" or "Exempt" or "ZeroRated")
                    || tax.Rate < 0 || tax.TaxMinor < 0
                    || (tax.Outcome is "Exempt" or "ZeroRated") && tax.TaxMinor != 0)
                    return null;
                net = checked(net + allocation.RemainingMinor);
                taxTotal = checked(taxTotal + tax.TaxMinor);
                lines.Add(new(cartLine.LineId, cartLine.SellerPartyId, cartLine.OfferId, cartLine.CatalogVariantId,
                    allocation.PriceId, cartLine.MerchandisingCampaignId, cartLine.ReservationId, cartLine.Quantity,
                    paid.QuantityPrecision, unit, cartLine.QuotedAt, allocation.OriginalMinor, allocation.RemainingMinor,
                    tax.RuleId, tax.Outcome, tax.Rate, tax.TaxMinor));
            }
            foreach (var allocation in basis.ShippingGroups)
            {
                if (!seenGroups.Add(allocation.GroupId) || !ownerGroups.TryGetValue(allocation.GroupId, out var original)
                    || !plans.TryGetValue(allocation.GroupId, out var plan) || plan.AcceptedEvidence is null
                    || original.SellerId != allocation.SellerId || original.SelectionRevision != revision
                    || plan.SellerPartyId != allocation.SellerId || plan.Currency != identity.Currency
                    || original.OriginalMinor != allocation.OriginalMinor || plan.ShippingCharge * factor != allocation.OriginalMinor
                    || allocation.OriginalMinor < 0 || allocation.RemainingMinor < 0
                    || allocation.RemainingMinor > allocation.OriginalMinor
                    || (basis.IsNoEligible && allocation.RemainingMinor != allocation.OriginalMinor)
                    || !SameAcceptanceMembers(original.PaidLineIds, allocation.PaidLineIds)
                    || !SameAcceptanceMembers(plan.CartLineIds, allocation.PaidLineIds)
                    || allocation.PaidLineIds.Count == 0) return null;
                foreach (var lineId in allocation.PaidLineIds)
                    if (!assigned.Add(lineId) || !cartLines.TryGetValue(lineId, out var line)
                        || line.SellerPartyId != allocation.SellerId) return null;
                shippingNet = checked(shippingNet + allocation.RemainingMinor);
                groups.Add(new(plan with { CartLineIds = plan.CartLineIds.Order().ToArray() },
                    allocation.OriginalMinor, allocation.RemainingMinor));
            }
            foreach (var nonShippable in owner.NonShippablePaidLineIds)
                if (!assigned.Add(nonShippable) || !cartLines.ContainsKey(nonShippable)) return null;
            if (assigned.Count != cartLines.Count) return null;

            var final = checked(net + taxTotal + shippingNet);
            string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
            if (payable.MerchandiseNetMinor != Number(net) || payable.MerchandiseTaxMinor != Number(taxTotal)
                || payable.ShippingNetMinor != Number(shippingNet) || payable.FinalPayableMinor != Number(final))
                return null;
            var capture = new StorefrontPromotionAcceptanceQuoteCapture(OrderPromotionCheckoutCaptureCodec.SchemaVersion,
                actor, cart.Market, cart.Channel, cart.ExpiresAt, identity, basis.IsNoEligible, rounding, payable, final,
                lines.OrderBy(x => x.CartLineId).ToArray(), groups.OrderBy(x => x.Plan.ShippingGroupId).ToArray(),
                owner.NonShippablePaidLineIds.Order().ToArray(), delivery, selection.GiftSelections.ToArray(), selection.ProtectedCouponReference,
                basis.OriginalProposal);
            return OrderPromotionOriginalProposalIntegrity.Matches(capture)
                ? capture with { OriginalProposal = OrderPromotionOriginalProposalIntegrity.Freeze(capture.OriginalProposal) }
                : null;
        }
        catch (OverflowException) { return null; }
    }

    private static Dictionary<Guid, T>? IndexAcceptanceRows<T>(IReadOnlyList<T> rows, Func<T, Guid> key) where T : class
    {
        var indexed = new Dictionary<Guid, T>(rows.Count);
        foreach (var row in rows)
        {
            if (row is null) return null;
            var id = key(row);
            if (id == Guid.Empty || !indexed.TryAdd(id, row)) return null;
        }
        return indexed;
    }

    private static bool SameAcceptanceMembers(IReadOnlyList<Guid> first, IReadOnlyList<Guid> second)
    {
        if (first.Count != second.Count) return false;
        var set = first.ToHashSet();
        return set.Count == first.Count && second.ToHashSet().Count == second.Count && set.SetEquals(second);
    }
}
