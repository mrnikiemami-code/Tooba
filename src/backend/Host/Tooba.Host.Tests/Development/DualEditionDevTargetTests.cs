using Tooba.BuildingBlocks;
using Tooba.Host.Configuration;
using Xunit;

namespace Tooba.Host.Tests.Development;

public sealed class DualEditionDevTargetTests
{
    [Fact]
    public void Exact_profiles_have_different_business_databases()
    {
        Assert.Equal("tooba_alpha", DualEditionDevTarget.ExpectedDatabase(ToobaEdition.SingleStore, "tenant-alpha", "store-alpha"));
        Assert.Equal("tooba_marketplace", DualEditionDevTarget.ExpectedDatabase(ToobaEdition.Marketplace, "marketplace", null));
    }

    [Theory]
    [InlineData(ToobaEdition.Marketplace, "tenant-alpha", null)]
    [InlineData(ToobaEdition.Marketplace, "marketplace", "store-alpha")]
    [InlineData(ToobaEdition.SingleStore, "marketplace", "store-alpha")]
    [InlineData(ToobaEdition.SingleStore, "tenant-alpha", null)]
    [InlineData(ToobaEdition.Unset, "tenant-alpha", "store-alpha")]
    public void Wrong_profile_cannot_select_a_database(ToobaEdition edition, string reference, string? tenant)
        => Assert.Throws<InvalidOperationException>(() => DualEditionDevTarget.ExpectedDatabase(edition, reference, tenant));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")]
    [InlineData(null)]
    public void Non_development_is_refused(string? environment)
        => Assert.Throws<InvalidOperationException>(() => DualEditionDevTarget.AssertDevelopment(environment));
}
