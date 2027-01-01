using System.Security.Cryptography;
using System.Text;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Payment.Contracts.FinancialLifecycle;

namespace Tooba.Order.Infrastructure.Checkout.Persistence;

/// <summary>Original H2 -> exact Payment consideration vector. No current price, gift valuation, reconstructed
/// taxes or live stock authorization. Deliberately not registered until owner freeze and live dispatch approval.</summary>
internal sealed class OrderPaymentV2PayableReader(OrderPromotionCheckoutCaptureStore captures,
    OrderPromotionCheckoutFinalizationStore finalization, ICurrentAuthenticatedUser user,
    int maximumCartLines, int maximumCaptureBytes, int maximumHistoryBytes, int rowBudget) : IOrderPaymentV2PayableReader
{
    public async Task<PaymentV2PayableMaterial?> ReadOriginalAsync(PaymentV2InitiationLookup lookup, CancellationToken token)
    {
        if (!user.IsAuthenticated || user.UserId is not Guid actor || actor == Guid.Empty || lookup is null || lookup.PaymentMethodId == Guid.Empty)
            return null;
        var key = new OrderPromotionReserveLookup(lookup.OperationId, lookup.IntentId, lookup.ClaimId,
            lookup.CheckoutId, lookup.CartId);
        var original = await captures.ReadOwnedAsync(key, actor, maximumCaptureBytes, token);
        if (original is null) return null;
        var committed = await finalization.ReadCommittedAsync(original, maximumCartLines, maximumHistoryBytes,
            rowBudget, token);
        if (committed is not { History: { } h } || h.PaymentMethodId != lookup.PaymentMethodId
            || h.SnapshotFingerprint != lookup.AcceptedSnapshotFingerprint || h.Sellers.Count == 0)
            return null;
        try
        {
            var sellers = new List<PaymentV2SellerAllocation>();
            foreach (var seller in h.Sellers.OrderBy(x => x.SellerOrderId))
            {
                var slices = new List<PaymentV2AllocationSlice>();
                void Add(Guid? line, Guid? group, Guid? charge, Guid? tax, long amount)
                {
                    if (amount < 0) throw new InvalidOperationException("payment.v2.negative_slice");
                    var identity = $"payment-v2:{lookup.OperationId:N}:{seller.SellerOrderId:N}:{line:N}:{group:N}:{charge:N}:{tax:N}";
                    var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(identity)).AsSpan(0, 16));
                    slices.Add(new(id, line, group, charge, tax, amount, null, null));
                }
                foreach (var line in seller.Lines.OrderBy(x => x.OrderLineId))
                {
                    Add(line.OrderLineId, null, null, null, line.NetMinor);
                    foreach (var tax in line.Taxes.OrderBy(x => x.TaxSliceId)) Add(line.OrderLineId, null, null, tax.TaxSliceId, tax.TaxMinor);
                }
                foreach (var group in seller.ShippingGroups.OrderBy(x => x.OrderShippingGroupId))
                {
                    Add(null, group.OrderShippingGroupId, null, null, group.NetMinor);
                    foreach (var tax in group.Taxes.OrderBy(x => x.TaxSliceId)) Add(null, group.OrderShippingGroupId, null, tax.TaxSliceId, tax.TaxMinor);
                }
                foreach (var charge in seller.OtherCharges.OrderBy(x => x.ChargeId))
                {
                    Add(null, null, charge.ChargeId, null, charge.AmountMinor);
                    foreach (var tax in charge.Taxes.OrderBy(x => x.TaxSliceId)) Add(null, null, charge.ChargeId, tax.TaxSliceId, tax.TaxMinor);
                }
                if (slices.Count == 0 || slices.Count > rowBudget || slices.Sum(x => x.PayableMinor) != seller.PayableMinor)
                    return null;
                sellers.Add(new(seller.SellerOrderId, seller.PayableMinor, null, slices));
            }
            if (sellers.Sum(x => (long)x.Slices.Count) > rowBudget
                || sellers.SelectMany(x => x.Slices).Select(x => x.AllocationId).Distinct().Count() != sellers.Sum(x => x.Slices.Count))
                return null;
            var total = sellers.Sum(x => x.PayableMinor);
            if (total != original.Envelope.Capture.AcceptedPayableMinor) return null;
            return new(lookup, actor, h.Scope.StoreId, h.Currency, h.CurrencyScale, total, sellers);
        }
        catch (OverflowException) { return null; }
        catch (InvalidOperationException) { return null; }
    }
}
