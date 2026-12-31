using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure acceptance and revalidation boundary for the owning Promotion module.</summary>
public static partial class CampaignAcceptedPlanPolicy
{
    // CandidateSources versions cover all eligibility/negative partition, catalog/matrix/economic bundle inputs
    // and immutable payload. The authoritative producer must rotate versions for ANY outcome-relevant change,
    // not just new economic amounts. Stable references/versions may not contain invocation IDs or clocks.
    private static void WriteSources(CampaignCanonicalWriter w, CampaignPlanHeader h, CampaignCompositionAuthorityFacts a,
        CampaignSelectedCompositionEvidence e, ProofIndex proofs, CancellationToken token) =>
        WriteSources(w, CampaignEconomicReadWindow.FromAccepted(h), a, e, proofs, token);

    private static void WriteSources(CampaignCanonicalWriter w, CampaignEconomicReadWindow h, CampaignCompositionAuthorityFacts a,
        CampaignSelectedCompositionEvidence e, ProofIndex proofs, CancellationToken token)
    {
        Need(e.Basis is not null && e.Basis.Scope == h.Scope && e.Basis.CartId == h.CartId
            && e.Basis.CartVersion == h.CartVersion && e.Basis.EvaluatedAt == a.EvaluatedAt
            && CampaignCanonicalWriter.IsFingerprint(e.Basis.StableMaterialFingerprint));
        w.Text(e.Basis.StableMaterialFingerprint);
        w.OrderedCount(e.Basis.Money.Groups.Count);
        foreach (var group in e.Basis.Money.Groups)
        {
            token.ThrowIfCancellationRequested();
            var price = group.Key.Price;
            Need(price is not null && (price.ImmutableAuthoredAmount || !string.IsNullOrWhiteSpace(price.OwnerVersion)));
            Window(h, price.ValidFrom, price.ValidTo);
            proofs.Require(CampaignAcceptedProofKind.Price, price.PriceId.ToString("N"), version: price.OwnerVersion);
        }
        foreach (var resource in w.SortedUnique(a.Resources, x => ResourceOrder(x.Key),
            Comparer<(int, Guid, Guid, Guid?, long?, Guid?, int?)>.Default))
        {
            Required(resource.ProofReference);
            proofs.Require(CampaignAcceptedProofKind.Resource, resource.ProofReference, resource.ProofReference);
            WriteResourceKey(w, resource.Key); w.Number(resource.Scale); w.Number(resource.QuantityScaled);
            w.Text(resource.ProofReference); WriteIds(w, resource.ShipmentLineIds);
        }
        var shipping = e.Shipping;
        Need(shipping is not null && shipping.Selection is { Complete: true } selection
            && selection.CartId == h.CartId && selection.CartVersion == h.CartVersion
            && selection.SelectionRevision == a.ShippingSelectionRevision
            && shipping.SelectionProofReference == a.ShippingSelectionProofReference);
        // Pattern variable declared inside a boolean expression is deliberately not used outside it.
        var freight = shipping.Selection;
        Required(shipping.SelectionProofReference);
        proofs.Require(CampaignAcceptedProofKind.ShippingSelection, h.CartId.ToString("N"),
            shipping.SelectionProofReference, Version(freight.SelectionRevision));
        w.Number(freight.SelectionRevision); w.Text(shipping.SelectionProofReference);
        WriteIds(w, freight.NonShippablePaidLineIds ?? []);
        Need(shipping.GroupProofReferences is not null && freight.Groups is not null
            && shipping.GroupProofReferences.Count == freight.Groups.Count);
        foreach (var group in w.SortedUnique(freight.Groups, x => x.GroupId, Comparer<Guid>.Default))
        {
            var charge = group.Charge;
            Need(charge is not null && charge.GroupId == group.GroupId);
            Need(shipping.GroupProofReferences.TryGetValue(group.GroupId, out var reference));
            Required(reference);
            proofs.Require(CampaignAcceptedProofKind.ShippingGroup, group.GroupId.ToString("N"), reference,
                Version(charge.CaptureRevision));
            Window(h, charge.ValidFrom, charge.ValidUntil);
            w.Id(group.GroupId); w.Id(group.SellerId); w.Text(group.MethodCode); w.Id(group.FulfillmentOwnerId);
            w.Text(group.FulfillmentOwnerKind); WriteIds(w, group.PaidLineIds);
            w.Id(charge.FulfillmentOwnerId); w.Text(charge.FulfillmentOwnerKind); w.Text(charge.CaptureId);
            w.Number(charge.CaptureRevision); w.Text(charge.QuoteId); w.Time(charge.ValidFrom); w.Time(charge.ValidUntil);
            w.Number(charge.ChargeMinor); w.Text(reference);
        }

        foreach (var gift in w.SortedUnique(e.Gifts, x => x.Id.RevisionId, Comparer<Guid>.Default))
        {
            var key = gift.Id.RevisionId.ToString("N");
            proofs.Require(CampaignAcceptedProofKind.GiftSources, key);
            w.Id(gift.Id.RevisionId); w.Flag(gift.GrantBindingsComplete);
            Need(gift.Choices is not null && gift.Facts is not null);
            w.ChargeRows(gift.Choices.Count, 0);
            foreach (var choice in w.SortedUnique(gift.Choices.ToArray(), x => x.Key, Comparer<Guid>.Default))
            {
                var request = choice.Value;
                Need(request is not null && request.CampaignId == gift.Id.CampaignId && request.RevisionId == gift.Id.RevisionId
                    && request.TermsFingerprint == gift.TermsFingerprint && request.BenefitId == choice.Key);
                w.Id(choice.Key);
                foreach (var chosen in w.SortedUnique(request.Selections, x => x.RowId, Comparer<Guid>.Default))
                { w.Id(chosen.RowId); w.Id(chosen.EffectiveCommitmentId); w.Text(chosen.CompositionFingerprint); }
            }
            foreach (var row in w.SortedUnique(gift.Facts.Gifts ?? [], x => x.Effective.CommitmentId, Comparer<Guid>.Default))
            {
                w.Id(row.Original.CommitmentId); w.Id(row.Effective.CommitmentId); w.Id(row.Effective.SupplierPartyId);
                w.Id(row.Effective.PriceId); w.Number(row.Effective.UnitPriceMinor); w.Number(row.Effective.TotalMinor);
                w.Id(row.SupplierRequestId); w.Id(row.AgreementId); w.Text(row.AgreementFingerprint); w.Number(row.ProposalVersion);
            }
            foreach (var supply in w.SortedUnique(gift.Facts.GiftSupply ?? [], x => x.EffectiveCommitmentId, Comparer<Guid>.Default))
            {
                w.Id(supply.EffectiveCommitmentId); w.Text(supply.CompositionFingerprint);
                w.Id(supply.BundleId); w.Number(supply.BundleRevision); w.Text(supply.Blocker);
                foreach (var component in w.SortedUnique(supply.Components, x => x.Offer.OfferId, Comparer<Guid>.Default))
                {
                    var offer = component.Offer; var quantity = component.Quantity;
                    w.Id(offer.OfferId); w.Id(offer.VariantId); w.Id(offer.SellerId); w.Flag(offer.SaleCapable); w.Flag(offer.GiftEligible);
                    w.Quantity(component.UnitsPerGift, quantity.DecimalPlaces);
                    w.Flag(offer.AvailableQuantity.HasValue);
                    if (offer.AvailableQuantity is decimal available) w.Quantity(available, quantity.DecimalPlaces);
                    w.Id(quantity.UnitOfMeasureId); w.Number((int)quantity.RoundingMode); w.Flag(quantity.Step.HasValue);
                    if (quantity.Step is decimal step) w.Quantity(step, quantity.DecimalPlaces);
                    w.Text(component.FulfillmentResponsibility); w.Id(component.FulfillmentShippingTypeId);
                    w.Number(component.PhysicalWeightGrams);
                }
            }
            foreach (var binding in w.SortedUnique(gift.GrantBindings, x => (x.BenefitId, x.RowId),
                Comparer<(Guid, Guid)>.Default))
            {
                w.Id(binding.BenefitId); w.Id(binding.RowId); w.Id(binding.OriginalCommitmentId);
                w.Id(binding.EffectiveCommitmentId); w.Id(binding.SupplierPartyId);
                WriteResourceKey(w, binding.Key); w.Text(binding.ProofReference);
            }
        }
        foreach (var deferred in w.SortedUnique(e.Deferred, x => x.Id.RevisionId, Comparer<Guid>.Default))
        {
            proofs.Require(CampaignAcceptedProofKind.DeferredSources, deferred.Id.RevisionId.ToString("N"));
            w.Id(deferred.Id.RevisionId); w.Flag(deferred.GrantBindingsComplete);
            foreach (var binding in w.SortedUnique(deferred.GrantBindings, x => x.BenefitId, Comparer<Guid>.Default))
            { w.Id(binding.BenefitId); WriteResourceKey(w, binding.Key); w.Text(binding.ProofReference); }
        }
        foreach (var funding in w.SortedUnique(e.Funding, x => x.Id.RevisionId, Comparer<Guid>.Default))
        {
            Required(funding.FundingProofReference);
            proofs.Require(CampaignAcceptedProofKind.FundingSources, funding.Id.RevisionId.ToString("N"), funding.FundingProofReference);
            w.Id(funding.Id.RevisionId); w.Text(funding.FundingProofReference); WriteIds(w, funding.EligiblePartnerIds);
        }
    }

    private static string CapacityProofKey(CampaignCompositionCapacityKey key) => key.Kind switch
    {
        CampaignCompositionCapacityKind.OfferSupply => "offer:" + key.SupplierId?.ToString("N") + ":" + key.OfferId?.ToString("N"),
        CampaignCompositionCapacityKind.ClaimBucket => "claim:" + key.BucketKey,
        _ => throw new ArgumentException("promotion.capacity_kind_unsupported")
    };

    private static CampaignAcceptedLocalBucket[] WriteCapacity(CampaignCanonicalWriter w, CampaignPlanHeader h,
        CampaignCompositionCapacitySnapshot capacity, CampaignSelectedCapacityOwnerEvidence owner,
        ProofIndex proofs, CancellationToken token) =>
        WriteCapacity(w, CampaignEconomicReadWindow.FromAccepted(h), capacity, owner, proofs, token);

    private static CampaignAcceptedLocalBucket[] WriteCapacity(CampaignCanonicalWriter w, CampaignEconomicReadWindow h,
        CampaignCompositionCapacitySnapshot capacity, CampaignSelectedCapacityOwnerEvidence owner,
        ProofIndex proofs, CancellationToken token)
    {
        Need(capacity.Complete && owner.Complete);
        var entries = new Dictionary<string, CampaignCompositionCapacityEntry>(StringComparer.Ordinal);
        foreach (var row in w.SortedUnique(capacity.Entries, x => ((int)x.Key.Kind, x.Key.SupplierId, x.Key.OfferId, x.Key.BucketKey),
            Comparer<(int, Guid?, Guid?, string?)>.Create((a, b) => a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1)
                : a.Item2 != b.Item2 ? Nullable.Compare(a.Item2, b.Item2) : a.Item3 != b.Item3
                    ? Nullable.Compare(a.Item3, b.Item3) : StringComparer.Ordinal.Compare(a.Item4, b.Item4))))
        {
            var key = row.Key; Need(row.OwnerVersion.HasValue); Required(row.ProofReference);
            proofs.Require(CampaignAcceptedProofKind.Capacity, CapacityProofKey(key), row.ProofReference, Version(row.OwnerVersion.Value));
            w.Number((int)key.Kind); w.Id(key.SupplierId); w.Id(key.OfferId); w.Text(key.BucketKey); w.Number(row.Scale);
            w.Number(row.AvailableUnits); w.Number(row.BaselineDemand); w.Number(row.OwnerVersion); w.Text(row.ProofReference);
            if (key.Kind == CampaignCompositionCapacityKind.ClaimBucket)
            {
                Required(key.BucketKey); entries.Add(key.BucketKey!, row);
            }
        }
        var result = new List<CampaignAcceptedLocalBucket>();
        var initialization = new List<CampaignCapacityInitializationProof>();
        foreach (var b in w.SortedUnique(owner.Bindings, x => x.BucketKey, StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            var k = b.Identity;
            Required(b.BucketKey); Required(b.ProofReference);
            proofs.Require(CampaignAcceptedProofKind.Capacity, "claim:" + b.BucketKey, b.ProofReference, Version(b.OwnerVersion));
            Need(CampaignCapacityBucketKey.Matches(k, b.BucketKey, b.Scale));
            if (k.WindowStart.HasValue)
            {
                Window(h, k.WindowStart, b.WindowEnd);
                var calendar = b.Calendar;
                Need(calendar is not null && calendar.Scope == h.Scope && calendar.Policy == h.Policy);
                Window(h, calendar.ValidFrom, calendar.ValidUntil);
                proofs.Require(CampaignAcceptedProofKind.CapacityCalendar, "claim:" + b.BucketKey,
                    calendar.ProofReference, Version(calendar.Version));
                w.Number((int)calendar.Calendar); w.Text(calendar.Zone?.Id); w.Text(calendar.ZoneRulesVersion);
                w.Number((int?)calendar.WeekStartsOn); w.Time(calendar.CampaignStart); w.Time(calendar.CampaignEnd);
                w.Text(calendar.ProofReference); w.Number(calendar.Version); w.Time(calendar.ValidFrom); w.Time(calendar.ValidUntil);
            }
            w.Number((int)k.Kind); w.Id(k.CampaignId); w.Text(k.Currency); w.Text(k.PartyType); w.Id(k.ProviderId);
            w.Id(k.CustomerId); w.Text(k.Period); w.Time(k.WindowStart); w.Time(b.WindowEnd);
            w.Id(b.CandidateId.RevisionId); w.Number(b.CommercialRevision); w.Text(b.TermsFingerprint); w.Text(b.PayloadHash);
            w.Text(b.GateProofReference); w.Text(b.BucketKey); w.Number(b.Scale); w.Text(b.LimitMode);
            w.Number(b.EffectiveLimitUnits); w.Number(b.OwnerVersion); w.Text(b.ProofReference);
            entries.Remove(b.BucketKey, out var entry);
            Need(entry is null || entry.OwnerVersion == b.OwnerVersion && entry.Scale == b.Scale && entry.ProofReference == b.ProofReference);
            if (b.Initialization is { } init)
            {
                Need(init.Scope == h.Scope && init.Policy == h.Policy && init.CampaignId == k.CampaignId
                    && init.RevisionId == b.CandidateId.RevisionId && init.BucketKey == b.BucketKey
                    && init.DefinitionVersion > 0 && CampaignCanonicalWriter.IsFingerprint(init.DefinitionHash)
                    && init.Version > 0 && b.OwnerVersion == 1
                    && (b.LimitMode == "limited" && b.EffectiveLimitUnits is >= 0 && entry is not null && entry.AvailableUnits == b.EffectiveLimitUnits
                        || b.LimitMode == "unlimited" && !b.EffectiveLimitUnits.HasValue && entry is null));
                Required(init.Reference); Window(h, init.ValidFrom, init.ValidUntil);
                proofs.Require(CampaignAcceptedProofKind.CapacityInitialization, "claim:" + b.BucketKey, init.Reference, Version(init.Version));
                initialization.Add(init);
            }
            result.Add(new(b.BucketKey, b.Identity, b.OwnerVersion, b.LimitMode, b.EffectiveLimitUnits,
                entry?.AvailableUnits, b.Scale, b.WindowEnd, b.Initialization));
        }
        // No orphan local bucket with no semantic capacity binding. Offer supply is externally owned.
        Need(entries.Count == 0);
        // No-init plans retain their original encoding. Explicit initialization is an additional
        // canonical proof section, ordered by the already sorted unique bucket keys.
        if (initialization.Count > 0)
        {
            w.Text("capacity-initialization-v1"); w.OrderedCount(initialization.Count);
            foreach (var init in initialization)
            {
                token.ThrowIfCancellationRequested();
                w.Text(init.BucketKey); w.Id(init.CampaignId); w.Id(init.RevisionId);
                w.Number(init.DefinitionVersion); w.Text(init.DefinitionHash); w.Number(init.Version);
                w.Text(init.Reference); w.Time(init.ValidFrom); w.Time(init.ValidUntil);
            }
        }
        return result.ToArray();
    }
}
