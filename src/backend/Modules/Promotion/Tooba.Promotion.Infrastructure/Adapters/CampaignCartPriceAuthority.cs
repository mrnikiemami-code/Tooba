using Tooba.Promotion.Contracts.Merchandising;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
using Tooba.BuildingBlocks;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Pricing.Contracts;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Events;
using Tooba.Promotion.Domain.Merchandising;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Adapters;

/// <summary>
/// مرجع قیمت کمپین برای Cart/Checkout: Store + runtime-active + membership + AuthoredPrice کمپین.
/// </summary>
public sealed class CampaignCartPriceAuthority : ICampaignCartPriceAuthority
{
    private readonly PromotionDbContext _db;
    private readonly IPriceLookupGateway _prices;
    private readonly IMerchandisingPriceBatchLookup? _batchPrices;
    private readonly ICurrentCommerceContext _commerce;
    private readonly Tooba.Offer.Contracts.Ports.IOfferLookupGateway _offers;

    /// <summary>
    /// مرجع را به schema promotion و قیمت canonical وصل می‌کند.
    /// </summary>
    public CampaignCartPriceAuthority(
        PromotionDbContext db,
        IPriceLookupGateway prices,
        ICurrentCommerceContext commerce,
        Tooba.Offer.Contracts.Ports.IOfferLookupGateway offers,
        IMerchandisingPriceBatchLookup? batchPrices = null)
    {
        _db = db;
        _prices = prices;
        _commerce = commerce;
        _offers = offers;
        _batchPrices = batchPrices;
    }

    /// <inheritdoc />
    public async Task<PriceQuote?> TryResolveEligibleCampaignPriceAsync(
        Guid merchandisingCampaignId,
        Guid offerId,
        string market,
        SalesChannel channel,
        string currency,
        DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        if (merchandisingCampaignId == Guid.Empty || offerId == Guid.Empty)
        {
            return null;
        }

        var key = new MerchandisingPriceKey(merchandisingCampaignId, offerId);
        if (!(await ReadEligibleMembersAsync([key], at, cancellationToken)).Contains(key))
            return null;

        // TB-289: membership is historical and may reference a withdrawn/archived Offer. The Offer module is the
        // lifecycle authority. An Archived/not-found Offer must NEVER receive a campaign quote from membership alone
        // (a cached/stale read fails closed; there is no fallback that grants the campaign discount).
        var offer = await _offers.FindOfferAsync(offerId, cancellationToken);
        if (offer is null || offer.Status != OfferStatus.Active)
        {
            return null;
        }

        var batch = await _prices.ResolveCampaignPricesBatchAsync(
            [offerId],
            merchandisingCampaignId,
            market,
            channel,
            currency,
            at,
            cancellationToken);
        return batch.TryGetValue(offerId, out var quote) ? quote : null;
    }

    // Internal S12 path: the Offer facts were resolved by the Offer owner in the same scope.
    internal async Task<IReadOnlyDictionary<MerchandisingPriceKey, PriceQuote>> ResolveEligibleBatchAsync(
        IReadOnlyCollection<MerchandisingPriceKey> keys, IReadOnlyDictionary<Guid, OfferReference> offerFacts,
        string market, SalesChannel channel, string currency, DateTimeOffset at, CancellationToken token)
    {
        var result = new Dictionary<MerchandisingPriceKey, PriceQuote>();
        var eligible = await ReadEligibleMembersAsync(keys.Where(key =>
            offerFacts.TryGetValue(key.OfferId, out var offer) && offer.OfferId == key.OfferId
            && offer.Status == OfferStatus.Active && offer.Channel == channel).ToArray(), at, token);
        if (eligible.Count == 0) return result;
        var batchPrices = _batchPrices ?? throw new InvalidOperationException("Merchandising price batch authority is missing.");
        var quotes = await batchPrices.ResolveMerchandisingPricesAsync(eligible, market, channel, currency, at, token);
        foreach (var pair in eligible)
            if (quotes.TryGetValue(pair, out var quote) && quote.OfferId == pair.OfferId)
                result[pair] = quote;
        return result;
    }

    private async Task<HashSet<MerchandisingPriceKey>> ReadEligibleMembersAsync(
        IReadOnlyCollection<MerchandisingPriceKey> keys, DateTimeOffset at, CancellationToken token)
    {
        var result = new HashSet<MerchandisingPriceKey>();
        var storeId = ResolveStoreId();
        if (storeId is null) return result;
        foreach (var batch in keys.Where(x => x.CampaignId != Guid.Empty && x.OfferId != Guid.Empty)
                     .Distinct().Chunk(200))
        {
            var campaignIds = batch.Select(x => x.CampaignId).Distinct().ToArray();
            var campaigns = await _db.MerchandisingCampaigns.AsNoTracking()
                .Where(x => campaignIds.Contains(x.Id) && x.StoreId == storeId.Value).ToArrayAsync(token);
            var active = campaigns.Where(x => x.IsRuntimeActive(at)).Select(x => x.Id).ToHashSet();
            var pairs = batch.Where(x => active.Contains(x.CampaignId)).ToArray();
            if (pairs.Length == 0) continue;
            var members = await _db.MerchandisingCampaignOffers.AsNoTracking()
                .Where(ExactMembershipPairs(pairs)).Select(x => new { x.CampaignId, x.SellerOfferId }).ToArrayAsync(token);
            var wanted = pairs.ToHashSet();
            result.UnionWith(members.Select(x => new MerchandisingPriceKey(x.CampaignId, x.SellerOfferId))
                .Where(wanted.Contains));
        }
        return result;
    }

    private static Expression<Func<MerchandisingCampaignOffer, bool>> ExactMembershipPairs(
        IEnumerable<MerchandisingPriceKey> keys)
    {
        var row = Expression.Parameter(typeof(MerchandisingCampaignOffer), "member");
        Expression body = Expression.Constant(false);
        foreach (var key in keys)
        {
            var campaign = Expression.Equal(Expression.Property(row, nameof(MerchandisingCampaignOffer.CampaignId)),
                Expression.Constant(key.CampaignId));
            var offer = Expression.Equal(Expression.Property(row, nameof(MerchandisingCampaignOffer.SellerOfferId)),
                Expression.Constant(key.OfferId));
            body = Expression.OrElse(body, Expression.AndAlso(campaign, offer));
        }
        return Expression.Lambda<Func<MerchandisingCampaignOffer, bool>>(body, row);
    }

    private Guid? ResolveStoreId()
    {
        var tenantId = _commerce.Current?.Tenant?.TenantId.Value;
        if (string.IsNullOrWhiteSpace(tenantId))
        {
            return null;
        }

        // Dev SingleStore store-alpha → stable seed StoreId (same as StoreLandingPageComposer).
        if (string.Equals(tenantId, "store-alpha", StringComparison.OrdinalIgnoreCase))
        {
            return Guid.Parse("aaaaaaaa-aaaa-7aaa-8aaa-aaaaaaaaaaa1");
        }

        return Guid.TryParse(tenantId, out var parsed) && parsed != Guid.Empty ? parsed : null;
    }
}

