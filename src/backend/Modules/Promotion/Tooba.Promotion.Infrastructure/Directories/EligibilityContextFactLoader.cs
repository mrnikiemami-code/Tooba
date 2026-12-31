using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

// The key includes the independent context AND frozen rule version. A result for
// one card, seller, revision or node is never applied to another.
internal readonly record struct EligibilityRuleKey(Guid ContextId, Guid RevisionId, Guid PromotionId, Guid VersionId);
internal readonly record struct EligibilityFactKey(EligibilityRuleKey Rule, Guid NodeId);
internal sealed record EligibilityRuleWork(EligibilityRuleKey Key, Guid CampaignId, Guid? CampaignSellerId,
    Guid? BuyerUserId, string Channel, EligibilityFacts Facts, IReadOnlyList<PromotionConditionNode> Nodes);
internal sealed record EligibilityCartSelection(
    IReadOnlyDictionary<Guid, (Guid SellerId, string Currency)> Lines, Guid? PaymentMethodId,
    CampaignCompositionSelections? Composition = null);
internal sealed record EligibilityFactRequest(EligibilityFactKey Key, Guid CampaignId, Guid? CampaignSellerId,
    Guid? BuyerUserId, CommerceContext Commerce, string Market, string Currency, string Channel, DateTimeOffset EvaluatedAt,
    bool HasCart, Guid? CartId, int? CartVersion, PromotionConditionNode Node,
    IReadOnlySet<Guid> AuthorizedSellers, IReadOnlyList<EligibilityPurchase> Purchases,
    EligibilityCartSelection? CartSelection = null);
internal sealed record EligibilityFactValue(EligibilityHistory? History = null,
    IReadOnlySet<string>? Shipping = null, Guid? PaymentMethod = null, DateTimeOffset? LocalTime = null,
    IReadOnlyList<CampaignEligibilitySourceVersion>? Versions = null);

// Implementations belong to the owner-contract adapters in Promotion infrastructure.
// This is a batch port for authoritative facts, not a caller-supplied payload.
// A missing provider or result means Unknown. No placeholder implementation is registered.
internal interface IEligibilityContextFactSource
{
    IReadOnlySet<string> Facts { get; }
    Task<IReadOnlyDictionary<EligibilityFactKey, EligibilityFactValue>> ReadAsync(
        IReadOnlyList<EligibilityFactRequest> requests, CancellationToken token);
}

internal sealed class EligibilityContextFactLoader(IEnumerable<IEligibilityContextFactSource> sources)
{
    private static readonly HashSet<string> ExternalFacts = new(StringComparer.Ordinal)
    {
        "first_purchase", "history_order_count", "history_purchase_amount",
        "shipping_method", "payment_method", "weekday", "clock_range"
    };

    internal static IReadOnlyList<EligibilityFactRequest> Requests(IReadOnlyList<EligibilityRuleWork> work,
        CommerceContext commerce, DateTimeOffset at, IReadOnlyDictionary<Guid, (Guid? CartId, int? CartVersion)> carts,
        IReadOnlyDictionary<Guid, EligibilityCartSelection?>? selections = null)
    {
        var output = new List<EligibilityFactRequest>();
        foreach (var rule in work)
        {
            var sellers = rule.Facts.AuthorizedSellers ?? rule.Facts.Purchases.Select(x => x.SellerId).ToHashSet();
            var cart = carts.GetValueOrDefault(rule.Key.ContextId);
            foreach (var node in rule.Nodes)
            {
                var fact = node.PredicateFact;
                if (fact is null || !ExternalFacts.Contains(fact)) continue;
                if ((fact is "first_purchase" or "history_order_count" or "history_purchase_amount")
                    && (rule.BuyerUserId is null || rule.BuyerUserId == Guid.Empty)) continue;
                if ((fact is "shipping_method" or "payment_method") && !rule.Facts.HasCart) continue;
                var seller = node.ScopeSellerId ?? rule.CampaignSellerId;
                if (seller is Guid owner && !sellers.Contains(owner)) continue;
                var scope = seller is Guid singleSeller ? new HashSet<Guid> { singleSeller } : sellers;
                var lines = rule.Facts.Purchases.Where(x => scope.Contains(x.SellerId)).ToArray();
                output.Add(new(new(rule.Key, node.NodeId), rule.CampaignId, rule.CampaignSellerId,
                    rule.BuyerUserId, commerce, rule.Facts.Market, rule.Facts.Currency, rule.Channel, at,
                    rule.Facts.HasCart, cart.CartId, cart.CartVersion, node, scope, lines, selections?.GetValueOrDefault(rule.Key.ContextId)));
            }
        }
        return output;
    }

    internal async Task<IReadOnlyDictionary<EligibilityFactKey, EligibilityFactValue>> ReadAsync(
        IReadOnlyList<EligibilityFactRequest> requests, CancellationToken token, Action? verifyScope = null)
    {
        token.ThrowIfCancellationRequested();
        verifyScope?.Invoke();
        var result = new Dictionary<EligibilityFactKey, EligibilityFactValue>();
        var readers = sources.ToArray();
        var byFact = readers.SelectMany(r => r.Facts.Select(f => (Fact: f, Reader: r)))
            .ToLookup(x => x.Fact, x => x.Reader, StringComparer.Ordinal);
        foreach (var group in requests.Where(r => byFact[r.Node.PredicateFact!].Count() == 1)
            .GroupBy(r => byFact[r.Node.PredicateFact!].Single()))
        {
            token.ThrowIfCancellationRequested();
            verifyScope?.Invoke();
            var batch = group.ToArray();
            var expected = batch.Select(r => r.Key).ToHashSet();
            IReadOnlyDictionary<EligibilityFactKey, EligibilityFactValue> loaded;
            try { loaded = await group.Key.ReadAsync(batch, token); }
            catch (ContractOperationException) when (!token.IsCancellationRequested) { continue; }
            catch (TimeoutException) when (!token.IsCancellationRequested) { continue; }
            token.ThrowIfCancellationRequested();
            verifyScope?.Invoke();
            // Owner failures remain missing; a foreign/extra key cannot enter the decision.
            if (loaded.Keys.Any(key => !expected.Contains(key))) continue;
            var byKey = batch.ToDictionary(r => r.Key);
            foreach (var pair in loaded)
            {
                // The time reader may choose an offset, but not a different instant.
                if (pair.Value.LocalTime is { } local && local != byKey[pair.Key].EvaluatedAt) continue;
                result.Add(pair.Key, pair.Value);
            }
        }
        token.ThrowIfCancellationRequested();
        verifyScope?.Invoke();
        return result;
    }

    internal static (EligibilityFacts Facts, IReadOnlyList<CampaignEligibilitySourceVersion> Versions) Apply(
        EligibilityRuleWork rule, IReadOnlyDictionary<EligibilityFactKey, EligibilityFactValue> results)
    {
        var history = new Dictionary<Guid, EligibilityHistory>();
        var shipping = new Dictionary<Guid, IReadOnlySet<string>>();
        var times = new Dictionary<Guid, DateTimeOffset>();
        var payments = new Dictionary<Guid, Guid>();
        var versions = new List<CampaignEligibilitySourceVersion>();
        foreach (var node in rule.Nodes)
        {
            if (!results.TryGetValue(new(rule.Key, node.NodeId), out var value)) continue;
            var valid = false;
            switch (node.PredicateFact)
            {
                case "first_purchase":
                case "history_order_count":
                case "history_purchase_amount":
                    if (value.History is { } past && past.OrderCount is not < 0 && past.NetSpend is not < 0)
                    {
                        history[node.NodeId] = past;
                        valid = true;
                    }
                    break;
                case "shipping_method":
                    if (value.Shipping is { Count: > 0 } methods && methods.All(x => !string.IsNullOrWhiteSpace(x)))
                    {
                        shipping[node.NodeId] = methods;
                        valid = true;
                    }
                    break;
                case "payment_method":
                    if (value.PaymentMethod is Guid method && method != Guid.Empty)
                    {
                        payments[node.NodeId] = method;
                        valid = true;
                    }
                    break;
                case "weekday":
                case "clock_range":
                    if (value.LocalTime is DateTimeOffset local)
                    {
                        times[node.NodeId] = local;
                        valid = true;
                    }
                    break;
            }
            if (valid && value.Versions is { } stamps)
                versions.AddRange(stamps.Where(x => x.NodeId == node.NodeId
                    && !string.IsNullOrWhiteSpace(x.Authority) && !string.IsNullOrWhiteSpace(x.Reference)));
        }
        return (rule.Facts with
        {
            History = history, Shipping = shipping, LocalTime = null, PaymentMethod = null,
            NodeLocalTimes = times, NodePaymentMethods = payments
        }, versions.Distinct().OrderBy(x => x.NodeId).ThenBy(x => x.Authority, StringComparer.Ordinal)
            .ThenBy(x => x.Reference, StringComparer.Ordinal).ThenBy(x => x.Version, StringComparer.Ordinal).ToArray());
    }
}
