using System.Net;
using System.Security.Cryptography;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionCouponNetworkPartitionTests
{
    [Fact]
    public void Verified_network_is_opaque_scope_bound_key_pinned_and_normalizes_mapped_ipv4()
    {
        var scope = new string('a', 64);
        var secret = Enumerable.Repeat((byte)5, 32).ToArray(); // test-only
        var key = Convert.ToHexString(SHA256.HashData(secret)).ToLowerInvariant();
        var ip = IPAddress.Parse("192.0.2.1");
        var first = PromotionCouponNetworkPartition.Bind(scope, key, ip, secret);
        Assert.True(CampaignCanonicalWriter.IsFingerprint(first));
        Assert.Equal(first, PromotionCouponNetworkPartition.Bind(scope, key, ip.MapToIPv6(), secret));
        Assert.NotEqual(first, PromotionCouponNetworkPartition.Bind(scope, key, IPAddress.Parse("192.0.2.2"), secret));
        Assert.NotEqual(first, PromotionCouponNetworkPartition.Bind(new string('b', 64), key, ip, secret));
        Assert.Null(PromotionCouponNetworkPartition.Bind(scope, new string('c', 64), ip, secret));
        Assert.Null(PromotionCouponNetworkPartition.Bind(scope, key, IPAddress.Any, secret));
        var emptyKey = new byte[32];
        var emptyFingerprint = Convert.ToHexString(SHA256.HashData(emptyKey)).ToLowerInvariant();
        Assert.Null(PromotionCouponNetworkPartition.Bind(scope, emptyFingerprint, ip, emptyKey));
    }

    [Fact]
    public void Financial_customer_mapping_requires_exact_signed_actor_scope_and_current_window()
    {
        var scope = new CampaignPolicyScope("test", ToobaEdition.SingleStore, "test-tenant", Guid.NewGuid(), "test-market");
        var actor = Guid.NewGuid(); var customer = Guid.NewGuid(); var at = DateTimeOffset.UnixEpoch.AddDays(1);
        var fingerprint = PromotionFinancialSubjectAuthority.Fingerprint(scope, actor, new(new(100_000, 1_000_000)), default);
        var document = new PromotionFinancialSubjectDocument("financial-subject", fingerprint, scope, actor,
            customer, 1, "TEST-OWNER", at, at.AddMinutes(1));
        Assert.True(PromotionFinancialSubjectAuthority.Matches(document, scope, actor, fingerprint, at));
        Assert.False(PromotionFinancialSubjectAuthority.Matches(document, scope, Guid.NewGuid(), fingerprint, at));
        Assert.False(PromotionFinancialSubjectAuthority.Matches(document, scope with { Market = "other" }, actor, fingerprint, at));
        Assert.False(PromotionFinancialSubjectAuthority.Matches(document with { CustomerId = Guid.Empty }, scope, actor, fingerprint, at));
        Assert.False(PromotionFinancialSubjectAuthority.Matches(document, scope, actor, fingerprint, document.ValidUntil));
    }
}
