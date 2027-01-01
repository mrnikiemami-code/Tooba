using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Inventory.Contracts.Checkout;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;
using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Application.ReservationCycle.Contracts;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Contracts.Checkout.V2;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Original native reference facts for H2 and initial owner hold policy. No current price.</summary>
internal sealed record OrderPromotionPreparedLine(Guid OrderLineId, Guid ReferenceVariantId,
    EffectiveQuantityPolicy QuantityPolicy, Guid? CategoryId);

internal sealed record OrderPromotionStockPreparation(int SchemaVersion, DateTimeOffset PreparedAt,
    PromotionCheckoutStockRequest Stock, ReservationCyclePolicySnapshot CyclePolicy,
    IReadOnlyList<OrderPromotionPreparedLine> Lines);

/// <summary>Actual batch owner projection of the accepted H0/H1 physical vector, used only
/// when primary original preparation is proven absent. No re-evaluation/discount/capacity
/// reserve, no new price; recovery uses the durable exact original request.</summary>
internal sealed class OrderPromotionStockPreparationProducer(IOfferGiftEligibilityLookup offers,
    IOfferBundleLookup bundles, ICatalogCheckoutLookup catalog, IReservationCyclePolicyResolver cycles)
{
    private sealed record Part(Guid? ComponentId, Guid OfferId, Guid VariantId, decimal Quantity,
        Guid? ExistingReservation, PromotionClaimGiftComponent? FrozenGift);
    private sealed record Parent(Guid OrderLineId, Guid? CartLineId, Guid? GiftRowId, Guid Seller,
        Guid ReferenceOffer, Guid Variant, decimal Quantity, int Scale, Guid? BundleId,
        long? BundleRevision, string? Composition, IReadOnlyList<Part> Parts);

    internal async Task<OrderPromotionStockPreparation?> PrepareAsync(OriginalOrderPromotionCheckoutCapture original,
        OrderPromotionReserveAuthority? authority, OrderPromotionReserveReceipt? reserve, PromotionClaimAllocationsSnapshot? h1,
        DateTimeOffset now, int rowBudget, CancellationToken token)
    {
        var map = OrderPromotionCheckoutMaterializationIdentity.Create(original, authority, reserve, h1, now, rowBudget);
        if (map is null) return null;
        try
        {
            var capture = original.Envelope.Capture;
            var binding = original.Envelope.Binding;
            var paid = capture.PaidLines.ToDictionary(x => x.CartLineId);
            var giftAwards = (h1?.Awards ?? []).Where(x => x.Gift is not null).ToDictionary(x => x.AwardOrdinal);
            var bundleEvidence = new Dictionary<Guid, PromotionClaimEconomicBundleAllocation>();
            var remaining = rowBudget;
            foreach (var award in h1?.Awards ?? [])
            {
                if (award.PaidLines.Count > remaining) return null;
                remaining -= award.PaidLines.Count;
                foreach (var detail in award.PaidLines)
                {
                    if (!paid.TryGetValue(detail.LineId, out var line)
                        || detail.OfferId is { } offer && offer != line.OfferId) return null;
                    if (detail.Bundle is not { } bundle) continue;
                    // An economic award over ordinary direct lines is NOT an extra stock pool.
                    // Only a paid line explicitly bound to a physical bundle and exact original
                    // composition can expand to components. Unknown standalone reference denies.
                    if (award.EconomicBundle is not { } economic || economic.Bundle != bundle
                        || economic.SellerId != line.SellerPartyId || string.IsNullOrWhiteSpace(economic.CompositionFingerprint))
                        return null;
                    if (bundleEvidence.TryGetValue(detail.LineId, out var prior)
                        && (prior.Bundle != economic.Bundle || prior.CompositionFingerprint != economic.CompositionFingerprint))
                        return null;
                    bundleEvidence[detail.LineId] = economic;
                }
            }
            var keys = bundleEvidence.Values.Select(x => new BundleRevisionKey(x.Bundle.BundleId, x.Bundle.BundleRevision))
                .Distinct().ToArray();
            var definitions = keys.Length == 0
                ? new Dictionary<BundleRevisionKey, BundleDefinitionReference>()
                : await bundles.FindBundlesBatchAsync(keys, token);
            var offerIds = new HashSet<Guid>(paid.Values.Select(x => x.OfferId));
            foreach (var def in definitions.Values)
                foreach (var part in def.Components)
                {
                    if (--remaining < 0) return null;
                    offerIds.Add(part.OfferId);
                }
            foreach (var gift in giftAwards.Values.Select(x => x.Gift!))
            {
                if (gift.Components.Count > remaining) return null;
                remaining -= gift.Components.Count;
                offerIds.Add(gift.ReferenceOfferId);
                foreach (var part in gift.Components) offerIds.Add(part.OfferId);
            }
            if (offerIds.Count > rowBudget) return null;
            var identities = await offers.GetOfferFactsBatchAsync(offerIds.ToArray(), token);
            if (identities is null || identities.Count != offerIds.Count) return null;
            OfferReference? Identity(Guid id, Guid seller) =>
                identities.TryGetValue(id, out var value) && value.Identity.OfferId == id
                && value.Identity.SellerPartyId == seller && value.Identity.CatalogVariantId != Guid.Empty
                && value.Identity.Status == OfferStatus.Active && value.Identity.Channel == capture.Channel
                && value.Capability.Exists && value.Capability.OfferId == id ? value.Identity : null;
            var parents = new List<Parent>();
            foreach (var destination in map.PaidLines)
            {
                var source = paid[destination.CartLineId];
                var reference = Identity(source.OfferId, source.SellerPartyId);
                if (reference is null || reference.CatalogVariantId != source.CatalogVariantId) return null;
                if (!bundleEvidence.TryGetValue(source.CartLineId, out var economic))
                {
                    if (!identities[source.OfferId].Capability.SaleCapable) return null;
                    parents.Add(new(destination.OrderLineId, source.CartLineId, null, source.SellerPartyId,
                        source.OfferId, source.CatalogVariantId, source.Quantity, source.QuantityPrecision,
                        null, null, null, [new(null, source.OfferId, source.CatalogVariantId, source.Quantity,
                            source.ExistingReservationId, null)]));
                    continue;
                }
                var key = new BundleRevisionKey(economic.Bundle.BundleId, economic.Bundle.BundleRevision);
                if (source.ExistingReservationId.HasValue || decimal.Truncate(source.Quantity) != source.Quantity
                    || !definitions.TryGetValue(key, out var definition) || definition.BundleId != key.BundleId
                    || definition.BundleRevision != key.BundleRevision || definition.CompositionMode != BundleCompositionMode.FixedAllOf
                    || !definition.IsPublishable || definition.SellerPartyId != source.SellerPartyId
                    || definition.Currency != binding.Currency || definition.CompositionFingerprint != economic.CompositionFingerprint
                    || definition.Components.Count == 0 || definition.Components.Count > rowBudget) return null;
                var components = new List<Part>();
                var seen = new HashSet<Guid>();
                foreach (var part in definition.Components)
                {
                    var actual = Identity(part.OfferId, source.SellerPartyId);
                    if (actual is null || !seen.Add(part.OfferId) || part.SellerPartyId != source.SellerPartyId
                        || part.Quantity <= 0 || !identities[part.OfferId].Capability.SaleCapable) return null;
                    components.Add(new(part.OfferId, part.OfferId, actual.CatalogVariantId,
                        checked(part.Quantity * source.Quantity), null, null));
                }
                parents.Add(new(destination.OrderLineId, source.CartLineId, null, source.SellerPartyId, source.OfferId,
                    source.CatalogVariantId, source.Quantity, source.QuantityPrecision, key.BundleId, key.BundleRevision,
                    definition.CompositionFingerprint, components));
            }
            foreach (var destination in map.Gifts)
            {
                var gift = giftAwards[destination.AwardOrdinal].Gift!;
                var reference = Identity(gift.ReferenceOfferId, gift.SupplierPartyId);
                if (reference is null || gift.QuantityScale is < 0 or > 6 || gift.Components.Count == 0
                    || (gift.Bundle is null && (gift.Components.Count != 1 || gift.Components[0].OfferId != gift.ReferenceOfferId)))
                    return null;
                var parts = new List<Part>();
                var seen = new HashSet<Guid>();
                foreach (var part in gift.Components)
                {
                    var actual = Identity(part.OfferId, gift.SupplierPartyId);
                    if (actual is null || !seen.Add(part.OfferId) || actual.CatalogVariantId != part.VariantId
                        || part.SupplierPartyId != gift.SupplierPartyId
                        || !identities[part.OfferId].Capability.GiftCapable || !identities[part.OfferId].Capability.EligibleForGift)
                        return null;
                    parts.Add(new(gift.Bundle is null ? null : part.OfferId, part.OfferId, part.VariantId,
                        Native(part.GrantedQuantityScaled, part.QuantityScale), null, part));
                }
                parents.Add(new(destination.OrderLineId, null, gift.RowId, gift.SupplierPartyId, gift.ReferenceOfferId,
                    reference.CatalogVariantId, Native(gift.GrantedQuantityScaled, gift.QuantityScale), gift.QuantityScale,
                    gift.Bundle?.BundleId, gift.Bundle?.BundleRevision, gift.CompositionFingerprint, parts));
            }
            if (parents.Count == 0 || parents.Count > rowBudget || parents.Sum(x => (long)x.Parts.Count) > rowBudget) return null;
            var variantIds = parents.Select(x => x.Variant).Concat(parents.SelectMany(x => x.Parts.Select(p => p.VariantId)))
                .Distinct().ToArray();
            var policies = await catalog.GetEffectiveQuantityPoliciesForVariantIdsAsync(variantIds, token);
            var categories = await catalog.GetPrimaryCategoryIdsByVariantIdsAsync(parents.Select(x => x.Variant).Distinct().ToArray(), token);
            var lines = new List<PromotionCheckoutStockLine>(parents.Count);
            var referenceFacts = new List<OrderPromotionPreparedLine>(parents.Count);
            foreach (var parent in parents)
            {
                if (!policies.TryGetValue(parent.Variant, out var referencePolicy) || referencePolicy.DecimalPlaces != parent.Scale
                    || !ValidQuantity(parent.Quantity, referencePolicy) || !categories.TryGetValue(parent.Variant, out var category)) return null;
                var components = new List<PromotionCheckoutStockComponent>();
                foreach (var part in parent.Parts)
                {
                    if (!policies.TryGetValue(part.VariantId, out var native) || !ValidQuantity(part.Quantity, native)) return null;
                    if (part.FrozenGift is { } gift && (native.UnitOfMeasureId != gift.UnitOfMeasureId
                        || native.DecimalPlaces != gift.QuantityScale || native.Step != (gift.StepScaled is { } step
                            ? Native(step, gift.QuantityScale) : (decimal?)null) || native.RoundingMode.ToString() != gift.RoundingMode)) return null;
                    components.Add(new(part.ComponentId, part.OfferId, part.VariantId, native.UnitOfMeasureId,
                        native.DecimalPlaces, native.Step, native.RoundingMode, part.Quantity, part.ExistingReservation));
                }
                lines.Add(new(parent.OrderLineId, parent.CartLineId, parent.GiftRowId, parent.Seller, parent.ReferenceOffer,
                    parent.Quantity, parent.BundleId, parent.BundleRevision, parent.Composition, components.ToArray()));
                referenceFacts.Add(new(parent.OrderLineId, parent.Variant, referencePolicy, category));
            }
            var policy = await cycles.ResolveAsync(parents.Select(p => new ReservationCyclePolicyLine(
                p.ReferenceOffer, categories[p.Variant])).ToArray(), token);
            if (policy.InitialHoldMinutes <= 0 || policy.RetryHoldMinutes <= 0 || policy.MaxCycles <= 0
                || string.IsNullOrWhiteSpace(policy.Source)) return null;
            var scope = h1?.ScopeFingerprint ?? AcceptedPromotionIntentMaterialCodec.ScopeIdentity(binding.Scope);
            if (scope is null) return null;
            var stock = new PromotionCheckoutStockRequest(binding.Key.OperationId, binding.Key.CheckoutId, binding.Key.CartId,
                binding.CartVersion, binding.ActorUserId, scope, original.Fingerprint, h1?.SnapshotFingerprint,
                now.AddMinutes(policy.InitialHoldMinutes), lines.OrderBy(x => x.OrderLineId).ToArray());
            return new(1, now, stock, policy, referenceFacts.OrderBy(x => x.OrderLineId).ToArray());
        }
        catch (Exception e) when (e is ArgumentException or OverflowException or KeyNotFoundException or InvalidOperationException)
        { return null; }
    }

    private static decimal Native(long scaled, int scale)
    {
        if (scaled <= 0 || scale is < 0 or > 6) throw new ArgumentException("Invalid original native quantity.");
        decimal factor = 1; for (var i = 0; i < scale; i++) factor *= 10;
        return scaled / factor;
    }

    private static bool ValidQuantity(decimal quantity, EffectiveQuantityPolicy policy) =>
        policy.UnitOfMeasureId != Guid.Empty && policy.DecimalPlaces is >= 0 and <= 6
        && quantity > 0 && quantity < 1_000_000_000_000m
        && decimal.Round(quantity, policy.DecimalPlaces) == quantity && Enum.IsDefined(policy.RoundingMode)
        && (policy.Step is null || policy.Step > 0 && quantity % policy.Step.Value == 0);
}
