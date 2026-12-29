using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCapacityWindowPolicyTests
{
    private static Guid Id(int n) => new(n, 0, 0, new byte[8]);
    private static readonly CampaignPolicyScope Scope = new("test", ToobaEdition.Marketplace, null, Id(500), "IR");
    private static readonly CampaignPolicyIdentity Policy = new(1, new string('a', 64));
    private static DateTimeOffset Utc(int year, int month, int day, int hour = 0) => new(year, month, day, hour, 0, 0, TimeSpan.Zero);

    private static CampaignCapacityCalendarApproval Approval(string period, DateTimeOffset at, TimeZoneInfo zone,
        CampaignCapacityCalendar calendar = CampaignCapacityCalendar.Gregorian, DayOfWeek? week = null) =>
        new(Scope, Policy, Id(900), period, 1, "TEST-ONLY-CALENDAR", at.AddYears(-1), at.AddYears(1),
            calendar, zone, "TEST-ONLY-RULESET", week);

    [Fact]
    public void Canonical_bucket_keys_are_exact_stable_typed_and_distinct_per_actual_provider()
    {
        var budget = new CampaignSelectedMovementIdentity(CampaignSelectedMovementKind.LifetimeBudget, Id(1), "IRR");
        var key = CampaignCapacityBucketKey.Create(budget)!;
        Assert.True(CampaignCapacityBucketKey.Matches(budget, key, 0));
        Assert.StartsWith("pc1:", key);
        Assert.NotEqual(key, CampaignCapacityBucketKey.Create(budget with { Currency = "USD" }));
        Assert.NotEqual(key, CampaignCapacityBucketKey.Create(budget with { CampaignId = Id(2) }));
        Assert.False(CampaignCapacityBucketKey.Matches(budget, "arbitrary-owner-alias", 0));
        Assert.Null(CampaignCapacityBucketKey.Create(budget with { CustomerId = Id(3) }));
        Assert.Null(CampaignCapacityBucketKey.Create(budget with { Currency = "irr" }));

        var seller = new CampaignSelectedMovementIdentity(CampaignSelectedMovementKind.FunderCost, Id(1), "IRR", "seller", Id(10));
        Assert.NotEqual(CampaignCapacityBucketKey.Create(seller), CampaignCapacityBucketKey.Create(seller with { ProviderId = Id(11) }));
        Assert.Null(CampaignCapacityBucketKey.Create(seller with { ProviderId = null }));
        Assert.Null(CampaignCapacityBucketKey.Create(seller with { PartyType = "platform" }));
        Assert.NotNull(CampaignCapacityBucketKey.Create(seller with { PartyType = "platform", ProviderId = null }));

        var count = new CampaignSelectedMovementIdentity(CampaignSelectedMovementKind.CustomerCount, Id(1), CustomerId: Id(3),
            Period: "day", WindowStart: Utc(2026, 12, 29));
        var countKey = CampaignCapacityBucketKey.Create(count)!;
        Assert.True(CampaignCapacityBucketKey.Matches(count, countKey, 0));
        Assert.False(CampaignCapacityBucketKey.Matches(count, countKey, 1));
        Assert.NotEqual(countKey, CampaignCapacityBucketKey.Create(count with { WindowStart = count.WindowStart!.Value.AddDays(1) }));
        Assert.NotEqual(countKey, CampaignCapacityBucketKey.Create(count with { Period = "week" }));
        Assert.Null(CampaignCapacityBucketKey.Create(count with { WindowStart = count.WindowStart!.Value.ToOffset(TimeSpan.FromHours(1)) }));
    }

    private static TimeZoneInfo DstZone()
    {
        var spring = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 2, DayOfWeek.Sunday);
        var autumn = TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 11, 1, DayOfWeek.Sunday);
        var rule = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(2020, 1, 1), new DateTime(2030, 12, 31),
            TimeSpan.FromHours(1), spring, autumn);
        return TimeZoneInfo.CreateCustomTimeZone("TEST-ONLY-DST", TimeSpan.FromHours(-5), "fixture", "standard", "daylight", [rule]);
    }

    [Theory]
    [InlineData(3, 8, 23)]
    [InlineData(11, 1, 25)]
    public void Local_day_is_exact_across_dst_and_end_exclusive(int month, int day, int hours)
    {
        var now = Utc(2026, month, day, 12);
        var a = Approval("day", now, DstZone());
        Assert.True(CampaignCapacityWindowPolicy.TryResolve(a, now, out var start, out var end));
        Assert.Equal(TimeSpan.FromHours(hours), end!.Value - start);
        Assert.True(CampaignCapacityWindowPolicy.TryResolve(a, end.Value, out var next, out _));
        Assert.Equal(end.Value, next);
        Assert.False(CampaignCapacityWindowPolicy.TryResolve(a with { Zone = null }, now, out _, out _));
        Assert.False(CampaignCapacityWindowPolicy.TryResolve(a with { ValidUntil = now }, now, out _, out _));
    }

    [Fact]
    public void Week_month_and_persian_calendar_have_explicit_boundaries_without_locale_defaults()
    {
        var sunday = Utc(2026, 12, 27, 12);
        var mondayWeek = Approval("week", sunday, TimeZoneInfo.Utc, week: DayOfWeek.Monday);
        Assert.True(CampaignCapacityWindowPolicy.TryResolve(mondayWeek, sunday, out var start, out var end));
        Assert.Equal(Utc(2026, 12, 21), start);
        Assert.Equal(Utc(2026, 12, 28), end);
        Assert.False(CampaignCapacityWindowPolicy.TryResolve(mondayWeek with { WeekStartsOn = null }, sunday, out _, out _));
        Assert.True(CampaignCapacityWindowPolicy.TryResolve(mondayWeek with { WeekStartsOn = DayOfWeek.Sunday }, sunday, out start, out end));
        Assert.Equal(Utc(2026, 12, 27), start);
        Assert.Equal(Utc(2027, 1, 3), end);

        var leap = Utc(2024, 2, 29, 12);
        Assert.True(CampaignCapacityWindowPolicy.TryResolve(Approval("month", leap, TimeZoneInfo.Utc), leap, out start, out end));
        Assert.Equal(Utc(2024, 2, 1), start);
        Assert.Equal(Utc(2024, 3, 1), end);
        var pc = new PersianCalendar();
        var monthStart = new DateTimeOffset(pc.ToDateTime(1405, 1, 1, 0, 0, 0, 0), TimeSpan.Zero);
        var nextMonth = new DateTimeOffset(pc.ToDateTime(1405, 2, 1, 0, 0, 0, 0), TimeSpan.Zero);
        var now = monthStart.AddDays(15);
        Assert.True(CampaignCapacityWindowPolicy.TryResolve(Approval("month", now, TimeZoneInfo.Utc,
            CampaignCapacityCalendar.Persian), now, out start, out end));
        Assert.Equal(monthStart, start);
        Assert.Equal(nextMonth, end);
    }

    [Fact]
    public void Lifetime_customer_and_definition_fence_do_not_reset_on_cap_or_revision_change()
    {
        var now = Utc(2026, 12, 29);
        var start = Utc(2025, 1, 1);
        var approval = new CampaignCapacityCalendarApproval(Scope, Policy, Id(900), "campaign", 3,
            "TEST-ONLY-CAMPAIGN-ORIGIN", now.AddDays(-1), now.AddDays(1), CampaignCapacityCalendar.Unspecified,
            null, null, null, start);
        Assert.True(CampaignCapacityWindowPolicy.TryResolve(approval, now, out var actual, out var end));
        Assert.Equal(start, actual);
        Assert.Null(end);
        var definition = new CampaignCapacityDefinition(Id(900), "IRR", 0, "campaign", CampaignCapacityCalendar.Unspecified,
            null, null, null, start);
        Assert.True(CampaignCapacityWindowPolicy.SameDefinition(definition, definition with { }));
        Assert.False(CampaignCapacityWindowPolicy.SameDefinition(definition, definition with { Currency = "USD" }));
        Assert.False(CampaignCapacityWindowPolicy.SameDefinition(definition, definition with { CurrencyScale = 2 }));
        Assert.False(CampaignCapacityWindowPolicy.SameDefinition(definition, definition with { CampaignStart = start.AddDays(1) }));
        Assert.False(CampaignCapacityWindowPolicy.SameDefinition(null, definition)); // no historical proof is not empty history
        Assert.False(CampaignCapacityWindowPolicy.TryResolve(approval with { CampaignEnd = now }, now, out _, out _));
    }
}
