using Tooba.Catalog.Application.Bundles.Models;
using Tooba.Inventory.Contracts.Availability;
using Tooba.Offer.Contracts.Dtos;

namespace Tooba.Catalog.Infrastructure.Adapters;

/// <summary>Evaluates sale readiness of one verified immutable Catalog definition using only owner read facts.</summary>
public static class BundleSaleReadinessPolicy
{
    /// <summary>Rejects ambiguous, unbounded or unscoped requests before any owner query.</summary>
    public static bool IsValidRequest(BundleSaleReadinessRequest? request) =>
        request is not null && request.SellerPartyId != Guid.Empty
        && request.Currency is { Length: 3 } && request.Currency.All(c => c is >= 'A' and <= 'Z')
        && Enum.IsDefined(request.Channel)
        && request.Keys is { Count: >= 1 and <= 60 }
        && request.Keys.All(k => k is not null && k.BundleId != Guid.Empty && k.BundleRevision >= 1)
        && request.Keys.Distinct().Count() == request.Keys.Count;

    /// <summary>All components must independently prove active sale capability, exact owner/channel and stock identity.</summary>
    public static BundleSaleReadinessFact Evaluate(
        BundleSaleReadinessRequest request, BundleRevisionKey key, BundleDefinitionReference? definition,
        IReadOnlyDictionary<Guid, OfferReference> offers,
        IReadOnlyDictionary<Guid, OfferGiftEligibilityFact> capabilities,
        IReadOnlyDictionary<Guid, InventoryAvailability> stock)
    {
        BundleSaleReadinessFact Block(string reason, bool saleCapable = false, string? fingerprint = null) =>
            new(key, saleCapable, false, 0m, fingerprint, reason);

        if (!IsValidRequest(request) || !request.Keys.Contains(key)
            || definition is null || key.BundleId != definition.BundleId || key.BundleRevision != definition.BundleRevision
            || request.SellerPartyId != definition.SellerPartyId || request.Currency != definition.Currency)
            return Block(OfferBundleContractReasons.BundleNotFound);
        if (!definition.IsPublishable || definition.CompositionMode != BundleCompositionMode.FixedAllOf || definition.GateCode is not null)
            return Block(OfferBundleContractReasons.CompositionGated);
        if (string.IsNullOrWhiteSpace(definition.CompositionFingerprint) || definition.Components is not { Count: >= 1 and <= BundleCompositionFingerprint.MaximumComponents }
            || definition.Components.Any(c => c is null || c.OfferId == Guid.Empty || c.SellerPartyId != request.SellerPartyId
                || !BundleCompositionFingerprint.IsValidQuantity(c.Quantity))
            || definition.Components.Select(c => c.OfferId).Distinct().Count() != definition.Components.Count)
            return Block(OfferBundleContractReasons.BundleUnavailable);
        foreach (var component in definition.Components)
        {
            if (!offers.TryGetValue(component.OfferId, out var offer) || offer is null
                || offer.OfferId != component.OfferId || offer.CatalogVariantId == Guid.Empty
                || !capabilities.TryGetValue(component.OfferId, out var capability) || capability is null
                || capability.OfferId != component.OfferId)
                return Block(OfferBundleContractReasons.SourceUnavailable, fingerprint: definition.CompositionFingerprint);
            if (offer.SellerPartyId != component.SellerPartyId || offer.Channel != request.Channel
                || offer.Status != OfferStatus.Active || !capability.Exists || !capability.SaleCapable)
                return Block(OfferBundleContractReasons.BundleUnavailable, fingerprint: definition.CompositionFingerprint);
        }

        decimal? maximum = null;
        foreach (var component in definition.Components)
        {
            if (!stock.TryGetValue(component.OfferId, out var fact) || fact is null
                || fact.OfferId != component.OfferId || fact.CatalogVariantId != offers[component.OfferId].CatalogVariantId
                || fact.Available < 0m)
                return Block(OfferBundleContractReasons.SourceUnavailable, true, definition.CompositionFingerprint);
            decimal units;
            // Remove the exact fractional remainder before division to avoid rounding a pack up.
            try { units = (fact.Available - fact.Available % component.Quantity) / component.Quantity; }
            catch (OverflowException) { return Block(OfferBundleContractReasons.SourceUnavailable, true, definition.CompositionFingerprint); }
            maximum = maximum is null || units < maximum ? units : maximum;
        }
        var complete = maximum ?? 0m;
        return new BundleSaleReadinessFact(key, true, complete >= 1m, complete, definition.CompositionFingerprint,
            complete >= 1m ? null : OfferBundleContractReasons.BundleUnavailable);
    }
}
