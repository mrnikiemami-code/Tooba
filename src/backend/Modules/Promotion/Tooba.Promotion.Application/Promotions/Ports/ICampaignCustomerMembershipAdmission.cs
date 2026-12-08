namespace Tooba.Promotion.Application.Promotions.Ports;

using Tooba.Promotion.Domain.Aggregates;

/// <summary>
/// Trusted CustomerAudience owner admission of campaign typed membership criteria.
/// The owner validates existence, kind, exact scope and active state; the draft tree only proves topology.
/// </summary>
public interface ICampaignCustomerMembershipAdmission
{
    /// <summary>
    /// Revalidates every membership_level/customer_group leaf of the candidate tree in bounded chunks.
    /// <paramref name="market"/> is the effective market context (single-store) or the campaign grant market
    /// (seller-owned); it never comes from request input directly.
    /// </summary>
    Task RequireAdmissibleTreeAsync(IReadOnlyList<Tooba.Promotion.Domain.Aggregates.CampaignCustomerTreeNode> nodes,
        string? market, Guid? sellerPartyId, Tooba.BuildingBlocks.ToobaEdition edition, string? tenantId,
        CancellationToken token);
}

/// <summary>
/// Effective campaign customer targeting used by runtime eligibility. Reads only the campaign-owned
/// persisted tree and delegates membership to the owning module; no cross-module SQL.
/// </summary>
public interface ICampaignCustomerTargetingSource
{
    /// <summary>Returns null when the campaign has not authored targeting (unchanged eligibility).</summary>
    Task<CampaignCustomerTargeting?> ReadAsync(Guid campaignId, string? market, Guid? sellerPartyId,
        CancellationToken token);
}

/// <summary>Validated persisted targeting plus the typed criterion identities one customer is judged against.</summary>
public sealed record CampaignCustomerTargeting(CampaignCustomerTreeDefinition Tree, bool HasTypedCriteria);
