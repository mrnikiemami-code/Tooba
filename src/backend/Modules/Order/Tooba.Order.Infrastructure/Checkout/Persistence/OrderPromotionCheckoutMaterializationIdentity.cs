using System.Security.Cryptography;
using System.Text;
using Tooba.Order.Application.Checkout.Contracts;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Stable actual destination identities for the future Order owner transaction. These are
/// not persisted orders, stock receipts or payment permissions. Source shipping group identity is
/// retained by the existing Order shipping materializer.</summary>
internal sealed record OrderPromotionMaterializationLine(Guid CartLineId, Guid OrderLineId,
    Guid SellerOrderId, Guid SellerPartyId);
internal sealed record OrderPromotionMaterializationGift(int AwardOrdinal, Guid BenefitId, Guid GiftRowId,
    Guid EffectiveCommitmentId, Guid OrderLineId, Guid SellerOrderId, Guid SupplierPartyId);
internal sealed record OrderPromotionMaterializationGroup(Guid SourceGroupId, Guid OrderShippingGroupId,
    Guid SellerOrderId, Guid SellerPartyId, IReadOnlyList<Guid> OrderLineIds);
internal sealed record OrderPromotionCheckoutMaterializationMap(Guid CheckoutId, string OriginalCaptureFingerprint,
    OrderHistoricalClaimBinding? Claim, IReadOnlyDictionary<Guid, Guid> SellerOrderIds,
    IReadOnlyList<OrderPromotionMaterializationLine> PaidLines, IReadOnlyList<OrderPromotionMaterializationGift> Gifts,
    IReadOnlyList<OrderPromotionMaterializationGroup> ShippingGroups)
{
    public override string ToString() => nameof(OrderPromotionCheckoutMaterializationMap);
}

/// <summary>
/// S16 source-only H0/H1 reconciliation and deterministic destination IDs. The caller must obtain
/// H0 and S14 authority/receipt from the actual Order primary and H1 from the authorized Promotion
/// primary reader; this helper does not establish that authority. Exact original quote allocation
/// is compared, never a new price, current benefit, distribution, tax, hold or checkout creation.
/// </summary>
internal static class OrderPromotionCheckoutMaterializationIdentity
{
    internal static OrderPromotionCheckoutMaterializationMap? Create(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionReserveAuthority? authority, OrderPromotionReserveReceipt? reserve,
        PromotionClaimAllocationsSnapshot? h1, DateTimeOffset now, int rowBudget)
    {
        if (original?.Envelope is not { Binding: not null, Capture: not null } envelope
            || envelope.SchemaVersion != OrderPromotionCheckoutCaptureCodec.SchemaVersion
            || !Hex(original.Fingerprint) || rowBudget <= 0) return null;
        var binding = envelope.Binding;
        var capture = envelope.Capture;
        var key = binding.Key;
        if (key is null || key.CheckoutId == Guid.Empty || capture.Identity is not { } identity
            || capture.SchemaVersion != envelope.SchemaVersion || capture.IsNoEligible != binding.IsNoEligible
            || binding.ActorUserId != capture.ActorUserId || binding.CartVersion != identity.CartVersion
            || key.CartId != identity.CartId || binding.PayableFingerprint != capture.Payable.Fingerprint
            || binding.QuoteValidUntil != identity.ValidUntil || now < envelope.CapturedAt || now >= binding.QuoteValidUntil
            || capture.CartExpiresAt is { } expiry && now >= expiry
            || capture.PaidLines.Count == 0 || !OrderPromotionOriginalProposalIntegrity.Matches(capture))
            return null;
        try
        {
            var remaining = rowBudget;
            if (!Charge(capture.PaidLines.Count, ref remaining) || !Charge(capture.ShippingGroups.Count, ref remaining)) return null;
            var sellerIds = new Dictionary<Guid, Guid>();
            var lines = new Dictionary<Guid, OrderPromotionMaterializationLine>(capture.PaidLines.Count);
            var destinations = new HashSet<Guid> { key.CheckoutId };
            Guid Seller(Guid seller)
            {
                if (seller == Guid.Empty) return Guid.Empty;
                if (sellerIds.TryGetValue(seller, out var existing)) return existing;
                var id = StableId(key.CheckoutId, "seller", seller.ToString("N"));
                if (!destinations.Add(id)) return Guid.Empty;
                sellerIds.Add(seller, id);
                return id;
            }
            foreach (var line in capture.PaidLines)
            {
                var seller = Seller(line.SellerPartyId);
                var id = StableId(key.CheckoutId, "paid-line", line.CartLineId.ToString("N"));
                if (seller == Guid.Empty || line.CartLineId == Guid.Empty || !destinations.Add(id)
                    || !lines.TryAdd(line.CartLineId, new(line.CartLineId, id, seller, line.SellerPartyId))) return null;
            }
            var groups = new List<OrderPromotionMaterializationGroup>(capture.ShippingGroups.Count);
            foreach (var group in capture.ShippingGroups)
            {
                var plan = group.Plan;
                if (!sellerIds.TryGetValue(plan.SellerPartyId, out var seller) || plan.ShippingGroupId == Guid.Empty
                    || !destinations.Add(plan.ShippingGroupId) || plan.AcceptedEvidence is null
                    || plan.AcceptedEvidence.CarrierQuote is { } carrier && now >= carrier.FreshUntilUtc
                    || !Charge(plan.CartLineIds.Count, ref remaining)) return null;
                var members = new List<Guid>(plan.CartLineIds.Count);
                foreach (var source in plan.CartLineIds)
                {
                    if (!lines.TryGetValue(source, out var line) || line.SellerOrderId != seller) return null;
                    members.Add(line.OrderLineId);
                }
                groups.Add(new(plan.ShippingGroupId, plan.ShippingGroupId, seller, plan.SellerPartyId, members.ToArray()));
            }
            var gifts = new List<OrderPromotionMaterializationGift>();
            OrderHistoricalClaimBinding? claim = null;
            if (binding.IsNoEligible)
            {
                if (authority is not null || reserve is not null || h1 is not null) return null;
            }
            else
            {
                if (authority is null || reserve is null || h1 is null || capture.OriginalProposal is not { } proposal
                    || proposal.DeferredAwards.Count != 0 || !ExactClaim(binding, proposal, authority, reserve, h1, now)
                    || !Charge(h1.Awards.Count, ref remaining)) return null;
                var expectedPaid = new Dictionary<Guid, Queue<PromotionQuoteLineAward>>();
                foreach (var line in proposal.Lines)
                {
                    if (!Charge(line.Awards.Count, ref remaining)) return null;
                    expectedPaid.Add(line.LineId, new(line.Awards.Where(a => a.DiscountMinor > 0 || a.ConsumedQuantityScaled > 0)));
                }
                var expectedGroups = new Dictionary<(Guid Group, Guid Benefit), long>();
                var sourceGroups = proposal.ShippingGroups.ToDictionary(g => g.GroupId);
                var paidSources = proposal.Lines.ToDictionary(l => l.LineId);
                var plans = capture.ShippingGroups.ToDictionary(g => g.Plan.ShippingGroupId);
                foreach (var group in proposal.ShippingGroups)
                {
                    if (!Charge(group.Awards.Count, ref remaining)) return null;
                    foreach (var award in group.Awards)
                        if (award.DiscountMinor > 0)
                        {
                            var k = (group.GroupId, award.BenefitId);
                            expectedGroups[k] = checked(expectedGroups.GetValueOrDefault(k) + award.DiscountMinor);
                        }
                }
                if (!Charge(proposal.Gifts.Count, ref remaining)) return null;
                var expectedGifts = proposal.Gifts.ToDictionary(g => (g.Selection.BenefitId, g.Selection.RowId, g.Selection.EffectiveCommitmentId));
                int priorOrdinal = -1;
                foreach (var award in h1.Awards)
                {
                    if (award is null || award.AwardOrdinal <= priorOrdinal || award.BenefitId == Guid.Empty
                        || award.AmountMinor < 0 || !Hex(award.AwardSnapshotHash) || award.PaidLines is null
                        || award.ShipmentGroups is null || award.Portions is null
                        || !Charge(award.PaidLines.Count, ref remaining) || !Charge(award.ShipmentGroups.Count, ref remaining)
                        || !Charge(award.Portions.Count, ref remaining)) return null;
                    priorOrdinal = award.AwardOrdinal;
                    long total = 0;
                    switch (award.Dimension)
                    {
                        case PromotionClaimAllocationDimension.Merchandise:
                            if (award.Gift is not null || award.ShipmentGroups.Count != 0) return null;
                            foreach (var detail in award.PaidLines)
                            {
                                if (!paidSources.TryGetValue(detail.LineId, out var source)
                                    || !expectedPaid.TryGetValue(detail.LineId, out var queue)
                                    || !queue.TryDequeue(out var expected) || expected.BenefitId != award.BenefitId
                                    || detail.SellerId != source.SellerId || detail.PriceId != source.PriceId
                                    || detail.QuantityScale != source.QuantityPrecision || detail.OriginalBaseMinor != source.OriginalMinor
                                    || detail.PreBenefitMinor != expected.PreBenefitMinor || detail.RemainingMinor != expected.RemainingMinor
                                    || detail.DiscountMinor != expected.DiscountMinor || detail.MatchedQuantityScaled != expected.MatchedQuantityScaled
                                    || detail.ConsumedQuantityScaled != expected.ConsumedQuantityScaled) return null;
                                total = checked(total + detail.DiscountMinor);
                            }
                            break;
                        case PromotionClaimAllocationDimension.Shipping:
                            if (award.Gift is not null || award.PaidLines.Count != 0) return null;
                            foreach (var detail in award.ShipmentGroups)
                            {
                                if (!sourceGroups.TryGetValue(detail.GroupId, out var source)
                                    || !expectedGroups.TryGetValue((detail.GroupId, award.BenefitId), out var left)
                                    || detail.DiscountMinor <= 0 || detail.DiscountMinor > left
                                    || detail.SellerId != source.SellerId || detail.SelectionRevision != source.SelectionRevision
                                    || detail.MethodCode != plans[detail.GroupId].Plan.MethodCode || detail.ChargeMinor != source.OriginalMinor
                                    || !Charge(detail.PaidLineIds.Count, ref remaining) || !SameMembers(detail.PaidLineIds, source.PaidLineIds))
                                    return null;
                                var k = (detail.GroupId, award.BenefitId);
                                expectedGroups[k] = left - detail.DiscountMinor;
                                total = checked(total + detail.DiscountMinor);
                            }
                            break;
                        case PromotionClaimAllocationDimension.GiftCost:
                            if (award.Gift is not { } gift || award.PaidLines.Count != 0 || award.ShipmentGroups.Count != 0
                                || !expectedGifts.Remove((award.BenefitId, gift.RowId, gift.EffectiveCommitmentId), out var proposed)
                                || gift.ReferenceOfferId != proposed.ReferenceOfferId || gift.QuantityScale != proposed.QuantityPrecision
                                || gift.GrantedQuantityScaled != ExactScaled(proposed.Quantity, proposed.QuantityPrecision)
                                || gift.Bundle?.BundleId != proposed.BundleId || gift.Bundle?.BundleRevision != proposed.BundleRevision
                                || gift.CompositionFingerprint != proposed.Selection.CompositionFingerprint
                                || gift.EconomicCostMinor != award.AmountMinor || gift.SupplierPartyId == Guid.Empty
                                || award.Portions.Any(p => p.SellerId != gift.SupplierPartyId || p.GiftRowId != gift.RowId)
                                || !Charge(gift.Components.Count, ref remaining) || gift.Components.Count == 0) return null;
                            // B's H1 typed gift projection proves the physical supplier and original
                            // gift cost attribution are the same seller. Never derive a different seller
                            // from the funded share or the paid qualifying line.
                            var giftSeller = Seller(gift.SupplierPartyId);
                            var giftId = StableId(key.CheckoutId, "gift-line", $"{award.BenefitId:N}/{gift.RowId:N}/{gift.EffectiveCommitmentId:N}");
                            if (giftSeller == Guid.Empty || !destinations.Add(giftId)) return null;
                            gifts.Add(new(award.AwardOrdinal, award.BenefitId, gift.RowId, gift.EffectiveCommitmentId,
                                giftId, giftSeller, gift.SupplierPartyId));
                            total = gift.EconomicCostMinor;
                            break;
                        default: return null;
                    }
                    if (total != award.AmountMinor) return null;
                }
                if (expectedPaid.Values.Any(q => q.Count != 0) || expectedGroups.Values.Any(amount => amount != 0)
                    || expectedGifts.Count != 0) return null;
                claim = new(key.ClaimId, key.IntentId, key.OperationId, reserve.ClaimVersion!.Value,
                    authority.AcceptedPlanFingerprint, h1.SnapshotFingerprint, proposal.CampaignId, proposal.RevisionId, proposal.TermsFingerprint);
            }
            return new(key.CheckoutId, original.Fingerprint, claim, sellerIds, lines.Values.OrderBy(l => l.CartLineId).ToArray(),
                gifts.OrderBy(g => g.AwardOrdinal).ToArray(), groups.OrderBy(g => g.SourceGroupId).ToArray());
        }
        catch (OverflowException) { return null; }
    }

    private static bool ExactClaim(OrderPromotionCheckoutAcceptanceBinding binding, PromotionQuoteProposal proposal,
        OrderPromotionReserveAuthority authority, OrderPromotionReserveReceipt reserve, PromotionClaimAllocationsSnapshot h1,
        DateTimeOffset now)
    {
        var key = binding.Key;
        var id = proposal.Identity;
        return authority.OperationId == key.OperationId && authority.IntentId == key.IntentId && authority.ClaimId == key.ClaimId
            && authority.CheckoutId == key.CheckoutId && authority.CartId == key.CartId && authority.CartVersion == binding.CartVersion
            // ReplayOnly is the S14 RESERVE permission, not authority to create a new reservation.
            // Actual creation still requires the current primary Reserved intent and explicit new-materialization command.
            && authority.ActorUserId == binding.ActorUserId && authority.CustomerId != Guid.Empty
            && authority.PolicyVersion == id.PolicyVersion && Hex(authority.AcceptedPlanFingerprint)
            && authority.Material is { } material && material.Scope == binding.Scope && material.AcceptanceReference == binding.AcceptanceReference
            && material.PolicyFingerprint == id.PolicyFingerprint && material.Generation == id.Generation
            && material.Currency == binding.Currency && material.CurrencyScale == binding.CurrencyScale
            && material.ValidFrom <= now && now < material.ValidUntil && material.ValidUntil <= binding.QuoteValidUntil
            && material.Selections is { } selected && selected.Payment == binding.Selections.Payment
            && selected.ShippingSelectionRevision == binding.Selections.ShippingSelectionRevision
            && selected.ProtectedCouponReference == binding.Selections.ProtectedCouponReference
            && selected.Gifts.Count == binding.Selections.Gifts.Count && selected.Gifts.ToHashSet().SetEquals(binding.Selections.Gifts)
            && reserve.OperationId == key.OperationId && reserve.ClaimId == key.ClaimId && reserve.CheckoutId == key.CheckoutId
            && reserve.ClaimVersion is > 0 && reserve.ExpiresAt is { } expires && now < expires
            && reserve.EventId is { } eventId && eventId != Guid.Empty && reserve.RejectionCode is null
            && h1.SchemaVersion == 1 && Hex(h1.ScopeFingerprint) && Hex(h1.SnapshotFingerprint)
            && h1.CartId == key.CartId && h1.CartVersion == binding.CartVersion && h1.OrderIntentId == key.IntentId
            && h1.AcceptedPlanFingerprint == authority.AcceptedPlanFingerprint && h1.PolicyVersion == id.PolicyVersion
            && h1.PolicyFingerprint == id.PolicyFingerprint && h1.Generation == id.Generation
            && h1.Currency == binding.Currency && h1.CurrencyScale == binding.CurrencyScale
            && h1.Revision is { } revision && revision.CampaignId == proposal.CampaignId
            && revision.RevisionId == proposal.RevisionId && revision.CommercialRevision == proposal.CommercialRevision
            && revision.TermsFingerprint == proposal.TermsFingerprint && h1.Awards is not null
            && h1.OriginalReserveReceipt is { } receipt && receipt.OperationId == key.OperationId
            && receipt.ClaimId == key.ClaimId && receipt.EventId == eventId && receipt.RejectionCode is null
            && receipt.Claim is { } claim && claim.ClaimId == key.ClaimId && claim.CheckoutId == key.CheckoutId
            && claim.Version == reserve.ClaimVersion && claim.ExpiresAt == expires && claim.Status == PromotionClaimStatus.Reserved
            && h1.CurrentClaim == claim;
    }

    private static Guid StableId(Guid checkout, string purpose, string subject)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"tooba.order.v2.materialization.v1/{checkout:N}/{purpose}/{subject}"));
        var bytes = hash[..16];
        bytes[7] = (byte)((bytes[7] & 0x0f) | 0x80);
        bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
        return new Guid(bytes);
    }

    private static long ExactScaled(decimal quantity, int scale)
    {
        if (scale is < 0 or > 6) return -1;
        for (int i = 0; i < scale; i++) quantity *= 10m;
        return quantity == decimal.Truncate(quantity) ? checked((long)quantity) : -1;
    }
    private static bool SameMembers(IReadOnlyList<Guid> left, IReadOnlyList<Guid> right) =>
        left.Count == right.Count && left.ToHashSet().Count == left.Count
        && right.ToHashSet().Count == right.Count && left.ToHashSet().SetEquals(right);
    private static bool Charge(int count, ref int remaining)
    { if (count < 0 || count > remaining) return false; remaining -= count; return true; }
    private static bool Hex(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
}
