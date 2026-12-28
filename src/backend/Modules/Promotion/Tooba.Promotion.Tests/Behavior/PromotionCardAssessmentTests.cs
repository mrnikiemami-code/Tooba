using Microsoft.Extensions.DependencyInjection;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Promotions.Queries;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Infrastructure.Adapters;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionCardAssessmentTests
{
    private sealed class Principal : ICurrentAuthenticatedUser
    {
        public bool IsAuthenticated { get; set; } = true;
        public Guid? UserId { get; set; } = Guid.NewGuid();
    }

    private sealed class Reader : ICampaignCardAssessmentReader
    {
        internal int Calls;
        internal Guid? Buyer;
        internal Guid[]? Requested;
        internal Action? DuringRead;
        internal CampaignCardAssessmentRead? Response;

        public Task<CampaignCardAssessmentRead> ReadForAssessmentAsync(IReadOnlyList<Guid> ids,
            Guid? authenticatedUserId, CancellationToken token)
        {
            Calls++;
            Buyer = authenticatedUserId;
            DuringRead?.Invoke();
            Requested = ids.ToArray();
            return Task.FromResult(Response ?? new CampaignCardAssessmentRead(
                Preview(ids.Select(id => new CampaignCardEligibility(id, null, [])).ToArray()), false));
        }
    }

    private static CampaignCardEligibilityPreview Preview(params CampaignCardEligibility[] rows) =>
        new("IR", "IRR", "Marketplace", DateTimeOffset.UnixEpoch, rows);

    private static CampaignCartEligibilityDecision Decision(bool? eligible, string currency = "IRR") =>
        new(currency, Guid.NewGuid(), Guid.NewGuid(), 1, Guid.NewGuid(), Guid.NewGuid(), 1,
            new string('a', 64), eligible, "TEST", [], [], [], []);

    [Fact]
    public async Task Adapter_dispatches_one_bounded_read_for_forty_cards_using_server_identity()
    {
        var ids = Enumerable.Range(0, 40).Select(_ => Guid.NewGuid()).ToArray();
        var reader = new Reader();
        var user = new Principal();
        var services = new ServiceCollection();
        services.AddMediatR(c => c.RegisterServicesFromAssemblyContaining<EvaluateBatchQuery>());
        services.AddSingleton<ICampaignCardAssessmentReader>(reader);
        services.AddSingleton<ICurrentAuthenticatedUser>(user);
        services.AddScoped<IPromotionEvaluationV2, PromotionEvaluationV2Adapter>();
        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        var port = scope.ServiceProvider.GetRequiredService<IPromotionEvaluationV2>();
        var result = await port.AssessCardsAsync(new(ids), default);
        Assert.True(result.IsSuccess);
        Assert.False(result.Value.ResourceLimited);
        Assert.Equal(ids, result.Value.Cards.Select(x => x.OfferId));
        Assert.All(result.Value.Cards, x => Assert.Equal(CardAssessmentStatus.NoEligible, x.Status));
        Assert.Equal(user.UserId, reader.Buyer);
        Assert.Equal(1, reader.Calls);
    }

    [Fact]
    public async Task Empty_duplicate_oversized_and_inconsistent_identity_are_rejected_before_owner_read()
    {
        var id = Guid.NewGuid();
        var reader = new Reader();
        var user = new Principal();
        var handler = new EvaluateBatchQueryHandler(reader, user);
        foreach (var ids in new IReadOnlyList<Guid>[]
        {
            [], [Guid.Empty], [id, id], Enumerable.Range(0, 41).Select(_ => Guid.NewGuid()).ToArray()
        })
        {
            var result = await handler.Handle(new(new(ids)), default);
            Assert.True(result.IsFailure);
            Assert.Equal(PromotionErrorCodes.CampaignValidation, result.FirstError.Code);
        }
        user.IsAuthenticated = false; // Do not silently use a residual authenticated user ID.
        Assert.True((await handler.Handle(new(new([id])), default)).IsFailure);
        user.UserId = null;
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            handler.Handle(new(new([id])), new CancellationToken(true)));
        Assert.Equal(0, reader.Calls);
    }

    [Fact]
    public async Task Anonymous_request_is_frozen_and_principal_drift_is_rejected()
    {
        var ids = new List<Guid> { Guid.NewGuid() };
        var original = ids[0];
        var user = new Principal { IsAuthenticated = false, UserId = null };
        var reader = new Reader { DuringRead = () => ids[0] = Guid.NewGuid() };
        var handler = new EvaluateBatchQueryHandler(reader, user);
        var result = await handler.Handle(new(new(ids)), default);
        Assert.Equal(original, Assert.Single(result.Value.Cards).OfferId);
        Assert.Equal(original, Assert.Single(reader.Requested!));
        Assert.Null(reader.Buyer);
        reader.DuringRead = () => { user.IsAuthenticated = true; user.UserId = Guid.NewGuid(); };
        Assert.True((await handler.Handle(new(new(ids)), default)).IsFailure);
    }

    [Fact]
    public async Task Unknown_unavailable_and_positive_are_not_conflated_with_no_match()
    {
        var ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        var reader = new Reader { Response = new(Preview(
            new CampaignCardEligibility(ids[4], null, [Decision(false)]),
            new(ids[3], "OFFER_UNAVAILABLE", []),
            new(ids[2], null, [Decision(true), Decision(null)]),
            new(ids[1], null, [Decision(true)]),
            new(ids[0], null, [])), false) };
        var handler = new EvaluateBatchQueryHandler(reader, new Principal());
        var result = await handler.Handle(new(new(ids)), default);
        Assert.Equal(ids, result.Value.Cards.Select(c => c.OfferId));
        Assert.Equal(new[] { CardAssessmentStatus.NoEligible, CardAssessmentStatus.PolicyBlocked,
            CardAssessmentStatus.IncompleteFacts, CardAssessmentStatus.IncompleteFacts, CardAssessmentStatus.NoEligible },
            result.Value.Cards.Select(c => c.Status));
    }

    [Fact]
    public async Task Foreign_missing_duplicate_cards_or_mixed_currency_cannot_establish_a_match()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var reader = new Reader();
        var handler = new EvaluateBatchQueryHandler(reader, new Principal());
        foreach (var preview in new[]
        {
            Preview(new CampaignCardEligibility(a, null, [])),
            Preview(new CampaignCardEligibility(a, null, []), new CampaignCardEligibility(a, null, [])),
            Preview(new CampaignCardEligibility(a, null, []), new CampaignCardEligibility(Guid.NewGuid(), null, []))
        })
        {
            reader.Response = new(preview, false);
            var result = await handler.Handle(new(new([a, b])), default);
            Assert.Equal(new[] { a, b }, result.Value.Cards.Select(c => c.OfferId));
            Assert.All(result.Value.Cards, c => Assert.Equal(CardAssessmentStatus.IncompleteFacts, c.Status));
        }
        var decision = Decision(true);
        reader.Response = new(Preview(new CampaignCardEligibility(a, null, [decision, decision]),
            new(b, null, [Decision(true, "USD")])), false);
        var mismatched = await handler.Handle(new(new([a, b])), default);
        Assert.All(mismatched.Value.Cards, c => Assert.Equal(CardAssessmentStatus.IncompleteFacts, c.Status));
    }

    [Fact]
    public async Task Resource_exhaustion_discards_even_positive_returned_rows()
    {
        var id = Guid.NewGuid();
        var reader = new Reader { Response = new(Preview(new CampaignCardEligibility(id, null, [Decision(true)])), true) };
        var result = await new EvaluateBatchQueryHandler(reader, new Principal()).Handle(new(new([id])), default);
        Assert.True(result.Value.ResourceLimited);
        Assert.Empty(result.Value.Cards);
    }

    private sealed record Commerce(CommerceContext? Current) : ICurrentCommerceContext;
    private sealed record Store(StoreCommerceContext? Current) : ICurrentStoreCommerceContext;

    [Theory]
    [InlineData(ToobaEdition.Marketplace)]
    [InlineData(ToobaEdition.SingleStore)]
    public async Task Actual_owner_reader_checks_scope_and_budget_before_any_owner_lookup(ToobaEdition edition)
    {
        var connection = new ConnectionReference("test-db");
        TenantContext? tenant = edition == ToobaEdition.SingleStore
            ? new(new TenantId("test-tenant"), TenantStatus.Active, connection, null, null, null, "test.local", null)
            : null;
        var context = new CommerceContext(new(edition, "test-deployment"), tenant, connection, "test");
        var store = new Store(new("IR", "IRR", "Marketplace"));
        // Deliberately omit downstream collaborators. Exhaustion must happen before those can be called.
        CampaignCartEligibilityReader Build(CommerceContext? value) =>
            new(null!, null!, null!, null!, new Commerce(value), store, null!, rewardSettings: new(1, 1024));
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var result = await Build(context).ReadForAssessmentAsync(ids, null, default);
        Assert.True(result.ResourceLimited);
        Assert.Null(result.Preview);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Build(null).ReadForAssessmentAsync(ids, null, default));
        if (tenant is not null)
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                Build(context with { Tenant = tenant with { Status = TenantStatus.Disabled } })
                    .ReadForAssessmentAsync(ids, null, default));
    }
}
