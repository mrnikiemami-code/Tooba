using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignContractStoreTests
{
    [Fact]
    public async Task Recovery_copies_exact_current_rule_and_members_then_retry_is_noop()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        var version = await SeedRecoveryRuleAsync(db, campaignId);
        var store = RecoveryStore(db);
        var (scope, grant) = RecoveryScope(campaignId);
        var draft = await store.SaveDraftAsync(scope.Campaign, 1, "Legacy", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        var revision = draft.RevisionId!.Value;
        var confirmed = await store.TransitionAsync(scope.Campaign, 2, revision, "confirmed", null, null, default);
        var original = await db.Set<EligibilityRule>().AsNoTracking().SingleAsync();
        var originalMember = await db.Set<EligibilityMember>().AsNoTracking().SingleAsync();
        var reward = await db.Set<CampaignRewardSnapshot>().AsNoTracking().SingleAsync();
        var terms = Assert.IsType<Tooba.Promotion.Domain.ValueObjects.CampaignRewardSnapshotTerms>(
            CampaignRewardSnapshotCodec.Decode(reward));
        Assert.Equal(confirmed.Snapshot.TermsFingerprint, terms.TermsFingerprint);
        Assert.Equal(version, terms.PromotionVersionId);
        Assert.Equal(0, terms.CurrencyScale);
        // Even a self-consistent recomputed digest does not authorize unknown
        // or repeated JSON properties in this exact immutable format.
        CampaignRewardSnapshot Tampered(string payload) => new()
        {
            RevisionId = reward.RevisionId, CampaignId = reward.CampaignId,
            TermsFingerprint = reward.TermsFingerprint, Format = reward.Format, Algorithm = reward.Algorithm,
            Payload = payload, PayloadHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant()
        };
        Assert.Null(CampaignRewardSnapshotCodec.Decode(Tampered("{\"UnexpectedField\":true," + reward.Payload[1..])));
        Assert.Null(CampaignRewardSnapshotCodec.Decode(Tampered("{\"Format\":1," + reward.Payload[1..])));
        var verified = await store.RecoverAsync(scope, grant, revision, 3, default);
        Assert.Equal("ALREADY_PRESENT", verified.Status);
        Assert.Null(verified.Reason);
        Assert.Equal(reward.PayloadHash, (await db.Set<CampaignRewardSnapshot>().AsNoTracking().SingleAsync()).PayloadHash);

        // A structurally valid and correctly hashed but different economic document is
        // not an idempotent recovery. The already-read row must not be overwritten.
        var forged = CampaignRewardSnapshotCodec.Encode(terms with
        {
            Document = terms.Document with { Benefits = [terms.Document.Benefits.Single() with { PercentageBps = 1001 }] }
        });
        Assert.NotNull(CampaignRewardSnapshotCodec.Decode(forged));
        Assert.NotEqual(reward.PayloadHash, forged.PayloadHash);
        db.Remove(reward);
        await db.SaveChangesAsync();
        db.Add(forged);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal("RECONFIRM_REQUIRED", (await store.RecoverAsync(scope, grant, revision, 3, default)).Status);
        Assert.Equal(forged.PayloadHash, (await db.Set<CampaignRewardSnapshot>().AsNoTracking().SingleAsync()).PayloadHash);
        await RemoveSnapshotForLegacyFixtureAsync(db, revision);

        var recovered = await store.RecoverAsync(scope, grant, revision, 3, default);
        Assert.Equal("RECOVERED", recovered.Status);
        Assert.Equal("REWARD_RECONFIRM_REQUIRED", recovered.Reason); // No frozen historical scale remains.
        Assert.False(await db.Set<CampaignRewardSnapshot>().AnyAsync());
        var row = await db.Set<EligibilityRule>().AsNoTracking().SingleAsync();
        Assert.Equal(version, row.PromotionVersionId);
        Assert.Equal(original.Payload, row.Payload);
        var member = await db.Set<EligibilityMember>().AsNoTracking().SingleAsync();
        Assert.Equal(originalMember.SelectionSetId, member.SelectionSetId);
        Assert.Equal(originalMember.ReferenceId, member.ReferenceId);
        Assert.Equal("ALREADY_PRESENT", (await store.RecoverAsync(scope, grant, revision, 3, default)).Status);
        Assert.Single(await db.Set<EligibilityHeader>().AsNoTracking().ToArrayAsync());
        var after = await store.GetAsync(scope.Campaign, default);
        Assert.Equal(confirmed.Snapshot.TermsFingerprint, after.TermsFingerprint);
        Assert.Equal(3, after.CampaignRevision);
        Assert.Equal("confirmed", after.Lifecycle);
        Assert.Single(await db.Set<CampaignContractTransition>().AsNoTracking().ToArrayAsync());

        // Simulate inconsistent same-count snapshot membership, not a supported mutation.
        // Recovery detects it and never repairs/overwrites existing immutable rows.
        db.Remove(member);
        var wrong = Guid.NewGuid();
        db.Add(new EligibilityMember { RevisionId = revision, Kind = "condition",
            SelectionSetId = member.SelectionSetId, ReferenceId = wrong });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal("RECONFIRM_REQUIRED", (await store.RecoverAsync(scope, grant, revision, 3, default)).Status);
        Assert.Equal(wrong, (await db.Set<EligibilityMember>().AsNoTracking().SingleAsync()).ReferenceId);
    }

    [Fact]
    public async Task Recovery_refuses_changed_source_fingerprint_and_zero_rules_without_writes()
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        var version = await SeedRecoveryRuleAsync(db, campaignId);
        var store = RecoveryStore(db);
        var (scope, grant) = RecoveryScope(campaignId);
        var draft = await store.SaveDraftAsync(scope.Campaign, 1, "Legacy", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        var revision = draft.RevisionId!.Value;
        await store.TransitionAsync(scope.Campaign, 2, revision, "confirmed", null, null, default);
        await RemoveSnapshotForLegacyFixtureAsync(db, revision);
        var changed = await db.Set<PromotionVersion>().SingleAsync(v => v.PromotionVersionId == version);
        changed.AdvanceRevision(changed.Revision, Now.AddSeconds(1)); // even if topology/count did not change
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal("RECONFIRM_REQUIRED", (await store.RecoverAsync(scope, grant, revision, 3, default)).Status);
        Assert.False(await db.Set<EligibilityHeader>().AnyAsync());
        Assert.False(await db.Set<EligibilityRule>().AnyAsync());
        Assert.False(await db.Set<EligibilityMember>().AnyAsync());

        var emptyCampaign = Guid.NewGuid();
        await Seed(db, emptyCampaign);
        var (emptyScope, emptyGrant) = RecoveryScope(emptyCampaign);
        var empty = await store.SaveDraftAsync(emptyScope.Campaign, 1, "No typed rules", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        await store.TransitionAsync(emptyScope.Campaign, 2, empty.RevisionId!.Value, "confirmed", null, null, default);
        await RemoveSnapshotForLegacyFixtureAsync(db, empty.RevisionId.Value);
        var missingRule = await store.RecoverAsync(emptyScope, emptyGrant, empty.RevisionId.Value, 3, default);
        Assert.Equal("RECONFIRM_REQUIRED", missingRule.Status);
        Assert.Equal("RULE_AUTHORING_REQUIRED", missingRule.Reason);
        Assert.False(await db.Set<EligibilityHeader>().AnyAsync());
        Assert.False(await db.Set<EligibilityRule>().AnyAsync());
        Assert.False(await db.Set<EligibilityMember>().AnyAsync());
        var unchanged = await store.GetAsync(emptyScope.Campaign, default);
        Assert.Equal(3, unchanged.CampaignRevision);
        Assert.Equal("confirmed", unchanged.Lifecycle);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Noncanonical_rule_history_never_creates_reward_or_recovers_eligibility(bool hasTypedRule)
    {
        await using var db = new PromotionDbContext(Db());
        var campaignId = Guid.NewGuid();
        if (hasTypedRule) await SeedRecoveryRuleAsync(db, campaignId);
        else await Seed(db, campaignId);
        var campaign = await db.Set<CommercialCampaign>().AsNoTracking().SingleAsync(c => c.CampaignId == campaignId);
        // Simulate otherwise-unrepresentable noncanonical imported history in the
        // InMemory fixture only, without weakening any production authoring invariant.
        var legacy = campaign.CreateRuleDraft(Guid.NewGuid(), "Noncanonical rule", Now);
        db.Add(legacy);
        db.Entry(legacy).Property(x => x.RuleSchemaVersion).CurrentValue = (short)0;
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var store = RecoveryStore(db);
        var (scope, grant) = RecoveryScope(campaignId);
        var draft = await store.SaveDraftAsync(scope.Campaign, 1, "Legacy", Now.AddMinutes(-1), null, "IR",
            Document(PercentageBenefit(Guid.NewGuid(), 1000)), default);
        var revision = draft.RevisionId!.Value;
        await store.TransitionAsync(scope.Campaign, 2, revision, "confirmed", null, null, default);

        var header = await db.Set<EligibilityHeader>().AsNoTracking().SingleAsync();
        Assert.Equal(hasTypedRule ? 1 : 0, header.RuleCount);
        Assert.False(await db.Set<CampaignRewardSnapshot>().AnyAsync());
        var recovered = await store.RecoverAsync(scope, grant, revision, 3, default);
        Assert.Equal("RECONFIRM_REQUIRED", recovered.Status);
        Assert.Null(recovered.Reason); // Legacy-only is different from genuinely having no authored rule.
        Assert.False(await db.Set<CampaignRewardSnapshot>().AnyAsync());
        Assert.Equal(header.RuleCount, (await db.Set<EligibilityHeader>().AsNoTracking().SingleAsync()).RuleCount);
    }

    private static CampaignContractStore RecoveryStore(PromotionDbContext db)
    {
        var facts = new Facts();
        return new(db, new FixedClock(), new SeqIds(), new AllowGuard(), facts.PartnersRegistry, facts.GiftLookup,
            facts.OfferGateway, facts.BundleLookup, facts.PriceGateway, new ScopeResolver(), new LanguageRegistry(),
            giftQuantityPolicies: facts, currencyReferences: facts, commerce: new RecoveryCommerce());
    }

    private sealed class RecoveryCommerce : ICurrentCommerceContext
    {
        public CommerceContext? Current { get; } = new(new EditionContext(ToobaEdition.Marketplace, "test-market"),
            null, new ConnectionReference("market"), "test");
    }

    private static (CampaignCustomerEditScope Scope, CampaignCustomerDirectoryGrant Grant) RecoveryScope(Guid campaignId)
    {
        var actor = Guid.NewGuid();
        return (new(new PromotionCampaignScope(campaignId, Seller), actor), new(actor, campaignId, Seller, "IR"));
    }

    private static async Task<Guid> SeedRecoveryRuleAsync(PromotionDbContext db, Guid campaignId,
        Guid? seller = null, Guid? offer = null)
    {
        await Seed(db, campaignId, seller);
        var campaign = await db.Set<CommercialCampaign>().AsNoTracking().SingleAsync(c => c.CampaignId == campaignId);
        var rule = campaign.CreateRuleDraft(Guid.NewGuid(), "Exact rule", Now);
        var version = PromotionVersion.CreateDraft(Guid.NewGuid(), rule.PromotionId, 1, Now);
        var root = PromotionConditionNode.CreateGroup(Guid.NewGuid(), version.PromotionVersionId, null, 0, "all", Now);
        var node = PromotionConditionNode.CreateDirectTarget(Guid.NewGuid(), version.PromotionVersionId, root, 0,
            "offer_id", "in", false, Now);
        node.ApplyMembershipDelta(1, 0);
        var set = PromotionConditionSelectionSet.Create(Guid.NewGuid(), node, Now);
        db.AddRange(rule, version, root, node, set, PromotionConditionMember.Create(set, offer ?? Offer));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        return version.PromotionVersionId;
    }

    private static async Task RemoveSnapshotForLegacyFixtureAsync(PromotionDbContext db, Guid revisionId)
    {
        // InMemory fixture only: simulate a pre-S13 revision, never a production delete.
        Assert.False(db.Database.IsRelational());
        db.RemoveRange(await db.Set<CampaignRewardSnapshot>().Where(r => r.RevisionId == revisionId).ToArrayAsync());
        db.RemoveRange(await db.Set<EligibilityMember>().Where(m => m.RevisionId == revisionId).ToArrayAsync());
        db.RemoveRange(await db.Set<EligibilityRule>().Where(r => r.RevisionId == revisionId).ToArrayAsync());
        db.RemoveRange(await db.Set<EligibilityHeader>().Where(h => h.RevisionId == revisionId).ToArrayAsync());
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }
}
