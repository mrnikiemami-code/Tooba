using Tooba.Order.Application.Checkout.Process;
using Tooba.Order.Contracts.Storefront;
using Tooba.Order.Domain.Checkout;
using Xunit;

namespace Tooba.Order.Tests.Checkout;

public sealed class AcceptedPromotionIntentMaterialTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(1);
    private static OrderPromotionAcceptedMaterial Material() => new(1, new("test", "Marketplace", null, Guid.NewGuid(), "IR"),
        new string('a', 64), new string('c', 64), 1, "IRR", 0, Now.AddMinutes(-1), Now.AddMinutes(2), "test-only-accepted-plan",
        new(new("IRR", Guid.NewGuid()), 2, []));
    private static AcceptedPromotionIntent Record(OrderPromotionAcceptedMaterial material, string? scope = null, string? json = null)
        => AcceptedPromotionIntent.Create(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            1, 1, Guid.NewGuid(), Guid.NewGuid(), material.Scope.StoreId,
            scope ?? AcceptedPromotionIntentMaterialCodec.ScopeIdentity(material.Scope)!,
            new string('b', 64), 3, json ?? AcceptedPromotionIntentMaterialCodec.Encode(material)!, Now);

    [Fact]
    public void Exact_durable_material_roundtrips_and_untyped_or_wrong_scope_fails_closed()
    {
        var material = Material();
        var actual = AcceptedPromotionIntentMaterialCodec.Decode(Record(material));
        Assert.NotNull(actual);
        Assert.Equal(material.Scope, actual!.Scope);
        Assert.Equal(material.ValidUntil, actual.ValidUntil);
        Assert.Equal(material.Selections.Payment, actual.Selections.Payment);
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Decode(Record(material, scope: "legacy")));
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Decode(Record(material, json: """{"gift":"old"}""")));
        var changed = material with { Scope = material.Scope with { Market = "US" } };
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Decode(Record(material,
            json: AcceptedPromotionIntentMaterialCodec.Encode(changed))));
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Decode(Record(material with { ValidUntil = Now })));
    }

    [Fact]
    public void V2_codec_preserves_exact_opaque_reference_and_v1_stays_unmodified()
    {
        var v1 = Material();
        Assert.DoesNotContain("protectedCouponReference", AcceptedPromotionIntentMaterialCodec.Encode(v1)!);
        var reference = Guid.NewGuid();
        var v2 = v1 with { Version = AcceptedPromotionIntentMaterialCodec.CouponVersion,
            Selections = v1.Selections with { ProtectedCouponReference = reference } };
        var decoded = AcceptedPromotionIntentMaterialCodec.Decode(Record(v2));
        Assert.NotNull(decoded);
        Assert.Equal(reference, decoded!.Selections.ProtectedCouponReference);
        Assert.Equal(2, decoded.Version);
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Encode(v2 with { Version = 1 }));
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Encode(v2 with
            { Selections = v2.Selections with { ProtectedCouponReference = Guid.Empty } }));
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Encode(v2 with
            { Selections = v2.Selections with { ProtectedCouponReference = null } }));
    }

    [Fact]
    public void Missing_policy_malformed_selection_and_ambiguous_gift_are_not_accepted()
    {
        var source = Material();
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Encode(source with { PolicyFingerprint = "not-a-hash" }));
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Encode(source with { Version = 2 }));
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Encode(source with { Scope = source.Scope with { TenantId = "other" } }));
        var gift = new OrderPromotionGiftChoice(Guid.NewGuid(), Guid.NewGuid(), new string('a', 64),
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Encode(source with
            { Selections = source.Selections with { Gifts = [gift, gift] } }));
        Assert.Null(AcceptedPromotionIntentMaterialCodec.Encode(source with
            { Selections = source.Selections with { ShippingSelectionRevision = 0 } }));
    }
}
