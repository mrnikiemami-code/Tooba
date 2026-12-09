using Microsoft.EntityFrameworkCore;
using Tooba.BuildingBlocks;
using Tooba.CustomerAudience.Contracts.Dtos;
using Tooba.CustomerAudience.Contracts.Errors;
using Tooba.CustomerAudience.Contracts.Ports;
using Tooba.Promotion.Application.Promotions;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Infrastructure.Persistence;
using Tooba.StoreContext.Contracts.Current;

namespace Tooba.Promotion.Infrastructure.CustomerAudience;

/// <summary>
/// Owner-side admission of typed membership criteria at campaign tree save, the bounded runtime
/// targeting source used by evaluation, and the single-line eligibility policy assembled from them.
/// CustomerAudience remains the owner of masters and membership; this adapter only translates trusted
/// scope, reads the campaign-owned tree and proves one buyer at a time.
/// </summary>
internal sealed class CampaignCustomerMembershipDirectory(PromotionDbContext db, ICustomerAudienceDirectory audience,
    ICustomerAudienceMembershipEligibility eligibility, ICurrentEdition edition, ICurrentCommerceContext commerce,
    ICurrentStoreCommerceContext storeMarket)
    : ICampaignCustomerMembershipAdmission, ICampaignCustomerTargetingSource, ICampaignCustomerEligibilityFactory
{
    private const int MaximumBatch = 200;

    /// <summary>Revalidates every typed criterion once per save before the tree is persisted.</summary>
    public async Task RequireAdmissibleTreeAsync(IReadOnlyList<CampaignCustomerTreeNode> nodes, string? market,
        Guid? sellerPartyId, ToobaEdition requestEdition, string? tenantId, CancellationToken token)
    {
        foreach (var kind in (AudienceReferenceKind[]) [AudienceReferenceKind.MembershipLevel, AudienceReferenceKind.CustomerGroup])
        {
            var authored = kind == AudienceReferenceKind.MembershipLevel
                ? CampaignCustomerTargetTree.MembershipLevelKind
                : CampaignCustomerTargetTree.CustomerGroupKind;
            var ids = nodes.Where(n => n.Kind == authored).Select(n => n.Id).Distinct().ToArray();
            foreach (var chunk in ids.Chunk(MaximumBatch))
                await RequireAdmissibleChunkAsync(kind, chunk, market, sellerPartyId, requestEdition, tenantId, token);
        }
    }

    private async Task RequireAdmissibleChunkAsync(AudienceReferenceKind kind, Guid[] ids, string? market, Guid? sellerPartyId,
        ToobaEdition requestEdition, string? tenantId, CancellationToken token)
    {
        if (ids.Any(id => id == Guid.Empty) || string.IsNullOrWhiteSpace(market) || market.Length > 16 || market != market.Trim()
            || sellerPartyId == Guid.Empty || (requestEdition == ToobaEdition.SingleStore && string.IsNullOrWhiteSpace(tenantId)))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        // Single-Store audiences are store-owned (platform seller); Marketplace audiences are seller-owned.
        // A seller-owned campaign never resolves another seller's or the platform's classifications.
        AudienceScope scope;
        if (requestEdition == ToobaEdition.SingleStore) scope = new(tenantId, market, null);
        else if (sellerPartyId is { } seller) scope = new(null, market, seller);
        else scope = new(null, market, null);
        try
        {
            await audience.ResolveAsync(scope, kind, ids, activeOnly: true, token);
        }
        catch (ContractOperationException ex) when (ex.Code is CustomerAudienceErrorCodes.Missing
            or CustomerAudienceErrorCodes.Retired or CustomerAudienceErrorCodes.Invalid
            or CustomerAudienceErrorCodes.Unavailable or CustomerAudienceErrorCodes.Conflict
            or CustomerAudienceErrorCodes.LanguageInvalid)
        {
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        }
    }

    /// <summary>Reads the campaign-authored tree once; null means evaluation keeps its unchanged behavior.</summary>
    public async Task<CampaignCustomerTargeting?> ReadAsync(Guid campaignId, string? market, Guid? sellerPartyId,
        CancellationToken token)
    {
        if (campaignId == Guid.Empty) return null;
        var campaign = await db.Set<CommercialCampaign>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token)
            ?? throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        if (campaign.SellerPartyId != sellerPartyId
            || (campaign.Market is not null && campaign.Market != market))
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
        // One campaign owns exactly one tree row; a single-row read is atomic and needs no wrapping transaction.
        var tree = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token);
        if (tree is null) return null;
        var definition = CampaignCustomerTargetingPolicy.ReadValidated(tree.DefinitionJson);
        return new CampaignCustomerTargeting(definition, CampaignCustomerTargetingPolicy.HasTypedCriteria(definition));
    }

    /// <summary>
    /// Builds the policy for one evaluation. Only campaigns with typed criteria become constraints;
    /// each carries its persisted market so references resolve in the campaign's own scope.
    /// </summary>
    public async Task<ICampaignCustomerEligibilityPolicy?> CreateAsync(IReadOnlyList<PromotionDefinition> candidates,
        string? requestMarket, Guid? requestSeller, CancellationToken token)
    {
        var byPromotion = candidates
            .Where(x => x.CampaignId is not null)
            .GroupBy(x => x.CampaignId!.Value)
            .ToDictionary(g => g.Key, g => g.Select(x => x.PromotionId).ToArray());
        if (byPromotion.Count == 0) return null;

        var campaigns = await db.Set<CommercialCampaign>().AsNoTracking()
            .Where(x => byPromotion.Keys.Contains(x.CampaignId))
            .Select(x => new { x.CampaignId, x.SellerPartyId, x.Market })
            .ToListAsync(token);
        if (campaigns.Count != byPromotion.Count)
            throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

        var requestEdition = edition.Current?.Edition;
        var currentMarket = storeMarket.Current?.Market;
        var tenantId = commerce.Current?.Tenant?.TenantId.Value.Trim();
        var market = requestMarket ?? currentMarket;
        var byCampaign = new Dictionary<Guid, CampaignCustomerTargeting>();
        var scopes = new Dictionary<Guid, AudienceScope>();
        foreach (var campaign in campaigns)
        {
            var targeting = await ReadAsync(campaign.CampaignId, campaign.Market ?? market,
                campaign.SellerPartyId, token);
            if (targeting is null) continue;
            var authoredMarket = campaign.Market ?? market;

            // The authored scope is authoritative; never substitute a checkout seller for
            // a platform campaign or accept a different market for a pinned campaign.
            if (requestEdition is null || string.IsNullOrWhiteSpace(authoredMarket)
                || (targeting.HasTypedCriteria && campaign.Market is null)
                || authoredMarket != market || authoredMarket != currentMarket
                || (campaign.SellerPartyId is not null && campaign.SellerPartyId != requestSeller))
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);

            AudienceScope scope;
            if (requestEdition == ToobaEdition.SingleStore)
            {
                if (string.IsNullOrWhiteSpace(tenantId))
                    throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
                scope = new(tenantId, authoredMarket, null);
            }
            else if (requestEdition == ToobaEdition.Marketplace)
            {
                scope = new(null, authoredMarket, campaign.SellerPartyId);
            }
            else throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            byCampaign.Add(campaign.CampaignId, targeting);
            scopes.Add(campaign.CampaignId, scope);
        }

        if (byCampaign.Count == 0) return null;
        var promotionCampaigns = new Dictionary<Guid, Guid>();
        foreach (var campaignId in byCampaign.Keys)
        {
            foreach (var promotionId in byPromotion[campaignId])
                promotionCampaigns[promotionId] = campaignId;
        }

        return new CampaignCustomerEligibilityPolicy(promotionCampaigns, byCampaign, eligibility, scopes, IsDirectMemberAsync);
    }

    private Task<bool?> IsDirectMemberAsync(Guid campaignId, CampaignCustomerTreeNode node, Guid customerUserId, CancellationToken token) =>
        db.Set<CampaignCustomerSelectionSet>().AsNoTracking()
            .Where(set => set.CampaignId == campaignId && set.CriterionId == node.Id && set.Side == node.Side && set.MemberCount > 0)
            .Select(set => (bool?)db.Set<CampaignCustomerSelectionMember>().Any(member =>
                member.SelectionSetId == set.SelectionSetId && member.CustomerUserId == customerUserId))
            .SingleOrDefaultAsync(token);
}
