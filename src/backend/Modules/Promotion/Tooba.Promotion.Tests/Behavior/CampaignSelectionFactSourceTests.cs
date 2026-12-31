using Tooba.BuildingBlocks;
using Tooba.Order.Contracts.Shipping;
using Tooba.Payment.Contracts.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.StoreContext.Contracts.Current;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignSelectionFactSourceTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 26, 21, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task Shipping_is_exactly_scoped_and_partial_or_foreign_membership_is_not_inferred()
    {
        var owner = new Owners();
        var a = owner.Request("shipping_method", owner.A);
        var both = owner.Request("shipping_method");
        var source = owner.Selections;
        var results = await source.ReadAsync([a, both], default);
        Assert.Equal(1, owner.ShippingCalls);
        Assert.True(results[a.Key].Shipping!.SetEquals(["method-a"]));
        Assert.True(results[both.Key].Shipping!.SetEquals(["method-a", "method-b"]));
        Assert.Equal("7", Assert.Single(results[a.Key].Versions!).Version);

        var original = owner.Selection;
        owner.Selection = original with { Groups = [original.Groups[0]] };
        results = await source.ReadAsync([a, both], default);
        Assert.True(results.ContainsKey(a.Key));
        Assert.False(results.ContainsKey(both.Key));

        owner.Selection = original with { Groups = [original.Groups[0], original.Groups[1] with { SellerId = owner.A }] };
        Assert.Empty(await source.ReadAsync([a, both], default));
        owner.Selection = original with { Key = original.Key with { CartVersion = 2 } };
        Assert.Empty(await source.ReadAsync([a, both], default));
    }

    [Fact]
    public async Task Payment_requires_explicit_selectable_method_and_card_never_consumes_selection()
    {
        var owner = new Owners();
        var selected = owner.Request("payment_method");
        var absent = owner.Request("payment_method");
        absent = absent with { CartSelection = absent.CartSelection! with { PaymentMethodId = null } };
        var card = owner.Request("payment_method") with { HasCart = false, CartId = null, CartVersion = null };
        var result = await owner.Selections.ReadAsync([selected, absent, card], default);
        Assert.Equal(owner.Method, Assert.Single(result).Value.PaymentMethod);
        Assert.Equal(1, owner.PaymentCalls);
        owner.Selectable = false;
        Assert.Empty(await owner.Selections.ReadAsync([selected, absent, card], default));
        Assert.Equal(0, owner.ShippingCalls);
    }

    [Fact]
    public async Task Complete_selection_is_loaded_once_and_rechecked_even_without_rule_stamps()
    {
        var owner = new Owners();
        var ship = owner.Request("shipping_method");
        var pay = owner.Request("payment_method");
        var selected = new CampaignSelectedPaymentMethod(ship.CartId!.Value, ship.CartVersion!.Value, ship.Currency, owner.Method);
        var proof = await CampaignCompositionSelectionReader.ReadAsync(selected.CartId, selected.CartVersion,
            ship.CartSelection!.Lines, selected, 7, owner, owner, new(new(100, 4096)), () => { }, default);
        Assert.NotNull(proof);
        Assert.Equal(1, owner.ShippingCalls);
        Assert.Equal(1, owner.PaymentCalls);
        var results = await owner.Selections.ReadAsync([
            ship with { CartSelection = ship.CartSelection with { Composition = proof } },
            pay with { CartSelection = pay.CartSelection! with { Composition = proof } }
        ], default);
        Assert.Equal("7", Assert.Single(results[ship.Key].Versions!).Version);
        Assert.Equal(owner.Method, results[pay.Key].PaymentMethod);
        Assert.Equal(1, owner.ShippingCalls);
        Assert.Equal(1, owner.PaymentCalls);
        Assert.True(await CampaignCompositionSelectionReader.VerifyAsync(proof!.Evidence, owner, owner, () => { }, default));
        Assert.Equal(1, owner.RevisionCalls);
        Assert.Equal(2, owner.PaymentCalls);
        owner.Selectable = false;
        Assert.False(await CampaignCompositionSelectionReader.VerifyAsync(proof.Evidence, owner, owner, () => { }, default));
        owner.Selection = owner.Selection with { SelectionRevision = 8 };
        Assert.False(await CampaignCompositionSelectionReader.VerifyAsync(proof.Evidence, owner, owner, () => { }, default));
    }

    [Fact]
    public async Task Complete_selection_never_defaults_to_saved_shipping_and_rejects_partial_or_stale_groups()
    {
        var owner = new Owners();
        var ship = owner.Request("shipping_method");
        var proof = await CampaignCompositionSelectionReader.ReadAsync(ship.CartId!.Value, ship.CartVersion!.Value,
            ship.CartSelection!.Lines, null, null, owner, owner, new(new(100, 4096)), () => { }, default);
        Assert.NotNull(proof);
        Assert.Empty(await owner.Selections.ReadAsync([ship with { CartSelection = ship.CartSelection with { Composition = proof } }], default));
        Assert.Equal(0, owner.ShippingCalls);
        var saved = owner.Selection;
        owner.Selection = saved with { Groups = [saved.Groups[0]] };
        async Task<CampaignCompositionSelections?> Read(long revision) =>
            await CampaignCompositionSelectionReader.ReadAsync(ship.CartId.Value, ship.CartVersion.Value,
                ship.CartSelection.Lines, null, revision, owner, owner, new(new(100, 4096)), () => { }, default);
        Assert.Null(await Read(7));
        owner.Selection = saved with { Key = saved.Key with { CartVersion = 2 } };
        Assert.Null(await Read(7));
        owner.Selection = saved with { SelectionRevision = 8 };
        await Assert.ThrowsAsync<SemanticException>(() => Read(7));
        Assert.False(CampaignCompositionSelectionReader.ExactPayment([owner.Method, owner.Method], owner.Method));
    }

    [Fact]
    public async Task Local_time_uses_the_same_instant_for_cart_and_card_and_missing_zone_is_unknown()
    {
        var owner = new Owners();
        var clock = owner.Request("clock_range");
        var card = owner.Request("weekday") with { HasCart = false, CartId = null, CartVersion = null, CartSelection = null };
        var source = new CampaignTimeFactSource(owner, owner);
        var result = await source.ReadAsync([clock, card], default);
        Assert.Equal(At, result[clock.Key].LocalTime);
        Assert.Equal(new DateTimeOffset(2026, 12, 27, 1, 0, 0, TimeSpan.FromHours(3.5)).Offset,
            result[card.Key].LocalTime!.Value.Offset);
        Assert.Equal(27, result[card.Key].LocalTime!.Value.Day);
        owner.Store = owner.Store with { TimeZoneId = null };
        Assert.Empty(await source.ReadAsync([clock, card], default));
    }

    private sealed class Owners : ICurrentCommerceContext, ICurrentStoreCommerceContext,
        IPromotionShippingSelectionReader, IPromotionPaymentMethodSelectionReader
    {
        public Guid A { get; } = Guid.NewGuid();
        private Guid B { get; } = Guid.NewGuid();
        public Guid Method { get; } = Guid.NewGuid();
        private Guid Cart { get; } = Guid.NewGuid();
        private Guid LineA { get; } = Guid.NewGuid();
        private Guid LineB { get; } = Guid.NewGuid();
        public bool Selectable { get; set; } = true;
        public int ShippingCalls, PaymentCalls, RevisionCalls;
        public PromotionShippingSelection Selection { get; set; }
        public CommerceContext? Current { get; } = new(new EditionContext(ToobaEdition.Marketplace, "test-market"),
            null, new ConnectionReference("market"), "test");
        public StoreCommerceContext Store { get; set; } = new("IR", "IRR", "Marketplace") { TimeZoneId = "Asia/Tehran" };
        StoreCommerceContext? ICurrentStoreCommerceContext.Current => Store;
        public CampaignSelectionFactSource Selections => new(this, this, this, this);

        public Owners()
        {
            Selection = new(new(Cart, 1), 7,
                [new(Guid.NewGuid(), A, "IRR", "method-a", [LineA]),
                 new(Guid.NewGuid(), B, "IRR", "method-b", [LineB])]);
        }

        public EligibilityFactRequest Request(string fact, Guid? seller = null)
        {
            var version = Guid.NewGuid();
            var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version, null, 0, "all", At);
            var node = fact == "clock_range"
                ? PromotionConditionNode.CreateScalar(Guid.NewGuid(), version, root, 0,
                    new("clock_range", "between", TimeFrom: new TimeOnly(22, 0), TimeTo: new TimeOnly(2, 0)), At)
                : PromotionConditionNode.CreateReferenceSet(Guid.NewGuid(), version, root, 0,
                    fact == "payment_method" ? new(fact, "eq", PaymentMethodIds: [Method])
                    : new(fact, "eq", Codes: [fact == "weekday" ? "sun" : "method-a"], SellerId: seller), At);
            var purchases = new[] {
                new EligibilityPurchase(LineA, Guid.NewGuid(), A, Guid.NewGuid(), Guid.NewGuid(), 1, 10, 10, null),
                new EligibilityPurchase(LineB, Guid.NewGuid(), B, Guid.NewGuid(), Guid.NewGuid(), 1, 10, 10, null)
            }.Where(p => seller is null || p.SellerId == seller).ToArray();
            return new(new(new(Cart, Guid.NewGuid(), Guid.NewGuid(), version), node.NodeId),
                Guid.NewGuid(), seller, null, Current!, "IR", "IRR", "Marketplace", At, true, Cart, 1,
                node, purchases.Select(p => p.SellerId).ToHashSet(), purchases,
                new(new Dictionary<Guid, (Guid SellerId, string Currency)> { [LineA] = (A, "IRR"), [LineB] = (B, "IRR") }, Method));
        }

        public Task<IReadOnlyList<PromotionShippingSelection>> ReadAsync(
            IReadOnlyList<PromotionShippingSelectionKey> keys, CancellationToken token)
        {
            ShippingCalls++;
            Assert.Single(keys);
            return Task.FromResult<IReadOnlyList<PromotionShippingSelection>>([Selection]);
        }

        public Task<long?> ReadRevisionAsync(PromotionShippingSelectionKey key, CancellationToken token)
        {
            RevisionCalls++;
            return Task.FromResult<long?>(Selection.SelectionRevision);
        }

        public Task<IReadOnlyList<Guid>> ResolveSelectableAsync(IReadOnlyList<Guid> ids, CancellationToken token)
        {
            PaymentCalls++;
            Assert.Equal(Method, Assert.Single(ids));
            return Task.FromResult<IReadOnlyList<Guid>>(Selectable ? [Method] : []);
        }
    }
}
