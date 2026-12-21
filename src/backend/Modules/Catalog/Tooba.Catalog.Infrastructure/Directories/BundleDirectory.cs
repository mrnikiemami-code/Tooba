using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Application;
using Tooba.Catalog.Application.Bundles.Models;
using Tooba.Catalog.Application.Bundles.Ports;
using Tooba.Catalog.Contracts.Errors;
using Tooba.Catalog.Infrastructure.Adapters;
using Tooba.Catalog.Infrastructure.Persistence;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;

namespace Tooba.Catalog.Infrastructure.Directories;

/// <summary>
/// Catalog persistence for immutable versioned bundle composition. Components are validated
/// against authoritative Offer identities; Inventory totals stay in the Inventory module.
/// </summary>
public sealed class BundleDirectory : IBundleDirectory
{
    private const int MaxComponents = 200;

    private readonly CatalogDbContext _db;
    private readonly ICatalogUseCaseGuard _guard;
    private readonly IOfferLookupGateway _offers;
    private readonly IOfferBundleLookup _bundleLookup;

    /// <summary>Creates the directory.</summary>
    public BundleDirectory(
        CatalogDbContext db,
        ICatalogUseCaseGuard guard,
        IOfferLookupGateway offers,
        IOfferBundleLookup bundleLookup)
    {
        _db = db;
        _guard = guard;
        _offers = offers;
        _bundleLookup = bundleLookup;
    }

    /// <inheritdoc />
    public async Task<Result<BundleRevisionView>> CreateRevisionAsync(
        BundleRevisionWriteModel model,
        CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);

        if (model.BundleId == Guid.Empty
            || model.BundleRevision < 1
            || model.SellerPartyId == Guid.Empty
            || model.Components is null
            || model.Components.Count == 0
            || model.Components.Count > MaxComponents)
        {
            return Invalid<BundleRevisionView>();
        }

        var token = NormalizeModeToken(model.CompositionMode);
        if (token is null)
        {
            return Invalid<BundleRevisionView>();
        }

        var currency = (model.Currency ?? string.Empty).Trim().ToUpperInvariant();
        if (currency.Length != 3 || !currency.All(char.IsLetter))
        {
            return Invalid<BundleRevisionView>();
        }

        var seenOffers = new HashSet<Guid>();
        foreach (var component in model.Components)
        {
            if (component.OfferId == Guid.Empty
                || component.SellerPartyId == Guid.Empty
                || component.Quantity <= 0m
                || !seenOffers.Add(component.OfferId))
            {
                return Invalid<BundleRevisionView>();
            }
        }

        var offerIds = model.Components.Select(c => c.OfferId).ToArray();
        var offerRefs = await _offers.FindOffersBatchAsync(offerIds, cancellationToken);
        foreach (var component in model.Components)
        {
            if (!offerRefs.TryGetValue(component.OfferId, out var offer)
                || offer is null
                || offer.Status != OfferStatus.Active
                || offer.SellerPartyId != component.SellerPartyId)
            {
                return Result.Failure<BundleRevisionView>(
                    new SemanticError(CatalogErrorCodes.ReferenceRequestInvalid));
            }
        }

        var existing = await _db.Database.SqlQuery<BundleRevisionRow>($"""
            SELECT r.bundle_id AS "BundleId", r.bundle_revision AS "BundleRevision",
                   r.composition_mode AS "CompositionMode", r.seller_party_id AS "SellerPartyId",
                   r.currency AS "Currency", r.composition_fingerprint AS "CompositionFingerprint"
            FROM catalog.bundle_revisions r
            WHERE r.bundle_id = {model.BundleId} AND r.bundle_revision = {model.BundleRevision}
            """).ToListAsync(cancellationToken);
        if (existing.Count > 0)
        {
            return Result.Failure<BundleRevisionView>(
                new SemanticError(CatalogErrorCodes.CategoryConcurrencyConflict));
        }

        var fingerprint = string.IsNullOrWhiteSpace(model.CompositionFingerprint)
            ? ComputeFingerprint(model, token, currency)
            : model.CompositionFingerprint.Trim();
        var now = DateTimeOffset.UtcNow;

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _db.Database.ExecuteSqlAsync($"""
            INSERT INTO catalog.bundle_revisions
                (bundle_id, bundle_revision, composition_mode, seller_party_id, currency, composition_fingerprint, created_at)
            VALUES
                ({model.BundleId}, {model.BundleRevision}, {token}, {model.SellerPartyId}, {currency}, {fingerprint}, {now})
            """, cancellationToken);
        for (var index = 0; index < model.Components.Count; index++)
        {
            var component = model.Components[index];
            var componentId = ComponentId(model.BundleId, model.BundleRevision, component.OfferId);
            await _db.Database.ExecuteSqlAsync($"""
                INSERT INTO catalog.bundle_components
                    (component_id, bundle_id, bundle_revision, offer_id, quantity, seller_party_id, sort_order)
                VALUES
                    ({componentId}, {model.BundleId}, {model.BundleRevision}, {component.OfferId}, {component.Quantity}, {component.SellerPartyId}, {index})
                """, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return Result.Success(ToView(model.BundleId, model.BundleRevision, token, model.SellerPartyId, currency,
            fingerprint, model.Components));
    }

    /// <inheritdoc />
    public async Task<Result<BundleRevisionView>> GetRevisionAsync(
        Guid bundleId,
        long bundleRevision,
        CancellationToken cancellationToken)
    {
        var definition = await _bundleLookup.FindBundleAsync(bundleId, bundleRevision, cancellationToken);
        if (definition is null)
        {
            return Invalid<BundleRevisionView>();
        }

        return Result.Success(new BundleRevisionView(
            definition.BundleId,
            definition.BundleRevision,
            definition.CompositionMode == BundleCompositionMode.FixedAllOf
                ? CatalogBundleLookupAdapter.FixedAllOfToken
                : CatalogBundleLookupAdapter.ChooseNToken,
            definition.SellerPartyId,
            definition.Currency,
            definition.CompositionFingerprint,
            definition.Components
                .Select(c => new BundleComponentView(c.OfferId, c.Quantity, c.SellerPartyId))
                .ToList()));
    }

    private static Result<T> Invalid<T>() =>
        Result.Failure<T>(new SemanticError(CatalogErrorCodes.ReferenceRequestInvalid));

    private static string? NormalizeModeToken(string? raw) => raw?.Trim().ToLowerInvariant() switch
    {
        CatalogBundleLookupAdapter.FixedAllOfToken => CatalogBundleLookupAdapter.FixedAllOfToken,
        CatalogBundleLookupAdapter.ChooseNToken => CatalogBundleLookupAdapter.ChooseNToken,
        _ => null,
    };

    private static string ComputeFingerprint(BundleRevisionWriteModel model, string token, string currency)
    {
        var components = model.Components
            .OrderBy(c => c.OfferId)
            .Select(c => $"{c.OfferId:N}:{c.Quantity.ToString("0.######", CultureInfo.InvariantCulture)}:{c.SellerPartyId:N}");
        var canonical = new StringBuilder()
            .Append("bundle-v1")
            .Append('|').Append(model.BundleId.ToString("N"))
            .Append('|').Append(model.BundleRevision.ToString(CultureInfo.InvariantCulture))
            .Append('|').Append(token)
            .Append('|').Append(model.SellerPartyId.ToString("N"))
            .Append('|').Append(currency)
            .Append('|').AppendJoin('|', components)
            .ToString();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private static Guid ComponentId(Guid bundleId, long bundleRevision, Guid offerId)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(
            $"{bundleId:N}|{bundleRevision.ToString(CultureInfo.InvariantCulture)}|{offerId:N}"));
        var bytes = new byte[16];
        Array.Copy(hash, bytes, 16);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    private static BundleRevisionView ToView(
        Guid bundleId,
        long bundleRevision,
        string token,
        Guid sellerPartyId,
        string currency,
        string fingerprint,
        IReadOnlyList<BundleComponentWriteModel> components) =>
        new(
            bundleId,
            bundleRevision,
            token,
            sellerPartyId,
            currency,
            fingerprint,
            components.Select(c => new BundleComponentView(c.OfferId, c.Quantity, c.SellerPartyId)).ToList());
}
