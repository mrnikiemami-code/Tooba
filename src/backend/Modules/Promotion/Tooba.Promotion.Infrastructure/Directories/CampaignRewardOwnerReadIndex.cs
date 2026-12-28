using Tooba.BuildingBlocks;
using Tooba.Catalog.Contracts.Checkout;
using Tooba.Offer.Contracts.Ports;

namespace Tooba.Promotion.Infrastructure.Directories;

// One authenticated cart/market/channel/instant evaluation only. Owner identities are
// always rechecked against exact seller/variant/revision/currency at use. No pricing
// result, authority qualifier or live authorization decision is shared across contexts.
internal sealed class CampaignRewardOwnerReadIndex(IBundleOwnerReadSession? bundleSession)
{
    internal IBundleOwnerReadSession? BundleSession { get; } = bundleSession;
    private readonly Dictionary<Guid, EffectiveQuantityPolicy> quantities = new();
    private readonly Dictionary<Guid, long?> weights = new();
    private readonly HashSet<Guid> quantityReads = new();
    private readonly HashSet<Guid> weightReads = new();

    internal Task<IReadOnlyDictionary<Guid, EffectiveQuantityPolicy>> ReadQuantitiesAsync(
        ICatalogCheckoutLookup catalog, IReadOnlyCollection<Guid> ids, CancellationToken token) =>
        ReadMissingAsync(ids, quantities, quantityReads, catalog.GetEffectiveQuantityPoliciesForVariantIdsAsync, token);

    internal Task<IReadOnlyDictionary<Guid, long?>> ReadWeightsAsync(
        ICatalogCheckoutLookup catalog, IReadOnlyCollection<Guid> ids, CancellationToken token) =>
        ReadMissingAsync(ids, weights, weightReads, catalog.GetShippingWeightGramsByVariantIdsAsync, token);

    private static async Task<IReadOnlyDictionary<Guid, T>> ReadMissingAsync<T>(IReadOnlyCollection<Guid> ids,
        Dictionary<Guid, T> known, HashSet<Guid> read,
        Func<IReadOnlyCollection<Guid>, CancellationToken, Task<IReadOnlyDictionary<Guid, T>>> load,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        foreach (var chunk in ids.Distinct().Where(read.Add).Chunk(2000))
        {
            token.ThrowIfCancellationRequested();
            var requested = chunk.ToHashSet();
            try
            {
                foreach (var pair in await load(chunk, token))
                    if (requested.Contains(pair.Key)) known.TryAdd(pair.Key, pair.Value);
            }
            catch (ContractOperationException) when (!token.IsCancellationRequested) { /* Unknown owner fact. */ }
            catch (TimeoutException) when (!token.IsCancellationRequested) { /* Unknown owner fact. */ }
        }
        return ids.Distinct().Where(known.ContainsKey).ToDictionary(id => id, id => known[id]);
    }
}
