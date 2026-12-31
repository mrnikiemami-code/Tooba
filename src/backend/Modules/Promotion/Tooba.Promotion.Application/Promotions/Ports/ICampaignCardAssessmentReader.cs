namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Read result of the complete bounded S12 card pipeline.</summary>
public sealed record CampaignCardAssessmentRead(CampaignCardEligibilityPreview? Preview, bool ResourceLimited);

/// <summary>Read-only V2 card evaluation through the owning storefront scope.</summary>
public interface ICampaignCardAssessmentReader
{
    /// <summary>Evaluates all requested offers or reports invocation-wide resource exhaustion.</summary>
    Task<CampaignCardAssessmentRead> ReadForAssessmentAsync(IReadOnlyList<Guid> offerIds,
        Guid? authenticatedUserId, CancellationToken token);
}
