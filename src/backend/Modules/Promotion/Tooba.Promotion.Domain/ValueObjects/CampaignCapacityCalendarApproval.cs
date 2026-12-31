namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Explicit owner-approved capacity calendar.</summary>
public enum CampaignCapacityCalendar
{
    /// <summary>Unspecified.</summary>
    Unspecified = 0,
    /// <summary>Gregorian.</summary>
    Gregorian = 1,
    /// <summary>Persian.</summary>
    Persian = 2
}

/// <summary>Exact calendar approval from the owner, never sourced from a user locale.
/// Zone rules/version and the original campaign window are immutable definition material.
/// Calendar proof validity is independent of the usage window and limits accepted TTL.</summary>
public sealed record CampaignCapacityCalendarApproval(CampaignPolicyScope Scope, CampaignPolicyIdentity Policy,
    Guid CampaignId, string Period, long Version, string ProofReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, CampaignCapacityCalendar Calendar,
    TimeZoneInfo? Zone, string? ZoneRulesVersion, DayOfWeek? WeekStartsOn,
    DateTimeOffset? CampaignStart = null, DateTimeOffset? CampaignEnd = null);

/// <summary>Stable definition of a campaign's capacity namespace. No revision or current cap.
/// Previous persisted definition and committed migration evidence are owned by the publication transaction.</summary>
public sealed record CampaignCapacityDefinition(Guid CampaignId, string Currency, int CurrencyScale,
    string? CustomerPeriod, CampaignCapacityCalendar Calendar, string? ZoneId, string? ZoneRulesVersion,
    DayOfWeek? WeekStartsOn, DateTimeOffset? CampaignStart);
