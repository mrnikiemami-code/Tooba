using Microsoft.EntityFrameworkCore;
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
    IOfferLookupGateway offers) : IOfferBundleLookup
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
        if (bundleId == Guid.Empty || bundleRevision < 1)
        {
            return null;
        }

        var revisions = await db.Database.SqlQuery<BundleRevisionRow>($"""
            SELECT r.bundle_id AS "BundleId", r.bundle_revision AS "BundleRevision",
                   r.composition_mode AS "CompositionMode", r.seller_party_id AS "SellerPartyId",
                   r.currency AS "Currency", r.composition_fingerprint AS "CompositionFingerprint"
            FROM catalog.bundle_revisions r
            WHERE r.bundle_id = {bundleId} AND r.bundle_revision = {bundleRevision}
            """).ToListAsync(cancellationToken);
        var revision = revisions.SingleOrDefault();
        if (revision is null)
        {
            return null;
        }

        var mode = ParseMode(revision.CompositionMode);
        if (mode is null)
        {
            return null;
        }

        var componentRows = await db.Database.SqlQuery<BundleComponentRow>($"""
            SELECT c.bundle_id AS "BundleId", c.bundle_revision AS "BundleRevision",
                   c.offer_id AS "OfferId", c.quantity AS "Quantity", c.seller_party_id AS "SellerPartyId"
            FROM catalog.bundle_components c
            WHERE c.bundle_id = {bundleId} AND c.bundle_revision = {bundleRevision}
            ORDER BY c.sort_order ASC, c.offer_id ASC
            """).ToListAsync(cancellationToken);
        return Build(revision, mode.Value, componentRows);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<BundleRevisionKey, BundleDefinitionReference>> FindBundlesBatchAsync(
        IReadOnlyCollection<BundleRevisionKey> keys,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<BundleRevisionKey, BundleDefinitionReference>();
        if (keys is null || keys.Count == 0)
        {
            return result;
        }

        var wanted = keys
            .Where(k => k.BundleId != Guid.Empty && k.BundleRevision >= 1)
            .Distinct()
            .ToList();
        if (wanted.Count == 0)
        {
            return result;
        }

        var bundleIds = wanted.Select(k => k.BundleId).Distinct().ToArray();
        var revisionRows = await db.Database.SqlQuery<BundleRevisionRow>($"""
            SELECT r.bundle_id AS "BundleId", r.bundle_revision AS "BundleRevision",
                   r.composition_mode AS "CompositionMode", r.seller_party_id AS "SellerPartyId",
                   r.currency AS "Currency", r.composition_fingerprint AS "CompositionFingerprint"
            FROM catalog.bundle_revisions r
            WHERE r.bundle_id = ANY({bundleIds})
            """).ToListAsync(cancellationToken);
        var keySet = wanted.ToHashSet();
        var matched = revisionRows
            .Where(r => keySet.Contains(new BundleRevisionKey(r.BundleId, r.BundleRevision)))
            .ToList();
        if (matched.Count == 0)
        {
            return result;
        }

        var componentRows = await db.Database.SqlQuery<BundleComponentRow>($"""
            SELECT c.bundle_id AS "BundleId", c.bundle_revision AS "BundleRevision",
                   c.offer_id AS "OfferId", c.quantity AS "Quantity", c.seller_party_id AS "SellerPartyId"
            FROM catalog.bundle_components c
            WHERE c.bundle_id = ANY({bundleIds})
            ORDER BY c.sort_order ASC, c.offer_id ASC
            """).ToListAsync(cancellationToken);
        foreach (var row in matched)
        {
            var mode = ParseMode(row.CompositionMode);
            if (mode is null)
            {
                continue;
            }

            var components = componentRows
                .Where(c => c.BundleId == row.BundleId && c.BundleRevision == row.BundleRevision)
                .ToList();
            result[new BundleRevisionKey(row.BundleId, row.BundleRevision)] = Build(row, mode.Value, components);
        }

        return result;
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

    private static BundleDefinitionReference Build(
        BundleRevisionRow row,
        BundleCompositionMode mode,
        IReadOnlyList<BundleComponentRow> components) =>
        new(
            row.BundleId,
            row.BundleRevision,
            mode,
            row.SellerPartyId,
            (row.Currency ?? string.Empty).Trim().ToUpperInvariant(),
            row.CompositionFingerprint,
            components.Select(c => new BundleComponent(c.OfferId, c.Quantity, c.SellerPartyId)).ToList(),
            BundleCompositionPolicy.IsPublishable(mode),
            BundleCompositionPolicy.BlockingGateCode(mode));
}
