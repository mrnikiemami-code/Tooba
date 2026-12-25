using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class ItemScopeBundlePricesQueryTests
{
    [Fact]
    public void Exact_preview_shape_rejects_missing_duplicate_oversized_and_invalid_scope()
    {
        var validator = new GetItemScopeBundlePricesQueryValidator();
        var bundle = Guid.NewGuid();
        var request = new PromotionBundlePriceReadRequest(Guid.NewGuid(), "USD", [new(bundle, 1), new(bundle, 2)]);
        Assert.True(validator.Validate(new GetItemScopeBundlePricesQuery(request)).IsValid);
        Assert.True(validator.Validate(new GetItemScopeBundlePricesQuery(request with { OwnerSellerId = null })).IsValid);
        foreach (var invalid in new[]
        {
            request with { OwnerSellerId = Guid.Empty }, request with { Currency = "usd" },
            request with { BundleRevisions = null }, request with { BundleRevisions = [] },
            request with { BundleRevisions = [new(bundle, 1), new(bundle, 1)] },
            request with { BundleRevisions = [new(bundle, 0)] }, request with { BundleRevisions = [new(Guid.Empty, 1)] },
            request with { BundleRevisions = Enumerable.Range(1, 61).Select(i => new ScopedBundleKey(bundle, i)).ToArray() }
        })
        {
            var result = validator.Validate(new GetItemScopeBundlePricesQuery(invalid));
            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, e => e.ErrorCode == PromotionErrorCodes.BenefitSelectionInvalid);
        }
    }
}
