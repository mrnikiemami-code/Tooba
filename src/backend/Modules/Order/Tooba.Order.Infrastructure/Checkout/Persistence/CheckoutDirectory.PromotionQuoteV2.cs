using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Cart.Contracts;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Application.Storefront.Services;
using Tooba.Order.Domain;
using Tooba.Order.Domain.Checkout;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

public sealed partial class CheckoutDirectory : IStorefrontPromotionQuoteDirectory
{
    /// <summary>
    /// Same Cart authorization and Pricing/Catalog owners as legacy checkout, but only the V2 cart
    /// evaluator (never per-line V1). An incomplete capture can ask for a diagnostic/gift choice;
    /// no incomplete capture can emit monetary amounts. No order, reservation or payment is created.
    /// </summary>
    public Task<Result<StorefrontPromotionQuoteView>> QuotePromotionV2Async(Guid cartId,
        CartAccess access, StorefrontPromotionQuoteInput input, CancellationToken token) =>
        QuotePromotionV2CoreAsync(cartId, access, input, token);

    private async Task<Result<StorefrontPromotionQuoteView>> QuotePromotionV2CoreAsync(Guid cartId,
        CartAccess access, StorefrontPromotionQuoteInput input, CancellationToken token,
        Action<PromotionPayableBasis, QuantityRoundingMode>? onShippingBasis = null,
        Action<StorefrontPromotionAcceptanceQuoteCapture>? onAcceptanceCapture = null)
    {
        if (input is null || !input.HasValidSelections())
            throw new ContractOperationException("checkout.rejected");
        await _guard.EnsureCanMutateAsync(token);
        var cart = await _carts.GetCartAsync(cartId, access, token)
            ?? throw new ContractOperationException("checkout.cart.missing");
        if (cart.Status != CartStatus.Active) throw new ContractOperationException("checkout.cart.expired");
        if (cart.Lines.Count == 0) throw new ContractOperationException("checkout.cart.empty");
        var currency = StorefrontCartCurrencyCompatibility.ResolveSoleCurrency(cart);
        StorefrontPromotionQuoteView State(PromotionQuoteStatus status) =>
            new(cart.CartId, cart.Version, status.ToString(), currency);
        if (cart.Version != input.ExpectedCartVersion)
            return Result.Success(State(PromotionQuoteStatus.RepriceRequired));

        var providers = _promotionQuotesV2.Take(2).ToArray();
        if (providers.Length != 1 || _quoteCurrencies is null)
            return Result.Success(State(PromotionQuoteStatus.PolicyBlocked));
        if (input.PaymentMethodId is Guid method)
        {
            if (method == Guid.Empty || _quotePaymentMethods is null)
                return Result.Success(State(PromotionQuoteStatus.IncompleteFacts));
            var selectable = await _quotePaymentMethods.ResolveSelectableAsync([method], token);
            if (selectable.Count != 1 || selectable[0] != method)
                return Result.Success(State(PromotionQuoteStatus.RepriceRequired));
        }
        long? revision = null;
        if (input.ShippingSelectionRevision is { } revisionText)
        {
            if (!long.TryParse(revisionText, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                || parsed <= 0)
                return Result.Success(State(PromotionQuoteStatus.RepriceRequired));
            revision = parsed;
        }
        var configured = (await _quoteCurrencies.ListActiveAsync(token))
            .Where(x => string.Equals(x.Code, currency, StringComparison.Ordinal)).Take(2).ToArray();
        if (configured.Length != 1 || configured[0].DecimalPlaces is < 0 or > 4)
            return Result.Success(State(PromotionQuoteStatus.IncompleteFacts));

        var scale = configured[0].DecimalPlaces;
        var factor = 1m;
        for (var i = 0; i < scale; i++) factor *= 10m;
        var now = _clock.UtcNow;
        var rounding = await _catalog.GetGlobalRoundingModeAsync(token);
        if (!Enum.IsDefined(rounding)) return Result.Success(State(PromotionQuoteStatus.IncompleteFacts));
        var policies = await _catalog.GetEffectiveQuantityPoliciesForVariantIdsAsync(
            cart.Lines.Select(x => x.CatalogVariantId).Distinct().ToArray(), token);
        var lines = new List<OrderQuotePaidLine>(cart.Lines.Count);
        var groups = new List<OrderQuoteShippingGroup>();
        try
        {
            var offers = await _offers.FindOffersBatchAsync(cart.Lines.Select(line => line.OfferId).Distinct().ToArray(), token);
            if (cart.Lines.Any(line => !offers.TryGetValue(line.OfferId, out var offer)
                || offer.Status != OfferStatus.Active || offer.SellerPartyId != line.SellerPartyId))
                return Result.Success(State(PromotionQuoteStatus.RepriceRequired));

            var campaignKeys = cart.Lines
                .Where(line => line.MerchandisingCampaignId is Guid campaignId && campaignId != Guid.Empty)
                .Select(line => new MerchandisingPriceKey(line.MerchandisingCampaignId!.Value, line.OfferId))
                .Distinct().ToArray();
            IReadOnlyDictionary<MerchandisingPriceKey, PriceQuote> campaignQuotes =
                new Dictionary<MerchandisingPriceKey, PriceQuote>();
            if (campaignKeys.Length != 0)
            {
                if (_campaignPrices is not ICampaignCartPriceBatchAuthority campaignPrices)
                    return Result.Success(State(PromotionQuoteStatus.IncompleteFacts));
                campaignQuotes = await campaignPrices.ResolveEligibleCheckoutPricesAsync(campaignKeys, offers,
                    cart.Market, cart.Channel, currency, now, token);
            }

            // An ineligible merchandising price uses the base price, as in the single-offer path.
            // Current Pricing selects base prices by offer and scope; quantity is validated below.
            var baseOfferIds = cart.Lines.Where(line => line.MerchandisingCampaignId is not Guid campaignId
                || !campaignQuotes.ContainsKey(new MerchandisingPriceKey(campaignId, line.OfferId)))
                .Select(line => line.OfferId).Distinct().ToArray();
            var baseQuotes = await _prices.ResolvePricesBatchAsync(baseOfferIds, cart.Market, cart.Channel, currency, now, token);
            foreach (var line in cart.Lines)
            {
                token.ThrowIfCancellationRequested();
                var price = line.MerchandisingCampaignId is Guid campaignId
                    && campaignQuotes.TryGetValue(new MerchandisingPriceKey(campaignId, line.OfferId), out var campaignQuote)
                        ? campaignQuote : baseQuotes.GetValueOrDefault(line.OfferId);
                if (price is null || price.PriceId == Guid.Empty || price.PriceId != line.PriceId
                    || price.OfferId != line.OfferId || price.Amount < 0 || price.Amount != line.QuotedAmount
                    || price.Currency != currency || line.QuotedCurrency != currency
                    || !price.TaxExclusive || !line.QuotedTaxExclusive)
                    return Result.Success(State(PromotionQuoteStatus.RepriceRequired));
                if (!policies.TryGetValue(line.CatalogVariantId, out var policy) || policy is null
                    || policy.DecimalPlaces is < 0 or > 6 || policy.RoundingMode != rounding
                    || line.Quantity <= 0 || decimal.Round(line.Quantity, policy.DecimalPlaces) != line.Quantity
                    || decimal.Round(price.Amount, scale) != price.Amount)
                    return Result.Success(State(PromotionQuoteStatus.IncompleteFacts));
                var exact = checked(price.Amount * line.Quantity * factor);
                lines.Add(new(line.LineId, line.SellerPartyId, price.PriceId, line.Quantity,
                    policy.DecimalPlaces, checked((long)decimal.Ceiling(exact)), exact));
            }

            if (revision is long selectedRevision)
            {
                var stored = await ReadStoredCapturedDraftAsync(cartId, token);
                if (stored is null || stored.CartVersion != cart.Version || stored.SelectionRevision != selectedRevision)
                    return Result.Success(State(PromotionQuoteStatus.RepriceRequired));
                foreach (var group in stored.ShippingGroups)
                {
                    // The original capture is a proposal basis, not shipping acceptance. Never
                    // infer a tax-exclusive shipping charge from a tax-bearing carrier quote.
                    if (group.State != CartShippingDraftGroup.DraftState || group.AcceptedEvidence is not { } evidence
                        || group.Currency != currency || evidence.Currency != currency
                        || group.ShippingAmount != evidence.PayableAtCheckoutAmount || group.ShippingAmount < 0
                        || (evidence.CarrierQuote is { } carrier &&
                            (carrier.TaxAmount != 0 || now >= carrier.FreshUntilUtc)))
                        return Result.Success(State(PromotionQuoteStatus.IncompleteFacts));
                    var minor = checked(group.ShippingAmount * factor);
                    if (minor != decimal.Truncate(minor))
                        return Result.Success(State(PromotionQuoteStatus.IncompleteFacts));
                    groups.Add(new(group.ShippingGroupId, group.SellerPartyId, selectedRevision,
                        group.Lines.Select(x => x.CartLineId).ToArray(), checked((long)minor)));
                }
            }
        }
        catch (OverflowException)
        {
            return Result.Success(State(PromotionQuoteStatus.IncompleteFacts));
        }

        var owner = new OrderQuoteOwnerCapture(cartId, cart.Version, currency, scale, revision, input.PaymentMethodId,
            lines, groups, [], rounding, AwaitingShipping: revision is null);
        var request = new CheckoutAssessmentRequest(cartId, cart.Version, access.GuestSecret,
            input.PaymentMethodId is Guid id ? new(currency, id) : null, input.GiftSelections,
            revision, input.ProtectedCouponReference);
        var result = await new OrderPromotionQuoteReader(providers[0]).ReadAsync(request, owner, now, token);
        if (result.IsFailure) return Result.Failure<StorefrontPromotionQuoteView>(result.Errors);
        var outcome = result.Value;
        var payable = (Status: "IncompleteFacts", Payable: (StorefrontPromotionPayableView?)null);
        PromotionPayableBasis? basis;
        StorefrontPromotionAcceptanceQuoteCapture? acceptanceCapture = null;
        Action<StorefrontPromotionAcceptanceQuoteCapture>? collectCapture = onAcceptanceCapture is null
            ? null : value => acceptanceCapture = value;
        try
        {
            basis = outcome.Proposal is { } priceProposal
                ? PromotionPayableBasis.FromQuoted(priceProposal)
                : outcome.Status == PromotionQuoteStatus.NoEligible && outcome.Identity is { } negative
                    && revision.HasValue && input.PaymentMethodId.HasValue
                    && (input.GiftSelections?.Count ?? 0) == 0
                    ? PromotionPayableBasis.FromVerifiedNegative(negative, owner, rounding)
                    : null;
            if (basis is not null && onShippingBasis is null)
                payable = await ProjectPromotionPayableV2Async(cart, access, input, owner, basis, rounding, now, token,
                    collectCapture);
        }
        catch (OverflowException) { return Result.Success(State(PromotionQuoteStatus.IncompleteFacts)); }
        var giftPresentations = onShippingBasis is null
            ? await ReadPromotionGiftPresentationsAsync(outcome, token)
            : Array.Empty<StorefrontPromotionGiftPresentation>();
        if (giftPresentations is null) return Result.Success(State(PromotionQuoteStatus.IncompleteFacts));
        // Recheck the real cart and selection versions after independent owner evaluation (and tax/ship).
        var current = await _carts.GetCartAsync(cartId, access, token);
        if (current is null || current.Status != CartStatus.Active || current.Version != cart.Version)
            return Result.Success(State(PromotionQuoteStatus.RepriceRequired));
        if (revision is long expected)
        {
            var currentDraft = await ReadStoredCapturedDraftAsync(cartId, token);
            if (currentDraft is null || currentDraft.CartVersion != cart.Version || currentDraft.SelectionRevision != expected)
                return Result.Success(State(PromotionQuoteStatus.RepriceRequired));
        }
        if (outcome.Identity is { } identity && _clock.UtcNow >= identity.ValidUntil)
            return Result.Success(State(PromotionQuoteStatus.RepriceRequired));
        if (onShippingBasis is not null && basis is not null)
            onShippingBasis(basis, rounding);
        // Do not publish any internal capture on a stale quote, including a changed authenticated cart owner.
        // The public S15 quote shape and fingerprint remain unchanged.
        if (acceptanceCapture is { } exact && payable.Status == "Quoted" && payable.Payable == exact.Payable
            && current.AccessKind == CartAccessKind.Authenticated && current.OwnerUserId == exact.ActorUserId
            && access.UserId == exact.ActorUserId && System.Transactions.Transaction.Current is null)
            onAcceptanceCapture?.Invoke(exact);
        return Result.Success(new StorefrontPromotionQuoteView(cartId, cart.Version, outcome.Status.ToString(),
            currency, scale, outcome.Identity?.ProposalId, outcome.Identity?.MaterialFingerprint,
            outcome.Identity?.ValidUntil,
            outcome.Proposal is { } proposal ?
                (proposal.MerchandiseOriginalMinor - proposal.MerchandiseNetMinor).ToString(CultureInfo.InvariantCulture) : null,
            outcome.Proposal is { } quoted ?
                (quoted.ShippingOriginalMinor - quoted.ShippingNetMinor).ToString(CultureInfo.InvariantCulture) : null,
            outcome.GiftChoices, outcome.Proposal?.Gifts, payable.Status, payable.Payable, giftPresentations));
    }
}
