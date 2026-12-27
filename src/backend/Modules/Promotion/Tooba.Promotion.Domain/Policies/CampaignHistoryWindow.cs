namespace Tooba.Promotion.Domain.Policies;

/// <summary>Calendar window over verified payment instants, not order creation. Calendar days use only the trusted zone.</summary>
public sealed record CampaignHistoryWindow(DateTimeOffset Before, DateOnly? From, DateOnly? Through, TimeZoneInfo? Zone)
{
    /// <summary>All history doesn't require a time zone; local days/dates do.</summary>
    public static CampaignHistoryWindow? Create(string? window, int? days, DateOnly? from, DateOnly? through,
        DateTimeOffset before, TimeZoneInfo? zone)
    {
        if (window == "all" && days is null && from is null && through is null)
            return new(before, null, null, null);
        if (zone is null) return null;
        try
        {
            if (window == "days" && days is > 0 && from is null && through is null)
            {
                var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(before, zone).DateTime);
                return new(before, today.AddDays(1 - days.Value), today, zone);
            }
            if (window == "dates" && days is null && from.HasValue && through.HasValue && from <= through)
                return new(before, from, through, zone);
        }
        catch (ArgumentOutOfRangeException) { /* Unrepresentable date window. */ }
        return null;
    }

    /// <summary>Exclusive evaluation instant; inclusive local calendar dates, even across DST changes.</summary>
    public bool Includes(DateTimeOffset paid)
    {
        if (paid >= Before) return false;
        if (Zone is null) return From is null && Through is null;
        var local = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(paid, Zone).DateTime);
        return From is { } start && Through is { } end && start <= local && local <= end;
    }

    /// <summary>Valid actual refunds reduce the original allocation; over-refund and overflow are unknown.</summary>
    public static decimal? Net(decimal allocated, IEnumerable<decimal> refunds, decimal rate)
    {
        if (allocated <= 0 || rate <= 0) return null;
        try
        {
            decimal remaining = allocated;
            foreach (var refund in refunds)
            {
                if (refund <= 0 || refund > remaining) return null;
                remaining -= refund;
            }
            // One historical directional rate applies to the original and every associated refund.
            return remaining * rate;
        }
        catch (OverflowException) { return null; }
    }
}
