using Tooba.Order.Application.Storefront.Shipping;
using Xunit;

namespace Tooba.Order.Tests.Storefront;

public sealed class StorefrontOfferShippingEligibilityTests
{
    [Fact]
    public void Separate_groups_keep_their_own_methods_but_a_combined_group_requires_intersection()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var rules = new StorefrontOfferShippingEligibility(new Dictionary<Guid, HashSet<string>>
        {
            [first] = new(StringComparer.OrdinalIgnoreCase) { "truck", "post" },
            [second] = new(StringComparer.OrdinalIgnoreCase) { "freight", "post" },
        });

        Assert.True(rules.AllowsAnyGroup([[first], [second]], "truck"));
        Assert.True(rules.AllowsAnyGroup([[first], [second]], "freight"));
        Assert.False(rules.AllowsAnyGroup([[first, second]], "truck"));
        Assert.False(rules.AllowsAnyGroup([[first, second]], "freight"));
        Assert.True(rules.AllowsAnyGroup([[first, second]], "post"));
        Assert.True(rules.AllowsGroup([first], "TRUCK"));
        Assert.True(rules.AllowsGroup([second], "freight"));
        Assert.False(rules.AllowsGroup([first, second], "truck"));
        Assert.False(rules.AllowsGroup([first, second], "freight"));
        Assert.True(rules.AllowsGroup([first, second], "post"));
    }

    [Fact]
    public void Service_level_identity_does_not_authorize_an_unselected_child_option()
    {
        var line = Guid.NewGuid();
        var rules = new StorefrontOfferShippingEligibility(new Dictionary<Guid, HashSet<string>>
        {
            [line] = new(StringComparer.OrdinalIgnoreCase) { "post", "tipax:express" },
        });
        Assert.True(rules.AllowsGroup([line], "POST"));
        Assert.True(rules.AllowsGroup([line], "tipax:express"));
        Assert.False(rules.AllowsGroup([line], "post:standard"));
        Assert.False(rules.AllowsGroup([line], "tipax"));
    }

    [Fact]
    public void Missing_empty_or_disjoint_membership_never_falls_back_to_automatic()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var unavailable = Guid.NewGuid();
        var rules = new StorefrontOfferShippingEligibility(new Dictionary<Guid, HashSet<string>>
        {
            [first] = new(StringComparer.OrdinalIgnoreCase) { "truck" },
            [second] = new(StringComparer.OrdinalIgnoreCase) { "freight" },
            [unavailable] = new(StringComparer.OrdinalIgnoreCase),
        });

        Assert.False(rules.AllowsGroup([first, second], "truck"));
        Assert.False(rules.AllowsGroup([first, second], "freight"));
        Assert.False(rules.AllowsGroup([first, unavailable], "truck"));
        Assert.False(rules.AllowsGroup([Guid.NewGuid()], "truck"));
        Assert.False(rules.AllowsGroup([], "truck"));
        Assert.False(rules.AllowsGroup([first], ""));
    }
}
