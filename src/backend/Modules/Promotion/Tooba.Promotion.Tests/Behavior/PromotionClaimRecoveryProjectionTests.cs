using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionClaimRecoveryProjectionTests
{
    private static PromotionClaimRow Row() => new()
    {
        ClaimId = Guid.NewGuid(), CheckoutId = Guid.NewGuid(), Status = "consumed", Version = 2,
        ExpiresAt = DateTimeOffset.UnixEpoch.AddDays(3), ScopeFingerprint = new string('a', 64),
        PlanId = new string('b', 64), AcceptedFingerprint = new string('c', 64),
        PolicyFingerprint = new string('d', 64), Currency = "IRR"
    };

    [Fact]
    public void Historic_receipt_is_not_rewritten_when_current_claim_is_terminal()
    {
        var row = Row();
        var original = new PromotionClaimReceipt(Guid.NewGuid(), row.ClaimId,
            new(row.ClaimId, row.CheckoutId, PromotionClaimStatus.Reserved, 1, row.ExpiresAt), Guid.NewGuid());
        var result = PromotionClaimRecoveryReader.Project(row, original, row.ExpiresAt);
        Assert.Null(result.ErrorCode);
        Assert.Equal(original, result.Value!.Receipt);
        Assert.Equal(PromotionClaimStatus.Consumed, result.Value.Claim!.Status);
        Assert.Equal(2L, result.Value.Claim.Version);
        Assert.Null(PromotionClaimRecoveryReader.Project(row, null, row.ExpiresAt).Value!.Receipt);
    }

    [Fact]
    public void Scope_identity_and_terminal_version_disagreement_are_not_exposed()
    {
        var row = Row();
        var bad = new PromotionClaimReceipt(Guid.NewGuid(), row.ClaimId,
            new(row.ClaimId, row.CheckoutId, PromotionClaimStatus.Released, 2, row.ExpiresAt), Guid.NewGuid());
        Assert.Null(PromotionClaimRecoveryReader.Project(row, bad, row.ExpiresAt).Value);
        Assert.Null(PromotionClaimRecoveryReader.Project(row, bad with { ClaimId = Guid.NewGuid() }, row.ExpiresAt).Value);
        Assert.Null(PromotionClaimRecoveryReader.Project(row, null, row.ExpiresAt.AddSeconds(1)).Value);
        Assert.Null(PromotionClaimRecoveryReader.Project(null, bad, row.ExpiresAt).Value);
        var rejected = new PromotionClaimReceipt(Guid.NewGuid(), row.ClaimId, null, null, PromotionErrorCodes.CheckoutV2Capacity);
        Assert.Equal(rejected, PromotionClaimRecoveryReader.Project(null, rejected, row.ExpiresAt).Value!.Receipt);
    }
}
