using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.Catalog.Application;
using Tooba.Catalog.Application.Bundles.Models;
using Tooba.Catalog.Application.Bundles.Ports;
using Tooba.Catalog.Contracts.Errors;
using Tooba.Catalog.Contracts.Ports;
using Tooba.Catalog.Infrastructure.Adapters;
using Tooba.Catalog.Infrastructure.Persistence;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Offer.Contracts.Ports;

namespace Tooba.Catalog.Infrastructure.Directories;

/// <summary>
/// Catalog persistence for immutable versioned bundle composition. Components are validated
/// against authoritative Offer identities; Inventory totals stay in the Inventory module.
/// </summary>
public sealed class BundleDirectory : IBundleDirectory, Tooba.Catalog.Application.Bundles.Queries.IBundleReferencesReader, ICatalogBundleOfferReferenceReader
{
    private readonly CatalogDbContext _db;
    private readonly ICatalogUseCaseGuard _guard;
    private readonly IOfferLookupGateway _offers;
    private readonly IOfferBundleLookup _bundleLookup;
    private readonly IOfferReferenceProtection _offerReferences;

    /// <summary>Creates the directory.</summary>
    public BundleDirectory(
        CatalogDbContext db,
        ICatalogUseCaseGuard guard,
        IOfferLookupGateway offers,
        IOfferBundleLookup bundleLookup,
        IOfferReferenceProtection offerReferences)
    {
        _db = db;
        _guard = guard;
        _offers = offers;
        _bundleLookup = bundleLookup;
        _offerReferences = offerReferences;
    }

    /// <inheritdoc />
    public async Task<Result<BundleRevisionView>> CreateRevisionAsync(
        BundleRevisionWriteModel model,
        CancellationToken cancellationToken)
    {
        await _guard.EnsureCanMutateAsync(cancellationToken);

        var token = NormalizeModeToken(model.CompositionMode);
        var currency = (model.Currency ?? string.Empty).Trim().ToUpperInvariant();
        if (token is null || !BundleCompositionFingerprint.HasValidShape(model, token, currency))
            return Invalid<BundleRevisionView>();

        var offerIds = model.Components.Select(c => c.OfferId).ToArray();
        var offerRefs = await _offers.FindOffersBatchAsync(offerIds, cancellationToken);
        foreach (var component in model.Components)
        {
            if (!offerRefs.TryGetValue(component.OfferId, out var offer)
                || offer is null
                || offer.OfferId != component.OfferId
                || offer.Status != OfferStatus.Active
                || offer.SellerPartyId != component.SellerPartyId)
            {
                return Result.Failure<BundleRevisionView>(
                    new SemanticError(CatalogErrorCodes.ReferenceRequestInvalid));
            }
        }

        var fingerprint = BundleCompositionFingerprint.Compute(model, token, currency);
        if (!string.IsNullOrWhiteSpace(model.CompositionFingerprint)
            && !string.Equals(model.CompositionFingerprint.Trim(), fingerprint, StringComparison.Ordinal))
            return Invalid<BundleRevisionView>();

        // Admission is durable and Offer-owned, before the Catalog transaction. A concurrently deleted
        // Offer must not become an immutable bundle component; a failed Catalog write stays conservative.
        if (!await _offerReferences.ProtectManyAsync(offerIds, cancellationToken))
            return Invalid<BundleRevisionView>();

        try
        {
            await using var transaction = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            var existing = await _db.Database.SqlQuery<BundleRevisionRow>($"""
            SELECT r.bundle_id, r.bundle_revision,
                   r.composition_mode, r.seller_party_id,
                   r.currency, r.composition_fingerprint
            FROM catalog.bundle_revisions r
            WHERE r.bundle_id = {model.BundleId}
            """).ToListAsync(cancellationToken);
            var latest = existing.OrderByDescending(x => x.BundleRevision).FirstOrDefault();
            if ((latest is null && model.BundleRevision != 1)
                || (latest is not null && (latest.BundleRevision == long.MaxValue
                    || model.BundleRevision != latest.BundleRevision + 1
                    || latest.SellerPartyId != model.SellerPartyId
                    || !string.Equals(latest.Currency, currency, StringComparison.Ordinal))))
                return Result.Failure<BundleRevisionView>(
                    new SemanticError(CatalogErrorCodes.CategoryConcurrencyConflict));

            var now = DateTimeOffset.UtcNow;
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
        catch (PostgresException ex) when (ex.SqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.SerializationFailure)
        {
            return Result.Failure<BundleRevisionView>(new SemanticError(CatalogErrorCodes.CategoryConcurrencyConflict));
        }
    }

    /// <inheritdoc />
    public Task<bool> HasBundleOfferReferenceAsync(Guid offerId, CancellationToken cancellationToken) =>
        _db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT 1 FROM catalog.bundle_components WHERE offer_id = {offerId}) AS "Value"
            """).SingleAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<Result<BundleRevisionView>> GetRevisionAsync(
        Guid bundleId,
        long bundleRevision,
        CancellationToken cancellationToken)
    {
        var definition = await _bundleLookup.FindBundleAsync(bundleId, bundleRevision, cancellationToken);
        if (definition is null || definition.BundleId != bundleId || definition.BundleRevision != bundleRevision)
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

    /// <inheritdoc />
    public async Task<Tooba.Catalog.Application.Bundles.Queries.BundleReferencePage> QueryAsync(
        Tooba.Catalog.Application.Bundles.Queries.BundleReferenceQuery request,
        CancellationToken token)
    {
        var hasSearch = !string.IsNullOrWhiteSpace(request.Search);
        var like = hasSearch ? "%" + request.Search!.Trim().ToLowerInvariant() + "%" : "";
        var hasInclude = request.IncludeIds is not null;
        var includeIds = request.IncludeIds ?? Array.Empty<Guid>();

        var exact = request.IncludeRevisions;
        var where = new StringBuilder(exact is null
            ? "WHERE r.bundle_revision = (SELECT MAX(r2.bundle_revision) FROM catalog.bundle_revisions r2 WHERE r2.bundle_id = r.bundle_id)"
            : "WHERE EXISTS (SELECT 1 FROM unnest(@revision_ids, @revisions) AS k(bundle_id, bundle_revision) WHERE k.bundle_id = r.bundle_id AND k.bundle_revision = r.bundle_revision)");
        if (request.SellerPartyId.HasValue) where.Append(" AND r.seller_party_id = @seller_id");
        if (hasInclude) where.Append(" AND r.bundle_id = ANY(@ids)");
        if (hasSearch)
        {
            where.Append("""

                 AND (lower(r.bundle_id::text) LIKE @like OR lower(r.seller_party_id::text) LIKE @like
                      OR lower(r.currency) LIKE @like OR lower(r.composition_mode) LIKE @like)
                """);
        }

        var connection = _db.Database.GetDbConnection();
        var opened = connection.State != ConnectionState.Open;
        if (opened) await connection.OpenAsync(token).ConfigureAwait(false);
        try
        {
            void Bind(NpgsqlCommand command)
            {
                if (hasInclude) command.Parameters.Add(new NpgsqlParameter("ids", includeIds));
                if (request.SellerPartyId is { } sellerId) command.Parameters.Add(new NpgsqlParameter("seller_id", sellerId));
                if (exact is not null)
                {
                    command.Parameters.Add(new NpgsqlParameter("revision_ids", exact.Select(key => key.BundleId).ToArray()));
                    command.Parameters.Add(new NpgsqlParameter("revisions", exact.Select(key => key.BundleRevision).ToArray()));
                }
                if (hasSearch) command.Parameters.Add(new NpgsqlParameter("like", like));
            }

            long total;
            using (var countCommand = new NpgsqlCommand(
                "SELECT COUNT(*)::bigint FROM catalog.bundle_revisions r " + where, (NpgsqlConnection)connection))
            {
                Bind(countCommand);
                total = Convert.ToInt64(await countCommand.ExecuteScalarAsync(token).ConfigureAwait(false), CultureInfo.InvariantCulture);
            }

            var offset = (request.Page - 1) * request.PageSize;
            var rows = new List<Tooba.Catalog.Application.Bundles.Queries.BundleReferenceRow>();
            using (var pageCommand = new NpgsqlCommand(
                "SELECT r.bundle_id, r.bundle_revision, r.composition_mode, r.seller_party_id, r.currency, r.composition_fingerprint "
                + "FROM catalog.bundle_revisions r " + where + " ORDER BY r.bundle_id, r.bundle_revision LIMIT @limit OFFSET @offset",
                (NpgsqlConnection)connection))
            {
                Bind(pageCommand);
                pageCommand.Parameters.AddWithValue("limit", request.PageSize);
                pageCommand.Parameters.AddWithValue("offset", offset);
                using var reader = await pageCommand.ExecuteReaderAsync(token).ConfigureAwait(false);
                while (await reader.ReadAsync(token).ConfigureAwait(false))
                {
                    var bundleId = reader.GetGuid(0);
                    var bundleRevision = reader.GetInt64(1);
                    var compositionMode = reader.GetString(2);
                    var sellerPartyId = reader.GetGuid(3);
                    var currency = reader.GetString(4);
                    rows.Add(new Tooba.Catalog.Application.Bundles.Queries.BundleReferenceRow(
                        bundleId,
                        string.Join(" · ", new[]
                        {
                            bundleId.ToString(),
                            "rev " + bundleRevision.ToString(CultureInfo.InvariantCulture),
                            compositionMode,
                            sellerPartyId.ToString(),
                            currency,
                        }),
                        bundleRevision,
                        compositionMode,
                        sellerPartyId,
                        currency,
                        CompositionFingerprint: reader.GetString(5)));
                }
            }

            if (rows.Count > 0)
            {
                var keys = rows.Select(row => new BundleRevisionKey(row.Id, row.BundleRevision)).ToArray();
                var definitions = await _bundleLookup.FindBundlesBatchAsync(keys, token)
                    ?? new Dictionary<BundleRevisionKey, BundleDefinitionReference>();
                for (var index = 0; index < rows.Count; index++)
                {
                    if (!definitions.TryGetValue(keys[index], out var definition) || definition is null
                        || definition.BundleId != rows[index].Id || definition.BundleRevision != rows[index].BundleRevision
                        || definition.SellerPartyId != rows[index].SellerPartyId || definition.Currency != rows[index].Currency
                        || definition.CompositionMode != CatalogBundleLookupAdapter.ParseMode(rows[index].CompositionMode)
                        || !string.Equals(definition.CompositionFingerprint, rows[index].CompositionFingerprint, StringComparison.Ordinal))
                    {
                        rows[index] = rows[index] with { CompositionFingerprint = null, GateCode = OfferBundleContractReasons.SourceUnavailable };
                        continue;
                    }
                    rows[index] = rows[index] with
                    {
                        Components = definition.Components
                            .Select(component => new Tooba.Catalog.Application.Bundles.Queries.BundleReferenceComponentRow(
                                component.OfferId, component.Quantity, component.SellerPartyId))
                            .ToList(),
                        IsPublishable = definition.IsPublishable,
                        CompositionFingerprint = definition.CompositionFingerprint,
                        GateCode = definition.GateCode,
                    };
                }
            }

            return new Tooba.Catalog.Application.Bundles.Queries.BundleReferencePage(rows, (int)total);
        }
        finally
        {
            if (opened) await connection.CloseAsync().ConfigureAwait(false);
        }
    }

    private static Result<T> Invalid<T>() =>
        Result.Failure<T>(new SemanticError(CatalogErrorCodes.ReferenceRequestInvalid));

    private static string? NormalizeModeToken(string? raw) => raw?.Trim().ToLowerInvariant() switch
    {
        CatalogBundleLookupAdapter.FixedAllOfToken => CatalogBundleLookupAdapter.FixedAllOfToken,
        CatalogBundleLookupAdapter.ChooseNToken => CatalogBundleLookupAdapter.ChooseNToken,
        _ => null,
    };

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
