using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.Offer.Contracts.Dtos;
using Tooba.Pricing.Contracts.Errors;
using Tooba.Pricing.Contracts.Ports;
using Tooba.Pricing.Domain.Aggregates;
using Tooba.Pricing.Domain.ValueObjects;

namespace Tooba.Pricing.Infrastructure.Adapters;

public sealed partial class PriceDirectory
{
    private const int MaximumBundleTargets = 60;

    /// <inheritdoc />
    public async Task<BundleBasePriceQuote> AuthorAsync(AuthorBundleBasePrice request, CancellationToken token)
    {
        await _guard.EnsureCanMutateAsync(token);
        if (request is null || request.Key is null || request.OperationId == Guid.Empty || request.ActorUserId == Guid.Empty
            || request.Key.BundleId == Guid.Empty || request.Key.BundleRevision < 1 || request.SellerPartyId == Guid.Empty
            || !HasTrustedBundleContext(request.Market, request.Channel) || _bundles is null)
            throw BundlePriceInvalid(PricingErrorCodes.OfferMissing);
        var scale = await BundleCurrencyScaleAsync(request.Currency, token)
            ?? throw BundlePriceInvalid(PricingErrorCodes.CurrencyInvalid);
        // PostgreSQL timestamp precision is microseconds. Reject unrepresentable input instead of changing replay semantics.
        if (request.ValidFrom.UtcTicks % 10 != 0 || request.ValidTo is { } end && end.UtcTicks % 10 != 0)
            throw BundlePriceInvalid(PricingErrorCodes.ValidityInverted);

        await using var transaction = await _db.Database.BeginTransactionAsync(token);
        var operationKey = $"pricing.bundle.operation:{request.OperationId:N}";
        await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({operationKey}, 0))", token);
        var replay = await _db.BundlePrices.AsNoTracking().SingleOrDefaultAsync(x => x.PriceId == request.OperationId, token);
        if (replay is not null)
        {
            if (replay.ActorUserId != request.ActorUserId || replay.BundleId != request.Key.BundleId
                || replay.BundleRevision != request.Key.BundleRevision || replay.SellerPartyId != request.SellerPartyId
                || replay.Market != request.Market || replay.Channel != ToPriceChannel(request.Channel)
                || replay.Currency != request.Currency || replay.Amount != request.Amount
                || replay.ValidFrom != request.ValidFrom || replay.ValidTo != request.ValidTo)
                throw BundlePriceInvalid(FoundationErrorCodes.ConcurrencyConflict);
            await transaction.CommitAsync(token);
            return ToBundleQuote(replay);
        }

        var readiness = await _bundles.GetSaleReadinessBatchAsync(
            new([request.Key], request.SellerPartyId, request.Currency, request.Channel), token);
        if (readiness is null || !readiness.TryGetValue(request.Key, out var fact) || fact is null || fact.Key != request.Key || !fact.SaleCapable
            || !AuthoredBundlePrice.IsFingerprint(fact.CompositionFingerprint))
            throw BundlePriceInvalid(PricingErrorCodes.OfferMissing);
        // Stock can be zero without revoking the right to author a base price.
        var price = AuthoredBundlePrice.Create(request.OperationId, request.ActorUserId, request.Key.BundleId,
            request.Key.BundleRevision, request.SellerPartyId, fact.CompositionFingerprint!, request.Market,
            ToPriceChannel(request.Channel), request.Currency, scale, request.Amount, request.ValidFrom, request.ValidTo, _clock.UtcNow);
        var lockKey = BundleLockKey(price.BundleId, price.BundleRevision, price.SellerPartyId, price.Market, request.Channel, price.Currency);
        await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", token);
        if (await _db.BundlePrices.AnyAsync(x => x.BundleId == price.BundleId && x.BundleRevision == price.BundleRevision
                && x.SellerPartyId == price.SellerPartyId && x.Market == price.Market && x.Channel == price.Channel
                && x.Currency == price.Currency && x.RetiredAt == null
                && (x.ValidTo == null || price.ValidFrom < x.ValidTo)
                && (price.ValidTo == null || x.ValidFrom < price.ValidTo), token))
            throw BundlePriceInvalid(PricingErrorCodes.Overlap);
        _db.BundlePrices.Add(price);
        await _db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return ToBundleQuote(price);
    }

    /// <inheritdoc />
    public async Task<BundleBasePriceQuote> RetireAsync(RetireBundleBasePrice request, CancellationToken token)
    {
        await _guard.EnsureCanMutateAsync(token);
        if (request is null || request.ActorUserId == Guid.Empty || request.PriceId == Guid.Empty
            || request.SellerPartyId == Guid.Empty || !HasTrustedBundleContext(request.Market, request.Channel))
            throw BundlePriceInvalid(PricingErrorCodes.OfferMissing);
        await using var transaction = await _db.Database.BeginTransactionAsync(token);
        var operationKey = $"pricing.bundle.operation:{request.PriceId:N}";
        await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({operationKey}, 0))", token);
        var price = await _db.BundlePrices.SingleOrDefaultAsync(x => x.PriceId == request.PriceId
            && x.SellerPartyId == request.SellerPartyId && x.Market == request.Market
            && x.Channel == ToPriceChannel(request.Channel), token)
            ?? throw BundlePriceInvalid(PricingErrorCodes.OfferMissing);
        var lockKey = BundleLockKey(price.BundleId, price.BundleRevision, price.SellerPartyId, price.Market, request.Channel, price.Currency);
        await _db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({lockKey}, 0))", token);
        price.Retire(request.ActorUserId, _clock.UtcNow);
        await _db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return ToBundleQuote(price);
    }

    /// <inheritdoc />
    public async Task<BundleBasePriceQuote?> ReadAuthoredBundlePriceAsync(AuthoredBundlePriceRead request,
        CancellationToken token)
    {
        if (request is null || request.PriceId == Guid.Empty || request.SellerPartyId == Guid.Empty
            || !HasTrustedBundleContext(request.Market, request.Channel)) return null;

        var channel = ToPriceChannel(request.Channel);
        var price = await _db.BundlePrices.AsNoTracking().SingleOrDefaultAsync(x => x.PriceId == request.PriceId
            && x.SellerPartyId == request.SellerPartyId && x.Market == request.Market
            && x.Channel == channel, token);
        // Historical authored terms are not a live price quote and do not consult mutable
        // currency/capability/stock owners. Read only the exact original Pricing row.
        return price is null ? null : ToBundleQuote(price);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<BundleRevisionKey, BundleBasePriceQuote>> ResolveBundlePricesBatchAsync(
        BundlePriceResolution request, CancellationToken token)
    {
        var result = new Dictionary<BundleRevisionKey, BundleBasePriceQuote>();
        if (request is null || request.Targets is not { Count: >= 1 and <= MaximumBundleTargets }
            || request.Targets.Any(t => t is null || t.Key is null || t.Key.BundleId == Guid.Empty || t.Key.BundleRevision < 1
                || t.SellerPartyId == Guid.Empty || !AuthoredBundlePrice.IsFingerprint(t.CompositionFingerprint))
            || request.Targets.Select(t => t.Key).Distinct().Count() != request.Targets.Count
            || !HasTrustedBundleContext(request.Market, request.Channel)) return result;
        var scale = await BundleCurrencyScaleAsync(request.Currency, token);
        if (scale is null) return result;

        var channel = ToPriceChannel(request.Channel);
        var at = request.At.ToUniversalTime();
        // Exact pair + seller predicates; no broad read of all historical revisions for a BundleId.
        var rows = await _db.BundlePrices.AsNoTracking()
            .Where(x => x.Market == request.Market && x.Channel == channel && x.Currency == request.Currency
                && x.RetiredAt == null && x.ValidFrom <= at && (x.ValidTo == null || at < x.ValidTo))
            .Where(BundleTargetPredicate(request.Targets)).Take(MaximumBundleTargets + 1).ToListAsync(token);
        if (rows.Count > MaximumBundleTargets) return result;
        var wanted = request.Targets.ToDictionary(t => t.Key);
        foreach (var group in rows.GroupBy(x => new BundleRevisionKey(x.BundleId, x.BundleRevision)))
        {
            if (group.Count() != 1 || !wanted.TryGetValue(group.Key, out var target)) continue;
            var price = group.Single();
            if (price.SellerPartyId != target.SellerPartyId || price.CompositionFingerprint != target.CompositionFingerprint
                || price.CurrencyScale != scale || !price.IsEffectiveAt(at)
                || !AuthoredBundlePrice.IsExactAmount(price.Amount, price.Currency, price.CurrencyScale)) continue;
            result[group.Key] = ToBundleQuote(price);
        }
        return result;
    }

    private static Expression<Func<AuthoredBundlePrice, bool>> BundleTargetPredicate(IEnumerable<BundlePriceTarget> targets)
    {
        var parameter = Expression.Parameter(typeof(AuthoredBundlePrice), "price");
        Expression body = Expression.Constant(false);
        foreach (var target in targets)
        {
            Expression<Func<AuthoredBundlePrice, bool>> one = price => price.BundleId == target.Key.BundleId
                && price.BundleRevision == target.Key.BundleRevision && price.SellerPartyId == target.SellerPartyId;
            var replaced = new BundleParameterVisitor(one.Parameters[0], parameter).Visit(one.Body)!;
            body = Expression.OrElse(body, replaced);
        }
        return Expression.Lambda<Func<AuthoredBundlePrice, bool>>(body, parameter);
    }

    private sealed class BundleParameterVisitor(ParameterExpression source, ParameterExpression target) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == source ? target : node;
    }

    private bool HasTrustedBundleContext(string market, SalesChannel channel) =>
        MarketCode.TryParse(market, out var canonical, out _) && canonical.Value == market
        && _storeCommerce?.Current is { } current && current.Market == market
        && Enum.IsDefined(channel) && Enum.TryParse<SalesChannel>(current.SalesChannel, true, out var currentChannel)
        && currentChannel == channel
        && string.Equals(current.SalesChannel, channel.ToString(), StringComparison.OrdinalIgnoreCase);

    private async Task<int?> BundleCurrencyScaleAsync(string currency, CancellationToken token)
    {
        if (_currencyReference is null || currency is not { Length: 3 } || currency.Any(ch => ch is < 'A' or > 'Z')
            || currency is "IRT" or "TMN") return null;
        var matches = (await _currencyReference.ListActiveAsync(token)).Where(x => x.Code == currency).ToArray();
        return matches.Length == 1 && matches[0].DecimalPlaces is >= 0 and <= 4 ? matches[0].DecimalPlaces : null;
    }

    private static string BundleLockKey(Guid id, long revision, Guid seller, string market, SalesChannel channel, string currency) =>
        FormattableString.Invariant($"pricing.bundle.base:{id:N}:{revision}:{seller:N}:{market}:{channel}:{currency}");

    private static BundleBasePriceQuote ToBundleQuote(AuthoredBundlePrice price) =>
        new(price.PriceId, new(price.BundleId, price.BundleRevision), price.SellerPartyId, price.Market,
            ToSalesChannel(price.Channel), price.Currency, price.CurrencyScale, price.Amount,
            price.CompositionFingerprint, price.ValidFrom, price.ValidTo, price.RetiredAt);

    private static SemanticException BundlePriceInvalid(string code) => new(new SemanticError(code));
}
