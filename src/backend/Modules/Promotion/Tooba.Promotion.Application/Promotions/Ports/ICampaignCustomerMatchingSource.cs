using Tooba.BuildingBlocks.Grid;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>
/// Trusted in-process authorization receipt: the actor must have passed the existing tenant-wide
/// Order admin customer-directory authorization in the same commerce context. Never deserialize from a client.
/// Seller or market-restricted grants must use a separately implemented scoped source, not this grant.
/// </summary>
public sealed record CampaignCustomerAdminDirectoryGrant(Guid ActorUserId);

/// <summary>Only counts and the session receipt cross the application boundary; no matching IDs are returned.</summary>
public sealed record CampaignCustomerAllMatchingReceipt(CampaignCustomerEditSnapshot Session, int MatchingCount, int AddedCount);

/// <summary>Authorized Order-owned customer population, evaluated as a single source snapshot.</summary>
public interface ICampaignCustomerMatchingSource
{
    IAsyncEnumerable<Guid> ReadAdminMatches(CampaignCustomerEditScope scope,
        CampaignCustomerAdminDirectoryGrant grant, GridQueryRequest request, CancellationToken token);
}
