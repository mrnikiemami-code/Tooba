using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Order.Contracts.Storefront;
using Tooba.Promotion.Application.Promotions.Commands;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Infrastructure.DependencyInjection;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

/// <summary>Actual module registration, contract adapter, MediatR handlers and reserve routing.
/// Owner/accepted execution and terminal fixtures are controlled test boundaries, NOT real
/// durable PostgreSQL receipts, owner approval, host activation, or end-to-end V12 evidence.</summary>
public sealed class PromotionClaimV2IntegrationTests
{
    private sealed record Commerce(CommerceContext? Current) : ICurrentCommerceContext;
    private sealed record Store(StoreCommerceContext? Current) : ICurrentStoreCommerceContext;
    private sealed class User : ICurrentAuthenticatedUser
    {
        public Guid? UserId { get; set; } = Guid.NewGuid();
        public bool IsAuthenticated => UserId.HasValue;
    }
    private sealed class Environment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Test";
        public string ApplicationName { get; set; } = "Promotion.Tests";
        public string ContentRootPath { get; set; } = ".";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
    private sealed class Owner : IOrderPromotionReserveIntentReader
    {
        internal OrderPromotionReserveAuthority? Fact;
        internal int Reads;
        internal Action? DuringRead;
        public Task<OrderPromotionReserveAuthority?> ReadAsync(OrderPromotionReserveLookup key, CancellationToken token)
        { Reads++; DuringRead?.Invoke(); return Task.FromResult(Fact); }
    }
    private sealed class Accepted : IPromotionAcceptedReserveV2
    {
        internal int Calls;
        internal PromotionAcceptedReserveIdentity? Identity;
        internal ReservePromotionClaimRequest? Request;
        internal Guid Customer;
        internal PromotionAcceptedReserveAttempt? Next;
        internal bool Throw;
        public Task<PromotionVerifiedAcceptedSubject?> VerifyAcceptedAsync(ReservePromotionClaimRequest request,
            PromotionAcceptedReserveIdentity expected, CancellationToken token) =>
            throw new InvalidOperationException("Reserve routing must not compute the accepted plan twice.");
        public Task<PromotionAcceptedReserveAttempt> ReserveAcceptedAsync(ReservePromotionClaimRequest request,
            PromotionAcceptedReserveIdentity expected, Guid customer, CancellationToken token)
        {
            Calls++; Identity = expected; Request = request; Customer = customer;
            if (Throw) throw new InvalidOperationException("TEST-ONLY lost response after dispatch");
            return Task.FromResult(Next ?? new(new(request.OperationId, request.ClaimId,
                new(request.ClaimId, request.CheckoutId, PromotionClaimStatus.Reserved, 1, expected.AcceptedUntil), Guid.NewGuid()), null));
        }
    }
    private sealed class Shadow : IPromotionShadowComparisonReader
    {
        internal int Calls;
        internal ComparePromotionShadowRequest? Input;
        public Task<Result<PromotionShadowAssessment>> CompareAsync(ComparePromotionShadowRequest request, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Calls++; Input = request;
            return Task.FromResult(Result.Success(new PromotionShadowAssessment(PromotionShadowStatus.NotComparable,
                PromotionShadowReason.MissingVerifiedFacts)));
        }
    }
    private sealed class Terminal : IPromotionTerminalClaimOperations
    {
        internal int Commits, Releases, Gets;
        private static Result<T> Denied<T>() => Result.Failure<T>(new SemanticError(PromotionErrorCodes.CheckoutV2Unavailable));
        public Task<Result<PromotionClaimReceipt>> CommitAsync(CommitPromotionClaimRequest request, CancellationToken token)
        { Commits++; return Task.FromResult(Denied<PromotionClaimReceipt>()); }
        public Task<Result<PromotionClaimReceipt>> ReleaseAsync(ReleasePromotionClaimRequest request, CancellationToken token)
        { Releases++; return Task.FromResult(Denied<PromotionClaimReceipt>()); }
        public Task<Result<PromotionClaimReadResult>> GetAsync(GetPromotionClaimRequest request, CancellationToken token)
        { Gets++; return Task.FromResult(Denied<PromotionClaimReadResult>()); }
    }

    private sealed class Fixture
    {
        internal readonly User Actor = new();
        internal readonly Owner Source = new();
        internal readonly Accepted Execution = new();
        internal readonly Terminal TerminalBoundary = new();
        internal readonly ReservePromotionClaimRequest Request;
        internal readonly Commerce CommerceAccess;
        internal readonly Store StoreAccess;
        internal Fixture(bool marketplace, bool coupon = true)
        {
            var store = Guid.NewGuid();
            var route = new ConnectionReference("v12-test");
            var edition = marketplace ? ToobaEdition.Marketplace : ToobaEdition.SingleStore;
            TenantContext? tenant = marketplace ? null : new(new TenantId("tenant"), TenantStatus.Active, route,
                null, null, null, "test.invalid", null);
            CommerceAccess = new(new CommerceContext(new(edition, "v12-test"), tenant, route, "test-only"));
            StoreAccess = new(new StoreCommerceContext("IR", "IRR", "Marketplace")
            { MerchandisingStoreId = store, AllowedMarkets = ["IR"] });
            var reference = coupon ? Guid.NewGuid() : (Guid?)null;
            Request = new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 7, 1,
                new string('a', 64), 3, new(new("IRR", Guid.NewGuid()), 5, [], reference));
            var now = DateTimeOffset.UnixEpoch.AddDays(1);
            var material = new OrderPromotionAcceptedMaterial(coupon ? 2 : 1,
                new("v12-test", edition.ToString(), tenant?.TenantId.Value, store, "IR"), new string('b', 64), new string('c', 64),
                4, "IRR", 0, now, now.AddMinutes(1), "TEST-ONLY", new(
                    new("IRR", Request.Selections.Payment!.MethodId), Request.Selections.ShippingSelectionRevision, [], reference));
            Source.Fact = new(Request.OperationId, Request.OrderIntentId, Request.ClaimId, Request.CheckoutId, Request.CartId,
                Request.CartVersion, Request.IntentSchemaVersion, Guid.NewGuid(), Actor.UserId!.Value,
                Request.AcceptedPlanFingerprint, Request.PolicyVersion, material, true); // replay-only fixture
        }

        internal ServiceProvider Build(bool registerOwner = true, bool duplicate = false, Shadow? shadow = null)
        {
            var services = new ServiceCollection();
            var config = new ConfigurationBuilder().Build();
            services.AddSingleton<IConfiguration>(config);
            services.AddLogging();
            services.AddMediatR(c => c.RegisterServicesFromAssemblyContaining<ReservePromotionClaimCommand>());
            new PromotionModule().AddServices(services, config, new Environment());
            // Resolve only the actual in-process route. Replace just the external execution
            // boundary for this mapping test; all actual M1/M2 provider tests are separate.
            services.RemoveAll<IPromotionAcceptedReserveV2>();
            services.AddSingleton<IPromotionAcceptedReserveV2>(Execution);
            services.RemoveAll<IPromotionTerminalClaimOperations>();
            services.AddSingleton<IPromotionTerminalClaimOperations>(TerminalBoundary);
            if (shadow is not null)
            {
                services.RemoveAll<IPromotionShadowComparisonReader>();
                services.AddSingleton<IPromotionShadowComparisonReader>(shadow);
            }
            if (registerOwner) services.AddSingleton<IOrderPromotionReserveIntentReader>(Source);
            if (duplicate) services.AddSingleton<IOrderPromotionReserveIntentReader>(new Owner());
            services.AddSingleton<ICurrentCommerceContext>(CommerceAccess);
            services.AddSingleton<ICurrentStoreCommerceContext>(StoreAccess);
            services.AddSingleton<ICurrentAuthenticatedUser>(Actor);
            return services.BuildServiceProvider();
        }
    }

    [Fact]
    public async Task Shadow_query_uses_registered_read_only_route_without_reserve_or_terminal_dispatch()
    {
        var f = new Fixture(true);
        var shadow = new Shadow();
        using var provider = f.Build(shadow: shadow); using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<IPromotionShadowComparisonV2>();
        var m = f.Source.Fact!.Material;
        var identity = new PromotionAcceptedReserveIdentity(m.Scope.DeploymentId, m.Scope.Edition,
            m.Scope.TenantId, m.Scope.StoreId, m.Scope.Market, m.PolicyFingerprint, m.PlanId,
            m.Generation, m.Currency, m.CurrencyScale, m.ValidFrom, m.ValidUntil, m.AcceptanceReference);
        var input = new ComparePromotionShadowRequest(f.Request, identity);
        var result = await port.CompareAsync(input, default);
        Assert.True(result.IsSuccess);
        Assert.Equal(PromotionShadowStatus.NotComparable, result.Value.Status);
        Assert.False(result.Value.FundingParityProved);
        Assert.Same(input, shadow.Input);
        Assert.Equal(1, shadow.Calls);
        Assert.Equal(0, f.Execution.Calls);
        Assert.Equal(0, f.Source.Reads);
        Assert.Equal(0, f.TerminalBoundary.Commits + f.TerminalBoundary.Releases + f.TerminalBoundary.Gets);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Registered_route_dispatches_exact_owner_identity_once_for_both_editions_and_versions(bool marketplace, bool coupon)
    {
        var f = new Fixture(marketplace, coupon);
        using var provider = f.Build(); using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<IPromotionClaimsV2>();
        var result = await port.ReserveAsync(f.Request, default);
        Assert.True(result.IsSuccess);
        Assert.Equal(f.Request.ClaimId, result.Value.Claim!.ClaimId);
        Assert.Equal(1, f.Source.Reads); Assert.Equal(1, f.Execution.Calls);
        Assert.Equal(f.Source.Fact!.CustomerId, f.Execution.Customer);
        Assert.Equal(f.Source.Fact.Material.Scope.StoreId, f.Execution.Identity!.StoreId);
        Assert.Equal(f.Source.Fact.Material.Scope.Market, f.Execution.Identity.Market);
        Assert.Equal(f.Source.Fact.Material.ValidUntil, f.Execution.Identity.AcceptedUntil);
        Assert.Equal(f.Request.Selections.ProtectedCouponReference, f.Execution.Request!.Selections.ProtectedCouponReference);

        // Each terminal command and read is sent through its own registered handler,
        // rather than accidentally invoking reserve or the old checkout evaluator.
        var commit = new CommitPromotionClaimRequest(Guid.NewGuid(), f.Request.ClaimId, f.Request.CheckoutId, 1,
            f.Request.OrderIntentId, Guid.NewGuid(), Guid.NewGuid());
        var release = new ReleasePromotionClaimRequest(Guid.NewGuid(), f.Request.ClaimId, f.Request.CheckoutId,
            1, f.Request.OrderIntentId, null, Guid.NewGuid(), PromotionClaimReleaseReason.CheckoutCancelled);
        Assert.False((await port.CommitAsync(commit, default)).IsSuccess);
        Assert.False((await port.ReleaseAsync(release, default)).IsSuccess);
        Assert.False((await port.GetAsync(new(f.Request.CheckoutId, f.Request.CartId, f.Request.ClaimId), default)).IsSuccess);
        Assert.Equal((1, 1, 1), (f.TerminalBoundary.Commits, f.TerminalBoundary.Releases, f.TerminalBoundary.Gets));
        Assert.Equal(1, f.Execution.Calls);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Missing_or_duplicate_owner_never_dispatches(bool registered, bool duplicate)
    {
        var f = new Fixture(true);
        using var provider = f.Build(registered, duplicate); using var scope = provider.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<IPromotionClaimsV2>().ReserveAsync(f.Request, default);
        Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, result.FirstError.Code);
        Assert.Equal(0, f.Source.Reads); Assert.Equal(0, f.Execution.Calls);
    }

    [Fact]
    public async Task Invalid_foreign_coupon_and_actor_drift_are_denied_before_execution()
    {
        var f = new Fixture(true);
        using var provider = f.Build(); using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<IPromotionClaimsV2>();
        var malformed = await port.ReserveAsync(f.Request with { OperationId = Guid.Empty }, default);
        Assert.Equal(PromotionErrorCodes.CheckoutV2Invalid, malformed.FirstError.Code);
        Assert.Equal(0, f.Source.Reads);
        foreach (var input in new[] { f.Request with { Selections = f.Request.Selections with { ProtectedCouponReference = Guid.NewGuid() } },
            f.Request with { ClaimId = Guid.NewGuid() } })
            Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, (await port.ReserveAsync(input, default)).FirstError.Code);
        f.Source.DuringRead = () => f.Actor.UserId = Guid.NewGuid();
        Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable, (await port.ReserveAsync(f.Request, default)).FirstError.Code);
        Assert.Equal(0, f.Execution.Calls);
    }

    [Fact]
    public async Task Missing_malformed_or_lost_receipt_cannot_be_reported_as_success()
    {
        var f = new Fixture(false);
        using var provider = f.Build(); using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<IPromotionClaimsV2>();
        f.Execution.Next = new(null, PromotionErrorCodes.CheckoutV2Capacity);
        Assert.Equal(PromotionErrorCodes.CheckoutV2UnknownOutcome, (await port.ReserveAsync(f.Request, default)).FirstError.Code);
        f.Execution.Next = new(null, null);
        Assert.Equal(PromotionErrorCodes.CheckoutV2UnknownOutcome, (await port.ReserveAsync(f.Request, default)).FirstError.Code);
        f.Execution.Next = new(new(Guid.NewGuid(), f.Request.ClaimId, null, null, PromotionErrorCodes.CheckoutV2Capacity),
            PromotionErrorCodes.CheckoutV2Capacity);
        Assert.Equal(PromotionErrorCodes.CheckoutV2UnknownOutcome, (await port.ReserveAsync(f.Request, default)).FirstError.Code);
        f.Execution.Next = new(new(f.Request.OperationId, f.Request.ClaimId, null, null, PromotionErrorCodes.CheckoutV2Capacity),
            PromotionErrorCodes.CheckoutV2Capacity);
        Assert.Equal(PromotionErrorCodes.CheckoutV2Capacity, (await port.ReserveAsync(f.Request, default)).FirstError.Code);
        // A receipt-shaped response with a technical, non-final code is not a
        // finalized rejection in the real receipt store.
        f.Execution.Next = new(new(f.Request.OperationId, f.Request.ClaimId, null, null, PromotionErrorCodes.CheckoutV2Retryable),
            PromotionErrorCodes.CheckoutV2Retryable);
        Assert.Equal(PromotionErrorCodes.CheckoutV2UnknownOutcome, (await port.ReserveAsync(f.Request, default)).FirstError.Code);
        f.Execution.Throw = true;
        Assert.Equal(PromotionErrorCodes.CheckoutV2UnknownOutcome, (await port.ReserveAsync(f.Request, default)).FirstError.Code);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => port.ReserveAsync(f.Request, cancelled.Token));
        Assert.Equal(6, f.Execution.Calls);
    }
    [Fact]
    public void H1_owner_read_contract_is_registered_once_as_scoped_without_adding_an_execution_route()
    {
        var services = new ServiceCollection();
        var config = new ConfigurationBuilder().Build();
        new PromotionModule().AddServices(services, config, new Environment());
        var registration = Assert.Single(services.Where(x => x.ServiceType == typeof(IPromotionClaimAllocationsV2)));
        Assert.Equal(ServiceLifetime.Scoped, registration.Lifetime);
        Assert.Equal(typeof(Tooba.Promotion.Infrastructure.Directories.PromotionClaimAllocationsV2Reader), registration.ImplementationType);
        Assert.Single(services.Where(x => x.ServiceType == typeof(IPromotionClaimsV2)));
    }
}
