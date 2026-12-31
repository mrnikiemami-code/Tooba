using System.Data.Common;
using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.Shipping;
using Tooba.Payment.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed class CampaignSelectionFactSource(ICurrentCommerceContext commerce, ICurrentStoreCommerceContext storeCommerce,
    IPromotionShippingSelectionReader shipping, IPromotionPaymentMethodSelectionReader payment) : IEligibilityContextFactSource
{
    internal const string ShippingAuthority = CampaignSelectionAuthorities.Shipping;
    internal const string PaymentAuthority = CampaignSelectionAuthorities.Payment;
    public IReadOnlySet<string> Facts { get; } = new HashSet<string>(StringComparer.Ordinal) { "shipping_method", "payment_method" };

    public async Task<IReadOnlyDictionary<EligibilityFactKey, EligibilityFactValue>> ReadAsync(
        IReadOnlyList<EligibilityFactRequest> requests, CancellationToken token)
    {
        var current = EligibilityCommerceScope.Require(commerce);
        var store = storeCommerce.Current ?? throw new InvalidOperationException(EligibilityInvariantDiagnostics.SelectionCommerceUnresolved);
        var valid = requests.Where(r => CampaignTimeFactSource.MatchesScope(r, current, store)
            && r.HasCart && r.CartId is Guid id && id != Guid.Empty && r.CartVersion >= 0
            && r.CartSelection is not null && r.Purchases.Count > 0
            && r.Purchases.All(p => r.AuthorizedSellers.Contains(p.SellerId)
                && r.CartSelection.Lines.TryGetValue(p.LineId, out var line)
                && line.SellerId == p.SellerId && line.Currency == r.Currency)).ToArray();
        var result = new Dictionary<EligibilityFactKey, EligibilityFactValue>();
        // S14 preloads explicit owner choices once for all currencies. A missing
        // choice in that complete request is Unknown, never a legacy fallback.
        foreach (var request in valid.Where(r => r.CartSelection!.Composition is not null))
        {
            token.ThrowIfCancellationRequested();
            var proof = request.CartSelection!.Composition!;
            var evidence = proof.Evidence;
            if (request.CartId != evidence.CartId || request.CartVersion != evidence.CartVersion) continue;
            if (request.Node.PredicateFact == "shipping_method" && evidence.ShippingSelectionRevision is long revision
                && request.Purchases.All(p => proof.ShippingMembership.ContainsKey(p.LineId)))
                result.Add(request.Key, new(Shipping: request.Purchases.Select(p => proof.ShippingMembership[p.LineId])
                    .ToHashSet(StringComparer.Ordinal), Versions:
                    [new(request.Node.NodeId, ShippingAuthority, evidence.CartId.ToString("D"), revision.ToString(CultureInfo.InvariantCulture))]));
            if (request.Node.PredicateFact == "payment_method" && evidence.Payment is { } selected
                && selected.Currency == request.Currency && request.CartSelection.PaymentMethodId == selected.MethodId)
                result.Add(request.Key, new(PaymentMethod: selected.MethodId, Versions:
                    [new(request.Node.NodeId, PaymentAuthority, selected.MethodId.ToString("D"), null)]));
        }
        var shippingRequests = valid.Where(r => r.CartSelection!.Composition is null && r.Node.PredicateFact == "shipping_method").ToArray();
        var keys = shippingRequests.Select(Key).Distinct().ToArray();
        if (keys.Length is > 0 and <= 40)
        {
            IReadOnlyList<PromotionShippingSelection> selections = [];
            try { selections = await shipping.ReadAsync(keys, token); }
            catch (Exception ex) when (!token.IsCancellationRequested && Unavailable(ex)) { }
            if (selections.All(x => keys.Contains(x.Key)) && selections.Select(x => x.Key).Distinct().Count() == selections.Count)
            {
                var byKey = selections.ToDictionary(x => x.Key);
                // Validate the complete saved membership once per authorized cart snapshot.
                foreach (var batch in shippingRequests.GroupBy(r => (Key: Key(r), Context: r.Key.Rule.ContextId)))
                {
                    if (!byKey.TryGetValue(batch.Key.Key, out var selection)) continue;
                    var membership = ValidateMembership(selection, batch.First().CartSelection!);
                    if (membership is null) continue;
                    foreach (var request in batch)
                    {
                        if (request.Purchases.Any(p => !membership.ContainsKey(p.LineId))) continue;
                        var methods = request.Purchases.Select(p => membership[p.LineId]).ToHashSet(StringComparer.Ordinal);
                        result.Add(request.Key, new(Shipping: methods, Versions:
                            [new(request.Node.NodeId, ShippingAuthority, batch.Key.Key.CartId.ToString("D"),
                                selection.SelectionRevision.ToString(CultureInfo.InvariantCulture))]));
                    }
                }
            }
        }
        var paymentRequests = valid.Where(r => r.CartSelection!.Composition is null && r.Node.PredicateFact == "payment_method"
            && r.CartSelection!.PaymentMethodId is Guid method && method != Guid.Empty).ToArray();
        var ids = paymentRequests.Select(r => r.CartSelection!.PaymentMethodId!.Value).Distinct().ToArray();
        if (ids.Length is > 0 and <= 40)
        {
            IReadOnlyList<Guid> resolved = [];
            try { resolved = await payment.ResolveSelectableAsync(ids, token); }
            catch (Exception ex) when (!token.IsCancellationRequested && Unavailable(ex)) { }
            if (resolved.All(id => ids.Contains(id)) && resolved.Distinct().Count() == resolved.Count)
            {
                var known = resolved.ToHashSet();
                foreach (var request in paymentRequests)
                {
                    var method = request.CartSelection!.PaymentMethodId!.Value;
                    if (!known.Contains(method)) continue;
                    result.Add(request.Key, new(PaymentMethod: method, Versions:
                        [new(request.Node.NodeId, PaymentAuthority, method.ToString("D"), null)]));
                }
            }
        }
        if (!ReferenceEquals(current, commerce.Current) || !ReferenceEquals(store, storeCommerce.Current))
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.SelectionCommerceChanged);
        return result;
    }

    private static PromotionShippingSelectionKey Key(EligibilityFactRequest request) =>
        new(request.CartId!.Value, request.CartVersion!.Value);

    internal static IReadOnlyDictionary<Guid, string>? ValidateMembership(PromotionShippingSelection selection,
        EligibilityCartSelection cart)
    {
        if (selection.SelectionRevision <= 0 || selection.Groups.Count == 0) return null;
        var groups = new HashSet<Guid>();
        var membership = new Dictionary<Guid, string>();
        foreach (var group in selection.Groups)
        {
            if (group.GroupId == Guid.Empty || !groups.Add(group.GroupId) || group.SellerId == Guid.Empty
                || group.LineIds.Count == 0 || string.IsNullOrWhiteSpace(group.MethodCode)
                || group.MethodCode != group.MethodCode.Trim()) return null;
            foreach (var lineId in group.LineIds)
            {
                if (!cart.Lines.TryGetValue(lineId, out var line) || line.SellerId != group.SellerId
                    || line.Currency != group.Currency || !membership.TryAdd(lineId, group.MethodCode)) return null;
            }
        }
        return membership;
    }

    internal static bool Unavailable(Exception ex) =>
        ex is ContractOperationException or SemanticException or TimeoutException or DbException;
}
