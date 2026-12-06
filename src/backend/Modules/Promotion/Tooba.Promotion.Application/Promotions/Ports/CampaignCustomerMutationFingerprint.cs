using System.Security.Cryptography;
using System.Text.Json;

namespace Tooba.Promotion.Application.Promotions.Ports;

/// <summary>Canonical operation payload; order of explicit IDs does not change intent.</summary>
public static class CampaignCustomerMutationFingerprint
{
    public static string Create(string kind, Guid[] add, Guid[] remove) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Version = 1, Kind = kind, Add = add.OrderBy(x => x).ToArray(), Remove = remove.OrderBy(x => x).ToArray()
        })));
}
