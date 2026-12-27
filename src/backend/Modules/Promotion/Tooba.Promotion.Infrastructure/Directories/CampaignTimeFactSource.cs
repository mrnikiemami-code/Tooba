using Tooba.BuildingBlocks;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed class CampaignTimeFactSource(ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeCommerce)
    : IEligibilityContextFactSource
{
    public IReadOnlySet<string> Facts { get; } = new HashSet<string>(StringComparer.Ordinal) { "weekday", "clock_range" };

    public Task<IReadOnlyDictionary<EligibilityFactKey, EligibilityFactValue>> ReadAsync(
        IReadOnlyList<EligibilityFactRequest> requests, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var current = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.TimeCommerceUnresolved);
        var result = new Dictionary<EligibilityFactKey, EligibilityFactValue>();
        var zone = ResolveZone(store.TimeZoneId);
        if (zone is not null)
        {
            foreach (var request in requests)
            {
                if (!MatchesScope(request, current, store) || !Facts.Contains(request.Node.PredicateFact!)) continue;
                var local = TimeZoneInfo.ConvertTime(request.EvaluatedAt, zone);
                result.Add(request.Key, new(LocalTime: local, Versions:
                    [new(request.Node.NodeId, "store-context.time-zone", zone.Id, null)]));
            }
        }
        if (!ReferenceEquals(current, commerce.Current) || !ReferenceEquals(store, storeCommerce.Current))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.TimeCommerceChanged);
        return Task.FromResult<IReadOnlyDictionary<EligibilityFactKey, EligibilityFactValue>>(result);
    }

    internal static bool MatchesScope(EligibilityFactRequest request, CommerceContext current, StoreCommerceContext store) =>
        ReferenceEquals(current, request.Commerce)
        && string.Equals(store.SalesChannel?.Trim(), request.Channel, StringComparison.OrdinalIgnoreCase)
        && !string.IsNullOrWhiteSpace(request.Market)
        && (store.AllowedMarkets is { } allowed ? allowed.Contains(request.Market) : store.Market == request.Market)
        && request.AuthorizedSellers.Count > 0 && !request.AuthorizedSellers.Contains(Guid.Empty)
        && (request.Node.ScopeSellerId is not Guid seller || request.AuthorizedSellers.Contains(seller))
        && (request.CampaignSellerId is not Guid owner || request.AuthorizedSellers.Contains(owner)
            && (request.Node.ScopeSellerId is null || request.Node.ScopeSellerId == owner));

    internal static TimeZoneInfo? ResolveZone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (TimeZoneNotFoundException) { return null; }
        catch (InvalidTimeZoneException) { return null; }
    }
}
