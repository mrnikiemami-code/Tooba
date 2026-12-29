using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    [Fact]
    public void V08_publication_seal_is_exact_scoped_and_time_bounded()
    {
        var f = Stage([Shipping("percentage")]);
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
}
