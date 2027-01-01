using Microsoft.Extensions.Configuration;
using Tooba.Tax.Contracts.Ports;
using Tooba.Order.Contracts.FinancialLifecycle;
using Tooba.Order.Contracts.Returns;

namespace Tooba.Returns.Infrastructure.Evaluators;

/// <summary>Classification of an Order-owner history read. Only an explicit legacy answer may use legacy money
/// once H2 is registered. NotConfigured is the pre-V2 deployment state, not proof of legacy for a V2 order.</summary>
public enum HistoricalReturnBasisStatus
{
    /// <summary>Unknown, unauthorized, ambiguous or inconsistent original evidence.</summary>
    Denied = 0,
    /// <summary>No H2 producer registered; V2 rollout must remain disabled.</summary>
    NotConfigured = 1,
    /// <summary>Owner proved that this order is legacy.</summary>
    Legacy = 2,
    /// <summary>Exact accepted seller history and independent original paid evidence.</summary>
    Verified = 3,
}

/// <summary>Owner-authenticated original facts, not permission to refund or proof of the remaining money ceiling.</summary>
public sealed record HistoricalReturnBasis(HistoricalReturnBasisStatus Status,
    OrderHistoricalFinancialSnapshot? History = null, OrderHistoricalSellerFinancialSnapshot? Seller = null,
    OrderHistoricalPaymentEvidence? Payment = null, OrderHistoricalPaidSellerAllocation? PaidSeller = null,
    TaxHistoricalReturnEvidence? OriginalTax = null);

/// <summary>Returns H2 consumer. Does not read another module's database or substitute catalog/pricing data.
/// The owning Order read must independently authorize the current actor/service and verify the canonical snapshot.</summary>
public sealed class HistoricalReturnBasisReader(IEnumerable<IOrderHistoricalFinancialReader> readers, IConfiguration? configuration = null,
    IEnumerable<ITaxHistoricalReturnEvidenceReader>? originalTaxReaders = null)
{
    /// <summary>Whether an H2 provider is registered; absence is pre-V2 only.</summary>
    public bool HasProvider => readers.Any() || string.Equals(configuration?["Returns:RequireHistoricalOrderClassification"], "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Exact single seller; caller must first validate the physical order identity and caller authority.</summary>
    public async Task<HistoricalReturnBasis> ReadAsync(OrderReturnContextSnapshot order, CancellationToken token)
    {
        var providers = readers.Take(2).ToArray();
        if (providers.Length == 0) return new(HasProvider ? HistoricalReturnBasisStatus.Denied : HistoricalReturnBasisStatus.NotConfigured);
        if (providers.Length != 1 || order.CheckoutId == Guid.Empty || order.SellerOrderId == Guid.Empty)
            return new(HistoricalReturnBasisStatus.Denied);
        var reply = await providers[0].ReadAsync(new ReadOrderHistoricalFinancialRequest(order.CheckoutId,
            OrderHistoricalFinancialReadScope.SellerOrders, [order.SellerOrderId]), token);
        var basis = Validate(order, reply);
        if (basis.Status != HistoricalReturnBasisStatus.Verified || basis.Seller is not { } seller ||
            basis.History is not { } history || (!seller.Lines.Any(x => x.Taxes.Any(t => t.TaxMinor > 0)) &&
            !seller.ShippingGroups.Any(x => x.Taxes.Any(t => t.TaxMinor > 0)))) return basis;
        var taxProviders = originalTaxReaders?.Take(2).ToArray() ?? [];
        if (taxProviders.Length != 1) return basis;
        var lookup = new TaxHistoricalReturnEvidenceLookup(history.CheckoutId, seller.SellerOrderId, seller.SellerPartyId,
            history.SnapshotFingerprint);
        var evidence = await taxProviders[0].ReadAsync(lookup, token);
        return HistoricalReturnTaxBinder.Matches(basis, evidence) ? basis with { OriginalTax = evidence } : basis;
    }

    /// <summary>Validates the exact paid destinations of the authorized single seller, without re-hashing or
    /// recalculating the accepted Order snapshot. Missing independent payment is never an assumed zero.</summary>
    public static HistoricalReturnBasis Validate(OrderReturnContextSnapshot order, OrderHistoricalFinancialReadResult? result)
    {
        try { return ValidateCore(order, result); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or OverflowException or NullReferenceException)
        { return new(HistoricalReturnBasisStatus.Denied); }
    }

    private static HistoricalReturnBasis ValidateCore(OrderReturnContextSnapshot order, OrderHistoricalFinancialReadResult? result)
    {
        var denied = new HistoricalReturnBasis(HistoricalReturnBasisStatus.Denied);
        if (result is null) return denied;
        if (result.Status == OrderHistoricalFinancialStatus.Legacy && result.History is null && result.Payment is null)
            return new(HistoricalReturnBasisStatus.Legacy);
        if (result.Status != OrderHistoricalFinancialStatus.VerifiedV2 || result.History is not { } history ||
            result.Payment is not { } payment || history.SchemaVersion != 1 || history.CheckoutId != order.CheckoutId ||
            history.Sellers is not { Count: 1 } || payment.Sellers is not { Count: 1 } ||
            history.Scope is not { } scope || scope.StoreId == Guid.Empty || !Present(scope.DeploymentId) ||
            !Present(scope.Edition) || !Present(scope.Market) || history.AcceptedAt == default || history.PolicyVersion <= 0 ||
            !Present(history.AcceptanceReference) || history.FundingRounding is not { Count: 0 } ||
            history.CurrencyScale is < 0 or > 4 || history.Currency != order.Currency ||
            history.PaymentMethodId == Guid.Empty || !Present(history.SnapshotFingerprint) ||
            !Present(history.PayableFingerprint) || !Present(history.PolicyFingerprint) ||
            history.IsNoEligible != (history.Claim is null) ||
            payment.CheckoutId != history.CheckoutId || payment.PaymentMethodId != history.PaymentMethodId ||
            payment.Currency != history.Currency || payment.CurrencyScale != history.CurrencyScale ||
            payment.AcceptedSnapshotFingerprint != history.SnapshotFingerprint ||
            !Present(payment.OwnerReceiptReference) || !Present(payment.PaymentEvidenceFingerprint))
            return denied;

        var seller = history.Sellers[0];
        var paid = payment.Sellers[0];
        if (seller.SellerOrderId != order.SellerOrderId || seller.SellerPartyId != order.SellerPartyId ||
            paid.SellerOrderId != seller.SellerOrderId || !Present(seller.SellerSnapshotFingerprint) ||
            seller.PayableMinor < 0 || paid.PaidMinor != seller.PayableMinor ||
            seller.Lines is not { Count: > 0 and <= 4096 } || paid.Slices is not { Count: <= 16384 } ||
            seller.ShippingGroups is not { Count: <= 4096 } || seller.OtherCharges is not { Count: <= 4096 } ||
            (payment.IsVerifiedZeroPayable
                ? payment.PaymentId is not null || payment.AttemptId is not null || paid.PaidMinor != 0
                : payment.PaymentId is null || payment.PaymentId == Guid.Empty ||
                  payment.AttemptId is null || payment.AttemptId == Guid.Empty))
            return denied;

        // Tax is a separate destination, not part of net merchandise. A gift's economic amount is distinct from
        // zero buyer consideration. Exact zero destinations may omit a Payment slice; positive destinations cannot.
        var expected = new Dictionary<Destination, long>();
        var taxIds = new Dictionary<Guid, Destination>();
        foreach (var line in seller.Lines)
        {
            if (line.OrderLineId == Guid.Empty || line.OfferId == Guid.Empty || line.Quantity is not { } quantity ||
                quantity.UnitOfMeasureId == Guid.Empty || quantity.Scale is < 0 or > 6 ||
                quantity.QuantityScaled <= 0 || quantity.StepScaled is <= 0 ||
                quantity.StepScaled is { } step && quantity.QuantityScaled % step != 0 ||
                line.Kind is not (OrderHistoricalLineKind.PaidItem or OrderHistoricalLineKind.PaidBundle
                    or OrderHistoricalLineKind.GiftItem or OrderHistoricalLineKind.GiftBundle) ||
                !Amounts(line.OriginalMinor, line.DiscountMinor, line.NetMinor))
                return denied;
            var gift = line.Kind is OrderHistoricalLineKind.GiftItem or OrderHistoricalLineKind.GiftBundle;
            var bundle = line.Kind is OrderHistoricalLineKind.PaidBundle or OrderHistoricalLineKind.GiftBundle;
            if (gift != (line.Gift is not null) || bundle != (line.Bundle is not null) ||
                !gift && (line.CartLineId is null || line.CartLineId == Guid.Empty || line.PriceId is null || line.PriceId == Guid.Empty) ||
                gift && (history.IsNoEligible || line.OriginalMinor != 0 || line.DiscountMinor != 0 || line.NetMinor != 0 || line.Gift!.GiftRowId == Guid.Empty ||
                    line.Gift.EffectiveCommitmentId == Guid.Empty || line.Gift.EconomicCostMinor < 0) ||
                bundle && (line.Bundle!.BundleId == Guid.Empty || line.Bundle.BundleRevision <= 0 ||
                    !Present(line.Bundle.CompositionFingerprint) || line.Bundle.Components is not { Count: > 0 } ||
                    line.Bundle.Components.Any(c => c.ComponentId == Guid.Empty || c.OfferId == Guid.Empty ||
                        c.InventoryReservationId == Guid.Empty || !Present(c.InventoryReceiptReference)) ||
                    line.Bundle.Components.Select(c => c.ComponentId).Distinct().Count() != line.Bundle.Components.Count))
                return denied;
            var dest = new Destination(line.OrderLineId, null, null, null);
            if (!expected.TryAdd(dest, line.NetMinor) || !AddTaxes(dest, line.Taxes, gift)) return denied;
        }
        var originalLineIds = seller.Lines.Select(x => x.OrderLineId).ToHashSet();
        foreach (var shipping in seller.ShippingGroups)
        {
            var dest = new Destination(null, shipping.OrderShippingGroupId, null, null);
            if (shipping.OrderShippingGroupId == Guid.Empty || shipping.SourceShippingGroupId == Guid.Empty ||
                !Present(shipping.MethodCode) || !Present(shipping.AcceptedQuoteVersion) ||
                shipping.OrderLineIds is not { Count: > 0 and <= 4096 } ||
                shipping.OrderLineIds.Distinct().Count() != shipping.OrderLineIds.Count ||
                shipping.OrderLineIds.Any(id => !originalLineIds.Contains(id)) ||
                !Amounts(shipping.OriginalMinor, shipping.DiscountMinor, shipping.NetMinor) ||
                !expected.TryAdd(dest, shipping.NetMinor) || !AddTaxes(dest, shipping.Taxes, false)) return denied;
        }
        foreach (var charge in seller.OtherCharges)
        {
            var dest = new Destination(null, null, charge.ChargeId, null);
            if (charge.ChargeId == Guid.Empty || !Present(charge.OwnerReference) || charge.AmountMinor < 0 ||
                !expected.TryAdd(dest, charge.AmountMinor) || !AddTaxes(dest, charge.Taxes, false)) return denied;
        }
        if (expected.Values.Aggregate((Int128)0, (sum, amount) => sum + amount) != seller.PayableMinor)
            return denied;

        var actual = new Dictionary<Destination, Int128>();
        var allocationIds = new HashSet<Guid>();
        foreach (var slice in paid.Slices)
        {
            var dest = new Destination(slice.OrderLineId, slice.OrderShippingGroupId, slice.OtherChargeId, slice.TaxSliceId);
            // The owner may use a tax-only destination ID; resolve it only by its unique original tax identity.
            if (slice.TaxSliceId is { } tax && slice.OrderLineId is null && slice.OrderShippingGroupId is null &&
                slice.OtherChargeId is null)
            {
                if (!taxIds.TryGetValue(tax, out dest)) return denied;
            }
            if (slice.AllocationId == Guid.Empty || !allocationIds.Add(slice.AllocationId) || slice.PaidMinor < 0 ||
                !expected.ContainsKey(dest)) return denied;
            actual[dest] = actual.GetValueOrDefault(dest) + slice.PaidMinor;
        }
        if (expected.Any(x => actual.GetValueOrDefault(x.Key) != x.Value)) return denied;
        return new(HistoricalReturnBasisStatus.Verified, history, seller, payment, paid);

        bool AddTaxes(Destination dest, IReadOnlyList<OrderHistoricalTaxSlice> taxes, bool gift)
        {
            if (taxes is not { Count: <= 4096 }) return false;
            foreach (var tax in taxes)
            {
                if (tax.TaxSliceId == Guid.Empty || !taxIds.TryAdd(tax.TaxSliceId, dest with { Tax = tax.TaxSliceId }) || tax.RuleId == Guid.Empty ||
                    !Present(tax.RuleVersion) || !Present(tax.PolicyReference) || !Present(tax.Outcome) ||
                    tax.TaxExclusiveMinor < 0 || tax.TaxMinor < 0 || gift && tax.TaxMinor != 0 ||
                    !expected.TryAdd(dest with { Tax = tax.TaxSliceId }, tax.TaxMinor)) return false;
            }
            return true;
        }
    }

    private static bool Present(string? value) => !string.IsNullOrWhiteSpace(value);
    private static bool Amounts(long original, long discount, long net) =>
        original >= 0 && discount >= 0 && discount <= original && original - discount == net;
    private readonly record struct Destination(Guid? Line, Guid? Shipping, Guid? Other, Guid? Tax);
}
