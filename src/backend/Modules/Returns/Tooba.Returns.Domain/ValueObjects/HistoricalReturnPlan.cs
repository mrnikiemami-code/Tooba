using System.Text.Json;

namespace Tooba.Returns.Domain.ValueObjects;

/// <summary>Immutable Returns-owned claim against exact historical paid allocations. Not refund authority.</summary>
public sealed record HistoricalReturnPlan(Guid CheckoutId, Guid SellerOrderId, string SnapshotFingerprint,
    string SellerFingerprint, string PaymentFingerprint, Guid? PaymentId, Guid? PaymentAttemptId,
    string Currency, int CurrencyScale, Guid PolicyId, long PolicyVersion, string PolicyFingerprint, string D03Reference, string D06Reference,
    HistoricalReturnResidualRule ResidualRule, IReadOnlyList<HistoricalReturnLinePlan> Lines,
    IReadOnlyList<HistoricalReturnShippingPlan>? ShippingGroups = null)
{
    /// <summary>Frozen sum of the exact payment allocation intervals, in original minor units.</summary>
    public long TotalMinor()
    {
        var groupRows = ShippingGroups ?? [];
        if (groupRows.Count > 4096 || groupRows.Select(x => x.OrderShippingGroupId).Distinct().Count() != groupRows.Count)
            throw new ArgumentException("returns.history.shipping_groups");
        foreach (var group in groupRows) group.Validate(Lines);
        var allAllocations = Lines.SelectMany(x => x.PaidSlices.Select(s => s.AllocationId)
                .Concat(x.BuyerTax is null ? Array.Empty<Guid>() : new[] { x.BuyerTax.PaymentAllocationId }))
            .Concat(groupRows.SelectMany(x => x.AllPaid().Select(s => s.AllocationId))).ToArray();
        if (allAllocations.Distinct().Count() != allAllocations.Length)
            throw new ArgumentException("returns.history.duplicate_paid_allocation");
        return checked(Lines.Sum(x => x.AmountFor(x.RequestedQuantity, ResidualRule)) +
            groupRows.Sum(x => x.AllPaid().Sum(s => s.PaidMinor)));
    }

    /// <summary>Exact group paid destinations for reviewed full-member returns; no group is inferred from line money.</summary>
    public IReadOnlyList<HistoricalReturnPaidSlice> ReviewedShippingAllocations(IReadOnlyDictionary<Guid, decimal> accepted) =>
        (ShippingGroups ?? []).Where(x => x.AllAccepted(Lines, accepted)).SelectMany(x => x.AllPaid()).ToArray();

    /// <summary>Reviewed group amount (separate from per-line claims).</summary>
    public decimal ReviewedShippingMoney(IReadOnlyDictionary<Guid, decimal> accepted) =>
        Money(ReviewedShippingAllocations(accepted).Sum(x => x.PaidMinor));

    /// <summary>Reopening a rejected case may only reacquire its original intervals and whole-group claims,
    /// never a different free interval. The caller must hold the seller-order lock and exclude only this case.
    /// This does not grant a payment occurrence.</summary>
    public void EnsureCanReoccupy(IReadOnlyList<HistoricalReturnPlan> others)
    {
        _ = TotalMinor();
        foreach (var other in others)
        {
            _ = other.TotalMinor();
            if (CheckoutId != other.CheckoutId || SellerOrderId != other.SellerOrderId ||
                SnapshotFingerprint != other.SnapshotFingerprint || SellerFingerprint != other.SellerFingerprint ||
                PaymentFingerprint != other.PaymentFingerprint || PaymentId != other.PaymentId ||
                PaymentAttemptId != other.PaymentAttemptId || Currency != other.Currency || CurrencyScale != other.CurrencyScale ||
                PolicyId != other.PolicyId || PolicyVersion != other.PolicyVersion || PolicyFingerprint != other.PolicyFingerprint ||
                D03Reference != other.D03Reference || D06Reference != other.D06Reference || ResidualRule != other.ResidualRule)
                throw new ArgumentException("returns.history.reoccupy_binding");
            if ((ShippingGroups ?? []).Any(g => (other.ShippingGroups ?? []).Any(o => o.OrderShippingGroupId == g.OrderShippingGroupId)))
                throw new ArgumentException("returns.history.reoccupy_shipping");
            foreach (var line in Lines)
            {
                var sibling = other.Lines.SingleOrDefault(x => x.OrderLineId == line.OrderLineId);
                if (sibling is null) continue;
                if (sibling.OfferId != line.OfferId || sibling.UnitOfMeasureId != line.UnitOfMeasureId ||
                    sibling.Scale != line.Scale || sibling.Step != line.Step || sibling.OriginalQuantity != line.OriginalQuantity ||
                    sibling.InventoryReservationId != line.InventoryReservationId || sibling.InventoryReceiptReference != line.InventoryReceiptReference ||
                    sibling.GiftRowId != line.GiftRowId || sibling.GiftCommitmentId != line.GiftCommitmentId ||
                    !sibling.PaidSlices.SequenceEqual(line.PaidSlices) || sibling.BuyerTax != line.BuyerTax ||
                    JsonSerializer.Serialize(sibling.Bundle) != JsonSerializer.Serialize(line.Bundle))
                    throw new ArgumentException("returns.history.reoccupy_line");
            }
        }
        // Validate the whole combined set, including overlap between siblings, without choosing a new interval.
        foreach (var line in Lines)
        {
            var combined = line.Intervals.Concat(others.SelectMany(x => x.Lines)
                .Where(x => x.OrderLineId == line.OrderLineId).SelectMany(x => x.Intervals)).OrderBy(x => x.Offset).ToArray();
            if (combined.Length > 4096) throw new ArgumentException("returns.history.reoccupy_intervals");
            long cursor = 0;
            foreach (var interval in combined)
            {
                if (interval.Offset < cursor || interval.Offset % line.Step != 0 || interval.Length <= 0 ||
                    interval.Length % line.Step != 0 || interval.Offset > line.OriginalQuantity ||
                    interval.Length > line.OriginalQuantity - interval.Offset)
                    throw new ArgumentException("returns.history.reoccupy_intervals");
                cursor = interval.Offset + interval.Length;
            }
        }
    }

    /// <summary>Converts minor units to the exact persisted amount, not a reconstructed price.</summary>
    public decimal Money(long minor)
    {
        if (CurrencyScale is < 0 or > 4 || minor < 0) throw new ArgumentException("returns.history.money");
        decimal factor = 1;
        for (var i = 0; i < CurrencyScale; i++) factor *= 10;
        var value = minor / factor;
        if (value >= 100000000000000m) throw new ArgumentException("returns.history.money_precision");
        return value;
    }

    /// <summary>Reviewed accepted quantity consumes the lowest native subintervals of the original claim.
    /// A later reviewed plan cannot borrow another case's reserved units.</summary>
    public decimal ReviewedMoney(Guid orderLineId, decimal accepted)
    {
        var line = Lines.Single(x => x.OrderLineId == orderLineId);
        return Money(line.AmountFor(accepted, ResidualRule));
    }

    /// <summary>Owner-only persistence representation. Immutable once a case has been inserted.</summary>
    public string Encode()
    {
        var value = JsonSerializer.Serialize(this);
        if (value.Length > 1_000_000) throw new ArgumentException("returns.history.plan_size");
        return value;
    }

    /// <summary>Reads and checks the stored claim; malformed or detached evidence must fail closed.</summary>
    public static HistoricalReturnPlan Decode(string encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded) || encoded.Length > 1_000_000)
            throw new ArgumentException("returns.history.plan");
        var plan = JsonSerializer.Deserialize<HistoricalReturnPlan>(encoded)
            ?? throw new ArgumentException("returns.history.plan");
        if (plan.CheckoutId == Guid.Empty || plan.SellerOrderId == Guid.Empty || plan.PolicyId == Guid.Empty ||
            plan.PolicyVersion <= 0 || (plan.PaymentId is null) != (plan.PaymentAttemptId is null) ||
            plan.PaymentId == Guid.Empty || plan.PaymentAttemptId == Guid.Empty || string.IsNullOrWhiteSpace(plan.SnapshotFingerprint) ||
            string.IsNullOrWhiteSpace(plan.SellerFingerprint) || string.IsNullOrWhiteSpace(plan.PaymentFingerprint) ||
            string.IsNullOrWhiteSpace(plan.PolicyFingerprint) || string.IsNullOrWhiteSpace(plan.D03Reference) || string.IsNullOrWhiteSpace(plan.D06Reference) ||
            string.IsNullOrWhiteSpace(plan.Currency) || plan.Lines is not { Count: > 0 and <= 4096 } ||
            plan.Lines.Select(x => x.OrderLineId).Distinct().Count() != plan.Lines.Count ||
            plan.ResidualRule is not (HistoricalReturnResidualRule.FloorCumulative or HistoricalReturnResidualRule.NearestCumulative))
            throw new ArgumentException("returns.history.plan");
        var total = plan.TotalMinor();
        if (plan.PaymentId is null && total != 0) throw new ArgumentException("returns.history.payment");
        _ = plan.Money(total);
        return plan;
    }
}

/// <summary>Exact native claim and original paid destination slices. A zero-paid gift uses no fictitious allocation.</summary>
public sealed record HistoricalReturnLinePlan(Guid OrderLineId, Guid OfferId, Guid UnitOfMeasureId,
    Guid? InventoryReservationId, string? InventoryReceiptReference, Guid? GiftRowId, Guid? GiftCommitmentId,
    int Scale, long Step, long OriginalQuantity, decimal RequestedQuantity,
    IReadOnlyList<HistoricalReturnInterval> Intervals, IReadOnlyList<HistoricalReturnPaidSlice> PaidSlices,
    HistoricalReturnTaxPlan? BuyerTax = null, HistoricalReturnBundlePlan? Bundle = null)
{
    /// <summary>Calculates the reviewed prefix of this claim against original cumulative amounts.</summary>
    public long AmountFor(decimal accepted, HistoricalReturnResidualRule rule) =>
        checked(AllocationsFor(accepted, rule).Sum(x => x.Minor));

    /// <summary>Exact independently paid allocation identities and reviewed native interval amounts, including Tax.</summary>
    public IReadOnlyList<HistoricalReturnMoneySlice> AllocationsFor(decimal accepted, HistoricalReturnResidualRule rule)
    {
        if (OrderLineId == Guid.Empty || OfferId == Guid.Empty || UnitOfMeasureId == Guid.Empty ||
            (Bundle is null ? InventoryReservationId is null || InventoryReservationId == Guid.Empty || string.IsNullOrWhiteSpace(InventoryReceiptReference)
                : InventoryReservationId is not null || InventoryReceiptReference is not null || Scale != 0 || Step != 1) ||
            Scale is < 0 or > 6 || Step <= 0 || OriginalQuantity <= 0 || OriginalQuantity % Step != 0 ||
            Intervals is not { Count: > 0 and <= 4096 } || PaidSlices is not { Count: <= 4096 } ||
            (GiftRowId is null) != (GiftCommitmentId is null) || GiftRowId == Guid.Empty || GiftCommitmentId == Guid.Empty ||
            accepted < 0 || accepted > RequestedQuantity)
            throw new ArgumentException("returns.history.line");
        var requested = HistoricalReturnAllocation.ToNative(RequestedQuantity, Scale, Step);
        if (Bundle is not null) _ = Bundle.Expected(OriginalQuantity, requested, ReturnItemCondition.Usable);
        // Validate the complete persisted interval set even for zero money.
        long cursor = 0;
        long total = 0;
        foreach (var interval in Intervals.OrderBy(x => x.Offset))
        {
            if (interval.Offset < cursor || interval.Offset % Step != 0 || interval.Length <= 0 ||
                interval.Length % Step != 0 || interval.Offset > OriginalQuantity ||
                interval.Length > OriginalQuantity - interval.Offset)
                throw new ArgumentException("returns.history.interval");
            cursor = interval.Offset + interval.Length;
            total = checked(total + interval.Length);
        }
        if (total != requested || PaidSlices.Any(x => x.AllocationId == Guid.Empty || x.PaidMinor < 0) ||
            PaidSlices.Select(x => x.AllocationId).Distinct().Count() != PaidSlices.Count ||
            GiftRowId is not null && PaidSlices.Any(x => x.PaidMinor != 0))
            throw new ArgumentException("returns.history.line");
        if (BuyerTax is not null && GiftRowId is not null) throw new ArgumentException("returns.history.gift_tax");
        BuyerTax?.Validate(PaidSlices);
        if (accepted == 0 || PaidSlices.Count == 0) return [];
        var left = HistoricalReturnAllocation.ToNative(accepted, Scale, Step);
        var selected = new List<HistoricalReturnInterval>();
        foreach (var interval in Intervals.OrderBy(x => x.Offset))
        {
            if (left == 0) break;
            var length = Math.Min(left, interval.Length);
            selected.Add(new HistoricalReturnInterval(interval.Offset, length));
            left -= length;
        }
        if (left != 0) throw new ArgumentException("returns.history.capacity");
        var merchandise = HistoricalReturnAllocation.Calculate(OriginalQuantity, Step, selected, PaidSlices, rule);
        return BuyerTax is null ? merchandise :
            merchandise.Concat(BuyerTax.Calculate(OriginalQuantity, Step, selected, PaidSlices, rule)).ToArray();
    }
}
