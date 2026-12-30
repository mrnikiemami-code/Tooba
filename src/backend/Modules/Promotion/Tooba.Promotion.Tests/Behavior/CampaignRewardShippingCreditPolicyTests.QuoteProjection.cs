using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed partial class CampaignRewardShippingCreditPolicyTests
{
    private static PromotionQuoteIdentity QuoteIdentity(SearchFixture fixture)
    {
        var a = fixture.First.Authority;
        return new(a.CartId, a.CartVersion, a.Currency.Code!, a.Currency.Scale, fixture.First.Policy.Version,
            fixture.First.Policy.Fingerprint, 3, new string('a', 64), new string('b', 64),
            At, At.AddMinutes(10), a.ShippingSelectionRevision, Id(21003));
    }

    [Fact]
    public void S15_quote_projects_actual_singleton_receipt_with_all_paid_lines_and_shipping_groups()
    {
        var f = SearchStage(secondBudget: 400000, secondRemaining: 249999, maximumStack: 1);
        var selected = SearchRun(f);
        var (_, evidence, _) = Acceptance(f);
        var identity = QuoteIdentity(f);
        var quote = CampaignQuoteProjection.Project(identity, selected, evidence, StageBudget(), default);
        Assert.NotNull(quote);
        Assert.Equal(f.First.Source.Candidate.Id.CampaignId, quote.CampaignId);
        Assert.Equal(f.First.Source.Candidate.Id.RevisionId, quote.RevisionId);
        Assert.Equal(f.First.Basis.Money.Groups.SelectMany(g => g.Lines).Select(l => l.LineId).Order(),
            quote.Lines.Select(l => l.LineId).Order());
        Assert.Equal(f.First.Evidence.Selection.Groups.Select(g => g.GroupId).Order(),
            quote.ShippingGroups.Select(g => g.GroupId).Order());
        Assert.Equal(150000L, quote.ShippingOriginalMinor - quote.ShippingNetMinor);
        Assert.Equal(quote.ShippingNetMinor, quote.ShippingGroups.Sum(g => g.RemainingMinor));
        Assert.Equal(quote.MerchandiseNetMinor, quote.Lines.Sum(l => l.RemainingMinor));
        Assert.Equal(selected.WinnerReceipt!.RemainingDirectPayableMinor,
            quote.MerchandiseNetMinor + quote.ShippingNetMinor);
        Assert.Empty(quote.Gifts);
        Assert.Empty(quote.DeferredAwards);
    }

    [Fact]
    public void S15_quote_rejects_multiwinner_unknown_and_wrong_quote_scope_or_expiry()
    {
        var f = SearchStage(secondBudget: 400000, secondRemaining: 249999, maximumStack: 1);
        var selected = SearchRun(f);
        var (_, evidence, _) = Acceptance(f);
        var identity = QuoteIdentity(f);
        PromotionQuoteProposal? Project(PromotionQuoteIdentity id) =>
            CampaignQuoteProjection.Project(id, selected, evidence, StageBudget(), default);
        Assert.Null(Project(identity with { CartVersion = identity.CartVersion + 1 }));
        Assert.Null(Project(identity with { Currency = "USD" }));
        Assert.Null(Project(identity with { ShippingSelectionRevision = identity.ShippingSelectionRevision + 1 }));
        Assert.Null(Project(identity with { ValidUntil = At }));
        var incomplete = SearchRun(f, bindings: f.FirstBindings.Concat(f.SecondBindings.Skip(1)).ToArray());
        Assert.Null(CampaignQuoteProjection.Project(identity, incomplete, evidence, StageBudget(), default));
        var multiple = SearchStage();
        var (_, multiEvidence, _) = Acceptance(multiple);
        Assert.Null(CampaignQuoteProjection.Project(QuoteIdentity(multiple), SearchRun(multiple),
            multiEvidence, StageBudget(), default));
    }
}
