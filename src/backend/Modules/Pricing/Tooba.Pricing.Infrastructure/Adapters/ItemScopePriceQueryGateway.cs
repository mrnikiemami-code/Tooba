#pragma warning disable CS1591
using Microsoft.EntityFrameworkCore;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Pricing.Domain.Enums;
using Tooba.Pricing.Infrastructure.Persistence;

namespace Tooba.Pricing.Infrastructure.Adapters;

/// <summary>Pricing-schema-only bounded reads of active authored Base prices for promotion item scopes.</summary>
public sealed class ItemScopePriceQueryGateway(PricingDbContext db) : IPriceItemScopeQueryGateway
{
    private static IQueryable<Domain.Aggregates.AuthoredPrice> Eligible(PriceItemScopeFilter filter, PricingDbContext db)
    {
        if (!Enum.TryParse<PriceChannel>(filter.Channel.Trim(), true, out var channel))
            return db.Prices.AsNoTracking().Where(_ => false);
        var market = filter.Market.Trim();
        var currency = filter.Currency.Trim().ToUpperInvariant();
        var at = filter.At;
        var query = db.Prices.AsNoTracking().Where(x =>
            x.Market == market
            && x.Channel == channel
            && x.Currency == currency
            && x.QualifierKind == PriceQualifierKind.Base
            && x.Status == PriceStatus.Active
            && x.ValidFrom <= at
            && (x.ValidTo == null || x.ValidTo > at));
        if (filter.MinInclusive is { } min) query = query.Where(x => x.Amount >= min);
        if (filter.MaxInclusive is { } max) query = query.Where(x => x.Amount <= max);
        if (filter.StrictlyAbove is { } above) query = query.Where(x => x.Amount > above);
        if (filter.StrictlyBelow is { } below) query = query.Where(x => x.Amount < below);
        if (filter.ExcludeExact is { } excluded) query = query.Where(x => x.Amount != excluded);
        return query;
    }

    public async Task<IReadOnlyList<Guid>> ListEligibleOfferIdsAsync(PriceItemScopeFilter filter, CancellationToken token)
    {
        var query = Eligible(filter, db);
        return await query.Select(x => x.OfferId).Distinct().OrderBy(x => x).ToListAsync(token);
    }

    public async Task<IReadOnlyDictionary<Guid, PriceItemScopeValue>> GetEligiblePricesAsync(IReadOnlyCollection<Guid> offerIds, PriceItemScopeFilter filter, CancellationToken token)
    {
        var ids = offerIds.Distinct().ToArray();
        if (ids.Length == 0) return new Dictionary<Guid, PriceItemScopeValue>();
        var rows = await Eligible(filter, db)
            .Where(x => ids.Contains(x.OfferId))
            .Select(x => new { x.OfferId, x.PriceId, x.Amount, x.Currency, x.ValidFrom })
            .ToListAsync(token);
        return rows.GroupBy(x => x.OfferId)
            .ToDictionary(
                group => group.Key,
                group =>
                {
                    var row = group.OrderByDescending(x => x.ValidFrom).ThenByDescending(x => x.PriceId).First();
                    return new PriceItemScopeValue(row.OfferId, row.Amount, row.Currency);
                });
    }
}
