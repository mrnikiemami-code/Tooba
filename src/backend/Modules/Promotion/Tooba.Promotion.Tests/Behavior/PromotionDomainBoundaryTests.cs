using System.Reflection;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Xunit;

namespace Tooba.Promotion.Tests.Behavior;

public sealed class PromotionDomainBoundaryTests
{
    [Fact]
    public void Domain_issued_economic_material_is_readable_but_cannot_be_fabricated_by_infrastructure()
    {
        Type[] issued =
        [
            typeof(CampaignAcceptedPlanReceipt), typeof(CampaignAcceptedPlanResult),
            typeof(CampaignSelectedPlanMaterialReceipt), typeof(CampaignSelectedCompositionEvaluation),
            typeof(CampaignAcceptedClaimEvidence), typeof(CampaignAcceptedGiftFulfillment),
            typeof(CampaignEconomicPublicationSeal), typeof(CampaignQuoteCalculation),
            typeof(CampaignClaimDomainResult), typeof(CampaignClaimBucketChange),
            typeof(CampaignSelectedCapacityPhasePreview), typeof(CampaignSelectedCostPhasePreview),
            typeof(CampaignSelectedDeferredPhasePreview), typeof(CampaignSelectedShippingPhasePreview),
            typeof(CampaignSelectedGiftPhasePreview)
        ];

        foreach (var type in issued)
        {
            Assert.True(type.IsPublic && type.IsSealed);
            Assert.Empty(type.GetConstructors(BindingFlags.Public | BindingFlags.Instance));
            Assert.All(type.GetProperties(BindingFlags.Public | BindingFlags.Instance),
                property => Assert.False(property.SetMethod?.IsPublic ?? false, $"{type.Name}.{property.Name}"));
        }

        Assert.Null(typeof(CampaignAcceptedPlanPolicy).GetMethod("Evaluate",
            BindingFlags.Public | BindingFlags.Static));
        Assert.DoesNotContain(typeof(CampaignAcceptedPlanReceipt).Assembly.GetCustomAttributes<
            System.Runtime.CompilerServices.InternalsVisibleToAttribute>(),
            attribute => attribute.AssemblyName.StartsWith("Tooba.Promotion.Infrastructure", StringComparison.Ordinal));
    }
    [Theory]
    [InlineData(CampaignClaimDomainOutcome.Prepared)]
    [InlineData(CampaignClaimDomainOutcome.ExpiredInsteadOfCommit)]
    public void Persistence_rejection_cannot_manufacture_success(CampaignClaimDomainOutcome outcome)
    {
        var rejected = CampaignClaimDomainResult.Rejected(outcome);
        Assert.Equal(CampaignClaimDomainOutcome.Invalid, rejected.Outcome);
        Assert.Null(rejected.State);
        Assert.Null(rejected.Changes);
    }
}
