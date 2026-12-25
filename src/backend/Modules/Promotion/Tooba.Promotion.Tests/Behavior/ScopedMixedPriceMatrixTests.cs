using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class ScopedMixedPriceMatrixTests
{
    [Fact]
    public void Mixed_scope_requires_every_distinct_typed_revision_and_a_lower_price()
    {
        var item = Guid.NewGuid(); // Offer and bundle can legitimately have the same UUID.
        var seller = Guid.NewGuid();
        var offer = new ScopedPriceOfferFact(item, seller, 100, "USD");
        var one = new ScopedPriceBundleFact(new(item, 1), seller, 500, "USD", Guid.NewGuid(), new string('a', 64));
        var two = one with { Key = one.Key with { BundleRevision = 2 }, PriceId = Guid.NewGuid(), BasePriceMinor = 900 };
        var ordinary = new SetPriceTargetInput(Guid.NewGuid(), item, 90, "USD");
        var first = new SetPriceTargetInput(Guid.NewGuid(), null, 400, "USD", "bundle", item, 1);
        var second = new SetPriceTargetInput(Guid.NewGuid(), null, 800, "USD", "bundle", item, 2);
        string Bind(SetPriceTargetInput[] rows, ScopedPriceBundleFact[] facts) =>
            CampaignScopedPriceMatrix.RequireExactTargets(true, [offer], rows, "IR", "USD", seller, facts);

        var binding = Bind([ordinary, first, second], [one, two]);
        Assert.Equal(binding, Bind([second, ordinary, first], [two, one]));
        Assert.Throws<ContractOperationException>(() => Bind([ordinary, first], [one, two]));
        Assert.Throws<ContractOperationException>(() => Bind([ordinary, first, second with { BundleRevision = 1 }], [one, two]));
        Assert.Throws<ContractOperationException>(() => Bind([ordinary, first, second with { OfferId = item }], [one, two]));
        Assert.Throws<ContractOperationException>(() => Bind([ordinary, first, second with { SpecialPriceMinor = 900 }], [one, two]));
        Assert.Throws<ContractOperationException>(() => Bind([ordinary, first, second], [one, two with { SellerId = Guid.NewGuid() }]));
        Assert.NotEqual(binding, Bind([ordinary, first, second], [one, two with { CompositionFingerprint = new string('b', 64) }]));
        var persisted = CampaignBenefitSetPriceTarget.Create(Guid.NewGuid(), Guid.NewGuid(), 0, second);
        Assert.Null(persisted.OfferId);
        Assert.Equal(item, persisted.BundleId);
        Assert.Equal(2L, persisted.BundleRevision);
        Assert.Equal(800L, persisted.SpecialPriceMinor);
    }
}
