using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Application.Storefront.Services;
using Tooba.Order.Domain;
using Tooba.Order.Domain.Checkout;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Tax.Contracts.Dtos;
using Tooba.Tax.Contracts.Ports;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

public sealed partial class CheckoutDirectory
{
    /// <summary>
    /// Tax is calculated by its owner once per paid line, on the reconciled net. The existing
    /// captured shipping revalidation is reused with those same line facts, without V1.
    /// A tax-exclusive proposal is not a final price until this whole pass succeeds.
    /// </summary>
    private async Task<(string Status, StorefrontPromotionPayableView? Payable)> ProjectPromotionPayableV2Async(
        CartSnapshot cart, CartAccess access, StorefrontPromotionQuoteInput input, OrderQuoteOwnerCapture owner,
        PromotionPayableBasis basis, QuantityRoundingMode rounding, DateTimeOffset now, CancellationToken token,
        Action<StorefrontPromotionAcceptanceQuoteCapture>? onAcceptanceCapture = null)
    {
        var identity = basis.Identity;
        // The stored shipping root is a selection of destination, method, rate and slot.
        // Its legacy coupon must be absent; V2 protected admission is bound to the fresh proposal
        // and payable, never translated to a legacy code.
        if (identity.ShippingSelectionRevision is not long revision
            || identity.PaymentMethodId is not Guid method || method == Guid.Empty
            || FinancialRounder.MoneyPlaces(identity.Currency) != identity.CurrencyScale)
            return ("IncompleteFacts", null);

        var draft = await ReadStoredCapturedDraftAsync(cart.CartId, token);
        if (draft is null || draft.CartVersion != cart.Version || draft.SelectionRevision != revision
            || !string.IsNullOrWhiteSpace(draft.SelectionCouponCode))
            return ("RepriceRequired", null);
        var factor = 1m;
        for (var i = 0; i < identity.CurrencyScale; i++) factor *= 10m;
        try
        {
            var lineFacts = await ReadPromotionPayableLineFactsAsync(cart, basis, rounding, now, token);
            if (lineFacts is null) return ("IncompleteFacts", null);
            var (facts, taxRows) = lineFacts.Value;

            var command = new SubmitCheckoutCommand(cart.CartId, access, cart.Version, OrderMode.OnlinePurchase,
                BuyerPartyId: null, PlacedByUserId: access.UserId ?? StorefrontCheckoutService.StorefrontGuestActorId,
                IdempotencyKey: "promotion-quote-v2", TaxJurisdiction: StorefrontCheckoutService.StorefrontTaxJurisdiction,
                RecipientName: draft.RecipientName, ContactMobile: draft.ContactMobile,
                ProvinceName: draft.ProvinceName, CityName: draft.CityName, PostalAddress: draft.PostalAddress,
                PostalCode: draft.PostalCode, ShippingMethodCode: draft.ShippingMethodCode,
                ShippingMethodLabel: draft.ShippingMethodLabel, ShippingAmount: draft.ShippingAmount,
                MinimumDeliveryDate: draft.MinimumDeliveryDate, RequestedDeliveryDate: draft.SelectedDeliveryDate,
                RequestedDeliveryTimeWindow: draft.SelectedDeliveryTimeWindow ?? string.Empty,
                ExpectedSelectionRevision: revision.ToString(CultureInfo.InvariantCulture));
            var shipping = await AcceptCapturedShippingCoreAsync(command, cart, [], now,
                requireExplicitSelectionRevision: false, token, promotionV2Lines: facts);
            if (shipping.SelectionRevisionText != revision.ToString(CultureInfo.InvariantCulture)
                || shipping.Groups.Count != basis.ShippingGroups.Count)
                return ("RepriceRequired", null);
            var live = shipping.Groups.ToDictionary(x => x.ShippingGroupId);
            foreach (var group in basis.ShippingGroups)
                if (!live.TryGetValue(group.GroupId, out var accepted) || accepted.SellerPartyId != group.SellerId
                    || accepted.Currency != identity.Currency || accepted.ShippingCharge * factor != group.OriginalMinor
                    || !accepted.CartLineIds.ToHashSet().SetEquals(group.PaidLineIds))
                    return ("RepriceRequired", null);

            if (_quotePaymentMethods is null) return ("IncompleteFacts", null);
            var selectable = await _quotePaymentMethods.ResolveSelectableAsync([method], token);
            if (selectable.Count != 1 || selectable[0] != method || _clock.UtcNow >= identity.ValidUntil)
                return ("RepriceRequired", null);

            var selection = new PromotionPayableSelection(input.ProtectedCouponReference,
                (input.GiftSelections ?? []).OrderBy(x => x.CampaignId).ThenBy(x => x.RevisionId)
                    .ThenBy(x => x.BenefitId).ThenBy(x => x.RowId).ThenBy(x => x.EffectiveCommitmentId).ToArray(),
                draft.DestinationCountryId, draft.DestinationAdministrativeAreaId, draft.DestinationCityId,
                draft.DestinationServiceAreaId, draft.SavedAddressId,
                shipping.Groups.OrderBy(x => x.ShippingGroupId).ToArray());
            var payable = CreatePromotionPayableView(basis, taxRows, selection);
            if (onAcceptanceCapture is not null && access.UserId is Guid actor)
            {
                var delivery = new StorefrontPromotionCapturedDelivery(draft.SavedAddressId, draft.DestinationCountryId,
                    draft.DestinationAdministrativeAreaId, draft.DestinationCityId, draft.DestinationServiceAreaId,
                    draft.RecipientName, draft.FirstName, draft.LastName, draft.ContactMobile, draft.ProvinceName,
                    draft.CityName, draft.PostalAddress, draft.PostalCode, draft.CustomerNote);
                var capture = CreateAcceptanceQuoteCapture(cart, actor, owner, basis, taxRows, selection, delivery, payable);
                if (capture is not null) onAcceptanceCapture(capture);
            }
            return ("Quoted", payable);
        }
        catch (OverflowException) { return ("IncompleteFacts", null); }
        catch (ContractOperationException ex) when (ex.Code.StartsWith("storefront.captured_", StringComparison.Ordinal)
            || ex.Code.StartsWith("shipping.", StringComparison.Ordinal)
            || ex.Code.StartsWith("checkout.", StringComparison.Ordinal))
        {
            // Selection or destination changed: keep the promotion proposal read-only and
            // withhold the final price until the actual selection has been re-established.
            return ("RepriceRequired", null);
        }
    }


    private async Task<(Dictionary<Guid, ShippingGroupGoodsFactsBuilder.FactsLine> Facts,
        List<PromotionPayableTaxRow> TaxRows)?> ReadPromotionPayableLineFactsAsync(CartSnapshot cart,
        PromotionPayableBasis basis, QuantityRoundingMode rounding, DateTimeOffset now, CancellationToken token)
    {
        var identity = basis.Identity;
        if (FinancialRounder.MoneyPlaces(identity.Currency) != identity.CurrencyScale
            || cart.CartId != identity.CartId || cart.Version != identity.CartVersion
            || now >= identity.ValidUntil) return null;
        var factor = 1m;
        for (var i = 0; i < identity.CurrencyScale; i++) factor *= 10m;
        var facts = new Dictionary<Guid, ShippingGroupGoodsFactsBuilder.FactsLine>();
        var taxRows = new List<PromotionPayableTaxRow>();
        var byId = cart.Lines.ToDictionary(x => x.LineId);
        foreach (var allocation in basis.Lines.OrderBy(x => x.LineId))
        {
            token.ThrowIfCancellationRequested();
            var line = byId[allocation.LineId];
            var net = allocation.RemainingMinor / factor;
            var original = allocation.OriginalMinor / factor;
            var tax = await _taxes.CalculateAsync(new TaxCalculationRequest(line.OfferId,
                StorefrontCheckoutService.StorefrontTaxJurisdiction, cart.Market, identity.Currency,
                net, 1, now, null, AllowTrustedOverride: false, TrustedOverrideRate: null, rounding), token);
            if (tax.Outcome is not (TaxOutcome.Taxable or TaxOutcome.Exempt or TaxOutcome.ZeroRated)
                || tax.Currency != identity.Currency || tax.TaxExclusiveAmount != net || tax.TaxAmount < 0
                || tax.TaxInclusiveAmount != net + tax.TaxAmount || tax.TaxRate < 0
                || tax.RuleId is not Guid rule || rule == Guid.Empty)
                return null;
            var taxMinor = checked(tax.TaxAmount * factor);
            if (taxMinor != decimal.Truncate(taxMinor)) return null;
            taxRows.Add(new(line.LineId, rule, tax.Outcome.ToString(), tax.TaxRate, checked((long)taxMinor)));
            // Like the legacy preview these are ephemeral line identities used only by
            // Shipping's in-memory fact adapter, never accepted or persisted order IDs.
            facts.Add(line.LineId, new(UuidV7.New(), line.OfferId, line.SellerPartyId, line.Quantity,
                identity.Currency, line.QuotedAmount!.Value, original, original - net, net,
                tax.TaxAmount, tax.TaxInclusiveAmount));
        }

        return facts.Count == cart.Lines.Count ? (facts, taxRows) : null;
    }

    internal sealed record PromotionPayableTaxRow(Guid LineId, Guid RuleId, string Outcome, decimal Rate, long TaxMinor);

    // A legacy captured echo is binding for a legacy submit. A V2 read is a fresh proposal
    // with independently calculated goods; require a real selected echo but reprice the exact
    // selected rate and slot with those facts. The core still compares every live rate/evidence
    // field against the stored selection and rejects any price/slot/revision change.
    private static void EnsureConfirmedGroupGoods(IReadOnlyList<CartShippingDraftGroup> groups,
        CheckoutShippingGroupGoodsFactsResult facts, bool prospectiveV2)
    {
        var current = facts.Groups.ToDictionary(x => x.GroupKey, x => x.FinalGoodsAmountAfterDiscountAndTax,
            StringComparer.Ordinal);
        foreach (var group in groups)
            if (!current.TryGetValue(group.ShippingGroupId.ToString("N"), out var goods)
                || group.ConfirmedGoodsAmount is not decimal confirmed || confirmed < 0
                || (!prospectiveV2 && confirmed != goods))
                throw new ContractOperationException(CapturedConflict);
    }

    internal sealed record PromotionPayableSelection(Guid? ProtectedCouponReference,
        IReadOnlyList<CheckoutGiftSelection> GiftSelections, Guid? CountryId, Guid? AreaId, Guid? CityId,
        Guid? ServiceAreaId, Guid? SavedAddressId, IReadOnlyList<OrderShippingGroupPlan> ShippingGroups)
    {
        public override string ToString() => nameof(PromotionPayableSelection);
    }

    /// <summary>Distinct Order price identity. Stable on equivalent material and insensitive to
    /// preview-only line IDs. Not a signature, accepted intent, authorization or reservation.</summary>
    internal static StorefrontPromotionPayableView CreatePromotionPayableView(PromotionQuoteProposal proposal,
        IReadOnlyList<PromotionPayableTaxRow> taxRows, PromotionPayableSelection? selection = null) =>
        CreatePromotionPayableView(PromotionPayableBasis.FromQuoted(proposal), taxRows, selection);

    internal static StorefrontPromotionPayableView CreatePromotionPayableView(PromotionPayableBasis basis,
        IReadOnlyList<PromotionPayableTaxRow> taxRows, PromotionPayableSelection? selection)
    {
        var identity = basis.Identity;
        var taxMinor = taxRows.Sum(x => x.TaxMinor);
        var final = checked(basis.MerchandiseNetMinor + taxMinor + basis.ShippingNetMinor);
        string Number(long x) => x.ToString(CultureInfo.InvariantCulture);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            Purpose = "tooba.order.promotion-payable.v2",
            identity.CartId, identity.CartVersion, identity.Currency, identity.CurrencyScale,
            identity.PolicyVersion, identity.PolicyFingerprint, identity.Generation,
            identity.ProposalId, identity.MaterialFingerprint, identity.ValidFrom, identity.ValidUntil,
            identity.ShippingSelectionRevision, identity.PaymentMethodId, basis.IsNoEligible,
            BaseLines = basis.Lines.OrderBy(x => x.LineId).ToArray(),
            // Bind the independent Order owner selections as well as the independently
            // generated Promotion material fingerprint. Never serialize these details to the client.
            Selection = selection is null ? null : new
            {
                selection.ProtectedCouponReference, selection.GiftSelections, selection.CountryId,
                selection.AreaId, selection.CityId, selection.ServiceAreaId, selection.SavedAddressId,
                Groups = selection.ShippingGroups.OrderBy(x => x.ShippingGroupId).Select(x => new
                {
                    x.ShippingGroupId, x.SellerPartyId, x.MethodCode, x.ServiceCode, x.OptionCode, x.Currency,
                    Charge = x.ShippingCharge.ToString("G29", CultureInfo.InvariantCulture),
                    Members = x.CartLineIds.OrderBy(id => id).ToArray(), Evidence = x.AcceptedEvidence
                }).ToArray()
            },
            Lines = taxRows.OrderBy(x => x.LineId).Select(x => new
            {
                x.LineId, x.RuleId, x.Outcome, Rate = x.Rate.ToString("G29", CultureInfo.InvariantCulture),
                TaxMinor = Number(x.TaxMinor),
            }).ToArray(),
            Merchandise = Number(basis.MerchandiseNetMinor),
            Shipping = Number(basis.ShippingNetMinor), Tax = Number(taxMinor), Payable = Number(final)
        });
        var fingerprint = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        return new(fingerprint, identity.ValidUntil, Number(basis.MerchandiseNetMinor), Number(taxMinor),
            Number(basis.ShippingNetMinor), Number(final));
    }
    // Order-owned price basis. A verified negative quote is not a Promotion grant.
    // Compute only the base amount from already reconciled owner money, using the
    // same grouped rounding boundary. Never instantiate a fictitious campaign/proposal.
    internal sealed record PromotionPayableLine(Guid LineId, Guid PriceId, long OriginalMinor, long RemainingMinor);
    internal sealed record PromotionPayableGroup(Guid GroupId, Guid SellerId, IReadOnlyList<Guid> PaidLineIds,
        long OriginalMinor, long RemainingMinor);
    internal sealed record PromotionPayableBasis(PromotionQuoteIdentity Identity, bool IsNoEligible,
        IReadOnlyList<PromotionPayableLine> Lines, IReadOnlyList<PromotionPayableGroup> ShippingGroups,
        PromotionQuoteProposal? OriginalProposal = null)
    {
        public long MerchandiseNetMinor => Lines.Sum(x => x.RemainingMinor);
        public long ShippingNetMinor => ShippingGroups.Sum(x => x.RemainingMinor);

        public static PromotionPayableBasis FromQuoted(PromotionQuoteProposal proposal) =>
            new(proposal.Identity, false,
                proposal.Lines.Select(l => new PromotionPayableLine(l.LineId, l.PriceId, l.OriginalMinor, l.RemainingMinor)).ToArray(),
                proposal.ShippingGroups.Select(g => new PromotionPayableGroup(g.GroupId, g.SellerId, g.PaidLineIds,
                    g.OriginalMinor, g.RemainingMinor)).ToArray(), proposal);

        public static PromotionPayableBasis FromVerifiedNegative(PromotionQuoteIdentity identity,
            OrderQuoteOwnerCapture capture, QuantityRoundingMode rounding)
        {
            var lines = new List<PromotionPayableLine>();
            foreach (var group in capture.Lines.GroupBy(l => l.PriceId))
            {
                // At the price-group boundary round once, then distribute only rounding
                // remainder to the largest fractional parts, stably by CartLineId.
                var rows = group.Select(l => (Line: l, Exact: l.ExactOriginalMinor ?? l.OriginalMinor))
                    .OrderByDescending(l => l.Exact - decimal.Floor(l.Exact)).ThenBy(l => l.Line.LineId).ToArray();
                var total = FinancialRounder.Round(rows.Sum(l => l.Exact), 0, rounding);
                var remainder = checked((int)(total - rows.Sum(l => decimal.Floor(l.Exact))));
                if (remainder < 0 || remainder > rows.Length) throw new OverflowException();
                for (var i = 0; i < rows.Length; i++)
                {
                    var amount = checked((long)decimal.Floor(rows[i].Exact) + (i < remainder ? 1 : 0));
                    lines.Add(new(rows[i].Line.LineId, rows[i].Line.PriceId, amount, amount));
                }
            }
            return new(identity, true, lines, capture.ShippingGroups.Select(g =>
                new PromotionPayableGroup(g.GroupId, g.SellerId, g.PaidLineIds, g.OriginalMinor, g.OriginalMinor)).ToArray());
        }
    }
}
