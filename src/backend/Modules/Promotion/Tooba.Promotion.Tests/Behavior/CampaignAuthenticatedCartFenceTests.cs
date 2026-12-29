using Tooba.BuildingBlocks;
using Tooba.Cart.Contracts.Checkout;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignAuthenticatedCartFenceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(1);
    private static readonly Guid Actor = Guid.NewGuid(), Cart = Guid.NewGuid();
    private static readonly CampaignPolicyScope Scope = new("test-only", ToobaEdition.Marketplace, null, Guid.NewGuid(), "IR");
    private const int Version = 7;
    private const string Channel = "Marketplace";
    private static readonly AuthenticatedCartAccessSnapshot Valid = new(Cart, Version, Actor, "IR", Channel, Now, Now.AddMinutes(2));

    private sealed class Owner(AuthenticatedCartAccessSnapshot? evidence) : ICartAuthenticatedAccessReader
    {
        internal int Reads;
        public Task<AuthenticatedCartAccessSnapshot?> ReadAsync(Guid cartId, int version, Guid actorUserId,
            string market, string channel, CancellationToken token)
        {
            Assert.Equal(Cart, cartId);
            Assert.Equal(Version, version);
            Assert.Equal(Actor, actorUserId);
            Assert.Equal("IR", market);
            Assert.Equal(Channel, channel);
            Reads++;
            return Task.FromResult(evidence);
        }
    }

    private static Task<AuthenticatedCartAccessSnapshot?> Read(params ICartAuthenticatedAccessReader[] owners) =>
        new CampaignAuthenticatedCartFence(owners).ReadAsync(Scope, Channel, Actor, Cart, Version, new(new(100_000, 1_000_000)), default);

    [Fact]
    public async Task Only_one_exact_cart_owner_can_prove_the_accepted_lifetime()
    {
        var owner = new Owner(Valid);
        Assert.Null(await Read());
        Assert.Null(await Read(owner, owner));
        Assert.Equal(0, owner.Reads);
        var exact = Assert.IsType<AuthenticatedCartAccessSnapshot>(await Read(owner));
        Assert.Equal(1, owner.Reads);
        Assert.True(CampaignAuthenticatedCartFence.Covers(exact, Now.AddMinutes(-1), Now.AddMinutes(2)));
        Assert.False(CampaignAuthenticatedCartFence.Covers(exact, Now.AddTicks(10), Now.AddMinutes(2)));
        Assert.False(CampaignAuthenticatedCartFence.Covers(exact, Now.AddMinutes(-1), Now));
        Assert.False(CampaignAuthenticatedCartFence.Covers(exact, Now.AddMinutes(-1), Now.AddMinutes(2).AddTicks(10)));
    }

    [Fact]
    public async Task Missing_or_foreign_owner_material_is_not_an_access_proof()
    {
        Assert.Null(await Read(new Owner(null)));
        AuthenticatedCartAccessSnapshot[] invalid =
        [
            Valid with { ActorUserId = Guid.NewGuid() },
            Valid with { CartId = Guid.NewGuid() },
            Valid with { Version = Version + 1 },
            Valid with { Market = "OTHER" },
            Valid with { Channel = "OTHER" },
            Valid with { ExpiresAt = Now },
            Valid with { CheckedAt = Now.AddTicks(1) }
        ];
        foreach (var evidence in invalid)
            Assert.Null(await Read(new Owner(evidence)));
    }
}
