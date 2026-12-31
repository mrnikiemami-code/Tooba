namespace Tooba.Promotion.Infrastructure.Persistence;

// Technical current-window counters, not campaign budget, capacity or a financial ledger.
internal sealed class PromotionCouponRateScopeRow
{
    public string ScopeFingerprint { get; set; } = "";
    public long PolicyVersion { get; set; }
    public string PolicyFingerprint { get; set; } = "";
    public string? NetworkKeyFingerprint { get; set; }
    public int WindowSeconds { get; set; }
    public long WindowStartSeconds { get; set; }
    public int ScopeLimit { get; set; }
    public int SubjectLimit { get; set; }
    public int NetworkLimit { get; set; }
    public int Admitted { get; set; }
}

internal sealed class PromotionCouponRatePartitionRow
{
    public string ScopeFingerprint { get; set; } = "";
    public int Dimension { get; set; }
    public string PartitionFingerprint { get; set; } = "";
    public int Admitted { get; set; }
}
