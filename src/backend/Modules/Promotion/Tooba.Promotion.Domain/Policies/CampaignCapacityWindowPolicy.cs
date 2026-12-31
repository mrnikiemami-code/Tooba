using System.Globalization;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Pure owner-approved half-open local calendar window. No clock, locale, I/O or zone lookup.
/// Ordinary DST yields 23/25-hour days. Unrepresentable or ambiguous local boundaries fail closed
/// rather than guessing an offset; a new explicit calendar contract is needed for those cases.</summary>
public static class CampaignCapacityWindowPolicy
{
    internal static bool Matches(CampaignSelectedCapacityBinding b, CampaignCompositionAuthorityFacts a,
        CampaignCompositionPolicySnapshot p, ICampaignCompositionWorkBudget budget)
    {
        budget.ChargeWork(1);
        if (b.Identity.Kind != CampaignSelectedMovementKind.CustomerCount)
            return b.Calendar is null && b.WindowEnd is null;
        var approval = b.Calendar;
        if (approval is not null)
            budget.ChargePayload(128L + 4L * ((long)(approval.ProofReference?.Length ?? 0)
                + (approval.Zone?.Id.Length ?? 0) + (approval.ZoneRulesVersion?.Length ?? 0)));
        return approval is not null && approval.CampaignId == b.Identity.CampaignId
            && approval.Scope == a.Scope && approval.Policy == p.Identity && approval.Period == b.Identity.Period
            && TryResolve(approval, a.EvaluatedAt, out var start, out var end)
            && b.Identity.WindowStart == start && b.WindowEnd == end;
    }

    /// <summary>Resolve the approved capacity calendar window without guessing its definition.</summary>
    public static bool TryResolve(CampaignCapacityCalendarApproval? approval, DateTimeOffset now,
        out DateTimeOffset start, out DateTimeOffset? end)
    {
        start = default; end = null;
        if (approval is null || approval.Scope is not { IsValid: true } || approval.Policy is null
            || approval.CampaignId == Guid.Empty || approval.Version <= 0 || string.IsNullOrWhiteSpace(approval.ProofReference)
            || !Utc(approval.ValidFrom) || !Utc(approval.ValidUntil) || now < approval.ValidFrom || now >= approval.ValidUntil)
            return false;
        if (approval.Period == "campaign")
        {
            if (approval.Calendar != CampaignCapacityCalendar.Unspecified || approval.Zone is not null
                || approval.ZoneRulesVersion is not null || approval.WeekStartsOn is not null
                || approval.CampaignStart is not DateTimeOffset s || !Utc(s) || s > now
                || approval.CampaignEnd is DateTimeOffset e && (!Utc(e) || e <= now)) return false;
            start = s; end = approval.CampaignEnd; return true;
        }
        if (approval.Period is not ("day" or "week" or "month") || approval.Zone is not { } zone
            || string.IsNullOrWhiteSpace(approval.ZoneRulesVersion) || approval.CampaignStart.HasValue || approval.CampaignEnd.HasValue
            || approval.Calendar is not (CampaignCapacityCalendar.Gregorian or CampaignCapacityCalendar.Persian)
            || (approval.Period == "week" ? !approval.WeekStartsOn.HasValue || !Enum.IsDefined(approval.WeekStartsOn.Value)
                : approval.WeekStartsOn.HasValue)) return false;
        try
        {
            DateTime date = TimeZoneInfo.ConvertTime(now, zone).Date;
            DateTime first = date, next;
            if (approval.Period == "day") next = first.AddDays(1);
            else if (approval.Period == "week")
            {
                int days = (7 + (int)date.DayOfWeek - (int)approval.WeekStartsOn!.Value) % 7;
                first = date.AddDays(-days); next = first.AddDays(7);
            }
            else
            {
                Calendar calendar = approval.Calendar == CampaignCapacityCalendar.Persian ? new PersianCalendar() : new GregorianCalendar();
                first = calendar.ToDateTime(calendar.GetYear(date), calendar.GetMonth(date), 1, 0, 0, 0, 0);
                next = calendar.AddMonths(first, 1);
            }
            if (!Boundary(zone, first, out start) || !Boundary(zone, next, out var until)
                || start >= until || now < start || now >= until) return false;
            end = until;
            return true;
        }
        catch (ArgumentException) { return false; }
    }

    private static bool Boundary(TimeZoneInfo zone, DateTime date, out DateTimeOffset utc)
    {
        utc = default;
        var local = DateTime.SpecifyKind(date, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local)) return false;
        utc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
        return Utc(utc);
    }

    private static bool Utc(DateTimeOffset value) => value.Offset == TimeSpan.Zero && value.UtcTicks % 10 == 0;

    /// <summary>Publication must not replace a namespace or time definition in place.
    /// Cap changes are deliberately excluded; incompatible changes require a separate approved
    /// reconciliation/migration and cannot use this predicate as an adoption shortcut.</summary>
    public static bool SameDefinition(CampaignCapacityDefinition? persisted, CampaignCapacityDefinition? proposed) =>
        persisted is not null && proposed is not null && ValidDefinition(persisted) && persisted == proposed;

    /// <summary>Validate the configured immutable capacity definition.</summary>
    public static bool ValidDefinition(CampaignCapacityDefinition d)
    {
        if (d.CampaignId == Guid.Empty || d.Currency is not { Length: 3 }
            || !d.Currency.All(c => c is >= 'A' and <= 'Z') || d.CurrencyScale is < 0 or > 4) return false;
        if (d.CustomerPeriod is null or "campaign")
            return d.Calendar == CampaignCapacityCalendar.Unspecified && d.ZoneId is null && d.ZoneRulesVersion is null
                && d.WeekStartsOn is null && (d.CustomerPeriod is null ? !d.CampaignStart.HasValue
                    : d.CampaignStart.HasValue && Utc(d.CampaignStart.Value));
        return (d.CustomerPeriod is "day" or "week" or "month")
            && (d.Calendar is CampaignCapacityCalendar.Gregorian or CampaignCapacityCalendar.Persian)
            && !string.IsNullOrWhiteSpace(d.ZoneId) && !string.IsNullOrWhiteSpace(d.ZoneRulesVersion)
            && !d.CampaignStart.HasValue
            && (d.CustomerPeriod == "week" ? d.WeekStartsOn.HasValue && Enum.IsDefined(d.WeekStartsOn.Value)
                : !d.WeekStartsOn.HasValue);
    }
}
