using System.Globalization;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Canonical stable local bucket tuple. No revision, cap, policy version or amount in the key.
/// The DB/owner namespace is external; campaign ID is included so an alias cannot cross campaigns.
/// Exact length-prefixed components distinguish null from empty and preserve the complete tuple.</summary>
public static class CampaignCapacityBucketKey
{
    private static bool Currency(string? value) => value is { Length: 3 } && value.All(c => c is >= 'A' and <= 'Z');

    /// <summary>Encode the validated semantic bucket identity.</summary>
    public static string? Create(CampaignSelectedMovementIdentity? k)
    {
        if (k is null || k.CampaignId == Guid.Empty) return null;
        var baseKey = new CampaignSelectedMovementIdentity(k.Kind, k.CampaignId);
        var valid = k.Kind switch
        {
            CampaignSelectedMovementKind.LifetimeBudget => Currency(k.Currency) && k == (baseKey with { Currency = k.Currency }),
            CampaignSelectedMovementKind.OrderCount => k == baseKey,
            CampaignSelectedMovementKind.CustomerCount => k.CustomerId is Guid customer && customer != Guid.Empty
                && (k.Period is "campaign" or "day" or "week" or "month")
                && k.WindowStart is DateTimeOffset start && start.Offset == TimeSpan.Zero && start.UtcTicks % 10 == 0
                && k == (baseKey with { CustomerId = customer, Period = k.Period, WindowStart = start }),
            CampaignSelectedMovementKind.FunderCost => Currency(k.Currency)
                && (k.PartyType == "platform" && k.ProviderId is null
                    || (k.PartyType is "seller" or "partner") && k.ProviderId is Guid provider && provider != Guid.Empty)
                && k == (baseKey with { Currency = k.Currency, PartyType = k.PartyType, ProviderId = k.ProviderId }),
            _ => false
        };
        if (!valid) return null;
        static string Part(string? s) => s is null ? "-:" : s.Length.ToString(CultureInfo.InvariantCulture) + ":" + s;
        return "pc1:" + string.Concat(new[]
        {
            Part(((int)k.Kind).ToString(CultureInfo.InvariantCulture)), Part(k.CampaignId.ToString("N")), Part(k.Currency),
            Part(k.PartyType), Part(k.ProviderId?.ToString("N")), Part(k.CustomerId?.ToString("N")), Part(k.Period),
            Part(k.WindowStart?.UtcTicks.ToString(CultureInfo.InvariantCulture))
        });
    }

    /// <summary>Validate the exact canonical bucket key and quantity scale.</summary>
    public static bool Matches(CampaignSelectedMovementIdentity? identity, string? key, int scale)
    {
        if (key is null || key.Length > 256 || scale is < 0 or > 4
            || identity is null || (identity.Kind is CampaignSelectedMovementKind.OrderCount or CampaignSelectedMovementKind.CustomerCount) && scale != 0)
            return false;
        return string.Equals(Create(identity), key, StringComparison.Ordinal);
    }
}
