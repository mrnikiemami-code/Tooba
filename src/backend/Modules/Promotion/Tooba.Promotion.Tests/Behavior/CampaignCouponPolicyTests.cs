using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class CampaignCouponPolicyTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(1);
    private static readonly Guid Cart = Guid.NewGuid(), Campaign = Guid.NewGuid(), Revision = Guid.NewGuid();
    private static readonly Guid Token = Guid.NewGuid(), Reference = Guid.NewGuid();
    private static readonly CampaignPlanSubject Buyer = new(Guid.NewGuid(), Guid.NewGuid(), null);
    private static readonly CampaignPolicyIdentity Policy = new(1, new string('a', 64));
    // Synthetic, test-only keys; never a production default.
    private static byte[] Key(byte b) => Enumerable.Repeat(b, 32).ToArray();

    [Theory]
    [InlineData(ToobaEdition.SingleStore)]
    [InlineData(ToobaEdition.Marketplace)]
    public void Canonical_lookup_is_scoped_versioned_and_bounded(ToobaEdition edition)
    {
        var scope = Scope(edition);
        string hash = ScopeHash(scope);
        var lower = PromotionCouponLookupKeys.Create(hash, "test-code", 2, Key(1));
        var upper = PromotionCouponLookupKeys.Create(hash, "TEST-CODE", 2, Key(1));
        Assert.NotNull(lower); Assert.NotNull(upper);
        Assert.True(lower!.Digest.SequenceEqual(upper!.Digest));
        Assert.Equal(32, lower.Digest.Length);
        Assert.Equal("[redacted coupon alias]", lower.ToString());
        Assert.False(lower.Digest.SequenceEqual(PromotionCouponLookupKeys.Create(
            ScopeHash(scope with { StoreId = Guid.NewGuid() }), "TEST-CODE", 2, Key(1))!.Digest));
        Assert.False(lower.Digest.SequenceEqual(PromotionCouponLookupKeys.Create(hash, "TEST-CODE", 3, Key(1))!.Digest));
        Assert.False(lower.Digest.SequenceEqual(PromotionCouponLookupKeys.Create(hash, "TEST-CODE", 2, Key(2))!.Digest));
        foreach (var invalid in new[] { null, "", " TEST-CODE", "TEST CODE", "TEST\tCODE", "TEST\u0000CODE",
            "\ud800", new string('A', 65) })
            Assert.Null(PromotionCouponLookupKeys.Create(hash, invalid, 2, Key(1)));
        Assert.NotNull(PromotionCouponLookupKeys.Create(hash, new string('A', 64), 2, Key(1)));
        Assert.Null(PromotionCouponLookupKeys.Create(hash, "TEST-CODE", 0, Key(1)));
        Assert.Null(PromotionCouponLookupKeys.Create(hash, "TEST-CODE", 1, new byte[31]));
        Assert.Null(PromotionCouponLookupKeys.Create(hash, "TEST-CODE", 1, new byte[32]));
        Assert.Null(PromotionCouponLookupKeys.Create("bad", "TEST-CODE", 1, Key(1)));
    }

    [Fact]
    public void Rotation_requires_both_active_keys_and_expires_at_boundary()
    {
        string hash = ScopeHash(Scope(ToobaEdition.SingleStore));
        var active = PromotionCouponLookupKeys.Lookup(hash, "TEST-CODE", 2, Key(2), 1, Key(1), Now.AddMinutes(1), Now);
        Assert.NotNull(active);
        Assert.Equal(new[] { 2, 1 }, active!.Select(x => x.KeyVersion));
        Assert.Null(PromotionCouponLookupKeys.Lookup(hash, "TEST-CODE", 2, Key(2), 1, [], Now.AddMinutes(1), Now));
        Assert.Null(PromotionCouponLookupKeys.Lookup(hash, "TEST-CODE", 2, Key(2), 2, Key(1), Now.AddMinutes(1), Now));
        Assert.Null(PromotionCouponLookupKeys.Lookup(hash, "TEST-CODE", 2, Key(2), 1, Key(1), null, Now));
        Assert.Single(PromotionCouponLookupKeys.Lookup(hash, "TEST-CODE", 2, Key(2), 1, [], Now, Now)!);
        Assert.Single(PromotionCouponLookupKeys.Lookup(hash, "TEST-CODE", 2, Key(2), null, [], null, Now)!);
    }

    [Fact]
    public void Metadata_rotation_is_monotone_bounded_and_cannot_skip_active_grace()
    {
        var scope = Scope(ToobaEdition.SingleStore);
        var change = new PromotionCouponRotationChange(scope, 0, 1, 1, null, null);
        PromotionCouponRotationApproval Approve(PromotionCouponRotationChange c, bool continuity = true) =>
            new(c, continuity, 60, "TEST-ONLY", Now.AddMinutes(-1), Now.AddMinutes(2));
        Assert.True(PromotionCouponAdministration.CanRotate(change, Approve(change), null, Now));
        Assert.False(PromotionCouponAdministration.CanRotate(change, Approve(change, false), null, Now));
        var old = new PromotionCouponRotationRow { ScopeFingerprint = ScopeHash(scope), Generation = 1,
            CurrentKeyVersion = 1, UpdatedAt = Now.AddMinutes(-1) };
        var next = new PromotionCouponRotationChange(scope, 1, 2, 2, 1, Now.AddSeconds(60));
        Assert.True(PromotionCouponAdministration.CanRotate(next, Approve(next), old, Now));
        var tooLong = next with { PreviousUntil = Now.AddSeconds(61) };
        Assert.False(PromotionCouponAdministration.CanRotate(tooLong, Approve(tooLong), old, Now));
        var wrongVersion = next with { PreviousVersion = 3 };
        Assert.False(PromotionCouponAdministration.CanRotate(wrongVersion, Approve(wrongVersion), old, Now));
        old.Generation = 2; old.CurrentKeyVersion = 2; old.PreviousKeyVersion = 1; old.PreviousUntil = Now.AddSeconds(60);
        var retire = new PromotionCouponRotationChange(scope, 2, 3, 2, null, null);
        Assert.False(PromotionCouponAdministration.CanRotate(retire, Approve(retire), old, Now));
        Assert.True(PromotionCouponAdministration.CanRotate(retire, Approve(retire), old, Now.AddSeconds(60)));
        using var incomplete = new PromotionCouponKeyLease(2, 2, Key(2), 1, [], Now.AddSeconds(60));
        Assert.False(incomplete.HasUsableKeys(Now));
        Assert.True(incomplete.HasUsableKeys(Now.AddSeconds(60)));
    }

    [Fact]
    public void Alias_ambiguity_never_selects_a_winner()
    {
        var aliases = PromotionCouponLookupKeys.Lookup(ScopeHash(Scope(ToobaEdition.SingleStore)),
            "TEST-CODE", 2, Key(2), 1, Key(1), Now.AddMinutes(1), Now)!;
        Assert.Equal(Token, PromotionCouponLookupKeys.ResolveUnique(aliases, [new(2, Token), new(1, Token)]));
        Assert.Equal(Token, PromotionCouponLookupKeys.ResolveUnique(aliases, [new(1, Token)]));
        Assert.Null(PromotionCouponLookupKeys.ResolveUnique(aliases, []));
        Assert.Null(PromotionCouponLookupKeys.ResolveUnique(aliases, [new(2, Token), new(1, Guid.NewGuid())]));
        Assert.Null(PromotionCouponLookupKeys.ResolveUnique(aliases, [new(2, Token), new(2, Token)]));
        Assert.Null(PromotionCouponLookupKeys.ResolveUnique(aliases, [new(3, Token)]));
    }

    [Theory]
    [InlineData(ToobaEdition.SingleStore)]
    [InlineData(ToobaEdition.Marketplace)]
    public void One_time_reserve_rechecks_exact_binding_and_fails_closed(ToobaEdition edition)
    {
        var scope = Scope(edition);
        var facts = Facts(scope);
        var binding = Binding(scope);
        var plan = Plan(scope);
        var selected = Selected();
        Assert.Equal(new CampaignCouponCounterDelta(1, 1, 0),
            CampaignCouponTokenPolicy.Reserve(facts, binding, plan, selected, Reference, Now));
        foreach (var denied in new[] {
            facts with { Revoked = true }, facts with { Reserved = 1 }, facts with { Spent = 1 },
            facts with { Reuse = CampaignCouponReuse.Unspecified }, facts with { Limit = null },
            facts with { AssignedSubject = new(Guid.NewGuid(), Buyer.CustomerId, null) },
            facts with { Scope = scope with { StoreId = Guid.NewGuid() } }
        })
            Assert.Null(CampaignCouponTokenPolicy.Reserve(denied, binding, plan, selected, Reference, Now));
        foreach (var denied in new[] {
            binding with { CartVersion = 2 }, binding with { CartId = Guid.NewGuid() },
            binding with { Subject = new(Guid.NewGuid(), Buyer.CustomerId, null) },
            binding with { RevisionId = Guid.NewGuid() }, binding with { CampaignId = Guid.NewGuid() },
            binding with { CommercialRevision = 2 }, binding with { TokenId = Guid.NewGuid() },
            binding with { ValidUntil = Now }, binding with { Policy = Policy with { Version = 2 } }
        })
            Assert.Null(CampaignCouponTokenPolicy.Reserve(facts, denied, plan, selected, Reference, Now));
        Assert.Null(CampaignCouponTokenPolicy.Reserve(facts, binding, plan, selected with { Selected = false }, Reference, Now));
        Assert.Null(CampaignCouponTokenPolicy.Reserve(facts, binding, plan, selected, Guid.NewGuid(), Now));
        Assert.Null(CampaignCouponTokenPolicy.Reserve(facts, binding, plan, selected, Reference, binding.ValidUntil));
        Assert.Null(CampaignCouponTokenPolicy.Reserve(facts, binding, plan with { AcceptedUntil = binding.ValidUntil.AddSeconds(1) }, selected, Reference, Now));
    }

    [Fact]
    public void Quota_is_explicit_and_terminal_uses_frozen_reuse_even_after_revocation()
    {
        var facts = Facts(Scope(ToobaEdition.SingleStore));
        Assert.False(CampaignCouponTokenPolicy.HasValidShape(facts with { Quota = CampaignCouponQuota.Unspecified }));
        Assert.False(CampaignCouponTokenPolicy.HasValidShape(facts with { Access = CampaignCouponAccess.Public }));
        Assert.True(CampaignCouponTokenPolicy.HasValidShape(facts with { Access = CampaignCouponAccess.Public, AssignedSubject = null,
            Quota = CampaignCouponQuota.Unlimited, Limit = null }));
        Assert.True(CampaignCouponTokenPolicy.HasValidShape(facts with { Quota = CampaignCouponQuota.Limited, Limit = 7, Spent = 6, Reserved = 1 }));
        Assert.False(CampaignCouponTokenPolicy.HasValidShape(facts with { Quota = CampaignCouponQuota.Limited, Limit = 7, Spent = 6, Reserved = 2 }));
        Assert.False(CampaignCouponTokenPolicy.HasValidShape(facts with { Quota = CampaignCouponQuota.Unlimited, Limit = null, Spent = long.MaxValue, Reserved = 1 }));
        var held = facts with { Reserved = 1, Revoked = true, Version = 2, ValidUntil = Now };
        Assert.Equal(new CampaignCouponCounterDelta(2, -1, 1),
            CampaignCouponTokenPolicy.Terminal(held, CampaignCouponReuse.RestoreOnReleaseOrExpiry, CampaignCouponTerminal.Commit));
        foreach (var terminal in new[] { CampaignCouponTerminal.Release, CampaignCouponTerminal.Expire })
        {
            Assert.Equal(new CampaignCouponCounterDelta(2, -1, 0),
                CampaignCouponTokenPolicy.Terminal(held, CampaignCouponReuse.RestoreOnReleaseOrExpiry, terminal));
            Assert.Equal(new CampaignCouponCounterDelta(2, -1, 1),
                CampaignCouponTokenPolicy.Terminal(held, CampaignCouponReuse.NeverRestore, terminal));
        }
        Assert.Null(CampaignCouponTokenPolicy.Terminal(held, CampaignCouponReuse.Unspecified, CampaignCouponTerminal.Release));
        Assert.Null(CampaignCouponTokenPolicy.Terminal(facts, CampaignCouponReuse.NeverRestore, CampaignCouponTerminal.Commit));
        Assert.Equal("[protected coupon token facts]", facts.ToString());
        Assert.Equal("[protected coupon binding]", Binding(facts.Scope).ToString());
    }

    [Fact]
    public void Reserve_preserves_versions_for_all_held_terminals_and_revocation()
    {
        var scope = Scope(ToobaEdition.SingleStore);
        var facts = Facts(scope) with { Version = long.MaxValue - 3 };
        Assert.NotNull(CampaignCouponTokenPolicy.Reserve(facts, Binding(scope), Plan(scope), Selected(), Reference, Now));
        Assert.Null(CampaignCouponTokenPolicy.Reserve(facts with { Version = long.MaxValue - 2 },
            Binding(scope), Plan(scope), Selected(), Reference, Now));
        Assert.False(CampaignCouponTokenPolicy.HasReserveHeadroom(long.MaxValue - 4, 2));
        Assert.True(CampaignCouponTokenPolicy.HasReserveHeadroom(long.MaxValue - 5, 2));
        Assert.True(CampaignCouponTokenPolicy.HasRevocationHeadroom(long.MaxValue - 2, 1));
        Assert.False(CampaignCouponTokenPolicy.HasRevocationHeadroom(long.MaxValue - 1, 1));
        var revoked = facts with { Reserved = 1, Revoked = true, Version = long.MaxValue - 1 };
        Assert.Equal(new CampaignCouponCounterDelta(long.MaxValue - 1, -1, 1),
            CampaignCouponTokenPolicy.Terminal(revoked, CampaignCouponReuse.RestoreOnReleaseOrExpiry, CampaignCouponTerminal.Commit));
    }

    [Fact]
    public void Accepted_coupon_hold_requires_the_revalidated_winner_and_exact_publication()
    {
        var scope = Scope(ToobaEdition.SingleStore);
        var header = Plan(scope);
        var selected = Selected();
        var binding = Binding(scope);
        var publication = new CampaignAcceptedLocalPublication(selected.CampaignId, selected.RevisionId,
            selected.CommercialRevision, selected.TermsFingerprint, selected.PayloadHash,
            selected.PublicationVersion, selected.Epoch);
        // Test assembly may construct synthetic Domain-issued material; production adapters cannot.
        Assert.True(CampaignRewardCurrency.TryCreate(header.Currency, header.CurrencyScale, out var currency));
        var winner = new CampaignSelectedPlanMaterialReceipt("commitment", "evidence", "baseline", Policy,
            currency, [new(selected.CampaignId, selected.RevisionId)], 0, true, null!);
        var receipt = new CampaignAcceptedPlanReceipt(header, new("plan", "fingerprint"), winner,
            new(scope, header.Generation, Policy, [publication], [], []), Revalidated: true, Coupon: binding);
        var facts = Facts(scope);

        Assert.Equal(CampaignCouponTokenPolicy.Reserve(facts, binding, header, selected, Reference, Now),
            CampaignCouponTokenPolicy.ReserveAccepted(facts, binding, receipt, publication, Now));
        Assert.NotNull(CampaignCouponTokenPolicy.ReserveAccepted(facts, binding, receipt, publication, Now));
        Assert.Null(CampaignCouponTokenPolicy.ReserveAccepted(facts, binding,
            receipt with { Revalidated = false }, publication, Now));
        Assert.Null(CampaignCouponTokenPolicy.ReserveAccepted(facts, binding, receipt,
            publication with { CommercialRevision = publication.CommercialRevision + 1 }, Now));
        Assert.Null(CampaignCouponTokenPolicy.ReserveAccepted(facts, binding with { Reference = Guid.NewGuid() },
            receipt, publication, Now));
    }

    private static CampaignPolicyScope Scope(ToobaEdition edition) =>
        new("test-deployment", edition, edition == ToobaEdition.SingleStore ? "test-tenant" : null, Guid.NewGuid(), "IR");
    private static string ScopeHash(CampaignPolicyScope scope) =>
        CampaignEconomicPublicationPolicy.ScopeHash(scope, new CampaignRewardWorkBudget(new(100_000, 1_000_000)), default);
    private static CampaignCouponTokenFacts Facts(CampaignPolicyScope scope) =>
        new(Token, scope, Campaign, Revision, 1, Policy, CampaignCouponAccess.Individual, Buyer,
            CampaignCouponQuota.OneTime, 1, CampaignCouponReuse.RestoreOnReleaseOrExpiry,
            Now.AddHours(-1), Now.AddHours(1), false, 0, 0, 1);
    private static CampaignCouponBinding Binding(CampaignPolicyScope scope) =>
        new(Reference, Token, scope, Buyer, Cart, 1, Campaign, Revision, 1, Policy, Now.AddMinutes(-1), Now.AddMinutes(5));
    private static CampaignPlanHeader Plan(CampaignPolicyScope scope) =>
        new(scope, Buyer, Cart, 1, Guid.NewGuid(), Guid.NewGuid(), "IRR", 0, Policy, 1, Now, Now.AddMinutes(5));
    private static CampaignPlanRevision Selected() =>
        new(Campaign, Revision, 1, Guid.NewGuid(), Guid.NewGuid(), 1, new string('a', 64), new string('b', 64),
            null, 1, 1, true);
}
