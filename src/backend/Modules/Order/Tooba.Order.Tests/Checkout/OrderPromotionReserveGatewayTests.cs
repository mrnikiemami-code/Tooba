using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Infrastructure.Checkout.Persistence;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class OrderPromotionReserveGatewayTests
{
    private sealed class PromotionBoundary : IPromotionAcceptedReserveV2
    {
        internal readonly Guid Actor = Guid.NewGuid();
        internal readonly Guid Customer = Guid.NewGuid();
        internal ReservePromotionClaimRequest? VerifyRequest, ReserveRequest;
        internal PromotionAcceptedReserveIdentity? VerifyIdentity, ReserveIdentity;
        internal PromotionAcceptedReserveAttempt Next = new(null, null);
        public Task<PromotionVerifiedAcceptedSubject?> VerifyAcceptedAsync(ReservePromotionClaimRequest request,
            PromotionAcceptedReserveIdentity expected, CancellationToken token)
        {
            VerifyRequest = request; VerifyIdentity = expected;
            return Task.FromResult<PromotionVerifiedAcceptedSubject?>(new(Actor, Customer));
        }
        public Task<PromotionAcceptedReserveAttempt> ReserveAcceptedAsync(ReservePromotionClaimRequest request,
            PromotionAcceptedReserveIdentity expected, Guid expectedCustomerId, CancellationToken token)
        {
            Assert.Equal(Customer, expectedCustomerId);
            ReserveRequest = request; ReserveIdentity = expected;
            // Fixture only: absence of durable receipt must remain unknown.
            return Task.FromResult(Next);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Verify_and_reserve_preserve_exact_durable_v1_or_v2_selection(bool coupon)
    {
        var boundary = new PromotionBoundary();
        var gateway = new OrderPromotionReserveGateway([boundary]);
        var key = new OrderPromotionReserveLookup(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var reference = coupon ? Guid.NewGuid() : (Guid?)null;
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var material = new OrderPromotionAcceptedMaterial(coupon ? 2 : 1,
            new("test", "Marketplace", null, Guid.NewGuid(), "IR"), new string('a', 64), new string('b', 64),
            3, "IRR", 0, now, now.AddMinutes(1), "TEST-ONLY", new(new("IRR", Guid.NewGuid()), 4, [], reference));
        var fingerprint = new string('c', 64);
        var verified = await gateway.VerifyAcceptedAsync(new(key, 7, 1, fingerprint, 2, material), default);
        Assert.NotNull(verified);
        var result = await gateway.ReserveAsync(new(key.OperationId, key.IntentId, key.ClaimId, key.CheckoutId, key.CartId,
            7, 1, boundary.Customer, boundary.Actor, fingerprint, 2, material, false), default);
        Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome, result.Outcome);
        Assert.Equal(reference, boundary.VerifyRequest!.Selections.ProtectedCouponReference);
        Assert.Equal(reference, boundary.ReserveRequest!.Selections.ProtectedCouponReference);
        Assert.Equal(boundary.VerifyIdentity, boundary.ReserveIdentity);
        Assert.Equal(boundary.VerifyRequest.OperationId, boundary.ReserveRequest.OperationId);
        Assert.Equal(boundary.VerifyRequest.Selections.Payment, boundary.ReserveRequest.Selections.Payment);
        Assert.Equal(boundary.VerifyRequest.Selections.ShippingSelectionRevision, boundary.ReserveRequest.Selections.ShippingSelectionRevision);
    }

    [Fact]
    public async Task Missing_or_duplicate_execution_provider_denies_before_any_boundary_call()
    {
        var first = new PromotionBoundary();
        var second = new PromotionBoundary();
        var (input, authority) = Requests(first);
        foreach (IPromotionAcceptedReserveV2[] sources in new IPromotionAcceptedReserveV2[][] { [], [first, second] })
        {
            var gateway = new OrderPromotionReserveGateway(sources);
            Assert.Null(await gateway.VerifyAcceptedAsync(input, default));
            Assert.Equal(OrderPromotionReserveOutcome.UnknownOutcome, (await gateway.ReserveAsync(authority, default)).Outcome);
        }
        Assert.Null(first.VerifyRequest); Assert.Null(second.VerifyRequest);
        Assert.Null(first.ReserveRequest); Assert.Null(second.ReserveRequest);
    }

    [Theory]
    [InlineData(PromotionErrorCodes.CheckoutV2Stale, OrderPromotionReserveOutcome.Rejected)]
    [InlineData(PromotionErrorCodes.CheckoutV2Capacity, OrderPromotionReserveOutcome.Rejected)]
    [InlineData(PromotionErrorCodes.CheckoutV2Conflict, OrderPromotionReserveOutcome.Rejected)]
    [InlineData(PromotionErrorCodes.CheckoutV2UnknownOutcome, OrderPromotionReserveOutcome.UnknownOutcome)]
    [InlineData(PromotionErrorCodes.CheckoutV2Retryable, OrderPromotionReserveOutcome.UnknownOutcome)]
    [InlineData(PromotionErrorCodes.CheckoutV2Unavailable, OrderPromotionReserveOutcome.UnknownOutcome)]
    [InlineData("unexpected", OrderPromotionReserveOutcome.UnknownOutcome)]
    public async Task Only_supported_finalized_rejections_are_terminal(string code, OrderPromotionReserveOutcome expected)
    {
        var boundary = new PromotionBoundary();
        var (_, authority) = Requests(boundary);
        var gateway = new OrderPromotionReserveGateway([boundary]);
        boundary.Next = new(new(authority.OperationId, authority.ClaimId, null, null, code), code);
        var result = await gateway.ReserveAsync(authority, default);
        Assert.Equal(expected, result.Outcome);
        Assert.Equal(expected == OrderPromotionReserveOutcome.Rejected, result.Receipt is not null);
    }

    private static (AcceptOrderPromotionIntent, OrderPromotionReserveAuthority) Requests(PromotionBoundary boundary)
    {
        var key = new OrderPromotionReserveLookup(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var now = DateTimeOffset.UnixEpoch.AddDays(1);
        var material = new OrderPromotionAcceptedMaterial(1, new("test", "Marketplace", null, Guid.NewGuid(), "IR"),
            new string('a', 64), new string('b', 64), 3, "IRR", 0, now, now.AddMinutes(1), "TEST-ONLY", new(null, null, []));
        var fingerprint = new string('c', 64);
        return (new(key, 7, 1, fingerprint, 2, material),
            new(key.OperationId, key.IntentId, key.ClaimId, key.CheckoutId, key.CartId, 7, 1,
                boundary.Customer, boundary.Actor, fingerprint, 2, material, false));
    }
}
