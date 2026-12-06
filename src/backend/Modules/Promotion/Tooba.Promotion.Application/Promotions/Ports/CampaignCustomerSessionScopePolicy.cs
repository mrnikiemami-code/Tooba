using System.Security.Cryptography;
using System.Text.Json;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Canonical identity of a server-authorized directory grant within the resolved commerce database.</summary>
public static class CampaignCustomerSessionScopePolicy
{
    public static string Fingerprint(CampaignCustomerEditScope scope, CampaignCustomerDirectoryGrant grant)
    {
        CampaignCustomerDirectoryGrantPolicy.Require(scope, grant);
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Version = 1, grant.ActorUserId, grant.CampaignId, scope.Campaign.CallerSellerId,
            grant.SellerPartyId, grant.Market
        })));
    }
}
