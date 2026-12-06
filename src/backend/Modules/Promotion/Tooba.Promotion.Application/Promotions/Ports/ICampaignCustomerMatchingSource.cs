using Tooba.BuildingBlocks.Grid;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>
/// Trusted in-process authorization receipt: resolved by the server for the current commerce context.
/// Seller and market must be independently authorized; never deserialize this grant from client input.
/// Null seller/market together means explicitly authorized tenant-wide admin population.
/// </summary>
public sealed record CampaignCustomerDirectoryGrant(Guid ActorUserId, Guid CampaignId, Guid? SellerPartyId, string? Market);

/// <summary>Only counts and the session receipt cross the application boundary; no matching IDs are returned.</summary>
public sealed record CampaignCustomerAllMatchingReceipt(CampaignCustomerEditSnapshot Session, Guid OperationId, int MatchingCount, int AddedCount);
public sealed record CampaignCustomerMatchingPreview(string Fingerprint, int MatchingCount);
public sealed record CampaignCustomerMatchingPlan(string Fingerprint, CampaignCustomerDirectoryGrant Grant, IAsyncEnumerable<Guid> Matches);

/// <summary>Authorized Order-owned customer population, evaluated as a single source snapshot.</summary>
public interface ICampaignCustomerMatchingSource
{
    CampaignCustomerMatchingPlan PrepareMatches(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, GridQueryRequest request, CancellationToken token);
    Task<CampaignCustomerMatchingPreview> PreviewMatchesAsync(CampaignCustomerEditScope scope,
        CampaignCustomerDirectoryGrant grant, GridQueryRequest request, CancellationToken token);
}
