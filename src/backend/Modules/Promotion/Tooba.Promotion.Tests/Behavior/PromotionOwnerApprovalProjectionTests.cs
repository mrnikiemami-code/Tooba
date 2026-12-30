using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionOwnerApprovalProjectionTests
{
    private static readonly DateTimeOffset At = DateTimeOffset.UnixEpoch.AddDays(10);
    private static readonly string Digest = new('a', 64);
    private static readonly CampaignPolicyScope Scope = new("test-only", ToobaEdition.SingleStore, "test-tenant",
        Guid.Parse("3bb7cea7-1f76-4e82-a798-2bad3f3749a8"), "test-market");
    private static CampaignRewardWorkBudget Budget() => new(new(100_000, 1_000_000));

    // Ephemeral test-only signing key. Production never creates a signing key or approval.
    private static byte[] Sign(ECDsa key, byte[] payload)
    {
        var signed = new byte[12 + payload.Length + 64];
        "TOOBAA01"u8.CopyTo(signed.AsSpan(0, 8));
        BinaryPrimitives.WriteInt32BigEndian(signed.AsSpan(8, 4), payload.Length);
        payload.CopyTo(signed, 12);
        var signature = key.SignData(signed.AsSpan(0, 12 + payload.Length), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        Assert.Equal(64, signature.Length);
        signature.CopyTo(signed, 12 + payload.Length);
        return signed;
    }

    [Fact]
    public void Signed_exact_permit_is_required_and_tampered_or_wrong_owner_denies()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var foreign = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var permit = new PromotionOwnerCouponPermit("coupon-issue", Digest, "TEST-OWNER", At.AddMinutes(-1),
            At.AddMinutes(1), true, true, false, null);
        var signed = Sign(key, JsonSerializer.SerializeToUtf8Bytes(permit));
        var spki = key.ExportSubjectPublicKeyInfo();
        var decoded = PromotionOwnerApprovalProjection.Decode<PromotionOwnerCouponPermit>(signed, signed.Length, spki);
        Assert.Equal(permit, decoded);
        Assert.True(PromotionOwnerCouponAdministrationAuthority.Matches(decoded, "coupon-issue", Digest, At));
        Assert.False(PromotionOwnerCouponAdministrationAuthority.Matches(decoded, "coupon-revoke", Digest, At));
        Assert.False(PromotionOwnerCouponAdministrationAuthority.Matches(decoded, "coupon-issue", new string('b', 64), At));
        Assert.False(PromotionOwnerCouponAdministrationAuthority.Matches(decoded, "coupon-issue", Digest, permit.ValidUntil));
        Assert.Null(PromotionOwnerApprovalProjection.Decode<PromotionOwnerCouponPermit>(signed, signed.Length - 1, spki));
        Assert.Null(PromotionOwnerApprovalProjection.Decode<PromotionOwnerCouponPermit>(signed, signed.Length, foreign.ExportSubjectPublicKeyInfo()));
        signed[12] ^= 1;
        Assert.Null(PromotionOwnerApprovalProjection.Decode<PromotionOwnerCouponPermit>(signed, signed.Length, spki));
        var duplicate = Sign(key, Encoding.UTF8.GetBytes("{\"Purpose\":\"coupon-issue\",\"Purpose\":\"coupon-revoke\"}"));
        Assert.Null(PromotionOwnerApprovalProjection.Decode<PromotionOwnerCouponPermit>(duplicate, duplicate.Length, spki));
    }

    [Fact]
    public void Signed_economic_currency_is_reconstructed_through_the_domain_factory()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        Assert.True(CampaignRewardCurrency.TryCreate("IRR", 0, out var currency));
        var capture = new CampaignCompositionCapacitySnapshot(true, Digest, currency, []);
        var signed = Sign(key, JsonSerializer.SerializeToUtf8Bytes(capture));
        var restored = PromotionOwnerApprovalProjection.Decode<CampaignCompositionCapacitySnapshot>(
            signed, signed.Length, key.ExportSubjectPublicKeyInfo());
        Assert.NotNull(restored);
        Assert.Equal(currency, restored!.Currency);
        Assert.True(restored.Currency.IsValid);
    }

    [Theory]
    [InlineData("{\"Code\":\"IRR\",\"Scale\":0}")]
    [InlineData("{\"Code\":\"USD\",\"Scale\":2,\"IsValid\":true}")]
    public void Explicit_signed_currency_shape_accepts_valid_owner_material(string currency)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var payload = Encoding.UTF8.GetBytes("{\"Complete\":true,\"BaselineFingerprint\":\"" + Digest + "\",\"Currency\":" + currency + ",\"Entries\":[]}");
        var signed = Sign(key, payload);
        var decoded = PromotionOwnerApprovalProjection.Decode<CampaignCompositionCapacitySnapshot>(
            signed, signed.Length, key.ExportSubjectPublicKeyInfo());
        Assert.NotNull(decoded);
        Assert.True(decoded!.Currency.IsValid);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"Code\":\"IRR\"}")]
    [InlineData("{\"Code\":\"irr\",\"Scale\":0}")]
    [InlineData("{\"Code\":\"IRR\",\"Scale\":5}")]
    [InlineData("{\"Code\":\"IRR\",\"Scale\":0,\"IsValid\":false}")]
    [InlineData("{\"Code\":\"IRR\",\"Scale\":0,\"Scale\":2}")]
    [InlineData("{\"Code\":\"IRR\",\"Scale\":0,\"Unknown\":0}")]
    public void Malformed_signed_currency_cannot_become_a_default_or_coerced_value(string currency)
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var payload = Encoding.UTF8.GetBytes("{\"Complete\":true,\"BaselineFingerprint\":\"" + Digest + "\",\"Currency\":" + currency + ",\"Entries\":[]}");
        var signed = Sign(key, payload);
        Assert.Null(PromotionOwnerApprovalProjection.Decode<CampaignCompositionCapacitySnapshot>(
            signed, signed.Length, key.ExportSubjectPublicKeyInfo()));
    }

    [Fact]
    public void Policy_is_reconstructed_and_must_match_its_approved_scope_window_and_fingerprint()
    {
        var rules = new CampaignCompositionRules(CampaignCompetitionScope.CurrencyPartition, 1,
            CampaignCompositionObjective.MaximizeDirectPayableReduction, CampaignCompositionPriority.NoPriority,
            CampaignCompositionTie.BlockDifferentCommitments, CampaignPricePrecedence.SetPriceFirst,
            CampaignOverlapRule.DisallowSharedQuantity, 0,
            [CampaignDiscountFamily.Percentage, CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Tier]);
        var policy = CampaignCompositionPolicySnapshotFactory.Create(1, Scope, "TEST-ONLY", At, At.AddDays(1),
            rules, Budget(), default);
        var ns = CampaignEconomicPublicationPolicy.ScopeHash(Scope, Budget(), default);
        var document = new PromotionOwnerPolicyDocument("policy", ns, Scope, 1, "TEST-ONLY", At,
            At.AddDays(1), rules, policy.Fingerprint);
        Assert.Equal(policy.Identity, PromotionOwnerPolicyCatalog.Materialize(document, Scope, ns, At, Budget(), default)?.Identity);
        Assert.Null(PromotionOwnerPolicyCatalog.Materialize(document with { Version = 2 }, Scope, ns, At, Budget(), default));
        Assert.Null(PromotionOwnerPolicyCatalog.Materialize(document with { Scope = Scope with { Market = "other" } },
            Scope, ns, At, Budget(), default));
        Assert.Null(PromotionOwnerPolicyCatalog.Materialize(document with { Rules = rules with { MaximumStack = 2 } },
            Scope, ns, At, Budget(), default));
        Assert.Null(PromotionOwnerPolicyCatalog.Materialize(document, Scope, ns, document.EffectiveTo, Budget(), default));
    }

    [Fact]
    public void Exact_coupon_permit_material_changes_with_actor_alias_token_or_rotation()
    {
        var actor = Guid.NewGuid();
        var t = new CampaignCouponTokenFacts(Guid.NewGuid(), Scope, Guid.NewGuid(), Guid.NewGuid(), 1,
            new(1, Digest), CampaignCouponAccess.Public, null, CampaignCouponQuota.OneTime, 1,
            CampaignCouponReuse.NeverRestore, At, At.AddMinutes(5), false, 0, 0, 1);
        var alias = new PromotionCouponLookupAlias(1, new byte[32]);
        string Fingerprint(Guid user, CampaignCouponTokenFacts token, long generation, PromotionCouponLookupAlias a) =>
            PromotionOwnerCouponAdministrationAuthority.IssueFingerprint(user, token, generation, a, Budget(), default);
        var original = Fingerprint(actor, t, 1, alias);
        Assert.NotEqual(original, Fingerprint(Guid.NewGuid(), t, 1, alias));
        Assert.NotEqual(original, Fingerprint(actor, t with { ValidUntil = t.ValidUntil.AddMinutes(1) }, 1, alias));
        Assert.NotEqual(original, Fingerprint(actor, t, 2, alias));
        Assert.NotEqual(original, Fingerprint(actor, t, 1, new(1, Enumerable.Repeat((byte)1, 32).ToArray())));
        Assert.NotEqual(original, PromotionOwnerCouponAdministrationAuthority.RevocationFingerprint(actor, Scope, t.TokenId, Budget(), default));
        var rotation = new PromotionCouponRotationChange(Scope, 1, 2, 2, 1, At.AddMinutes(2));
        Assert.NotEqual(PromotionOwnerCouponAdministrationAuthority.RotationFingerprint(actor, rotation, Budget(), default),
            PromotionOwnerCouponAdministrationAuthority.RotationFingerprint(actor,
                rotation with { PreviousUntil = At.AddMinutes(3) }, Budget(), default));
    }
}
