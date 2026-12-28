using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Catalog.Application.Bundles.Models;
using Tooba.Catalog.Infrastructure.Persistence;
using Tooba.Inventory.Contracts.Availability;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;

namespace Tooba.Catalog.Infrastructure.Adapters;

/// <summary>One persisted immutable bundle revision row.</summary>
public sealed class BundleRevisionRow
{
    /// <summary>Bundle identity.</summary>
    public Guid BundleId { get; set; }

    /// <summary>Immutable revision number.</summary>
    public long BundleRevision { get; set; }

    /// <summary>Persisted composition mode token.</summary>
    public string CompositionMode { get; set; } = string.Empty;

    /// <summary>Owning seller Party identity.</summary>
    public Guid SellerPartyId { get; set; }

    /// <summary>Currency code.</summary>
    public string Currency { get; set; } = string.Empty;

    /// <summary>Composition fingerprint.</summary>
    public string CompositionFingerprint { get; set; } = string.Empty;
}

/// <summary>One persisted bundle component row.</summary>
public sealed class BundleComponentRow
{
    /// <summary>Bundle identity.</summary>
    public Guid BundleId { get; set; }

    /// <summary>Immutable revision number.</summary>
    public long BundleRevision { get; set; }

    /// <summary>Referenced Offer identity.</summary>
    public Guid OfferId { get; set; }

    /// <summary>Required quantity.</summary>
    public decimal Quantity { get; set; }

    /// <summary>Owning seller Party identity.</summary>
    public Guid SellerPartyId { get; set; }
}

/// <summary>
/// Catalog-owned read adapter over immutable versioned bundle composition.
/// Inventory availability comes only from the canonical Inventory contract; nothing is fabricated.
/// </summary>
public sealed class CatalogBundleLookupAdapter(
    CatalogDbContext db,
    IInventoryAvailabilityGateway inventory,
    IOfferLookupGateway offers,
    IOfferGiftEligibilityLookup? capabilities = null) : IOfferBundleLookup
{
    /// <summary>Persisted mode token for fixed all-of composition.</summary>
    public const string FixedAllOfToken = "fixed_all_of";

    /// <summary>Persisted mode token for gated choose-N composition.</summary>
    public const string ChooseNToken = "choose_n";

    /// <inheritdoc />
    public async Task<BundleDefinitionReference?> FindBundleAsync(
        Guid bundleId,
        long bundleRevision,
        CancellationToken cancellationToken)
    {
        var key = new BundleRevisionKey(bundleId, bundleRevision);
        var definitions = await FindBundlesBatchAsync([key], cancellationToken);
        return definitions.GetValueOrDefault(key);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>> FindBundlesBatchAsync(
        IReadOnlyCollection<BundleRevisionKey> keys,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<BundleRevisionKey, BundleDefinitionReference>();
        if (keys is null || keys.Count == 0) return result;
        foreach (var batch in keys.Where(k => k is not null && k.BundleId != Guid.Empty && k.BundleRevision >= 1)
                     .Distinct().Chunk(20))
        {
            var bundleIds = batch.Select(k => k.BundleId).ToArray();
            var revisions = batch.Select(k => k.BundleRevision).ToArray();
            var rows = await db.Database.SqlQuery<BundleRevisionRow>($"""
                SELECT r.bundle_id, r.bundle_revision, r.composition_mode, r.seller_party_id,
                       r.currency, r.composition_fingerprint
                FROM catalog.bundle_revisions r
                JOIN unnest({bundleIds}::uuid[], {revisions}::bigint[]) AS k(bundle_id, bundle_revision)
                  ON k.bundle_id = r.bundle_id AND k.bundle_revision = r.bundle_revision
                """).ToListAsync(cancellationToken);
            var componentRows = await db.Database.SqlQuery<BundleComponentRow>($"""
                SELECT c.bundle_id, c.bundle_revision, c.offer_id, c.quantity, c.seller_party_id
                FROM catalog.bundle_components c
                JOIN unnest({bundleIds}, {revisions}) AS k(bundle_id, bundle_revision)
                  ON k.bundle_id = c.bundle_id AND k.bundle_revision = c.bundle_revision
                ORDER BY c.sort_order ASC, c.offer_id ASC
                """).ToListAsync(cancellationToken);
            var grouped = componentRows.ToLookup(c => new BundleRevisionKey(c.BundleId, c.BundleRevision));
            var wanted = batch.ToHashSet();
            foreach (var group in rows.GroupBy(r => new BundleRevisionKey(r.BundleId, r.BundleRevision)))
            {
                if (!wanted.Contains(group.Key) || group.Count() != 1) continue;
                var row = group.Single();
                if (ParseMode(row.CompositionMode) is not { } mode) continue;
                var definition = Build(row, mode, grouped[group.Key].ToList());
                if (definition is not null) result[group.Key] = definition;
            }
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<BundleRevisionKey, BundleSaleReadinessFact>> GetSaleReadinessBatchAsync(
        BundleSaleReadinessRequest request, CancellationToken cancellationToken)
    {
        var result = new Dictionary<BundleRevisionKey, BundleSaleReadinessFact>();
        if (!BundleSaleReadinessPolicy.IsValidRequest(request)) return result;
        var definitions = await FindBundlesBatchAsync(request.Keys, cancellationToken);
        var eligibleDefinitions = definitions.Values.Where(d => d.IsPublishable && d.SellerPartyId == request.SellerPartyId
            && d.Currency == request.Currency && d.Components.All(c => c.SellerPartyId == request.SellerPartyId));
        var identities = eligibleDefinitions.SelectMany(d => d.Components).Select(c => c.OfferId).Distinct().ToArray();
        var offerFacts = await ReadOwnerFactsAsync(identities, offers.FindOffersBatchAsync, cancellationToken);
        var capabilityFacts = capabilities is null
            ? new Dictionary<Guid, OfferGiftEligibilityFact>()
            : await ReadOwnerFactsAsync(identities, capabilities.GetOfferGiftEligibilityBatchAsync, cancellationToken);
        var stockFacts = await ReadOwnerFactsAsync(identities, inventory.GetAvailabilityBatchAsync, cancellationToken);
        foreach (var key in request.Keys)
        {
            result[key] = BundleSaleReadinessPolicy.Evaluate(request, key,
                definitions.GetValueOrDefault(key), offerFacts, capabilityFacts, stockFacts);
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<BundleRevisionKey, BundleSaleProof>> GetSaleProofBatchAsync(
        BundleSaleProofRequest request, CancellationToken cancellationToken)
    {
        var result = new Dictionary<BundleRevisionKey, BundleSaleProof>();
        if (request is null || request.Targets is not { Count: >= 1 and <= 60 }
            || request.Currency is not { Length: 3 } || !request.Currency.All(c => c is >= 'A' and <= 'Z')
            || !Enum.IsDefined(request.Channel) || request.Targets.Any(t => t is null || t.Key is null
                || t.Key.BundleId == Guid.Empty || t.Key.BundleRevision < 1 || t.SellerPartyId == Guid.Empty)
            || request.Targets.Select(t => t.Key).Distinct().Count() != request.Targets.Count) return result;

        var definitions = await FindBundlesBatchAsync(request.Targets.Select(t => t.Key).ToArray(), cancellationToken);
        // No data for a mismatched seller/currency; input identity does not confer access.
        var matched = request.Targets.Where(t => definitions.TryGetValue(t.Key, out var d)
            && d.SellerPartyId == t.SellerPartyId && d.Currency == request.Currency).ToArray();
        var ids = matched.Select(t => definitions[t.Key]).Where(d => d.IsPublishable
            && d.Components.All(c => c.SellerPartyId == d.SellerPartyId))
            .SelectMany(d => d.Components).Select(c => c.OfferId).Distinct().ToArray();
        var (offerFacts, capabilityFacts) = await ReadComponentProofFactsAsync(ids, cancellationToken);
        var stockFacts = await ReadOwnerFactsAsync(ids, inventory.GetAvailabilityBatchAsync, cancellationToken);

        foreach (var target in matched)
            result.Add(target.Key, BuildSaleProof(target, definitions[target.Key], request.Currency,
                request.Channel, offerFacts, capabilityFacts, stockFacts));
        return result;
    }

    private static BundleSaleProof BuildSaleProof(BundleSaleProofTarget target, BundleDefinitionReference d,
        string currency, SalesChannel channel, IReadOnlyDictionary<Guid, OfferReference> offerFacts,
        IReadOnlyDictionary<Guid, OfferGiftEligibilityFact> capabilityFacts,
        IReadOnlyDictionary<Guid, InventoryAvailability> stockFacts)
    {
        var readiness = BundleSaleReadinessPolicy.Evaluate(
            new([target.Key], target.SellerPartyId, currency, channel), target.Key,
            d, offerFacts, capabilityFacts, stockFacts);
        return new(d, readiness, d.Components.Select(c => Component(c.OfferId, target.SellerPartyId,
            channel, offerFacts, capabilityFacts, stockFacts)).ToArray());
    }

    private static BundleSaleComponentProof Component(Guid id, Guid seller, SalesChannel channel,
        IReadOnlyDictionary<Guid, OfferReference> offers, IReadOnlyDictionary<Guid, OfferGiftEligibilityFact> caps,
        IReadOnlyDictionary<Guid, InventoryAvailability> stock)
    {
        var identity = offers.GetValueOrDefault(id);
        var cap = caps.GetValueOrDefault(id);
        var available = stock.GetValueOrDefault(id);
        var authorized = identity is not null && identity.OfferId == id && identity.SellerPartyId == seller
            && identity.Channel == channel && identity.CatalogVariantId != Guid.Empty;
        return new(id, authorized ? identity : null, authorized && cap?.OfferId == id ? cap : null,
            authorized && available is not null && available.OfferId == id
                && available.CatalogVariantId == identity!.CatalogVariantId && available.Available >= 0
                ? available.Available : null);
    }

    /// <inheritdoc />
    public IBundleOwnerReadSession? OpenRewardReadSession(SalesChannel channel) =>
        Enum.IsDefined(channel) ? new RewardReadSession(this, inventory, channel) : null;

    // All maps belong to this object, never to the scoped adapter or shared cache.
    // The owner handles missing data once and evaluates the canonical readiness policy.
    private sealed class RewardReadSession(CatalogBundleLookupAdapter owner,
        IInventoryAvailabilityGateway inventory, SalesChannel channel) : IBundleOwnerReadSession
    {
        private readonly Dictionary<BundleRevisionKey, BundleDefinitionReference> definitions = new();
        private readonly HashSet<BundleRevisionKey> definitionReads = new();
        private readonly Dictionary<Guid, OfferReference> identities = new();
        private readonly Dictionary<Guid, OfferGiftEligibilityFact> capabilities = new();
        private readonly HashSet<Guid> offerReads = new();
        private readonly Dictionary<Guid, InventoryAvailability> stock = new();
        private readonly HashSet<Guid> stockReads = new();

        public async Task<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>> ReadDefinitionsAsync(
            IReadOnlyCollection<BundleRevisionKey> keys, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var missing = keys.Distinct().Where(definitionReads.Add).ToArray();
            if (missing.Length > 0)
                foreach (var pair in await owner.FindBundlesBatchAsync(missing, token))
                    if (definitionReads.Contains(pair.Key)) definitions.TryAdd(pair.Key, pair.Value);
            return keys.Distinct().Where(definitions.ContainsKey).ToDictionary(k => k, k => definitions[k]);
        }

        private async Task ReadOffersAsync(IReadOnlyCollection<Guid> keys, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var missing = keys.Distinct().Where(offerReads.Add).ToArray();
            if (missing.Length == 0) return;
            var (i, c) = await owner.ReadComponentProofFactsAsync(missing, token);
            foreach (var id in missing)
            {
                if (i.TryGetValue(id, out var identity)) identities.Add(id, identity);
                if (c.TryGetValue(id, out var capability)) capabilities.Add(id, capability);
            }
        }

        public async Task<IReadOnlyDictionary<Guid, OfferIdentityCapabilityFact>> ReadOfferFactsAsync(
            IReadOnlyCollection<Guid> ids, CancellationToken token)
        {
            await ReadOffersAsync(ids, token);
            return ids.Distinct().Where(id => identities.ContainsKey(id) && capabilities.ContainsKey(id))
                .ToDictionary(id => id, id => new OfferIdentityCapabilityFact(identities[id], capabilities[id]));
        }

        public async Task<IReadOnlyDictionary<Guid, BundleSaleComponentProof>> ReadStockedComponentsAsync(
            IReadOnlyCollection<Guid> ids, CancellationToken token)
        {
            await ReadOffersAsync(ids, token);
            var missing = ids.Distinct().Where(id => identities.ContainsKey(id) && stockReads.Add(id)).ToArray();
            if (missing.Length > 0)
                foreach (var pair in await ReadOwnerFactsAsync(missing, inventory.GetAvailabilityBatchAsync, token))
                    stock.Add(pair.Key, pair.Value);
            return ids.Distinct().Where(identities.ContainsKey).ToDictionary(id => id, id =>
                Component(id, identities[id].SellerPartyId, channel, identities, capabilities, stock));
        }

        public async Task<IReadOnlyDictionary<BundleRevisionKey, BundleSaleProof>> ReadSaleProofsAsync(
            IReadOnlyCollection<BundleRevisionKey> keys, string currency, CancellationToken token)
        {
            var result = new Dictionary<BundleRevisionKey, BundleSaleProof>();
            if (keys.Count is < 1 or > 60 || currency is not { Length: 3 }
                || !currency.All(c => c is >= 'A' and <= 'Z')
                || keys.Any(k => k is null || k.BundleId == Guid.Empty || k.BundleRevision < 1)
                || keys.Distinct().Count() != keys.Count) return result;
            var resolved = await ReadDefinitionsAsync(keys, token);
            var valid = resolved.Where(p => p.Value.Currency == currency && p.Value.SellerPartyId != Guid.Empty).ToArray();
            var componentIds = valid.Where(p => p.Value.IsPublishable
                && p.Value.Components.All(c => c.SellerPartyId == p.Value.SellerPartyId))
                .SelectMany(p => p.Value.Components.Select(c => c.OfferId)).Distinct().ToArray();
            await ReadStockedComponentsAsync(componentIds, token);
            foreach (var pair in valid)
                result.Add(pair.Key, BuildSaleProof(new(pair.Key, pair.Value.SellerPartyId), pair.Value,
                    currency, channel, identities, capabilities, stock));
            return result;
        }
    }

    private async Task<(Dictionary<Guid, OfferReference> Identities, Dictionary<Guid, OfferGiftEligibilityFact> Capabilities)>
        ReadComponentProofFactsAsync(Guid[] ids, CancellationToken token)
    {
        var identities = new Dictionary<Guid, OfferReference>();
        var facts = new Dictionary<Guid, OfferGiftEligibilityFact>();
        foreach (var chunk in ids.Chunk(200))
        {
            token.ThrowIfCancellationRequested();
            try
            {
                var combined = capabilities is null ? null : await capabilities.GetOfferFactsBatchAsync(chunk, token);
                if (combined is not null)
                {
                    foreach (var id in chunk)
                        if (combined.TryGetValue(id, out var proof))
                        { identities.Add(id, proof.Identity); facts.Add(id, proof.Capability); }
                    continue;
                }
                // Compatibility for older owners only. Authoritative empty or failed proof does not fall back.
                foreach (var pair in await ReadOwnerFactsAsync(chunk, offers.FindOffersBatchAsync, token))
                    identities.Add(pair.Key, pair.Value);
                if (capabilities is not null)
                    foreach (var pair in await ReadOwnerFactsAsync(chunk, capabilities.GetOfferGiftEligibilityBatchAsync, token))
                        facts.Add(pair.Key, pair.Value);
            }
            catch (Exception) when (!token.IsCancellationRequested) { continue; /* Unknown owner proof. */ }
        }
        return (identities, facts);
    }

    private static async Task<Dictionary<Guid, T>> ReadOwnerFactsAsync<T>(
        IReadOnlyCollection<Guid> identities,
        Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyDictionary<Guid, T>>> read,
        CancellationToken cancellationToken)
    {
        var facts = new Dictionary<Guid, T>();
        foreach (var ids in identities.Chunk(200))
        {
            try
            {
                var batch = await read(ids, cancellationToken);
                if (batch is null) continue;
                foreach (var id in ids)
                    if (batch.TryGetValue(id, out var fact))
                        facts.Add(id, fact);
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // Missing owner facts fail closed only for dependent revisions. Inventory failure
                // must not erase independently proved sale capability.
            }
        }
        return facts;
    }

    /// <inheritdoc />
    public async Task<BundleAvailabilityFact?> GetBundleAvailabilityAsync(
        Guid bundleId,
        long bundleRevision,
        CancellationToken cancellationToken)
    {
        var definition = await FindBundleAsync(bundleId, bundleRevision, cancellationToken);
        if (definition is null || !definition.IsPublishable)
        {
            return null;
        }

        var offerIds = definition.Components.Select(c => c.OfferId).Distinct().ToArray();
        IReadOnlyDictionary<Guid, InventoryAvailability> indexed;
        IReadOnlyDictionary<Guid, OfferReference> offerFacts;
        try
        {
            offerFacts = await offers.FindOffersBatchAsync(offerIds, cancellationToken)
                ?? new Dictionary<Guid, OfferReference>();
            indexed = await inventory.GetAvailabilityBatchAsync(offerIds, cancellationToken)
                ?? new Dictionary<Guid, InventoryAvailability>();
        }
        catch (Exception) when (!cancellationToken.IsCancellationRequested)
        {
            var failed = definition.Components
                .Select(c => new BundleAvailabilityComponent(c.OfferId, c.Quantity, 0m, false))
                .ToList();
            return new BundleAvailabilityFact(bundleId, bundleRevision, true, false, 0m, failed,
                OfferBundleContractReasons.SourceUnavailable);
        }

        var components = new List<BundleAvailabilityComponent>(definition.Components.Count);
        decimal? maxUnits = null;
        var allSufficient = definition.Components.Count > 0;
        foreach (var component in definition.Components)
        {
            var eligible = offerFacts.TryGetValue(component.OfferId, out var offer) && offer is not null
                && offer.Status == OfferStatus.Active && offer.SellerPartyId == component.SellerPartyId;
            var available = eligible && indexed.TryGetValue(component.OfferId, out var fact) && fact is not null
                ? fact.Available
                : 0m;
            if (available < 0m)
            {
                available = 0m;
            }

            var sufficient = component.Quantity > 0m && available >= component.Quantity;
            if (!sufficient)
            {
                allSufficient = false;
            }

            components.Add(new BundleAvailabilityComponent(
                component.OfferId, component.Quantity, available, sufficient));
            if (component.Quantity > 0m)
            {
                var units = Math.Floor(available / component.Quantity);
                maxUnits = maxUnits is null || units < maxUnits ? units : maxUnits;
            }
        }

        return new BundleAvailabilityFact(
            bundleId,
            bundleRevision,
            true,
            allSufficient,
            maxUnits ?? 0m,
            components,
            allSufficient ? null : OfferBundleContractReasons.BundleUnavailable);
    }

    /// <summary>Parses the persisted composition mode token; unknown tokens fail closed.</summary>
    public static BundleCompositionMode? ParseMode(string? token) => token switch
    {
        FixedAllOfToken => BundleCompositionMode.FixedAllOf,
        ChooseNToken => BundleCompositionMode.ChooseN,
        _ => null,
    };

    private static BundleDefinitionReference? Build(
        BundleRevisionRow row,
        BundleCompositionMode mode,
        IReadOnlyList<BundleComponentRow> components)
    {
        if (components.Any(c => c.BundleId != row.BundleId || c.BundleRevision != row.BundleRevision)) return null;
        var model = new BundleRevisionWriteModel(row.BundleId, row.BundleRevision, row.CompositionMode,
            row.SellerPartyId, row.Currency, row.CompositionFingerprint,
            components.Select(c => new BundleComponentWriteModel(c.OfferId, c.Quantity, c.SellerPartyId)).ToList());
        if (!BundleCompositionFingerprint.HasValidShape(model, row.CompositionMode, row.Currency)
            || !string.Equals(row.CompositionFingerprint, BundleCompositionFingerprint.Compute(model, row.CompositionMode, row.Currency), StringComparison.Ordinal))
            return null;
        return new BundleDefinitionReference(row.BundleId, row.BundleRevision, mode, row.SellerPartyId, row.Currency,
            row.CompositionFingerprint, components.Select(c => new BundleComponent(c.OfferId, c.Quantity, c.SellerPartyId)).ToList(),
            BundleCompositionPolicy.IsPublishable(mode), BundleCompositionPolicy.BlockingGateCode(mode));
    }
}
