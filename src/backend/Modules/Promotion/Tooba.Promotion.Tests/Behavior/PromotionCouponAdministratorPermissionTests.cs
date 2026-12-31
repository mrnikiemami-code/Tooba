using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionCouponAdministratorPermissionTests
{
    [Fact]
    public void OnlyUniqueGlobalManageGrantOutsideCeilingAllowsAdministration()
    {
        var exact = new PlatformPermissionGrant("promotion.manage", PlatformAccessScopeKind.GlobalWithinOwner, null, false);
        Assert.True(PromotionCouponAdministratorPermission.HasManage([exact]));
        Assert.False(PromotionCouponAdministratorPermission.HasManage([]));
        Assert.False(PromotionCouponAdministratorPermission.HasManage([exact with { DeniedByCeiling = true }]));
        Assert.False(PromotionCouponAdministratorPermission.HasManage([exact with { PermissionId = "promotion.view" }]));
        Assert.False(PromotionCouponAdministratorPermission.HasManage([exact with { ScopeKind = PlatformAccessScopeKind.Product,
            ScopeResourceId = Guid.NewGuid() }]));
        Assert.False(PromotionCouponAdministratorPermission.HasManage([exact, exact]));
        Assert.False(PromotionCouponAdministratorPermission.HasManage([exact, exact with { DeniedByCeiling = true }]));
    }
}
