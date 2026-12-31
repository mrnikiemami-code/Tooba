using System.Globalization;
using Microsoft.Extensions.Configuration;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

// Technical protection only; never a commercial cap or a partial grant. Defaults are configurable.
internal sealed record CampaignRewardEvaluationSettings(long MaxWorkItems, long MaxSnapshotBytes)
{
    internal const long DefaultWorkItems = 100_000;
    internal const long DefaultSnapshotBytes = 32L * 1024 * 1024;

    internal static CampaignRewardEvaluationSettings FromConfiguration(IConfiguration config) =>
        new(Read(config, "Promotion:Reward:MaxWorkItems", DefaultWorkItems, 1),
            Read(config, "Promotion:Reward:MaxSnapshotBytes", DefaultSnapshotBytes, 1));

    private static long Read(IConfiguration config, string key, long fallback, long minimum)
    {
        var value = config[key];
        if (value is null) return fallback;
        if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var result) || result < minimum)
            throw new InvalidOperationException(EligibilityInvariantDiagnostics.RewardResourceSettingInvalidPrefix + key);
        return result;
    }
}

internal sealed class CampaignRewardResourceLimitException : CampaignCompositionBudgetExceededException
{
    internal const string Code = "EVALUATION_RESOURCE_LIMIT";
}

// One instance per invocation, not a cache or scoped counter reused across requests.
internal sealed class CampaignRewardWorkBudget(CampaignRewardEvaluationSettings settings) : ICampaignCompositionWorkBudget
{
    private long remainingWork = settings.MaxWorkItems;
    internal long RemainingWork => remainingWork;
    internal long RemainingSnapshotBytes { get; private set; } = settings.MaxSnapshotBytes;

    // One sentinel row beyond the affordable cardinality; never accept a truncated result.
    internal int BoundedTake(long workPerRow = 1)
    {
        if (workPerRow <= 0) throw new CampaignRewardResourceLimitException();
        long affordable = remainingWork / workPerRow;
        return affordable >= int.MaxValue ? int.MaxValue : (int)affordable + 1;
    }

    void ICampaignCompositionWorkBudget.ChargeWork(long amount) => ChargeWork(amount);
    void ICampaignCompositionWorkBudget.ChargePayload(long bytes) => ChargePayload(bytes);
    void ICampaignCompositionWorkBudget.ChargeProduct(long left, long right) => ChargeProduct(left, right);

    internal void ChargeWork(long amount)
    {
        if (amount < 0 || amount > remainingWork) throw new CampaignRewardResourceLimitException();
        remainingWork -= amount;
    }

    internal void ChargeProduct(long left, long right)
    {
        if (left < 0 || right < 0 || left != 0 && right > remainingWork / left)
            throw new CampaignRewardResourceLimitException();
        ChargeWork(left * right);
    }

    internal void ChargePayload(long bytes)
    {
        if (bytes < 0 || bytes > RemainingSnapshotBytes) throw new CampaignRewardResourceLimitException();
        RemainingSnapshotBytes -= bytes;
    }
}
