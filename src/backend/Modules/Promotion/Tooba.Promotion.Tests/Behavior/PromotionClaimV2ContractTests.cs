using System.Globalization;
using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Presentation.Errors;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Endpoints.Errors;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionClaimV2ContractTests
{
    private static readonly string Hash = new('a', 64);

    private static CheckoutGiftSelection Gift() =>
        new(Guid.NewGuid(), Guid.NewGuid(), Hash, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

    private static ReservePromotionClaimRequest Reserve(IReadOnlyList<CheckoutGiftSelection> gifts) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 7, 1, Hash, 1,
            new(new("IRR", Guid.NewGuid()), 1, gifts, Guid.NewGuid()), "test-secret");

    private static void Invalid(Action action) =>
        Assert.Equal(PromotionErrorCodes.CheckoutV2Invalid, Assert.Throws<ContractOperationException>(action).Code);

    [Fact]
    public void Reserve_freezes_choices_and_rejects_missing_identity_duplicate_and_over_budget()
    {
        var first = Gift();
        var gifts = new List<CheckoutGiftSelection> { first };
        var input = Reserve(gifts);
        var frozen = PromotionCheckoutV2Validation.FreezeReserve(input, 2);
        gifts[0] = Gift();
        Assert.Equal(first, Assert.Single(frozen.Selections.Gifts));
        Assert.DoesNotContain("test-secret", frozen.ToString());
        Assert.DoesNotContain("test-secret", JsonSerializer.Serialize(frozen));
        foreach (var invalid in new[] {
            input with { OperationId = Guid.Empty },
            input with { ClaimId = Guid.Empty },
            input with { CartVersion = 0 },
            input with { AcceptedPlanFingerprint = new string('A', 64) },
            input with { PolicyVersion = 0 },
            input with { Selections = input.Selections with { Payment = new("irr", Guid.NewGuid()) } },
            input with { Selections = input.Selections with { ShippingSelectionRevision = 0 } },
            input with { Selections = input.Selections with { ProtectedCouponReference = Guid.Empty } },
            input with { Selections = input.Selections with { Gifts = [first, first with { RowId = Guid.NewGuid() }] } },
            input with { Selections = input.Selections with { Gifts = [first, Gift(), Gift()] } },
            input with { Selections = input.Selections with { Gifts = [first with { EffectiveCommitmentId = Guid.Empty }] } }
        })
            Invalid(() => PromotionCheckoutV2Validation.FreezeReserve(invalid, 2));
    }

    [Fact]
    public void Terminal_and_recovery_shape_requires_stable_ids_version_and_one_lookup_key()
    {
        var commit = new CommitPromotionClaimRequest(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1,
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        PromotionCheckoutV2Validation.RequireCommit(commit);
        Invalid(() => PromotionCheckoutV2Validation.RequireCommit(commit with { FinalOrderEventId = Guid.Empty }));
        Invalid(() => PromotionCheckoutV2Validation.RequireCommit(commit with { ExpectedClaimVersion = 0 }));
        var release = new ReleasePromotionClaimRequest(commit.OperationId, commit.ClaimId, commit.CheckoutId,
            1, commit.OrderIntentId, null, Guid.NewGuid(), PromotionClaimReleaseReason.CheckoutCancelled);
        PromotionCheckoutV2Validation.RequireRelease(release);
        Invalid(() => PromotionCheckoutV2Validation.RequireRelease(release with { Reason = PromotionClaimReleaseReason.Compensation }));
        Invalid(() => PromotionCheckoutV2Validation.RequireRelease(release with { Reason = (PromotionClaimReleaseReason)999 }));
        var recover = new GetPromotionClaimRequest(commit.CheckoutId, Guid.NewGuid(), OperationId: commit.OperationId,
            GuestSecret: "test-secret");
        PromotionCheckoutV2Validation.RequireRecovery(recover);
        Assert.DoesNotContain("test-secret", JsonSerializer.Serialize(recover));
        Assert.DoesNotContain("test-secret", recover.ToString());
        Invalid(() => PromotionCheckoutV2Validation.RequireRecovery(recover with { ClaimId = commit.ClaimId }));
        Invalid(() => PromotionCheckoutV2Validation.RequireRecovery(recover with { OperationId = null }));
    }

    [Theory]
    [InlineData(PromotionErrorCodes.CheckoutV2Invalid, 400)]
    [InlineData(PromotionErrorCodes.CheckoutV2Unavailable, 404)]
    [InlineData(PromotionErrorCodes.CheckoutV2Stale, 409)]
    [InlineData(PromotionErrorCodes.CheckoutV2Capacity, 409)]
    [InlineData(PromotionErrorCodes.CheckoutV2Conflict, 409)]
    [InlineData(PromotionErrorCodes.CheckoutV2Retryable, 503)]
    [InlineData(PromotionErrorCodes.CheckoutV2UnknownOutcome, 503)]
    public void V2_errors_are_uniquely_catalogued_and_use_real_module_resource_fallback(string code, int http)
    {
        var contributor = new PromotionErrorCatalogContributor();
        var descriptor = Assert.Single(contributor.Contribute().Where(d => d.Code == code));
        Assert.Equal(http, descriptor.HttpStatus);
        Assert.Equal(code, descriptor.LocalizationKey);
        Assert.True(PromotionErrorCodes.IsKnown(code));
        var resources = new PromotionErrorResourceSet();
        Assert.True(resources.Owns(code));
        var en = resources.GetString(code, CultureInfo.GetCultureInfo("en-US"));
        var fa = resources.GetString(code, CultureInfo.GetCultureInfo("fa-IR"));
        Assert.False(string.IsNullOrWhiteSpace(en));
        Assert.False(string.IsNullOrWhiteSpace(fa));
        Assert.NotEqual(en, fa);
        Assert.Equal(en, resources.GetString(code, CultureInfo.InvariantCulture));
    }
}
