namespace Tooba.Returns.Domain.ValueObjects;

/// <summary>Only an explicitly approved D06 residual rule may be selected; default denies.</summary>
public enum HistoricalReturnResidualRule
{
    /// <summary>No approved rule.</summary>
    Unknown = 0,
    /// <summary>Floor cumulative target; residual belongs to the final interval.</summary>
    FloorCumulative = 1,
    /// <summary>Nearest cumulative target, ties away from zero.</summary>
    NearestCumulative = 2,
}

/// <summary>Half-open native quantity interval; the same physical units cannot be reserved twice.</summary>
public readonly record struct HistoricalReturnInterval(long Offset, long Length);

/// <summary>One original payment allocation, never a current unit price.</summary>
public readonly record struct HistoricalReturnPaidSlice(Guid AllocationId, long PaidMinor);

/// <summary>Minor units assigned to one exact paid allocation and native interval.</summary>
public readonly record struct HistoricalReturnMoneySlice(Guid AllocationId, HistoricalReturnInterval Interval, long Minor);

/// <summary>Original-quantity cumulative allocation, independently for each actual paid allocation.
/// Released gaps may be reused, but never re-slice or move a surviving interval.
/// This is a calculation, not payment/refund authority.</summary>
public static class HistoricalReturnAllocation
{
    /// <summary>Converts a physical decimal into exact original native units; never round or guess a unit.</summary>
    public static long ToNative(decimal quantity, int scale, long step)
    {
        if (quantity <= 0 || scale is < 0 or > 6 || step <= 0)
            throw new ArgumentException("returns.history.quantity");
        decimal factor = 1;
        for (var i = 0; i < scale; i++) factor *= 10;
        var scaled = checked(quantity * factor);
        if (scaled != decimal.Truncate(scaled) || scaled > long.MaxValue || (long)scaled % step != 0)
            throw new ArgumentException("returns.history.quantity");
        return (long)scaled;
    }

    /// <summary>Finds stable lowest free native intervals. Caller must read all occupying facts and serialize writes.</summary>
    public static IReadOnlyList<HistoricalReturnInterval> Reserve(long original, long step, long requested,
        IReadOnlyList<HistoricalReturnInterval> occupied)
    {
        if (original <= 0 || step <= 0 || original % step != 0 || requested <= 0 ||
            requested > original || requested % step != 0 || occupied.Count > 4096)
            throw new ArgumentException("returns.history.quantity");
        var sorted = occupied.OrderBy(x => x.Offset).ToArray();
        var result = new List<HistoricalReturnInterval>();
        long cursor = 0;
        var remaining = requested;
        // Continue validating ALL occupying intervals even if the requested quantity was already found.
        foreach (var row in sorted)
        {
            if (row.Offset < cursor || row.Offset % step != 0 || row.Length <= 0 ||
                row.Length % step != 0 || row.Offset > original || row.Length > original - row.Offset)
                throw new ArgumentException("returns.history.occupancy");
            TakeGap(cursor, row.Offset);
            cursor = row.Offset + row.Length;
        }
        TakeGap(cursor, original);
        if (remaining != 0 || result.Count > 4096)
            throw new ArgumentException("returns.history.capacity");
        return result;

        void TakeGap(long start, long end)
        {
            var length = Math.Min(remaining, end - start);
            if (length == 0) return;
            result.Add(new HistoricalReturnInterval(start, length));
            remaining -= length;
        }
    }

    /// <summary>Allocates each original paid slice against the same native intervals without floating-point arithmetic.</summary>
    public static IReadOnlyList<HistoricalReturnMoneySlice> Calculate(long original, long step,
        IReadOnlyList<HistoricalReturnInterval> intervals, IReadOnlyList<HistoricalReturnPaidSlice> paid,
        HistoricalReturnResidualRule rule)
    {
        if (rule is not (HistoricalReturnResidualRule.FloorCumulative or HistoricalReturnResidualRule.NearestCumulative)
            || original <= 0 || step <= 0 || original % step != 0 || intervals.Count is 0 or > 4096
            || paid.Count is 0 or > 4096 || (long)intervals.Count * paid.Count > 16384 ||
            paid.Any(x => x.AllocationId == Guid.Empty || x.PaidMinor < 0) ||
            paid.Select(x => x.AllocationId).Distinct().Count() != paid.Count)
            throw new ArgumentException("returns.history.allocation");
        long cursor = 0;
        foreach (var interval in intervals.OrderBy(x => x.Offset))
        {
            if (interval.Offset < cursor || interval.Offset % step != 0 || interval.Length <= 0 ||
                interval.Length % step != 0 || interval.Offset > original || interval.Length > original - interval.Offset)
                throw new ArgumentException("returns.history.interval");
            cursor = interval.Offset + interval.Length;
        }
        return intervals.OrderBy(x => x.Offset).SelectMany(interval => paid.OrderBy(x => x.AllocationId)
            .Select(slice => new HistoricalReturnMoneySlice(slice.AllocationId, interval,
                Target(slice.PaidMinor, interval.Offset + interval.Length) - Target(slice.PaidMinor, interval.Offset))))
            .ToArray();

        long Target(long minor, long quantity) => CumulativeTarget(original, minor, quantity, rule);
    }

    /// <summary>Exact cumulative original allocation at an immutable native boundary.</summary>
    public static long CumulativeTarget(long original, long minor, long quantity, HistoricalReturnResidualRule rule)
    {
        if (original <= 0 || minor < 0 || quantity < 0 || quantity > original ||
            rule is not (HistoricalReturnResidualRule.FloorCumulative or HistoricalReturnResidualRule.NearestCumulative))
            throw new ArgumentException("returns.history.target");
        var numerator = (Int128)minor * quantity;
        if (rule == HistoricalReturnResidualRule.NearestCumulative) numerator += original / 2;
        return checked((long)(numerator / original));
    }
}
