using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

internal static partial class PromotionClaimAllocationDetailReader
{
    private static PromotionClaimAwardAllocation Gift(PromotionClaimAllocationEnvelope e,
        PromotionClaimAllocationRow row, bool first, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var d = e.Detail; var g = d.GetProperty("row");
        var giftId = Id(g, "rowId"); var tier = MaybeId(g, "tierId");
        var original = Id(g, "originalCommitmentId"); var effective = Id(g, "effectiveCommitmentId");
        var supplier = Id(g, "supplierPartyId"); var plan = Id(g, "planId");
        var request = MaybeId(g, "supplierRequestId"); var agreement = MaybeId(g, "agreementId");
        var agreementHash = MaybeText(g, "agreementFingerprint"); var proposal = MaybeInt(g, "proposalVersion");
        var kind = Text(g, "rowKind"); var reference = Id(g, "referenceOfferId"); var price = Id(g, "priceId");
        var bundle = Bundle(MaybeId(g, "bundleId"), MaybeLong(g, "bundleRevision"));
        var composition = MaybeText(g, "compositionFingerprint");
        var granted = g.GetProperty("proposedQuantity").GetDecimal();
        var frozen = g.GetProperty("frozenQuantity").GetDecimal();
        var unit = Minor(g, "frozenUnitMinor"); var total = Minor(g, "frozenTotalMinor");
        var cost = Minor(g, "proposedCostMinor");
        Need(e.GiftRowId == giftId && e.CommitmentId == effective && row.CommitmentId == effective
            && plan == e.FundingPlanId && cost == e.AmountMinor && Minor(g, "customerChargeMinor") == 0
            && row.LineId is null && row.ComponentId is null && row.ShipmentGroupId is null
            && row.OriginalMinor is null && row.RemainingMinor is null
            && (kind switch { "offer" => bundle is null && composition is null,
                "bundle" => bundle is not null && composition is not null && CampaignCanonicalWriter.IsFingerprint(composition), _ => false })
            && (agreement.HasValue ? request.HasValue && agreement == effective && original != effective && proposal is > 0
                && agreementHash is not null && CampaignCanonicalWriter.IsFingerprint(agreementHash)
                : original == effective && proposal is null && agreementHash is null));

        var fulfillment = new Dictionary<Guid, JsonElement>();
        foreach (var f in Items(d.GetProperty("fulfillment"), budget, token))
        {
            Need(Id(f, "effectiveCommitmentId") == effective && fulfillment.TryAdd(Id(f, "offerId"), f));
        }
        var components = new List<PromotionClaimGiftComponent>();
        var seen = new HashSet<Guid>();
        (string Responsibility, Guid ShippingType)? fulfillmentKind = null;
        foreach (var c in Items(g.GetProperty("components"), budget, token))
        {
            var offer = Id(c, "offerId"); var variant = Id(c, "variantId");
            var owner = Id(c, "supplierPartyId"); var qp = c.GetProperty("quantityPolicy");
            var precision = Scale(qp, "decimalPlaces");
            var units = c.GetProperty("unitsPerGift").GetDecimal();
            var quantity = c.GetProperty("proposedQuantity").GetDecimal();
            var rounding = (QuantityRoundingMode)Integer(qp, "roundingMode");
            Need(seen.Add(offer) && owner == supplier && Enum.IsDefined(rounding)
                && quantity == checked(granted * units) && (bundle is not null || offer == reference && units == 1m));
            var unitsScaled = Exact(units, precision); var quantityScaled = Exact(quantity, precision);
            Need(unitsScaled > 0 && quantityScaled > 0);
            long? step = qp.GetProperty("step").ValueKind == JsonValueKind.Null
                ? null : Exact(qp.GetProperty("step").GetDecimal(), precision);
            Need(step is null || step > 0 && quantityScaled % step.Value == 0
                && (bundle is null || unitsScaled % step.Value == 0));
            Need(fulfillment.Remove(offer, out var f) && Id(f, "variantId") == variant && Id(f, "supplierId") == owner);
            var responsibility = MaybeText(f, "responsibility"); var shippingType = MaybeId(f, "shippingTypeId");
            var weight = MaybeLong(f, "weightGrams");
            // The accepted physical gift source requires one known fulfillment mode
            // and shipping type for the complete commitment. Do not infer absent facts.
            Need(responsibility is "Seller" or "Platform" && shippingType.HasValue && weight is > 0);
            fulfillmentKind ??= (responsibility!, shippingType!.Value);
            Need(fulfillmentKind is { } ownerKind && ownerKind.Responsibility == responsibility
                && ownerKind.ShippingType == shippingType);
            components.Add(new(offer, variant, owner, Id(qp, "unitOfMeasureId"), precision, unitsScaled, quantityScaled,
                step, rounding.ToString(), responsibility, shippingType, weight));
        }
        Need(fulfillment.Count == 0 && (kind == "offer" ? components.Count == 1 : components.Count > 0 && seen.Contains(reference)));
        int scale = kind == "bundle" ? 0 : components[0].QuantityScale;
        var grantedScaled = Exact(granted, scale); var frozenScaled = Exact(frozen, scale);
        Need(grantedScaled > 0 && frozenScaled > 0 && row.QuantityScale == scale && row.QuantityScaled == grantedScaled);

        // Gift obligations preserve the original frozen share identities as well as
        // the positive actual funding rows; zero shares create no new liability.
        budget.ChargeWork(e.FundingShares.Count + e.FundingRounding.Count + e.Portions.Count);
        var actual = e.FundingShares.ToDictionary(x => x.FrozenShareId!.Value);
        var roundingByAllocation = e.FundingRounding.ToDictionary(x => x.AllocationId);
        var shareIds = new HashSet<Guid>(); var allocations = new HashSet<Guid>();
        long frozenSum = 0; long proposedSum = 0;
        foreach (var s in Items(g.GetProperty("shares"), budget, token))
        {
            var id = Id(s, "shareId"); var allocation = Id(s, "allocationId");
            var order = Integer(s, "allocationOrder"); var role = Text(s, "partyType");
            var party = MaybeId(s, "partyId"); var bps = Integer(s, "shareBps");
            var frozenMinor = Minor(s, "frozenMinor"); var proposedMinor = Minor(s, "proposedMinor");
            Need(shareIds.Add(id) && allocations.Add(allocation) && order >= 0
                && roundingByAllocation.TryGetValue(allocation, out var round) && round.ShareBps == bps
                && round.AmountMinor == proposedMinor
                && (role switch { "platform" => party is null, "seller" => party is null || party == supplier,
                    "partner" => party.HasValue, _ => false }));
            frozenSum = checked(frozenSum + frozenMinor); proposedSum = checked(proposedSum + proposedMinor);
            if (proposedMinor > 0)
                Need(actual.Remove(id, out var a) && a.AllocationId == allocation && a.AllocationOrder == order
                    && a.PartyType == role && a.ProviderPartyId == (role == "seller" ? supplier : party) && a.AttributedSellerId == supplier
                    && a.AmountMinor == proposedMinor && a.PlanId == plan && a.GiftRowId == giftId && a.EffectiveCommitmentId == effective);
        }
        Need(actual.Count == 0 && allocations.SetEquals(roundingByAllocation.Keys)
            && frozenSum == total && proposedSum == cost);
        Need(e.Portions.All(p => p.SellerId == supplier && p.GiftRowId == giftId && p.TierId == tier
            && p.LineId is null && p.PriceId is null && p.ComponentId is null && p.ShipmentGroupId is null));
        Need(e.Portions.Count(p => p.AmountMinor > 0) == (cost > 0 ? 1 : 0));
        Need(d.GetProperty("includesBenefitSlices").GetBoolean() == first);
        var paid = Slices(d.GetProperty("paidSlices"), "gift-paid", budget, token);
        var grant = Slices(d.GetProperty("grantSlices"), "gift-grant", budget, token);
        Need(first ? grant.Count > 0 : paid.Count == 0 && grant.Count == 0);
        var output = new PromotionClaimGiftAllocation(giftId, tier, original, effective, supplier,
            request, agreement, agreementHash, proposal, plan, Text(g, "authority"), reference, price, bundle, composition,
            grantedScaled, frozenScaled, scale, unit, total, cost, components.AsReadOnly());
        return Make(e, gift: output, slices: Array.AsReadOnly(paid.Concat(grant).ToArray()));
    }

    private static long Exact(decimal value, int scale)
    {
        Need(CampaignQuantity.TryToScaled(value, scale, out var scaled));
        return scaled;
    }
}
