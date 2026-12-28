using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Errors;
using Tooba.Order.Contracts.Shipping;
using Tooba.Payment.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;

namespace Tooba.Promotion.Infrastructure.Directories;

// Request-local owner evidence. No price, payment execution, selection write or coupon lookup.
internal sealed record CampaignCompositionSelections(CampaignCompositionSelectionEvidence Evidence,
    IReadOnlyDictionary<Guid, string> ShippingMembership);

internal static class CampaignCompositionSelectionReader
{
    internal static async Task<CampaignCompositionSelections?> ReadAsync(Guid cartId, int cartVersion,
        IReadOnlyDictionary<Guid, (Guid SellerId, string Currency)> authorizedLines,
        CampaignSelectedPaymentMethod? selectedPayment, long? shippingRevision,
        IPromotionShippingSelectionReader? shipping, IPromotionPaymentMethodSelectionReader? payment,
        CampaignRewardWorkBudget budget, Action requireScope, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        requireScope();
        if (cartId == Guid.Empty || cartVersion <= 0 || shippingRevision is <= 0
            || selectedPayment is not null && (selectedPayment.CartId != cartId || selectedPayment.CartVersion != cartVersion
                || selectedPayment.MethodId == Guid.Empty || !authorizedLines.Values.Any(l => l.Currency == selectedPayment.Currency)))
            return null;

        IReadOnlyList<CampaignCompositionShippingGroup> groups = [];
        IReadOnlyDictionary<Guid, string> membership = new Dictionary<Guid, string>();
        if (shippingRevision is long revision)
        {
            if (shipping is null) return null;
            var key = new PromotionShippingSelectionKey(cartId, cartVersion);
            IReadOnlyList<PromotionShippingSelection> rows;
            try { rows = await shipping.ReadAsync([key], token); }
            catch (Exception ex) when (!token.IsCancellationRequested && CampaignSelectionFactSource.Unavailable(ex)) { return null; }
            token.ThrowIfCancellationRequested();
            requireScope();
            if (rows is not { Count: 1 } || rows[0] is not { } selected || selected.Key != key) return null;
            if (selected.SelectionRevision != revision)
                throw new SemanticException(new SemanticError(CartErrorCodes.VersionConflict));
            if (selected.Groups is null) return null;
            budget.ChargeWork(selected.Groups.Count);
            foreach (var group in selected.Groups)
            {
                token.ThrowIfCancellationRequested();
                if (group is null || group.LineIds is null || group.MethodCode is null) return null;
                budget.ChargeWork(group.LineIds.Count);
                budget.ChargePayload(4L * group.MethodCode.Length + 16L * group.LineIds.Count);
            }
            var checkedMembership = CampaignSelectionFactSource.ValidateMembership(selected, new(authorizedLines, null));
            // The current Order contract has no explicit non-shippable-line proof.
            // Do not infer excluded/free shipping or accept a partial saved selection.
            if (checkedMembership is null || checkedMembership.Count != authorizedLines.Count) return null;
            membership = new System.Collections.ObjectModel.ReadOnlyDictionary<Guid, string>(
                checkedMembership.ToDictionary(p => p.Key, p => p.Value));
            groups = Array.AsReadOnly(selected.Groups.Select(g => new CampaignCompositionShippingGroup(
                g.GroupId, g.SellerId, g.Currency, g.MethodCode, Array.AsReadOnly(g.LineIds.ToArray()))).OrderBy(g => g.GroupId).ToArray());
        }
        if (selectedPayment is not null)
        {
            if (payment is null) return null;
            budget.ChargeWork(1);
            IReadOnlyList<Guid> resolved;
            try { resolved = await payment.ResolveSelectableAsync([selectedPayment.MethodId], token); }
            catch (Exception ex) when (!token.IsCancellationRequested && CampaignSelectionFactSource.Unavailable(ex)) { return null; }
            token.ThrowIfCancellationRequested();
            requireScope();
            if (!ExactPayment(resolved, selectedPayment.MethodId)) return null;
        }
        return new(new(cartId, cartVersion, selectedPayment, shippingRevision, groups), membership);
    }

    internal static bool ExactPayment(IReadOnlyList<Guid>? resolved, Guid expected) =>
        expected != Guid.Empty && resolved is { Count: 1 } && resolved[0] == expected;

    // Final owner read, including explicit choices not referenced by any eligibility rule.
    internal static async Task<bool> VerifyAsync(CampaignCompositionSelectionEvidence evidence,
        IPromotionShippingSelectionReader? shipping, IPromotionPaymentMethodSelectionReader? payment,
        Action requireScope, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        requireScope();
        if (evidence.ShippingSelectionRevision is long revision)
        {
            if (shipping is null || await shipping.ReadRevisionAsync(new(evidence.CartId, evidence.CartVersion), token) != revision)
                return false;
            token.ThrowIfCancellationRequested();
            requireScope();
        }
        if (evidence.Payment is { } choice)
        {
            if (payment is null || !ExactPayment(await payment.ResolveSelectableAsync([choice.MethodId], token), choice.MethodId))
                return false;
            token.ThrowIfCancellationRequested();
            requireScope();
        }
        return true;
    }
}
