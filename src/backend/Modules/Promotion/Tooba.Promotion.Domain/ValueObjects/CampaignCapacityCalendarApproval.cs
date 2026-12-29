namespace Tooba.Promotion.Domain.ValueObjects;

internal enum CampaignCapacityCalendar { Unspecified = 0, Gregorian = 1, Persian = 2 }

/// <summary>Exact calendar approval from the owner, never sourced from a user locale.
/// Zone rules/version and the original campaign window are immutable definition material.
/// Calendar proof validity is independent of the usage window and limits accepted TTL.</summary>
internal sealed record CampaignCapacityCalendarApproval(CampaignPolicyScope Scope, CampaignPolicyIdentity Policy,
    Guid CampaignId, string Period, long Version, string ProofReference,
    DateTimeOffset ValidFrom, DateTimeOffset ValidUntil, CampaignCapacityCalendar Calendar,
    TimeZoneInfo? Zone, string? ZoneRulesVersion, DayOfWeek? WeekStartsOn,
    DateTimeOffset? CampaignStart = null, DateTimeOffset? CampaignEnd = null);

/// <summary>Stable definition of a campaign's capacity namespace. No revision or current cap.
/// Previous persisted definition and committed migration evidence are owned by the publication transaction.</summary>
internal sealed record CampaignCapacityDefinition(Guid CampaignId, string Currency, int CurrencyScale,
    string? CustomerPeriod, CampaignCapacityCalendar Calendar, string? ZoneId, string? ZoneRulesVersion,
    DayOfWeek? WeekStartsOn, DateTimeOffset? CampaignStart);
