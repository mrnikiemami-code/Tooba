using Tooba.Cart.Contracts.Checkout;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Verify real Cart owner facts independently of external checkout and coupon policy providers.
/// A Cart user is not an approved economic CustomerId. All other owner gates remain mandatory.</summary>
internal sealed class CampaignAuthenticatedCartFence(IEnumerable<ICartAuthenticatedAccessReader> readers)
{
    internal static bool Covers(AuthenticatedCartAccessSnapshot evidence, DateTimeOffset from, DateTimeOffset until) =>
        from <= evidence.CheckedAt && evidence.CheckedAt < until && until <= evidence.ExpiresAt;

    internal async Task<AuthenticatedCartAccessSnapshot?> ReadAsync(CampaignPolicyScope scope, string? channel,
        Guid actor, Guid cart, int version, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (channel is not { Length: > 0 and <= 32 } || actor == Guid.Empty || cart == Guid.Empty || version <= 0) return null;
        var sources = readers.Take(2).ToArray();
        if (sources.Length != 1) return null;
        budget.ChargeWork(1);
        budget.ChargePayload(256);
        var evidence = await sources[0].ReadAsync(cart, version, actor, scope.Market, channel, token);
        return evidence is not null && evidence.CartId == cart && evidence.Version == version
            && evidence.ActorUserId == actor && evidence.Market == scope.Market
            && string.Equals(evidence.Channel, channel, StringComparison.OrdinalIgnoreCase)
            && evidence.CheckedAt < evidence.ExpiresAt
            && evidence.CheckedAt.UtcTicks % 10 == 0 && evidence.ExpiresAt.UtcTicks % 10 == 0
            ? evidence : null;
    }
}
