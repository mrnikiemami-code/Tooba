using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Freeze and join the actual S15 proposal to the H0 material. The public payable hash
/// remains unchanged: proposal facts are bound by its existing material fingerprint and original
/// H0 digest. This does not verify a Promotion signature, re-evaluate, allocate, or authorize.</summary>
internal static class OrderPromotionOriginalProposalIntegrity
{
    internal static PromotionQuoteProposal? Freeze(PromotionQuoteProposal? proposal) => proposal is null ? null :
        proposal with
        {
            Lines = proposal.Lines.Select(l => l with { Awards = l.Awards.ToArray() }).ToArray(),
            ShippingGroups = proposal.ShippingGroups.Select(g => g with
            { PaidLineIds = g.PaidLineIds.ToArray(), Awards = g.Awards.ToArray() }).ToArray(),
            NonShippablePaidLineIds = proposal.NonShippablePaidLineIds.ToArray(),
            Gifts = proposal.Gifts.ToArray(),
            DeferredAwards = proposal.DeferredAwards.ToArray()
        };

    internal static bool Matches(StorefrontPromotionAcceptanceQuoteCapture capture)
    {
        if (capture.IsNoEligible)
            return capture.OriginalProposal is null && capture.GiftSelections.Count == 0;
        if (capture.OriginalProposal is not { } proposal || proposal.Identity != capture.Identity
            || proposal.CampaignId == Guid.Empty || proposal.RevisionId == Guid.Empty
            || proposal.CommercialRevision <= 0 || string.IsNullOrWhiteSpace(proposal.TermsFingerprint)
            || proposal.Lines is null || proposal.ShippingGroups is null || proposal.NonShippablePaidLineIds is null
            || proposal.Gifts is null || proposal.DeferredAwards is null
            || proposal.Lines.Count != capture.PaidLines.Count
            || proposal.ShippingGroups.Count != capture.ShippingGroups.Count
            || !SameMembers(proposal.NonShippablePaidLineIds, capture.NonShippablePaidLineIds))
            return false;
        try
        {
            var paid = new Dictionary<Guid, StorefrontPromotionCapturedPaidLine>(capture.PaidLines.Count);
            foreach (var line in capture.PaidLines)
                if (line is null || !paid.TryAdd(line.CartLineId, line)) return false;
            var groups = new Dictionary<Guid, StorefrontPromotionCapturedShippingGroup>(capture.ShippingGroups.Count);
            foreach (var group in capture.ShippingGroups)
                if (group?.Plan is null || !groups.TryAdd(group.Plan.ShippingGroupId, group)) return false;

            long gross = 0, net = 0, shipGross = 0, shipNet = 0;
            foreach (var line in proposal.Lines)
            {
                if (line is null || !paid.Remove(line.LineId, out var source) || line.SellerId != source.SellerPartyId
                    || line.PriceId != source.PriceId || line.Quantity != source.Quantity
                    || line.QuantityPrecision != source.QuantityPrecision || line.OriginalMinor != source.OriginalMinor
                    || line.RemainingMinor != source.NetMinor || line.Awards is null) return false;
                var balance = line.OriginalMinor;
                foreach (var award in line.Awards)
                {
                    if (award is null || award.BenefitId == Guid.Empty || award.MatchedQuantityScaled < 0
                        || award.ConsumedQuantityScaled < 0 || award.ConsumedQuantityScaled > award.MatchedQuantityScaled
                        || award.PreBenefitMinor != balance || award.DiscountMinor < 0 || award.DiscountMinor > balance
                        || award.RemainingMinor != balance - award.DiscountMinor) return false;
                    balance = award.RemainingMinor;
                }
                if (balance != line.RemainingMinor) return false;
                gross = checked(gross + line.OriginalMinor);
                net = checked(net + line.RemainingMinor);
            }
            foreach (var group in proposal.ShippingGroups)
            {
                if (group is null || !groups.Remove(group.GroupId, out var source)
                    || group.SellerId != source.Plan.SellerPartyId || group.SelectionRevision != capture.Identity.ShippingSelectionRevision
                    || group.OriginalMinor != source.OriginalMinor || group.RemainingMinor != source.NetMinor
                    || group.PaidLineIds is null || !SameMembers(group.PaidLineIds, source.Plan.CartLineIds)
                    || group.Awards is null) return false;
                long discount = 0;
                foreach (var award in group.Awards)
                {
                    if (award is null || award.BenefitId == Guid.Empty || award.DiscountMinor < 0) return false;
                    discount = checked(discount + award.DiscountMinor);
                }
                if (discount != group.OriginalMinor - group.RemainingMinor) return false;
                shipGross = checked(shipGross + group.OriginalMinor);
                shipNet = checked(shipNet + group.RemainingMinor);
            }
            var giftSelections = new HashSet<CheckoutGiftSelection>();
            var giftRows = new HashSet<(Guid Benefit, Guid Row)>();
            foreach (var gift in proposal.Gifts)
            {
                if (gift?.Selection is not { } selection || selection.CampaignId != proposal.CampaignId
                    || selection.RevisionId != proposal.RevisionId || selection.TermsFingerprint != proposal.TermsFingerprint
                    || selection.BenefitId == Guid.Empty || selection.RowId == Guid.Empty
                    || selection.EffectiveCommitmentId == Guid.Empty || !giftSelections.Add(selection)
                    || !giftRows.Add((selection.BenefitId, selection.RowId)) || gift.ReferenceOfferId == Guid.Empty
                    || gift.Quantity <= 0 || gift.QuantityPrecision is < 0 or > 6
                    || (gift.BundleId is null) != (gift.BundleRevision is null)
                    || gift.BundleId == Guid.Empty || gift.BundleRevision is <= 0) return false;
            }
            // Explicit choices may be a subset of grants (e.g. automatic gifts); retain every grant and
            // its original reference Offer, quantity and fixed bundle revision for H1 reconciliation.
            if (capture.GiftSelections.Any(x => !giftSelections.Contains(x))) return false;
            foreach (var award in proposal.DeferredAwards)
                if (award is null || award.BenefitId == Guid.Empty || award.CreditMinor < 0 || award.LoyaltyPoints < 0
                    || (award.CreditMinor is null) == (award.LoyaltyPoints is null)) return false;
            return paid.Count == 0 && groups.Count == 0 && gross == proposal.MerchandiseOriginalMinor
                && net == proposal.MerchandiseNetMinor && shipGross == proposal.ShippingOriginalMinor
                && shipNet == proposal.ShippingNetMinor;
        }
        catch (OverflowException) { return false; }
    }

    private static bool SameMembers(IReadOnlyList<Guid> left, IReadOnlyList<Guid> right) =>
        left.Count == right.Count && left.ToHashSet().Count == left.Count
        && right.ToHashSet().Count == right.Count && left.ToHashSet().SetEquals(right);
}
