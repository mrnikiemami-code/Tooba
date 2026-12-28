using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Errors;
using Microsoft.Extensions.DependencyInjection;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Infrastructure.Adapters;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionCheckoutAssessmentTests
{
    private static readonly Guid Cart = Guid.NewGuid();

    private sealed class Principal : ICurrentAuthenticatedUser
    {
        public bool IsAuthenticated { get; set; } = true;
        public Guid? UserId { get; set; } = Guid.NewGuid();
    }

    private sealed class Reader : ICampaignFullRewardBatchReader
    {
        internal int Calls;
        internal Guid? Buyer;
        internal string? Secret;
        internal Action? DuringRead;
        internal CampaignSelectedPaymentMethod? Payment;
        internal string? Fault;
        internal int Version;
        internal IReadOnlyList<CheckoutGiftSelection>? Selections;
        internal CampaignRewardBatchPreparation Batch = new(
            new(Cart, 7, DateTimeOffset.UnixEpoch, "IR", "Marketplace", []), [],
            Composition: new(true, true, [], [], []));

        public Task<CampaignRewardBatchPreparation> ReadCompleteAsync(Guid cartId, int expectedCartVersion,
            Guid? authenticatedUserId, string? guestSecret, CampaignSelectedPaymentMethod? selectedPayment,
            IReadOnlyList<CheckoutGiftSelection>? selections, CancellationToken token)
        {
            Assert.Equal(Cart, cartId);
            Payment = selectedPayment;
            Version = expectedCartVersion;
            Selections = selections;
            Calls++;
            Buyer = authenticatedUserId;
            Secret = guestSecret;
            DuringRead?.Invoke();
            if (Fault is { } code) throw new SemanticException(new SemanticError(code));
            return Task.FromResult(Batch);
        }
    }

    [Fact]
    public async Task Adapter_dispatches_once_with_server_principal_and_no_legacy_dependencies()
    {
        var reader = new Reader();
        var user = new Principal();
        var services = new ServiceCollection();
        services.AddMediatR(c => c.RegisterServicesFromAssemblyContaining<EvaluateCheckoutQuery>());
        services.AddSingleton<ICampaignFullRewardBatchReader>(reader);
        services.AddSingleton<ICurrentAuthenticatedUser>(user);
        services.AddScoped<IPromotionEvaluationV2, PromotionEvaluationV2Adapter>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<IPromotionEvaluationV2>();
        var result = await port.AssessCartAsync(new(Cart, 7), default);
        Assert.Equal(CheckoutAssessmentStatus.NoEligible, result.Value.Status);
        Assert.Equal(1, reader.Calls);
        Assert.Equal(user.UserId, reader.Buyer);
    }

    [Fact]
    public async Task Entire_gift_map_and_version_use_the_complete_reader_once()
    {
        var reader = new Reader();
        var handler = new EvaluateCheckoutQueryHandler(reader, new Principal());
        CheckoutGiftSelection[] selections =
        [
            new(Guid.NewGuid(), Guid.NewGuid(), new string('a', 64), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()),
            new(Guid.NewGuid(), Guid.NewGuid(), new string('b', 64), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid())
        ];
        reader.Batch = reader.Batch with { RequestStatus = "COMPOSITION_CHOICE_UNAVAILABLE" };
        var result = await handler.Handle(new(new(Cart, 7, GiftSelections: selections)), default);
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, result.Value.Status);
        Assert.Equal(7, reader.Version);
        Assert.Same(selections, reader.Selections);
        Assert.Equal(1, reader.Calls);
    }

    [Fact]
    public async Task Guest_access_is_forwarded_only_to_owner_and_omitted_from_diagnostics()
    {
        var reader = new Reader();
        var input = new CheckoutAssessmentRequest(Cart, 7, "test-guest-proof");
        var query = new EvaluateCheckoutQuery(input);
        var handler = new EvaluateCheckoutQueryHandler(reader, new Principal { IsAuthenticated = false, UserId = null });
        Assert.DoesNotContain("test-guest-proof", input.ToString());
        Assert.DoesNotContain("test-guest-proof", query.ToString());
        Assert.DoesNotContain("test-guest-proof", JsonSerializer.Serialize(query));
        Assert.True((await handler.Handle(query, default)).IsSuccess);
        Assert.Null(reader.Buyer);
        Assert.Equal(input.GuestSecret, reader.Secret);
    }

    [Fact]
    public async Task Invalid_requests_and_cancellation_do_not_reach_reader()
    {
        var reader = new Reader();
        var user = new Principal();
        var handler = new EvaluateCheckoutQueryHandler(reader, user);
        foreach (var input in new CheckoutAssessmentRequest[]
            { new(Guid.Empty, 7), new(Cart, 0), new(Cart, 7, new string('x', 257)) })
            Assert.Equal(PromotionErrorCodes.CheckoutV2Invalid,
                (await handler.Handle(new(input), default)).FirstError.Code);
        user.UserId = null;
        Assert.True((await handler.Handle(new(new(Cart, 7)), default)).IsFailure);
        user.IsAuthenticated = false;
        Assert.True((await handler.Handle(new(new(Cart, 7)), default)).IsFailure);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            handler.Handle(new(new(Cart, 7)), new CancellationToken(true)));
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task Stale_cart_changed_actor_or_foreign_cart_cannot_establish_eligibility()
    {
        var reader = new Reader();
        var user = new Principal();
        var handler = new EvaluateCheckoutQueryHandler(reader, user);
        var request = new EvaluateCheckoutQuery(new(Cart, 7));
        Assert.Equal(CheckoutAssessmentStatus.RepriceRequired,
            (await handler.Handle(new(new(Cart, 6)), default)).Value.Status);
        reader.DuringRead = () => user.UserId = Guid.NewGuid();
        Assert.True((await handler.Handle(request, default)).IsFailure);
        reader.DuringRead = null;
        reader.Batch = reader.Batch with { Eligibility = reader.Batch.Eligibility with { CartId = Guid.NewGuid() } };
        Assert.True((await handler.Handle(request, default)).IsFailure);
    }

    [Fact]
    public async Task Exhausted_unknown_truncated_and_unproved_batches_are_distinct_from_no_match()
    {
        var reader = new Reader();
        var handler = new EvaluateCheckoutQueryHandler(reader, new Principal());
        async Task<CheckoutAssessmentStatus> Read() =>
            (await handler.Handle(new(new(Cart, 7)), default)).Value.Status;
        reader.Batch = reader.Batch with { Composition = null };
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, await Read());
        reader.Batch = reader.Batch with { Composition = new(false, true, [], [], []) };
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, await Read());
        reader.Batch = reader.Batch with { RequestStatus = "EVALUATION_RESOURCE_LIMIT" };
        Assert.Equal(CheckoutAssessmentStatus.ResourceLimit, await Read());
        reader.Batch = reader.Batch with { RequestStatus = "FUTURE_FAILURE" };
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, await Read());
        foreach (var eligible in new bool?[] { null, true, false })
        {
            var decision = new CampaignCartEligibilityDecision("IRR", Guid.NewGuid(), Guid.NewGuid(), 1,
                Guid.NewGuid(), Guid.NewGuid(), 1, new string('a', 64), eligible, "TEST", [], [], [], []);
            reader.Batch = new(reader.Batch.Eligibility with { Decisions = [decision] }, [],
                Composition: new(true, true, ["IRR"], [], []));
            Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, await Read());
            reader.Batch = reader.Batch with { Candidates = [new(decision, eligible == false ? "NOT_ELIGIBLE" : "UNKNOWN", null, null)] };
            Assert.Equal(eligible == false ? CheckoutAssessmentStatus.NoEligible : CheckoutAssessmentStatus.IncompleteFacts, await Read());
        }
    }

    [Fact]
    public async Task Payment_selection_is_scoped_to_the_expected_cart_and_requires_owner_stamp()
    {
        var reader = new Reader();
        var handler = new EvaluateCheckoutQueryHandler(reader, new Principal());
        var method = Guid.NewGuid();
        var request = new EvaluateCheckoutQuery(new(Cart, 7, Payment: new("IRR", method)));
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, (await handler.Handle(request, default)).Value.Status);
        Assert.Equal(new CampaignSelectedPaymentMethod(Cart, 7, "IRR", method), reader.Payment);
        var decision = new CampaignCartEligibilityDecision("IRR", Guid.NewGuid(), Guid.NewGuid(), 1,
            Guid.NewGuid(), Guid.NewGuid(), 1, new string('a', 64), false, "TEST", [], [], [],
            [new(Guid.NewGuid(), CampaignSelectionAuthorities.Payment, method.ToString("D"), null)]);
        reader.Batch = new(reader.Batch.Eligibility with { Decisions = [decision] },
            [new(decision, "NOT_ELIGIBLE", null, null)], Composition: new(true, true, ["IRR"], [], []));
        Assert.Equal(CheckoutAssessmentStatus.NoEligible, (await handler.Handle(request, default)).Value.Status);
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts,
            (await handler.Handle(new(new(Cart, 7, Payment: new("USD", method))), default)).Value.Status);
        reader.Batch = new(reader.Batch.Eligibility with { Decisions = [decision, decision] },
            [new(decision, "NOT_ELIGIBLE", null, null), new(decision, "NOT_ELIGIBLE", null, null)]);
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, (await handler.Handle(request, default)).Value.Status);
        var calls = reader.Calls;
        Assert.True((await handler.Handle(new(new(Cart, 7, Payment: new("irr", method))), default)).IsFailure);
        Assert.True((await handler.Handle(new(new(Cart, 7, Payment: new("IRR", Guid.Empty))), default)).IsFailure);
        Assert.Equal(calls, reader.Calls);
    }

    [Fact]
    public async Task Port_collapses_owner_denials_but_preserves_unknown_errors_and_reprice()
    {
        var reader = new Reader();
        var services = new ServiceCollection();
        services.AddMediatR(c => c.RegisterServicesFromAssemblyContaining<EvaluateCheckoutQuery>());
        services.AddSingleton<ICampaignFullRewardBatchReader>(reader);
        services.AddSingleton<ICurrentAuthenticatedUser>(new Principal());
        services.AddScoped<IPromotionEvaluationV2, PromotionEvaluationV2Adapter>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<IPromotionEvaluationV2>();
        foreach (var code in new[] { CartErrorCodes.Missing, CartErrorCodes.AccessDenied, CartErrorCodes.GuestInvalid,
            CartErrorCodes.Expired, CartErrorCodes.AuthenticationRequired })
        {
            reader.Fault = code;
            Assert.Equal(PromotionErrorCodes.CheckoutV2Unavailable,
                (await port.AssessCartAsync(new(Cart, 7), default)).FirstError.Code);
        }
        reader.Fault = CartErrorCodes.VersionConflict;
        Assert.Equal(CheckoutAssessmentStatus.RepriceRequired, (await port.AssessCartAsync(new(Cart, 7), default)).Value.Status);
        reader.Fault = CartErrorCodes.CommerceContextUnavailable;
        Assert.Equal(reader.Fault, (await port.AssessCartAsync(new(Cart, 7), default)).FirstError.Code);
    }
}
