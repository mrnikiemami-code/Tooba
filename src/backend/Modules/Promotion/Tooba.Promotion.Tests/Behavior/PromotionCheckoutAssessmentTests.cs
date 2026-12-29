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
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionCheckoutAssessmentTests
{
    private static readonly Guid Cart = Guid.NewGuid();
    private static CampaignCompositionEvidence Evidence(CampaignSelectedPaymentMethod? payment = null,
        long? shipping = null) => new(true, true, payment is null ? ["IRR"] : [payment.Currency], [], [],
            new(Cart, 7, payment, shipping, shipping.HasValue
                ? [new(Guid.NewGuid(), Guid.NewGuid(), "IRR", "method", [Guid.NewGuid()])] : []));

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
        internal bool SuppressProjection;
        internal int Version;
        internal IReadOnlyList<CheckoutGiftSelection>? Selections;
        internal long? Shipping;
        internal Guid? Coupon;
        internal CampaignRewardBatchPreparation Batch = new(
            new(Cart, 7, DateTimeOffset.UnixEpoch, "IR", "Marketplace", []), [],
            Composition: Evidence(), ChoiceRequirements: []);

        public Task<CampaignRewardBatchPreparation> ReadCompleteAsync(Guid cartId, int expectedCartVersion,
            Guid? authenticatedUserId, string? guestSecret, CampaignSelectedPaymentMethod? selectedPayment,
            IReadOnlyList<CheckoutGiftSelection>? selections, CancellationToken token,
            long? shippingSelectionRevision = null, Guid? protectedCouponReference = null)
        {
            Assert.Equal(Cart, cartId);
            Payment = selectedPayment;
            Version = expectedCartVersion;
            Selections = selections;
            Shipping = shippingSelectionRevision;
            Coupon = protectedCouponReference;
            Calls++;
            Buyer = authenticatedUserId;
            Secret = guestSecret;
            DuringRead?.Invoke();
            if (Fault is { } code) throw new SemanticException(new SemanticError(code));
            // Handler-only fixture: the infrastructure partition mapper is tested separately.
            return Task.FromResult(SuppressProjection ? Batch with { CompositionProjection = null }
                : Batch with { CompositionProjection = Batch.CompositionProjection ?? FixtureProjection(Batch) });
        }
    }

    private static CampaignCompositionBatchProjection? FixtureProjection(CampaignRewardBatchPreparation batch)
    {
        if (batch.Composition is not { Complete: true } evidence) return null;
        var partitions = evidence.Currencies.Select(currency =>
        {
            var rows = batch.Candidates.Where(c => c.Eligibility.Currency == currency).ToArray();
            var seeds = rows.Where(c => c.Eligibility.Eligible == true && c.Terms is not null).Select(c =>
            {
                var d = c.Eligibility;
                var header = new CampaignCompositionRevisionHeader(d.RevisionId, d.CampaignId, d.CampaignRevision,
                    d.TermsFingerprint, currency, c.Terms!.SellerPartyId, batch.Eligibility.Market, false, false,
                    batch.Eligibility.EvaluatedAt, null, null, null, null, null);
                return new CampaignCompositionCandidateSeed(new(d.CampaignId, d.RevisionId), header, c.PayloadHash!,
                    c.Terms.Document.Benefits.Select(b => b.BenefitId).ToArray(), d.LineIds,
                    d.Purchases.Select(p => p.SellerId).Distinct().ToArray(), [], d.SourceVersions, [], []);
            }).ToArray();
            return new CampaignCompositionPartitionInput(currency, rows.FirstOrDefault(c => c.Terms is not null)?.Terms?.CurrencyScale,
                [], [], seeds, rows.Where(c => c.Eligibility.Eligible == false).Select(c => c.Eligibility.RevisionId).ToArray(), null);
        }).ToArray();
        return new(batch.Eligibility.CartId, batch.Eligibility.CartVersion, batch.Eligibility.EvaluatedAt, null, partitions);
    }

    [Fact]
    public async Task Missing_or_drifted_composition_projection_cannot_fall_back_to_legacy_batch()
    {
        var reader = new Reader { SuppressProjection = true };
        var handler = new EvaluateCheckoutQueryHandler(reader, new Principal());
        var request = new EvaluateCheckoutQuery(new(Cart, 7));
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, (await handler.Handle(request, default)).Value.Status);
        reader.SuppressProjection = false;
        var projection = FixtureProjection(reader.Batch)!;
        reader.Batch = reader.Batch with { CompositionProjection = projection with { CartVersion = 6 } };
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, (await handler.Handle(request, default)).Value.Status);
        reader.Batch = reader.Batch with { CompositionProjection = projection with { Partitions = [] } };
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, (await handler.Handle(request, default)).Value.Status);
        reader.Batch = reader.Batch with { CompositionProjection = projection };
        Assert.Equal(CheckoutAssessmentStatus.NoEligible, (await handler.Handle(request, default)).Value.Status);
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
            { new(Guid.Empty, 7), new(Cart, 0), new(Cart, 7, new string('x', 257)),
                new(Cart, 7, ShippingSelectionRevision: 0), new(Cart, 7, ProtectedCouponReference: Guid.Empty) })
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
                Composition: Evidence(), ChoiceRequirements: []);
            Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, await Read());
            reader.Batch = reader.Batch with { Candidates = [new(decision, eligible == false ? "NOT_ELIGIBLE" : "UNKNOWN", null, null)] };
            Assert.Equal(eligible == false ? CheckoutAssessmentStatus.NoEligible : CheckoutAssessmentStatus.IncompleteFacts, await Read());
        }
    }

    [Fact]
    public async Task Payment_selection_is_scoped_to_the_expected_cart_and_requires_independent_owner_proof()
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
            [new(decision, "NOT_ELIGIBLE", null, null)], Composition: Evidence(), ChoiceRequirements: []);
        // A rule stamp alone is not proof for the explicit complete request.
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, (await handler.Handle(request, default)).Value.Status);
        reader.Batch = reader.Batch with { Composition = Evidence(new(Cart, 7, "IRR", method)) };
        Assert.Equal(CheckoutAssessmentStatus.NoEligible, (await handler.Handle(request, default)).Value.Status);
        // No rule referenced the explicit payment, but its owner proof still binds the cart.
        decision = decision with { SourceVersions = [] };
        reader.Batch = reader.Batch with { Eligibility = reader.Batch.Eligibility with { Decisions = [decision] },
            Candidates = [new(decision, "NOT_ELIGIBLE", null, null)] };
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
    public async Task Shipping_revision_requires_exact_proof_and_protected_coupon_cannot_fall_back()
    {
        var reader = new Reader();
        var handler = new EvaluateCheckoutQueryHandler(reader, new Principal());
        var request = new EvaluateCheckoutQuery(new(Cart, 7, ShippingSelectionRevision: 9));
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, (await handler.Handle(request, default)).Value.Status);
        Assert.Equal(9L, reader.Shipping);
        reader.Batch = reader.Batch with { Composition = Evidence(shipping: 9) };
        Assert.Equal(CheckoutAssessmentStatus.NoEligible, (await handler.Handle(request, default)).Value.Status);
        var coupon = Guid.NewGuid();
        var withCoupon = new EvaluateCheckoutQuery(request.Input with { ProtectedCouponReference = coupon });
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, (await handler.Handle(withCoupon, default)).Value.Status);
        Assert.Equal(coupon, reader.Coupon);
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, (await handler.Handle(
            new(request.Input with { ShippingSelectionRevision = 10 }), default)).Value.Status);
    }

    [Fact]
    public async Task Choices_are_only_returned_to_the_authorized_cart_and_never_as_a_quote()
    {
        var reader = new Reader();
        var user = new Principal();
        var handler = new EvaluateCheckoutQueryHandler(reader, user);
        var campaign = Guid.NewGuid();
        var revision = Guid.NewGuid();
        var fp = new string('a', 64);
        var promotion = Guid.NewGuid();
        var version = Guid.NewGuid();
        var d = new CampaignCartEligibilityDecision("IRR", campaign, revision, 1, promotion, version, 1,
            fp, true, "TEST", [], [], [], []);
        var terms = new CampaignRewardSnapshotTerms(1, 1, campaign, revision, null, fp, promotion, version, 1, 0,
            new("IRR", null, [], [], null), false, []);
        var selection = new CheckoutGiftSelection(campaign, revision, fp, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var requirement = new CheckoutGiftChoiceRequirement(Cart, 7, "IRR", [new(selection, "offer", Guid.NewGuid(), null, null)]);
        reader.Batch = new(reader.Batch.Eligibility with { Decisions = [d] },
            [new(d, "TEST", terms, fp, new(0, null, [], []))], Composition: Evidence(), ChoiceRequirements: [requirement]);
        var response = await handler.Handle(new(new(Cart, 7)), default);
        Assert.Equal(CheckoutAssessmentStatus.ChoiceRequired, response.Value.Status);
        Assert.Equal(selection, Assert.Single(Assert.Single(response.Value.GiftChoices!).Options).Selection);
        // The safe option carries no money. Without that diagnostic, a positive
        // projection lacking the whole-partition monetary basis must be incomplete.
        reader.Batch = reader.Batch with { ChoiceRequirements = [] };
        response = await handler.Handle(new(new(Cart, 7)), default);
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, response.Value.Status);
        Assert.Null(response.Value.GiftChoices);
        reader.Batch = reader.Batch with { ChoiceRequirements = [requirement with { CartVersion = 8 }] };
        response = await handler.Handle(new(new(Cart, 7)), default);
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, response.Value.Status);
        Assert.Null(response.Value.GiftChoices);
        reader.Batch = reader.Batch with { ChoiceRequirements = [requirement] };
        reader.DuringRead = () => user.UserId = Guid.NewGuid();
        Assert.True((await handler.Handle(new(new(Cart, 7)), default)).IsFailure);
    }

    [Fact]
    public async Task Only_exact_verified_target_can_return_identity_only_coupon_choices()
    {
        var reader = new Reader();
        var user = new Principal();
        var handler = new EvaluateCheckoutQueryHandler(reader, user);
        var campaign = Guid.NewGuid(); var revision = Guid.NewGuid(); var reference = Guid.NewGuid();
        var promotion = Guid.NewGuid(); var version = Guid.NewGuid(); var fp = new string('a', 64);
        var scope = new CampaignPolicyScope("test", ToobaEdition.Marketplace, null, Guid.NewGuid(), "IR");
        var d = new CampaignCartEligibilityDecision("IRR", campaign, revision, 1, promotion, version, 1,
            fp, true, "TEST", [], [], [], []);
        var terms = new CampaignRewardSnapshotTerms(1, 1, campaign, revision, null, fp, promotion, version, 1, 0,
            new("IRR", null, [], [], new("unlimited", null, null, null, null, null, "code", null, [])), true, []);
        var selection = new CheckoutGiftSelection(campaign, revision, fp, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var requirement = new CheckoutGiftChoiceRequirement(Cart, 7, "IRR", [new(selection, "offer", Guid.NewGuid(), null, null)]);
        var binding = new CampaignCouponBinding(reference, Guid.NewGuid(), scope,
            new(user.UserId, Guid.NewGuid(), null), Cart, 7, campaign, revision, 1, new(1, fp),
            DateTimeOffset.UnixEpoch.AddMinutes(-1), DateTimeOffset.UnixEpoch.AddMinutes(1));
        reader.Batch = new(reader.Batch.Eligibility with { Decisions = [d] },
            [new(d, "TEST", terms, fp, new(0, null, [], []))], Composition: Evidence(), ChoiceRequirements: [requirement],
            VerifiedCoupon: binding);
        var projection = FixtureProjection(reader.Batch)!;
        var exact = reader.Batch with { CompositionProjection = projection with { Scope = scope } };
        reader.Batch = exact;
        var request = new EvaluateCheckoutQuery(new(Cart, 7, ProtectedCouponReference: reference));
        var result = await handler.Handle(request, default);
        Assert.Equal(CheckoutAssessmentStatus.ChoiceRequired, result.Value.Status);
        Assert.Equal(selection, Assert.Single(Assert.Single(result.Value.GiftChoices!).Options).Selection);
        foreach (var changed in new CampaignRewardBatchPreparation[]
        {
            exact with { VerifiedCoupon = null },
            exact with { VerifiedCoupon = binding with { Reference = Guid.NewGuid() } },
            exact with { VerifiedCoupon = binding with { CartVersion = 8 } },
            exact with { VerifiedCoupon = binding with { Subject = binding.Subject with { ActorUserId = Guid.NewGuid() } } },
            exact with { VerifiedCoupon = binding with { ValidUntil = DateTimeOffset.UnixEpoch } },
            exact with { ChoiceRequirements = [requirement with { Options =
                [new(selection with { RevisionId = Guid.NewGuid() }, "offer", Guid.NewGuid(), null, null)] }] }
        })
        {
            reader.Batch = changed;
            var denied = await handler.Handle(request, default);
            Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts, denied.Value.Status);
            Assert.Null(denied.Value.GiftChoices);
        }
        reader.Batch = exact;
        Assert.Equal(CheckoutAssessmentStatus.IncompleteFacts,
            (await handler.Handle(new(new(Cart, 7)), default)).Value.Status);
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
