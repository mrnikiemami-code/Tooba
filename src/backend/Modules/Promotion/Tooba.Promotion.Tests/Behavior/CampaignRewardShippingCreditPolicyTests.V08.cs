using Tooba.BuildingBlocks;
using Tooba.StoreContext.Contracts.Current;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Tooba.Promotion.Infrastructure.Persistence;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    [Fact]
    public void V08_publication_seal_is_exact_scoped_and_time_bounded()
    {
        var f = Stage([Shipping("percentage")], maximumStack: 1);
        var terms = f.Source.Terms;
        var required = CampaignRewardExecutionGatePolicy.FromTerms(terms, true);
        var definition = new CampaignCapacityDefinition(terms.CampaignId, "IRR", 0, null,
            CampaignCapacityCalendar.Unspecified, null, null, null, null);
        var approval = new CampaignEconomicPublicationApproval(f.Basis.Scope, terms.CampaignId, terms.RevisionId,
            1, 1, 1, Id(123), terms.TermsFingerprint, f.Source.PayloadHash!, f.Policy, f.Policy.Identity,
            f.Source.Candidate.Gates!, "TEST-ONLY-ADMISSION", At.AddMinutes(-1), At.AddMinutes(30),
            definition, 1, "TEST-ONLY-DEFINITION", "TEST-ONLY-OPENING");
        CampaignEconomicPublicationSeal? Seal(CampaignEconomicPublicationApproval value, CampaignRewardSnapshotTerms? source = null)
            => CampaignEconomicPublicationPolicy.Seal(value, source ?? terms, f.Source.PayloadHash!, required,
                At, At.AddMinutes(10), StageBudget(), default);
        var accepted = Seal(approval);
        Assert.NotNull(accepted);
        Assert.Equal(At.AddMinutes(10), accepted!.ValidUntil);
        Assert.Equal(accepted, Seal(approval));
        Assert.Null(Seal(approval with { RevisionId = Id(9999) }));
        Assert.Null(Seal(approval with { ResultingCommercialRevision = 2 }));
        Assert.Null(Seal(approval with { Scope = approval.Scope with { Market = "OTHER" } }));
        Assert.Null(Seal(approval with { PayloadHash = Fingerprint }));
        Assert.Null(Seal(approval with { ValidUntil = At }));
        Assert.Null(Seal(approval with { Definition = definition with { CurrencyScale = 1 } }));
        Assert.Null(Seal(approval, terms with { HasCoupon = true }));
        Assert.NotEqual(accepted.DefinitionHash, CampaignEconomicPublicationPolicy.DefinitionHash(
            definition with { CurrencyScale = 1 }, StageBudget(), default));
    }

    [Fact]
    public void V08_economic_scope_requires_explicit_store_authority_and_exact_database_owner()
    {
        var id = Id(900);
        var reference = new ConnectionReference("market-db");
        var scope = new CampaignPolicyScope("market-test", ToobaEdition.Marketplace, null, id, "IR");
        var commerce = new CommerceContext(new EditionContext(ToobaEdition.Marketplace, "market-test"),
            null, reference, "test");
        var store = new StoreCommerceContext("IR", "IRR", "Marketplace") { MerchandisingStoreId = id };
        Assert.True(CampaignEconomicScopeAuthority.Matches(scope, commerce, store));
        Assert.False(CampaignEconomicScopeAuthority.Matches(scope, commerce, store with { MerchandisingStoreId = null }));
        Assert.False(CampaignEconomicScopeAuthority.Matches(scope with { StoreId = Id(901) }, commerce, store));
        Assert.False(CampaignEconomicScopeAuthority.Matches(scope with { Market = "OTHER" }, commerce, store));
        Assert.False(CampaignEconomicScopeAuthority.Matches(scope with { DeploymentId = "other-deployment" }, commerce, store));
        var tenantId = id.ToString("D");
        var tenant = new TenantContext(new TenantId(tenantId), TenantStatus.Active, reference,
            null, null, "IR", "a.example", "a.example");
        var single = new CommerceContext(new EditionContext(ToobaEdition.SingleStore, "stores-test"),
            tenant, reference, "test");
        var singleScope = new CampaignPolicyScope("stores-test", ToobaEdition.SingleStore, tenantId, id, "IR");
        Assert.True(CampaignEconomicScopeAuthority.Matches(singleScope, single, store));
        Assert.False(CampaignEconomicScopeAuthority.Matches(singleScope, single, store with { MerchandisingStoreId = null }));
        Assert.False(CampaignEconomicScopeAuthority.Matches(singleScope, single with { DatabaseConnectionReference = new("other-db") }, store));
        Assert.False(CampaignEconomicScopeAuthority.Matches(singleScope,
            single with { Tenant = tenant with { Status = TenantStatus.Suspended } }, store));
    }
    [Fact]
    public void V08_local_publication_read_rejects_stale_foreign_and_closed_candidates()
    {
        var hash = new string('a', 64);
        var candidate = new CampaignEconomicCandidateIdentity(Id(101), Id(102), 3, Id(103), Id(104), 1,
            Id(105), "IRR", 0, hash, hash, true);
        var publication = new CampaignEconomicPublicationRow
        {
            CampaignId = candidate.CampaignId, RevisionId = candidate.RevisionId, PublicationVersion = 1,
            PublishedCommercialRevision = 2, PromotionId = candidate.PromotionId,
            PromotionVersionId = candidate.PromotionVersionId, RuleVersion = 1, Currency = "IRR", CurrencyScale = 0,
            TermsFingerprint = hash, PayloadHash = hash, ScopeFingerprint = hash, PolicyVersion = 1,
            PolicyFingerprint = hash, CapacityDefinitionHash = hash, AdmissionEvidenceHash = hash,
            Combinable = true, ActorId = Id(106), PublishedAt = At.AddMinutes(-1)
        };
        var state = new CampaignEconomicStateRow
        {
            CampaignId = candidate.CampaignId, CurrentRevisionId = candidate.RevisionId, CommercialRevision = 3,
            Epoch = 2, AdmissionOpen = true, AdmissionEvidenceHash = hash, AdmissionValidUntil = At.AddMinutes(1),
            UpdatedAt = At
        };
        var scope = new CampaignPolicyScope("market-test", ToobaEdition.Marketplace, null, Id(107), "IR");
        Assert.False(CampaignEconomicScopeAuthority.MatchesStoredScope(publication, scope));
        publication.DeploymentId = scope.DeploymentId;
        publication.Edition = scope.Edition.ToString();
        publication.StoreId = scope.StoreId;
        publication.Market = scope.Market;
        Assert.True(CampaignEconomicScopeAuthority.MatchesStoredScope(publication, scope));
        Assert.False(CampaignEconomicScopeAuthority.MatchesStoredScope(publication, scope with { StoreId = Id(108) }));
        Assert.True(CampaignEconomicPublicationReader.ValidIdentity(candidate, true));
        Assert.False(CampaignEconomicPublicationReader.ValidIdentity(candidate with { SellerId = null }, true));
        Assert.True(CampaignEconomicPublicationReader.ValidIdentity(candidate with { SellerId = null }, false));
        Assert.True(CampaignEconomicPublicationReader.Matches(candidate, publication, state, candidate.SellerId, At));
        Assert.False(CampaignEconomicPublicationReader.Matches(candidate, publication, state, Id(999), At));
        Assert.False(CampaignEconomicPublicationReader.Matches(candidate with { CommercialRevision = 2 }, publication, state, candidate.SellerId, At));
        Assert.False(CampaignEconomicPublicationReader.Matches(candidate with { PayloadHash = new string('b', 64) }, publication, state, candidate.SellerId, At));
        Assert.False(CampaignEconomicPublicationReader.Matches(candidate, publication, state, candidate.SellerId, At.AddMinutes(1)));
        state.AdmissionOpen = false;
        Assert.False(CampaignEconomicPublicationReader.Matches(candidate, publication, state, candidate.SellerId, At));
    }
}
