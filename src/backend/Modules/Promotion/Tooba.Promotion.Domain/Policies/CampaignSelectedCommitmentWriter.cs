using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Versioned, streamed commitment digest for search ties. Commits actual grants only.
/// The accepted checkout identity is a separate owner-bound fingerprint; this is not PlanId.
/// Internal callers must supply the result of the same fresh, completed invocation.</summary>
internal static partial class CampaignSelectedCommitmentWriter
{
    internal static string Compute(CampaignSelectedCapacityPhasePreview preview,
        CampaignSelectedMerchandiseBasis basis, CampaignSelectedMerchandiseExecution execution,
        IReadOnlyList<CampaignSelectedGiftOwnerEvidence> giftEvidence,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var a = execution.Authority;
        var cost = preview.Calculation;
        var deferred = cost.Calculation;
        var shipping = deferred.ShippingPhase;
        var gift = shipping.GiftPhase;
        var merchandise = gift.Merchandise;
        using var w = new CampaignCanonicalWriter("tooba.promotion.selected-commitment", budget, token);
        w.Scope(a.Scope); w.Id(a.CartId); w.Number(a.CartVersion);
        w.Text(a.Currency.Code); w.Number(a.Currency.Scale);
        // AuthorityBaselineFingerprint and MerchandiseFingerprint bind the invocation,
        // not the durable retry identity. Neither evaluation ticks nor opaque evaluation IDs enter this digest.
        w.Text(basis.StableMaterialFingerprint);
        CampaignPlanFingerprint.WritePolicy(w, merchandise.Policy);
        w.Number(merchandise.OriginalMinor); w.Number(merchandise.RemainingMinor);
        w.Number(shipping.OriginalShippingMinor); w.Number(shipping.RemainingShippingMinor);
        w.Number(shipping.RemainingDirectPayableMinor); w.Number(cost.TotalCostMinor); w.Flag(preview.HasGrant);

        // Existing stages produce deterministic phase order after proving disjoint intra-phase scopes.
        // Do not re-sort economic steps or hash the entire paid baseline again for each alternative.
        budget.ChargeWork((long)merchandise.Steps.Count + gift.Gifts.Count + shipping.Shipping.Count + deferred.Deferred.Count);
        var money = merchandise.Steps.Where(s => s.DiscountMinor > 0 || s.QuantitySlices.Count > 0).ToArray();
        w.OrderedCount(money.Length);
        foreach (var s in money) WriteMerchandise(w, s, execution.Quantities);
        var gifts = gift.Gifts.Where(g => g.Recalculation.Calculation.Rows.Count > 0).ToArray();
        w.OrderedCount(gifts.Length);
        var supplies = IndexGiftSupplies(giftEvidence, budget, token);
        var awardedGiftBenefits = new HashSet<CampaignSelectedBenefitId>();
        foreach (var g in gifts)
        {
            awardedGiftBenefits.Add(g.Id);
            WriteGift(w, g, supplies, execution.Quantities, budget);
        }
        var shipments = shipping.Shipping.Where(s => s.Proposal.Calculation!.DiscountMinor > 0
            || s.ShipmentSlices.Count > 0).ToArray();
        w.OrderedCount(shipments.Length);
        foreach (var s in shipments) WriteShipping(w, s, execution.Quantities);
        var grants = deferred.Deferred.Where(s => s.Credit?.AwardMinor > 0 || s.Loyalty?.AwardPoints > 0
            || s.GrantSlices.Count > 0).ToArray();
        w.OrderedCount(grants.Length);
        foreach (var s in grants) WriteDeferred(w, s, execution.Quantities);
        WriteFunding(w, cost, awardedGiftBenefits, budget, token);
        WriteCapacity(w, preview, token);
        return w.Complete();
    }

    /// <summary>During the one permitted aggregate-cap replay protect the exact first-pass
    /// non-divisible obligations, not just their totals. Positive gifts are always protected,
    /// including zero-cost gifts, and never participate in the monetary allowance.</summary>
    internal static string ProtectedReplay(CampaignSelectedShippingPhasePreview preview,
        CampaignSelectedMerchandiseExecution execution, IReadOnlyList<CampaignSelectedGiftOwnerEvidence> giftEvidence,
        Func<CampaignSelectedBenefitId, bool> isProtected, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        using var w = new CampaignCanonicalWriter("tooba.promotion.protected-cap-replay", budget, token);
        var gift = preview.GiftPhase;
        budget.ChargeWork((long)gift.Merchandise.Steps.Count + gift.Gifts.Count + preview.Shipping.Count);
        var money = gift.Merchandise.Steps.Where(s => isProtected(s.Id) && (s.DiscountMinor > 0 || s.QuantitySlices.Count > 0)).ToArray();
        w.OrderedCount(money.Length);
        foreach (var step in money) WriteMerchandise(w, step, execution.Quantities);
        var actualGifts = gift.Gifts.Where(g => g.Recalculation.Calculation.Rows.Count > 0).ToArray();
        w.OrderedCount(actualGifts.Length);
        if (actualGifts.Length > 0)
        {
            var supplies = IndexGiftSupplies(giftEvidence, budget, token);
            foreach (var step in actualGifts)
            {
                w.Flag(step.Recalculation.ReusesMonetaryTierApplication);
                WriteGift(w, step, supplies, execution.Quantities, budget);
            }
        }
        var shipments = preview.Shipping.Where(s => isProtected(s.Id) &&
            (s.Proposal.Calculation!.DiscountMinor > 0 || s.ShipmentSlices.Count > 0)).ToArray();
        w.OrderedCount(shipments.Length);
        foreach (var step in shipments) WriteShipping(w, step, execution.Quantities);
        return w.Complete();
    }

    private static Dictionary<(CampaignCompositionCandidateId, Guid), CampaignRewardGiftSupply> IndexGiftSupplies(
        IReadOnlyList<CampaignSelectedGiftOwnerEvidence> giftEvidence, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        // Index once, never scan all candidate/commitment supply rows per component.
        budget.ChargeWork(giftEvidence.Count);
        var supplies = new Dictionary<(CampaignCompositionCandidateId, Guid), CampaignRewardGiftSupply>();
        foreach (var evidence in giftEvidence)
        {
            token.ThrowIfCancellationRequested();
            var rows = evidence.Facts.GiftSupply ?? [];
            budget.ChargeWork(rows.Count);
            budget.ChargePayload(48L * rows.Count);
            foreach (var row in rows)
                if (!supplies.TryAdd((evidence.Id, row.EffectiveCommitmentId), row)) CampaignCanonicalWriter.Invalid();
        }
        return supplies;
    }

    private static void WriteId(CampaignCanonicalWriter w, CampaignSelectedBenefitId id)
    {
        w.Id(id.CandidateId.CampaignId); w.Id(id.CandidateId.RevisionId); w.Id(id.BenefitId);
    }

    private static void WriteBundle(CampaignCanonicalWriter w, ScopedBundleKey? bundle)
    {
        w.Id(bundle?.BundleId); w.Number(bundle?.BundleRevision);
    }

    private static void WriteSlices(CampaignCanonicalWriter w, IReadOnlyList<CampaignSelectedQuantitySlice> slices,
        CampaignSelectedQuantityFence quantities)
    {
        foreach (var s in w.SortedUnique(slices,
            x => ((int)x.Key.Kind, x.Key.SellerId, x.Key.SubjectId, x.Key.BundleId, x.Key.BundleRevision,
                x.Key.ComponentOfferId, (int?)x.Key.Dimension, x.OffsetScaled),
            Comparer<(int, Guid, Guid, Guid?, long?, Guid?, int?, long)>.Default))
        {
            var k = s.Key;
            w.Number((int)k.Kind); w.Id(k.SellerId); w.Id(k.SubjectId); w.Id(k.BundleId);
            w.Number(k.BundleRevision); w.Id(k.ComponentOfferId); w.Number((int?)k.Dimension);
            var proof = quantities.FindResource(k);
            if (proof is null || proof.Scale != s.Scale || s.OffsetScaled < 0 || s.QuantityScaled <= 0
                || s.OffsetScaled > proof.QuantityScaled - s.QuantityScaled) CampaignCanonicalWriter.Invalid();
            w.Number(s.Scale); w.Number(s.OffsetScaled); w.Number(s.QuantityScaled);
            w.Number(proof.QuantityScaled); w.Text(proof.ProofReference);
        }
    }

    private static void WriteMerchandise(CampaignCanonicalWriter w, CampaignSelectedMerchandiseStep s, CampaignSelectedQuantityFence quantities)
    {
        WriteId(w, s.Id); w.Number((int)s.Family); w.Number(s.DiscountMinor);
        // Zero-award/no-consumption lines are only read scope, not commitments. Baseline binds them.
        w.ChargeRows(s.Lines.Count, 0);
        var actual = s.Lines.Where(l => l.DiscountMinor > 0 || l.ConsumedQuantityScaled > 0).ToArray();
        foreach (var l in w.SortedUnique(actual, x => x.LineId, Comparer<Guid>.Default))
        {
            w.Id(l.LineId); w.Id(l.SellerId); w.Id(l.PriceId); w.Id(l.OfferId); w.Id(l.ProductId); WriteBundle(w, l.Bundle);
            w.Number(l.QuantityPrecision); w.Number(l.MatchedQuantityScaled); w.Number(l.ConsumedQuantityScaled);
            w.Number(l.OriginalBaseMinor); w.Number(l.PreBenefitMinor); w.Number(l.DiscountMinor); w.Number(l.RemainingMinor);
        }
        WriteSlices(w, s.QuantitySlices, quantities);
        // Distinct target/component commitments must differ even at the same line/amount.
        var set = s.SetPrice?.Calculation;
        w.Flag(set is not null);
        if (set is not null)
            foreach (var g in w.SortedUnique(set.Groups, x => (x.TargetId, x.SellerId, x.PriceId, x.OfferId,
                x.Bundle?.BundleId, x.Bundle?.BundleRevision), Comparer<(Guid, Guid, Guid, Guid?, Guid?, long?)>.Default))
            {
                w.Id(g.TargetId); w.Id(g.SellerId); w.Id(g.PriceId); w.Id(g.OfferId); WriteBundle(w, g.Bundle);
                var q = g.Selection;
                w.Number(q.QuantityPrecision); w.Number(q.StepScaled); w.Number(q.ConsumedQuantityScaled);
                w.Number(q.BaseUnitMinor); w.Number(q.SpecialUnitMinor);
            }
        var pack = s.EconomicBundle?.Calculation;
        w.Flag(pack is not null);
        if (pack is not null)
        {
            WriteBundle(w, pack.Key); w.Id(pack.SellerId); w.Text(pack.CompositionFingerprint);
            w.Number(pack.SelectedCompleteUnits); w.Number(pack.SpecialPriceMinor); w.Number(pack.SpecialTotalMinor);
            foreach (var c in w.SortedUnique(pack.Components, x => (x.OfferId, x.PriceId), Comparer<(Guid, Guid)>.Default))
            {
                w.Id(c.OfferId); w.Id(c.PriceId); w.Number(c.QuantityPrecision); w.Number(c.RequiredQuantityScaled);
                w.Number(c.ConsumedQuantityScaled); w.Number(c.DiscountMinor);
            }
        }
        var tier = s.Tier?.Calculation;
        w.Flag(tier is not null);
        if (tier is not null)
            foreach (var row in w.SortedUnique(tier.ComponentLines, x => (x.TierId, x.ComponentId, x.LineId),
                Comparer<(Guid, Guid, Guid)>.Default))
            { w.Id(row.TierId); w.Id(row.ComponentId); w.Id(row.LineId); w.Number(row.Minor); }
    }

    private static void WriteGift(CampaignCanonicalWriter w, CampaignSelectedGiftStep step,
        IReadOnlyDictionary<(CampaignCompositionCandidateId, Guid), CampaignRewardGiftSupply> supplies, CampaignSelectedQuantityFence quantities,
        ICampaignCompositionWorkBudget budget)
    {
        WriteId(w, step.Id);
        var calc = step.Recalculation.Calculation;
        w.Number(calc.ProposedCostMinor);
        foreach (var row in w.SortedUnique(calc.Rows, x => x.RowId, Comparer<Guid>.Default))
        {
            w.Id(row.RowId); w.Id(row.TierId); w.Id(row.OriginalCommitmentId); w.Id(row.EffectiveCommitmentId);
            w.Id(row.SupplierRequestId); w.Id(row.AgreementId); w.Text(row.AgreementFingerprint); w.Number(row.ProposalVersion);
            w.Id(row.SupplierPartyId); w.Id(row.PlanId); w.Text(row.Authority); w.Text(row.RowKind);
            w.Id(row.ReferenceOfferId); w.Id(row.BundleId); w.Number(row.BundleRevision); w.Text(row.CompositionFingerprint);
            w.Id(row.PriceId);
            int precision = row.RowKind == "bundle" ? 0 : row.Components[0].QuantityPolicy.DecimalPlaces;
            w.Quantity(row.FrozenQuantity, precision); w.Quantity(row.ProposedQuantity, precision);
            w.Number(row.FrozenUnitMinor); w.Number(row.FrozenTotalMinor); w.Number(row.ProposedCostMinor);
            if (!supplies.TryGetValue((step.Id.CandidateId, row.EffectiveCommitmentId), out var supply)
                || supply.Components.Count != row.Components.Count || supply.CompositionFingerprint != row.CompositionFingerprint)
                CampaignCanonicalWriter.Invalid();
            budget.ChargeWork(supply.Components.Count);
            var source = supply.Components.ToDictionary(c => c.Offer.OfferId);
            foreach (var c in w.SortedUnique(row.Components, x => x.OfferId, Comparer<Guid>.Default))
            {
                if (!source.TryGetValue(c.OfferId, out var owner) || owner.Offer.VariantId != c.VariantId
                    || owner.Offer.SellerId != c.SupplierPartyId || owner.Quantity != c.QuantityPolicy
                    || owner.UnitsPerGift != c.UnitsPerGift) CampaignCanonicalWriter.Invalid();
                var q = c.QuantityPolicy;
                w.Id(c.OfferId); w.Id(c.VariantId); w.Id(c.SupplierPartyId); w.Id(q.UnitOfMeasureId);
                w.Quantity(c.UnitsPerGift, q.DecimalPlaces); w.Quantity(c.ProposedQuantity, q.DecimalPlaces);
                w.Flag(q.Step.HasValue);
                if (q.Step is decimal increment) w.Quantity(increment, q.DecimalPlaces);
                w.Number((int)q.RoundingMode);
                w.Text(owner.FulfillmentResponsibility); w.Id(owner.FulfillmentShippingTypeId); w.Number(owner.PhysicalWeightGrams);
            }
            w.OrderedCount(row.Shares.Count);
            foreach (var s in row.Shares)
            {
                w.Id(s.ShareId); w.Id(s.AllocationId); w.Number(s.AllocationOrder); w.Text(s.PartyType);
                w.Id(s.PartyId); w.Number(s.ShareBps); w.Number(s.FrozenMinor); w.Number(s.ProposedMinor);
            }
        }
        WriteSlices(w, step.PaidSlices, quantities); WriteSlices(w, step.GrantSlices, quantities);
    }

    private static void WriteShipping(CampaignCanonicalWriter w, CampaignSelectedShippingStep step, CampaignSelectedQuantityFence quantities)
    {
        WriteId(w, step.Id);
        var calc = step.Proposal.Calculation!;
        w.Number(calc.DiscountMinor);
        w.ChargeRows(calc.Groups.Count, 0);
        var positive = calc.Groups.Where(g => g.DiscountMinor > 0).ToArray();
        foreach (var g in w.SortedUnique(positive, x => x.Charge.GroupId, Comparer<Guid>.Default))
        {
            var c = g.Charge;
            w.Id(c.GroupId); w.Id(c.SellerId); w.Number(c.SelectionRevision); w.Text(c.MethodCode);
            w.Id(c.FulfillmentOwnerId); w.Text(c.FulfillmentOwnerKind); w.Text(c.CaptureId); w.Number(c.CaptureRevision);
            w.Text(c.QuoteId); w.Time(c.ValidFrom); w.Time(c.ValidUntil); w.Number(c.ChargeMinor); w.Number(g.DiscountMinor);
            foreach (var line in w.SortedUnique(g.PaidLineIds, x => x, Comparer<Guid>.Default)) w.Id(line);
        }
        WriteSlices(w, step.ShipmentSlices, quantities);
    }

    private static void WriteDeferred(CampaignCanonicalWriter w, CampaignSelectedDeferredStep s, CampaignSelectedQuantityFence quantities)
    {
        WriteId(w, s.Id);
        w.Number(s.Net.BaseMinor); w.Number(s.Net.DirectDiscountMinor); w.Number(s.Net.NetMinor);
        foreach (var l in w.SortedUnique(s.Net.Lines, x => x.LineId, Comparer<Guid>.Default))
        { w.Id(l.LineId); w.Id(l.SellerId); w.Id(l.PriceId); w.Number(l.BaseMinor); w.Number(l.DirectDiscountMinor); w.Number(l.NetMinor); }
        w.Flag(s.Credit is not null);
        if (s.Credit is { } c)
        {
            w.Number(c.AwardMinor); w.Text(c.Demand.ExpiryKind); w.Number(c.Demand.ExpiryDays);
        }
        w.Flag(s.Loyalty is not null);
        if (s.Loyalty is { } loyalty)
        { w.Number(loyalty.AwardPoints); w.Number(loyalty.CompletedIncrements); w.Number(loyalty.PointsCap); w.Number((int)loyalty.FundingStatus); }
        WriteSlices(w, s.GrantSlices, quantities);
    }
}
