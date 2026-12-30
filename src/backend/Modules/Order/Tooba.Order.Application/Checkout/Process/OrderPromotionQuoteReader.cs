using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Application.Checkout.Process;

// Server-side capture only. Money is already quantized by the authoritative price/shipping owner,
// not by this reader. This is deliberately not a wire DTO or an accepted promotion intent.
public sealed record OrderQuotePaidLine(Guid LineId, Guid SellerId, Guid PriceId, decimal Quantity,
    int QuantityPrecision, long OriginalMinor, decimal? ExactOriginalMinor = null);

public sealed record OrderQuoteShippingGroup(Guid GroupId, Guid SellerId, long SelectionRevision,
    IReadOnlyList<Guid> PaidLineIds, long OriginalMinor);

public sealed record OrderQuoteOwnerCapture(Guid CartId, int CartVersion, string Currency, int CurrencyScale,
    long? ShippingSelectionRevision, Guid? PaymentMethodId, IReadOnlyList<OrderQuotePaidLine> Lines,
    IReadOnlyList<OrderQuoteShippingGroup> ShippingGroups, IReadOnlyList<Guid> NonShippablePaidLineIds,
    QuantityRoundingMode? OwnerRounding = null, bool AwaitingShipping = false);

/// <summary>
/// One batch call to the Promotion V2 owner, followed by reconciliation against *Order-owned*
/// facts. This is a read-only boundary: it never creates a payable, accepts a plan, runs V1,
/// reserves stock or claims a benefit. A caller must still compute tax and bind real acceptance.
/// </summary>
public sealed class OrderPromotionQuoteReader(IPromotionQuoteV2 promotion)
{
    public async Task<Result<PromotionQuoteOutcome>> ReadAsync(CheckoutAssessmentRequest request,
        OrderQuoteOwnerCapture owner, DateTimeOffset now, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var complete = CompleteCapture(owner);
        if (!ValidPaidCapture(owner) || (!complete && !owner.AwaitingShipping))
            return Result.Success(PromotionQuoteOutcome.Incomplete());
        if (request.CartId != owner.CartId || request.ExpectedCartVersion != owner.CartVersion
            || request.ShippingSelectionRevision != owner.ShippingSelectionRevision
            || request.Payment?.MethodId != owner.PaymentMethodId
            || (request.Payment is { } payment && !string.Equals(payment.Currency, owner.Currency, StringComparison.Ordinal)))
            return Result.Success(PromotionQuoteOutcome.Reprice());

        var result = await promotion.QuoteCartAsync(request, token);
        if (result.IsFailure)
            return Result.Failure<PromotionQuoteOutcome>(result.Errors);
        var outcome = result.Value;
        if (outcome is null)
            return Result.Success(PromotionQuoteOutcome.Incomplete());

        try
        {
            return outcome.Status switch
            {
                PromotionQuoteStatus.NoEligible when MatchesIdentity(outcome.Identity, owner, now)
                    => result,
                PromotionQuoteStatus.Quoted when complete && MatchesIdentity(outcome.Identity, owner, now)
                    && outcome.Proposal is { } proposal
                    && Reconciles(proposal, owner, request.GiftSelections) => result,
                PromotionQuoteStatus.ChoiceRequired when outcome.GiftChoices is { Count: > 0 } choices
                    && choices.All(x => x.CartId == owner.CartId && x.CartVersion == owner.CartVersion
                        && string.Equals(x.Currency, owner.Currency, StringComparison.Ordinal)
                        && x.Options.Count > 0) => result,
                PromotionQuoteStatus.Quoted when !complete => Result.Success(PromotionQuoteOutcome.Incomplete()),
                PromotionQuoteStatus.IncompleteFacts or PromotionQuoteStatus.RepriceRequired
                    or PromotionQuoteStatus.ResourceLimit or PromotionQuoteStatus.PolicyBlocked => result,
                _ => Result.Success(PromotionQuoteOutcome.Reprice())
            };
        }
        catch (OverflowException)
        {
            return Result.Success(PromotionQuoteOutcome.Incomplete());
        }
    }

    private static bool ValidPaidCapture(OrderQuoteOwnerCapture owner) =>
        !(owner.CartId == Guid.Empty || owner.CartVersion < 0 || string.IsNullOrWhiteSpace(owner.Currency)
            || owner.CurrencyScale < 0 || owner.Lines.Count == 0
            || owner.PaymentMethodId == Guid.Empty
            || owner.Lines.Any(x => x.LineId == Guid.Empty || x.SellerId == Guid.Empty || x.PriceId == Guid.Empty
                || x.Quantity <= 0 || x.QuantityPrecision < 0 || x.OriginalMinor < 0)
            || !Unique(owner.Lines.Select(x => x.LineId)))
        && (owner.Lines.All(x => x.ExactOriginalMinor is null)
            || (owner.OwnerRounding is { } mode && Enum.IsDefined(mode)
                && owner.Lines.All(x => x.ExactOriginalMinor is >= 0 && x.OriginalMinor == decimal.Ceiling(x.ExactOriginalMinor.Value))));

    private static bool CompleteCapture(OrderQuoteOwnerCapture owner)
    {
        if (owner.AwaitingShipping || !ValidPaidCapture(owner) || !Unique(owner.ShippingGroups.Select(x => x.GroupId)))
            return false;
        if (owner.ShippingGroups.Any(x => x.GroupId == Guid.Empty || x.SellerId == Guid.Empty
            || x.SelectionRevision != owner.ShippingSelectionRevision || x.OriginalMinor < 0
            || x.PaidLineIds.Count == 0))
            return false;

        var allocated = owner.ShippingGroups.SelectMany(x => x.PaidLineIds)
            .Concat(owner.NonShippablePaidLineIds).ToArray();
        if (!Unique(allocated) || !SameIds(allocated, owner.Lines.Select(x => x.LineId)))
            return false;

        var lines = owner.Lines.ToDictionary(x => x.LineId);
        return owner.ShippingGroups.All(group => group.PaidLineIds.All(id => lines[id].SellerId == group.SellerId));
    }

    private static bool MatchesIdentity(PromotionQuoteIdentity? identity, OrderQuoteOwnerCapture owner, DateTimeOffset now) =>
        identity is not null && identity.CartId == owner.CartId && identity.CartVersion == owner.CartVersion
        && string.Equals(identity.Currency, owner.Currency, StringComparison.Ordinal)
        && identity.CurrencyScale == owner.CurrencyScale
        && identity.PaymentMethodId == owner.PaymentMethodId
        && identity.ShippingSelectionRevision == owner.ShippingSelectionRevision
        && identity.ValidFrom <= now && now < identity.ValidUntil
        && identity.PolicyVersion > 0 && identity.Generation > 0
        && !string.IsNullOrWhiteSpace(identity.PolicyFingerprint)
        && !string.IsNullOrWhiteSpace(identity.ProposalId)
        && !string.IsNullOrWhiteSpace(identity.MaterialFingerprint);

    private static bool Reconciles(PromotionQuoteProposal proposal, OrderQuoteOwnerCapture owner,
        IReadOnlyList<CheckoutGiftSelection>? requestedGifts)
    {
        if (proposal.CampaignId == Guid.Empty || proposal.RevisionId == Guid.Empty
            || proposal.CommercialRevision <= 0 || string.IsNullOrWhiteSpace(proposal.TermsFingerprint)
            || !Unique(proposal.Lines.Select(x => x.LineId))
            || !SameIds(proposal.Lines.Select(x => x.LineId), owner.Lines.Select(x => x.LineId))
            || !Unique(proposal.ShippingGroups.Select(x => x.GroupId))
            || !SameIds(proposal.ShippingGroups.Select(x => x.GroupId), owner.ShippingGroups.Select(x => x.GroupId))
            || !Unique(proposal.NonShippablePaidLineIds)
            || !SameIds(proposal.NonShippablePaidLineIds, owner.NonShippablePaidLineIds))
            return false;

        var paidLines = owner.Lines.ToDictionary(x => x.LineId);
        foreach (var line in proposal.Lines)
        {
            var expected = paidLines[line.LineId];
            if (line.SellerId != expected.SellerId || line.PriceId != expected.PriceId
                || line.Quantity != expected.Quantity || line.QuantityPrecision != expected.QuantityPrecision
                || (expected.ExactOriginalMinor is null ? line.OriginalMinor != expected.OriginalMinor
                    : line.OriginalMinor < 0 || line.OriginalMinor > expected.OriginalMinor)
                || !ReconcilesLineAwards(line))
                return false;
        }

        var shippingGroups = owner.ShippingGroups.ToDictionary(x => x.GroupId);
        foreach (var group in proposal.ShippingGroups)
        {
            var expected = shippingGroups[group.GroupId];
            if (group.SellerId != expected.SellerId || group.SelectionRevision != expected.SelectionRevision
                || group.OriginalMinor != expected.OriginalMinor || !Unique(group.PaidLineIds)
                || !SameIds(group.PaidLineIds, expected.PaidLineIds)
                || group.Awards.Any(x => x.BenefitId == Guid.Empty || x.DiscountMinor < 0)
                || group.RemainingMinor < 0 || group.RemainingMinor > group.OriginalMinor
                || group.Awards.Sum(x => x.DiscountMinor) != group.OriginalMinor - group.RemainingMinor)
                return false;
        }

        // Gifts and deferred awards never alter the customer-payable reduction checked below.
        if (proposal.Gifts.Any(gift => gift.Selection.CampaignId != proposal.CampaignId
            || gift.Selection.RevisionId != proposal.RevisionId
            || !string.Equals(gift.Selection.TermsFingerprint, proposal.TermsFingerprint, StringComparison.Ordinal)
            || gift.ReferenceOfferId == Guid.Empty || gift.Quantity <= 0
            || gift.QuantityPrecision < 0
            || (gift.BundleId is null) != (gift.BundleRevision is null))
            || (requestedGifts ?? []).Any(selection => !proposal.Gifts.Any(gift => gift.Selection == selection))
            || proposal.DeferredAwards.Any(x => x.BenefitId == Guid.Empty
                || x.CreditMinor < 0 || x.LoyaltyPoints < 0
                || (x.CreditMinor is null) == (x.LoyaltyPoints is null)))
            return false;

        // Reconcile group-quantized base money against the central rounding policy, not a second
        // per-line rounding/allocation algorithm. Promotion owns distribution within each PriceId.
        if (owner.OwnerRounding is { } mode && owner.Lines.All(x => x.ExactOriginalMinor.HasValue))
        {
            var actualByPrice = proposal.Lines.GroupBy(x => x.PriceId).ToDictionary(x => x.Key, x => x.Sum(l => l.OriginalMinor));
            foreach (var group in owner.Lines.GroupBy(x => x.PriceId))
            {
                var expectedGroup = FinancialRounder.Round(group.Sum(x => x.ExactOriginalMinor!.Value), 0, mode);
                if (actualByPrice[group.Key] != expectedGroup) return false;
            }
        }
        else if (proposal.MerchandiseOriginalMinor != owner.Lines.Sum(x => x.OriginalMinor)) return false;

        return proposal.MerchandiseOriginalMinor == proposal.Lines.Sum(x => x.OriginalMinor)
            && proposal.MerchandiseNetMinor == proposal.Lines.Sum(x => x.RemainingMinor)
            && proposal.ShippingOriginalMinor == owner.ShippingGroups.Sum(x => x.OriginalMinor)
            && proposal.ShippingNetMinor == proposal.ShippingGroups.Sum(x => x.RemainingMinor);
    }

    private static bool ReconcilesLineAwards(PromotionQuoteLine line)
    {
        var balance = line.OriginalMinor;
        foreach (var award in line.Awards)
        {
            if (award.BenefitId == Guid.Empty || award.MatchedQuantityScaled < 0
                || award.ConsumedQuantityScaled < 0 || award.ConsumedQuantityScaled > award.MatchedQuantityScaled
                || award.PreBenefitMinor != balance || award.DiscountMinor < 0 || award.DiscountMinor > balance
                || award.RemainingMinor != balance - award.DiscountMinor)
                return false;
            balance = award.RemainingMinor;
        }
        return line.RemainingMinor == balance;
    }

    private static bool Unique(IEnumerable<Guid> ids)
    {
        var seen = new HashSet<Guid>();
        return ids.All(seen.Add);
    }

    private static bool SameIds(IEnumerable<Guid> left, IEnumerable<Guid> right) =>
        left.ToHashSet().SetEquals(right);
}
