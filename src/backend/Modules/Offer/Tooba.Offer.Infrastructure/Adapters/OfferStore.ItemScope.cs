#pragma warning disable CS1591
using Microsoft.EntityFrameworkCore;
using Tooba.Offer.Contracts.Ports;
using Tooba.Offer.Domain.Aggregates;
using Tooba.Offer.Domain.ValueObjects;
using DomainOfferStatus = Tooba.Offer.Domain.ValueObjects.OfferStatus;

namespace Tooba.Offer.Infrastructure.Adapters;

/// <summary>Offer-schema-only bounded read queries for promotion item-scope resolution.</summary>
public sealed partial class OfferStore : IOfferItemScopeQueryGateway
{
    private sealed record ScopeResult(bool Empty, IQueryable<SellerOffer> Query);

    private ScopeResult BuildScopeQuery(OfferItemScopeFilter filter)
    {
        var query = db.Offers.AsNoTracking().Where(x => x.Status == DomainOfferStatus.Active);
        if (filter.SellerIds is { } sellerIds)
        {
            if (sellerIds.Count == 0) return new ScopeResult(true, query);
            var ids = sellerIds.Distinct().ToArray();
            query = query.Where(x => ids.Contains(x.SellerPartyId));
        }
        if (filter.ExcludeSellerIds is { Count: > 0 } excludeSellers)
        {
            var ids = excludeSellers.Distinct().ToArray();
            query = query.Where(x => !ids.Contains(x.SellerPartyId));
        }
        if (filter.VariantIds is { } variantIds)
        {
            if (variantIds.Count == 0) return new ScopeResult(true, query);
            var ids = variantIds.Distinct().ToArray();
            query = query.Where(x => ids.Contains(x.CatalogVariantId));
        }
        if (filter.ExcludeVariantIds is { Count: > 0 } excludeVariants)
        {
            var ids = excludeVariants.Distinct().ToArray();
            query = query.Where(x => !ids.Contains(x.CatalogVariantId));
        }
        if (filter.OfferIds is { } offerIds)
        {
            if (offerIds.Count == 0) return new ScopeResult(true, query);
            var ids = offerIds.Distinct().ToArray();
            query = query.Where(x => ids.Contains(x.OfferId));
        }
        if (!string.IsNullOrWhiteSpace(filter.Channel))
        {
            if (!Enum.TryParse<SalesChannel>(filter.Channel.Trim(), true, out var channel))
                return new ScopeResult(true, query);
            query = query.Where(x => x.Channel == channel);
        }
        if (filter.SearchTerms is { Count: > 0 } terms)
        {
            foreach (var rawTerm in terms.Select(t => t.Trim().ToLowerInvariant()).Where(t => t.Length > 0).Take(5))
            {
                var term = rawTerm;
                var variantFilter = filter.SearchVariantIds;
                var sellerFilter = filter.SearchSellerIds;
                query = query.Where(x =>
                    (x.SellerSku != null && x.SellerSku.ToLower().Contains(term))
                    || (variantFilter != null && variantFilter.Contains(x.CatalogVariantId))
                    || (sellerFilter != null && sellerFilter.Contains(x.SellerPartyId)));
            }
        }
        return new ScopeResult(false, query);
    }

    private static string ChannelName(SalesChannel channel) => channel.ToString();

    public async Task<OfferItemScopeCounts> CountActiveAsync(OfferItemScopeFilter filter, CancellationToken token)
    {
        var scope = BuildScopeQuery(filter);
        if (scope.Empty) return new OfferItemScopeCounts(0, 0, 0);
        var offers = await scope.Query.CountAsync(token);
        if (offers == 0) return new OfferItemScopeCounts(0, 0, 0);
        var sellers = await scope.Query.Select(x => x.SellerPartyId).Distinct().CountAsync(token);
        var variants = await scope.Query.Select(x => x.CatalogVariantId).Distinct().CountAsync(token);
        return new OfferItemScopeCounts(offers, sellers, variants);
    }

    public async Task<OfferItemScopePage> QueryActiveAsync(OfferItemScopeFilter filter, int page, int pageSize, CancellationToken token)
    {
        if (page < 1 || page > 100000 || pageSize < 1 || pageSize > 20) throw new ArgumentOutOfRangeException(nameof(pageSize));
        var scope = BuildScopeQuery(filter);
        if (scope.Empty) return new OfferItemScopePage([], new OfferItemScopeCounts(0, 0, 0));
        var counts = await CountActiveAsync(filter, token);
        if (counts.OfferCount == 0 || (page - 1) * pageSize >= counts.OfferCount)
            return new OfferItemScopePage([], counts);
        var rows = await scope.Query.OrderBy(x => x.OfferId)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.OfferId, x.CatalogVariantId, x.SellerPartyId, x.SellerSku, x.Channel })
            .ToListAsync(token);
        return new OfferItemScopePage(rows.Select(x => new OfferItemScopeRow(
            x.OfferId, x.CatalogVariantId, x.SellerPartyId, x.SellerSku, ChannelName(x.Channel))).ToArray(), counts);
    }

    public async Task<IReadOnlyList<OfferItemScopeRow>> ListActiveAsync(OfferItemScopeFilter filter, CancellationToken token)
    {
        var scope = BuildScopeQuery(filter);
        if (scope.Empty) return [];
        var rows = await scope.Query.OrderBy(x => x.OfferId)
            .Select(x => new { x.OfferId, x.CatalogVariantId, x.SellerPartyId, x.SellerSku, x.Channel })
            .ToListAsync(token);
        return rows.Select(x => new OfferItemScopeRow(
            x.OfferId, x.CatalogVariantId, x.SellerPartyId, x.SellerSku, ChannelName(x.Channel))).ToArray();
    }

    public async Task<IReadOnlyList<Guid>> ListOfferIdsAsync(OfferItemScopeFilter filter, int? take, CancellationToken token)
    {
        var scope = BuildScopeQuery(filter);
        if (scope.Empty) return [];
        var query = scope.Query.OrderBy(x => x.OfferId).Select(x => x.OfferId);
        if (take is { } limit) query = query.Take(Math.Max(1, limit));
        return await query.ToListAsync(token);
    }

    public async Task<IReadOnlyList<Guid>> ListDistinctVariantIdsAsync(OfferItemScopeFilter filter, CancellationToken token)
    {
        var scope = BuildScopeQuery(filter);
        if (scope.Empty) return [];
        return await scope.Query.Select(x => x.CatalogVariantId).Distinct().OrderBy(x => x).ToListAsync(token);
    }

    public async Task<IReadOnlyList<Guid>> ListDistinctSellerIdsAsync(OfferItemScopeFilter filter, int take, CancellationToken token)
    {
        var scope = BuildScopeQuery(filter);
        if (scope.Empty) return [];
        return await scope.Query.Select(x => x.SellerPartyId).Distinct().OrderBy(x => x).Take(Math.Max(1, take)).ToListAsync(token);
    }

    public async Task<IReadOnlyList<Guid>> ListAllDistinctSellerIdsAsync(OfferItemScopeFilter filter, CancellationToken token)
    {
        var scope = BuildScopeQuery(filter);
        if (scope.Empty) return [];
        return await scope.Query.Select(x => x.SellerPartyId).Distinct().OrderBy(x => x).ToListAsync(token);
    }

    public async Task<OfferSellerRosterPage> QueryDistinctSellerIdsPagedAsync(OfferItemScopeFilter filter,
        IReadOnlyCollection<Guid>? restrictToSellerIds, int page, int pageSize, CancellationToken token)
    {
        if (page < 1 || page > 100000 || pageSize < 1 || pageSize > 20) throw new ArgumentOutOfRangeException(nameof(pageSize));
        var scope = BuildScopeQuery(filter);
        if (scope.Empty) return new OfferSellerRosterPage([], 0);
        var distinct = scope.Query.Select(x => x.SellerPartyId).Distinct();
        if (restrictToSellerIds is { } restrict)
        {
            // An explicit empty restriction is an authoritative "no matches", never "unrestricted".
            if (restrict.Count == 0) return new OfferSellerRosterPage([], 0);
            var ids = restrict.Distinct().ToArray();
            distinct = distinct.Where(x => ids.Contains(x));
        }
        var total = await distinct.CountAsync(token);
        if (total == 0) return new OfferSellerRosterPage([], 0);
        var rows = await distinct.OrderBy(x => x).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(token);
        return new OfferSellerRosterPage(rows, total);
    }
}
