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
    IReadOnlyDictionary<Guid, AudienceScope> scopes,
    Func<Guid, CampaignCustomerTreeNode, Guid, CancellationToken, Task<bool?>>? directMembership = null) : ICampaignCustomerEligibilityPolicy
{
    public Guid? CampaignFor(Guid promotionId) =>
        promotionCampaigns.TryGetValue(promotionId, out var campaignId) ? campaignId : null;

    public Task<bool> MatchesAsync(Guid campaignId, PromotionEligibilityFacts facts, CancellationToken token)
    {
        // The economic request carries a Party ID, not a proven Customer User ID.
        // Do not infer one identity from the other. The independent contract below is
        // the future integration boundary; schema-1 economic activation remains gated.
        if (!byCampaign.TryGetValue(campaignId, out var targeting)
            || CampaignCustomerTargetingPolicy.RelevantLeaves(targeting.Tree).Count != 0)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        return MatchesCustomerAsync(campaignId, Guid.Empty, facts, token);
    }

    public async Task<bool> MatchesCustomerAsync(Guid campaignId, Guid customerUserId, PromotionEligibilityFacts facts, CancellationToken token)
    {
        if (!byCampaign.TryGetValue(campaignId, out var targeting))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (!scopes.TryGetValue(campaignId, out var scope) || scope.Market != facts.Market
            || (scope.SellerPartyId is not null && scope.SellerPartyId != facts.SellerPartyId))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var tree = targeting.Tree;
        var leaves = CampaignCustomerTargetingPolicy.RelevantLeaves(tree);
        if (leaves.Count == 0) return tree.Mode == "all";
        if (tree.Mode == "selected" && tree.Nodes.Any(n => n.Side == "include" && n.Kind == "group"
            && !tree.Nodes.Any(child => child.ParentId == n.Id))) return false;
        if (customerUserId == Guid.Empty)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        // Establish every relevant reference before evaluating boolean/negative operators.
        // An invalid reference (including an excluded one) must not broaden the audience.
        var proven = new Dictionary<Guid, bool>();
        foreach (var node in leaves)
        {
            if (node.Kind == "direct_customer")
            {
                if (directMembership is null)
                    throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
                var direct = await directMembership(campaignId, node, customerUserId, token);
                if (direct is null)
                {
                    // Unconfirmed/empty direct sets are incomplete, not a wildcard under NOT.
                    // Empty exclusion has no effect; incomplete inclusion cannot admit a buyer.
                    if (node.Side == "include") return false;
                    proven[node.Id] = node.Operator == "not_in";
                }
                else proven[node.Id] = direct.Value;
            }
            else
            {
                var result = await OwnedMemberAsync(scope, customerUserId, KindOf(node.Kind), node.Id, token);
                if (result is null) return false;
                proven[node.Id] = result.Value;
            }
        }

        Task<bool> Probe(CampaignCustomerTreeNode node) => Task.FromResult(proven[node.Id]);
        if (await CampaignCustomerTargetingPolicy.EvaluateExcludeAsync(tree, Probe)) return false;
        return tree.Mode == "all" || await CampaignCustomerTargetingPolicy.EvaluateIncludeAsync(
            tree, CampaignCustomerTargetingPolicy.IncludeRoot(tree).Id, Probe);
    }

    private async Task<bool?> OwnedMemberAsync(AudienceScope scope, Guid buyer, AudienceReferenceKind kind, Guid criterionId, CancellationToken token)
    {
        try
        {
            return await membership.ProbeAsync(scope, kind, criterionId, buyer, token);
        }
        catch (ContractOperationException ex) when (ex.Code is CustomerAudienceErrorCodes.Missing or CustomerAudienceErrorCodes.Retired
            or CustomerAudienceErrorCodes.Conflict or CustomerAudienceErrorCodes.Invalid or CustomerAudienceErrorCodes.LanguageInvalid)
        {
            return null;
        }
        catch (ContractOperationException)
        {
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
