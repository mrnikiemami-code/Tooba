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
        _ = market;
        _ = sellerPartyId;
        if (campaignId == Guid.Empty) return null;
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
        var owner = requestSeller is { } seller && seller != Guid.Empty ? seller : (Guid?)null;
        string? market;
        string? tenantId;
        AudienceScope memberScope;
        var requestEdition = edition.Current?.Edition;
        if (requestEdition is null)
        {
            // No edition context (background/batched callers): scope comes from the evaluated store request only.
            market = requestMarket;
            tenantId = null;
            memberScope = new(null, market ?? "", owner);
        }
        else
        {
            var current = storeMarket.Current?.Market;
            var tenant = commerce.Current?.Tenant?.TenantId.Value.Trim();
            // The boundary names the buyer's own market; it never overrides the campaign's authored market.
            if (requestEdition == ToobaEdition.SingleStore && string.IsNullOrWhiteSpace(tenant))
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            market = requestMarket ?? current;
            tenantId = tenant;
            // Store-owned (platform) audiences resolve under the tenant; seller-owned under the seller.
            memberScope = owner is null ? new(tenantId, market ?? "", null) : new(null, market ?? "", owner);
        }

        var byCampaign = new Dictionary<Guid, CampaignCustomerTargeting>();
        foreach (var campaign in campaigns)
        {
            var scope = CampaignScope(campaign.SellerPartyId, campaign.Market, market, tenantId, requestEdition, owner);
            // An unpinned campaign shares the buyer scope; a pinned campaign must match it, never silently degrade.
            if (scope is null)
            {
                if (campaign.Market is null && requestEdition is null) continue;
                throw new ContractOperationException(PromotionErrorCodes.CampaignValidation);
            }

            var targeting = await ReadAsync(campaign.CampaignId, scope.Market, scope.SellerPartyId, token);
            // Typed trees are only built while an edition is resolved, so a trusted market always exists here.
            if (targeting is { HasTypedCriteria: true })
                byCampaign[campaign.CampaignId] = targeting;
            // A tree without typed criteria stays readable and unchanged; eligibility keeps the unconstrained
            // legacy behavior instead of failing when such unpinned campaigns appear in a scoped evaluation.
            else if (targeting is not null)
                byCampaign[campaign.CampaignId] = targeting;
        }

        if (byCampaign.Count == 0) return null;
        var promotionCampaigns = new Dictionary<Guid, Guid>();
        foreach (var campaignId in byCampaign.Keys)
        {
            foreach (var promotionId in byPromotion[campaignId])
                promotionCampaigns[promotionId] = campaignId;
        }

        return new CampaignCustomerEligibilityPolicy(promotionCampaigns, byCampaign, eligibility, memberScope);
    }

    /// <summary>
    /// The only place a campaign's audience market is decided: the campaign's authored market wins,
    /// otherwise the effective store market; seller-owned campaigns also require an explicit scope.
    /// </summary>
    private static AudienceScope? CampaignScope(Guid? campaignSeller, string? campaignMarket, string? effectiveMarket,
        string? tenantId, ToobaEdition? requestEdition, Guid? requestSeller)
    {
        var market = string.IsNullOrWhiteSpace(campaignMarket) ? effectiveMarket : campaignMarket;
        if (string.IsNullOrWhiteSpace(market)) return null;
        if (requestEdition == ToobaEdition.SingleStore)
        {
            if (string.IsNullOrWhiteSpace(tenantId)) return null;
            // A seller-scoped evaluation is already excluded by SingleStore's own scope guard.
            return new(tenantId, market, requestSeller);
        }

        // Marketplace: the seller whose storefront/checkout is being evaluated, else the campaign owner.
        var seller = requestSeller ?? (campaignSeller is { } owner && owner != Guid.Empty ? owner : (Guid?)null);
        return new(null, market, seller);
    }
}
