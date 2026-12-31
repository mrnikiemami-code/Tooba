using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Pricing.Contracts.Dtos;
using Tooba.Pricing.Contracts.Errors;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Pricing.Domain.Aggregates;
using Tooba.Pricing.Domain.Enums;
using Tooba.Pricing.Domain.ValueObjects;

namespace Tooba.Pricing.Infrastructure.Adapters;

public sealed partial class PriceDirectory : ICheckoutMerchandisingPriceBatchLookup
{
    /// <inheritdoc />
    public Task<IReadOnlyDictionary<MerchandisingPriceKey, PriceQuote>> ResolveMerchandisingPricesAsync(
        IReadOnlyCollection<MerchandisingPriceKey> keys, string market, SalesChannel channel,
        string currency, DateTimeOffset at, CancellationToken token) =>
        ReadMerchandisingPricesAsync(keys, market, channel, currency, at, rejectOverlap: false, token);

    /// <inheritdoc />
    public Task<IReadOnlyDictionary<MerchandisingPriceKey, PriceQuote>> ResolveCheckoutMerchandisingPricesAsync(
        IReadOnlyCollection<MerchandisingPriceKey> keys, string market, SalesChannel channel,
        string currency, DateTimeOffset at, CancellationToken token) =>
        ReadMerchandisingPricesAsync(keys, market, channel, currency, at, rejectOverlap: true, token);

    private async Task<IReadOnlyDictionary<MerchandisingPriceKey, PriceQuote>> ReadMerchandisingPricesAsync(
        IReadOnlyCollection<MerchandisingPriceKey> keys, string market, SalesChannel channel,
        string currency, DateTimeOffset at, bool rejectOverlap, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var result = new Dictionary<MerchandisingPriceKey, PriceQuote>();
        var marketCode = MarketCode.Parse(market);
        var currencyCode = CurrencyCode.Parse(currency);
        var priceChannel = ToPriceChannel(channel);
        foreach (var batch in keys.Where(x => x.CampaignId != Guid.Empty && x.OfferId != Guid.Empty)
                     .Distinct().Chunk(200))
        {
            var rows = await _db.Prices.AsNoTracking()
                .Where(x => x.Market == marketCode.Value && x.Channel == priceChannel
                    && x.Currency == currencyCode.Value && x.QualifierKind == PriceQualifierKind.MerchandisingCampaign
                    && x.Status == PriceStatus.Active && x.ValidFrom <= at && (x.ValidTo == null || at < x.ValidTo))
                .Where(ExactMerchandisingPairs(batch)).ToArrayAsync(token);
            var wanted = batch.ToHashSet();
            foreach (var group in rows.Where(x => Guid.TryParseExact(x.QualifierKey, "D", out _))
                         .GroupBy(x => new MerchandisingPriceKey(Guid.Parse(x.QualifierKey!), x.OfferId)))
            {
                if (!wanted.Contains(group.Key))
                    continue;
                var effective = group.Where(price => price.IsEffectiveAt(at)).Take(2).ToArray();
                if (rejectOverlap && effective.Length > 1)
                    throw new SemanticException(new SemanticError(PricingErrorCodes.Overlap));
                if (effective.Length == 1)
                    result[group.Key] = ToQuote(effective[0]);
            }
        }
        return result;
    }

    private static Expression<Func<AuthoredPrice, bool>> ExactMerchandisingPairs(IEnumerable<MerchandisingPriceKey> keys)
    {
        var price = Expression.Parameter(typeof(AuthoredPrice), "price");
        Expression body = Expression.Constant(false);
        foreach (var key in keys)
        {
            var campaign = Expression.Equal(Expression.Property(price, nameof(AuthoredPrice.QualifierKey)),
                Expression.Constant(key.CampaignId.ToString("D"), typeof(string)));
            var offer = Expression.Equal(Expression.Property(price, nameof(AuthoredPrice.OfferId)),
                Expression.Constant(key.OfferId));
            body = Expression.OrElse(body, Expression.AndAlso(campaign, offer));
        }
        return Expression.Lambda<Func<AuthoredPrice, bool>>(body, price);
    }
}
