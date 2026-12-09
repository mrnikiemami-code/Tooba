using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Infrastructure.CustomerAudience;

/// <summary>
/// Runtime typed-membership targeting for promotion eligibility. The campaign tree is authored and
/// owned by Promotion; membership facts are proven by the CustomerAudience owner through a bounded
/// per-buyer probe — Promotion never reads audience tables and never enumerates a population.
/// A missing identity or owner outage is a typed fault, never a silent match.
/// </summary>
internal sealed class CampaignCustomerEligibilityPolicy(
    IReadOnlyDictionary<Guid, Guid> promotionCampaigns,
    IReadOnlyDictionary<Guid, CampaignCustomerTargeting> byCampaign,
    ICustomerAudienceMembershipEligibility membership,
    IReadOnlyDictionary<Guid, AudienceScope> scopes) : ICampaignCustomerEligibilityPolicy
{
    public Guid? CampaignFor(Guid promotionId) =>
        promotionCampaigns.TryGetValue(promotionId, out var campaignId) ? campaignId : null;

    public async Task<bool> MatchesAsync(Guid campaignId, PromotionEligibilityFacts facts, CancellationToken token)
    {
        if (!byCampaign.TryGetValue(campaignId, out var targeting) || !targeting.HasTypedCriteria) return true;
        if (!scopes.TryGetValue(campaignId, out var scope) || scope.Market != facts.Market
            || (scope.SellerPartyId is not null && scope.SellerPartyId != facts.SellerPartyId))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (facts.CustomerPartyId is not { } buyer || buyer == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var tree = targeting.Tree;
        var proven = new Dictionary<(AudienceReferenceKind, Guid), bool>();
        async Task<bool> IsTyped(CampaignCustomerTreeNode node)
        {
            var kind = KindOf(node.Kind);
            if (proven.TryGetValue((kind, node.Id), out var cached)) return cached;
            var admitted = await OwnedMemberAsync(scope, buyer, kind, node.Id, token);
            proven[(kind, node.Id)] = admitted;
            return admitted;
        }

        if (await CampaignCustomerTargetingPolicy.EvaluateExcludeAsync(tree, IsTyped)) return false;
        return await CampaignCustomerTargetingPolicy.EvaluateIncludeAsync(
            tree, CampaignCustomerTargetingPolicy.IncludeRoot(tree).Id, IsTyped);
    }

    private async Task<bool> OwnedMemberAsync(AudienceScope scope, Guid buyer, AudienceReferenceKind kind, Guid criterionId, CancellationToken token)
    {
        try
        {
            return await membership.IsMemberAsync(scope, kind, criterionId, buyer, token);
        }
        catch (ContractOperationException ex) when (ex.Code is CustomerAudienceErrorCodes.Missing or CustomerAudienceErrorCodes.Retired
            or CustomerAudienceErrorCodes.Conflict or CustomerAudienceErrorCodes.Invalid or CustomerAudienceErrorCodes.LanguageInvalid)
        {
            // A reference that no longer exists, was retired, or is out of the buyer's scope is not a match.
            return false;
        }
        catch (ContractOperationException)
        {
            // The owner could not prove membership: fail closed as a typed targeting fault (campaign.validation).
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        }
    }

    private static AudienceReferenceKind KindOf(string kind) => kind switch
    {
        "membership_level" => AudienceReferenceKind.MembershipLevel,
        "customer_group" => AudienceReferenceKind.CustomerGroup,
        _ => throw new ContractOperationException(PromotionErrorCodes.CampaignValidation)
    };
}
