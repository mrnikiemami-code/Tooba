namespace Tooba.Returns.Domain.ValueObjects;

/// <summary>Original actual paid shipping group, separate from line prices. One original group can only be claimed
/// as a complete group; no component or member receives a guessed share.</summary>
public sealed record HistoricalReturnShippingPlan(Guid OrderShippingGroupId, Guid SourceShippingGroupId,
    string AcceptedQuoteVersion, IReadOnlyList<Guid> MemberOrderLineIds,
    IReadOnlyList<HistoricalReturnPaidSlice> PaidSlices, HistoricalReturnTaxPlan? BuyerTax)
{
    /// <summary>All original member quantities must be completely reserved by the same case.</summary>
    public void Validate(IReadOnlyList<HistoricalReturnLinePlan> lines)
    {
        if (OrderShippingGroupId == Guid.Empty || SourceShippingGroupId == Guid.Empty ||
            string.IsNullOrWhiteSpace(AcceptedQuoteVersion) || MemberOrderLineIds is not { Count: > 0 and <= 4096 } ||
            MemberOrderLineIds.Distinct().Count() != MemberOrderLineIds.Count || PaidSlices is not { Count: <= 4096 } ||
            PaidSlices.Any(x => x.AllocationId == Guid.Empty || x.PaidMinor < 0) ||
            PaidSlices.Select(x => x.AllocationId).Distinct().Count() != PaidSlices.Count)
            throw new ArgumentException("returns.history.shipping");
        foreach (var member in MemberOrderLineIds)
        {
            var line = lines.Single(x => x.OrderLineId == member);
            if (HistoricalReturnAllocation.ToNative(line.RequestedQuantity, line.Scale, line.Step) != line.OriginalQuantity)
                throw new ArgumentException("returns.history.shipping_member");
        }
        BuyerTax?.Validate(PaidSlices);
    }

    /// <summary>Exact original paid allocations. A full group adjustment consumes original Tax in full; no new rate.</summary>
    public IReadOnlyList<HistoricalReturnPaidSlice> AllPaid() =>
        BuyerTax is null ? PaidSlices : PaidSlices.Append(
            new HistoricalReturnPaidSlice(BuyerTax.PaymentAllocationId, BuyerTax.OriginalTaxMinor)).ToArray();

    /// <summary>Selection is all-or-nothing by actual accepted quantities, not merely requested or received status.</summary>
    public bool AllAccepted(IReadOnlyList<HistoricalReturnLinePlan> lines, IReadOnlyDictionary<Guid, decimal> accepted)
    {
        Validate(lines);
        return MemberOrderLineIds.All(id => accepted.TryGetValue(id, out var quantity) &&
            quantity == lines.Single(x => x.OrderLineId == id).RequestedQuantity);
    }
}
