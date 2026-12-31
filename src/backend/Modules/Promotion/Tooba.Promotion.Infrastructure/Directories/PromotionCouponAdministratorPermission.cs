using Tooba.BuildingBlocks.Security;

namespace Tooba.Promotion.Infrastructure.Directories;

/// <summary>Independent AccessControl gate for real coupon administration. An economic
/// owner approval never grants a platform permission, and promotion.manage alone
/// never grants permission to issue, rekey, rotate or revoke an economic token.</summary>
internal sealed class PromotionCouponAdministratorPermission(IEnumerable<IPlatformEffectiveAccessReader> readers)
{
    internal async Task<bool> AllowsAsync(Guid actor, CampaignRewardWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (actor == Guid.Empty || System.Transactions.Transaction.Current is not null) return false;
        var selected = readers.Take(2).ToArray();
        if (selected.Length != 1) return false;
        budget.ChargeWork(1);
        var grants = await selected[0].GetEffectivePermissionsAsync(actor, PlatformAccessOwnerKind.Platform, null, token);
        token.ThrowIfCancellationRequested();
        if (grants is null) return false;
        budget.ChargeWork(grants.Count);
        return HasManage(grants);
    }

    internal static bool HasManage(IReadOnlyList<PlatformPermissionGrant> grants)
    {
        var exact = grants.Where(g => g.PermissionId == "promotion.manage"
            && g.ScopeKind == PlatformAccessScopeKind.GlobalWithinOwner && g.ScopeResourceId is null).Take(2).ToArray();
        return exact.Length == 1 && !exact[0].DeniedByCeiling;
    }
}
