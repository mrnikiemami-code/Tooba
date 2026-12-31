using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Directories;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionOwnerGateCatalogTests
{
    [Fact]
    public void Signed_gate_bundle_must_bind_every_required_gate_without_duplicates_or_foreign_revision()
    {
        var at = DateTimeOffset.UnixEpoch.AddDays(10);
        var scope = new CampaignPolicyScope("test", ToobaEdition.SingleStore, "tenant", Guid.NewGuid(), "market");
        CampaignRewardWorkBudget Budget() => new(new(100_000, 1_000_000));
        var policy = CampaignCompositionPolicySnapshotFactory.Create(1, scope, "TEST-OWNER", at, at.AddDays(1),
            new(CampaignCompetitionScope.CurrencyPartition, 1, CampaignCompositionObjective.MaximizeDirectPayableReduction,
                CampaignCompositionPriority.NoPriority, CampaignCompositionTie.BlockDifferentCommitments,
                CampaignPricePrecedence.SetPriceFirst, CampaignOverlapRule.DisallowSharedQuantity, 0,
                [CampaignDiscountFamily.Percentage, CampaignDiscountFamily.Fixed, CampaignDiscountFamily.Tier]), Budget(), default);
        var context = new CampaignGateContext(Guid.NewGuid(), Guid.NewGuid(), 1, scope, policy.Identity, at);
        var required = PromotionProtectedCouponUseCase.RequiredGates;
        var rows = CampaignExecutionGateCatalog.AlwaysRequired.Concat(required).Distinct()
            .Select(id => new CampaignGateEvidence(id, context.CampaignId, context.RevisionId, context.CommercialRevision,
                scope, policy.Identity, "TEST-OWNER-PROOF", at, at.AddHours(1))).ToArray();
        IReadOnlyList<ICampaignExecutionGateVerifier>? Bind(CampaignGateEvidence[] evidence) =>
            PromotionOwnerGateCatalog.Bind(evidence, context, policy, at, at.AddHours(1), Budget(), default);
        Assert.True(CampaignExecutionGatePolicy.Evaluate(context, policy, required, Bind(rows)!, Budget(), default).AllSatisfied);
        Assert.False(CampaignExecutionGatePolicy.Evaluate(context, policy, required, Bind(rows[1..])!, Budget(), default).AllSatisfied);
        Assert.Null(Bind([..rows, rows[0]]));
        Assert.Null(Bind([..rows[1..], rows[0] with { RevisionId = Guid.NewGuid() }]));
        Assert.Null(Bind([..rows[1..], rows[0] with { EffectiveTo = at.AddHours(2) }]));
        Assert.Null(Bind([..rows[1..], rows[0] with { GateId = "UNKNOWN" }]));
        var verified = Bind(rows)!;
        Assert.False(CampaignExecutionGatePolicy.Evaluate(context, policy, required, [..verified, verified[0]], Budget(), default).AllSatisfied);
    }
}
