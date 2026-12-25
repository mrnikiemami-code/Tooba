using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Infrastructure.Directories;

internal sealed partial class CampaignContractStore
{
    // Read under the same owning confirmation transaction; do not fetch live CustomerAudience
    // membership or infer customer scope from its count. Only authored classification IDs are terms.
    private async Task<string> ReadCustomerSemanticFingerprintAsync(Guid campaignId, CancellationToken token)
    {
        var tree = await db.Set<CampaignCustomerTargetTree>().AsNoTracking()
            .SingleOrDefaultAsync(x => x.CampaignId == campaignId, token);
        var definition = tree?.Read();
        var sets = await db.Set<CampaignCustomerSelectionSet>().AsNoTracking()
            .Where(x => x.CampaignId == campaignId).ToArrayAsync(token);
        var digests = new Dictionary<Guid, string>();
        var criteria = (definition?.Nodes ?? []).Where(x => x.Kind == "direct_customer")
            .ToDictionary(x => x.Id);
        foreach (var set in sets)
        {
            if (!criteria.TryGetValue(set.CriterionId, out var criterion) || criterion.Side != set.Side
                || set.MemberCount < 0 || set.MemberCount > CampaignCustomerSelectionSet.MaximumMembers
                || digests.ContainsKey(set.CriterionId)) throw ScopeRejected();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var count = 0;
            await foreach (var id in db.Set<CampaignCustomerSelectionMember>().AsNoTracking()
                .Where(m => m.SelectionSetId == set.SelectionSetId).OrderBy(m => m.CustomerUserId)
                .Select(m => m.CustomerUserId).AsAsyncEnumerable().WithCancellation(token))
            {
                if (id == Guid.Empty || ++count > set.MemberCount) throw ScopeRejected();
                hash.AppendData(Encoding.ASCII.GetBytes(id.ToString("D")));
            }
            if (count != set.MemberCount) throw ScopeRejected();
            digests.Add(set.CriterionId, Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant());
        }
        return CampaignCustomerSemanticFingerprint.Compute(definition, digests);
    }

    // PrepareGiftCommitments returns rows in existing benefit/tier/gift authoring order. Compare
    // exact verified obligation and funding amounts, not generated commitment/allocation IDs.
    private static string CompareFrozenCommitmentTerms(string authored,
        IReadOnlyList<CampaignGiftCommitment> commitments, IReadOnlyList<CampaignGiftCommitmentShare> shares, int? currencyScale)
    {
        var byCommitment = shares.ToLookup(s => s.CommitmentId);
        var rows = commitments.Select(row => new
        {
            row.RowKind, row.ReferenceOfferId, row.BundleId, row.BundleRevision,
            Quantity = row.Quantity.ToString("G29", CultureInfo.InvariantCulture),
            row.SupplierPartyId, row.Authority, row.Market, row.Currency, row.CurrencyDecimalPlaces,
            row.SalesChannel, row.UnitPriceMinor, row.TotalMinor, row.CustomerChargeMinor,
            Shares = byCommitment[row.CommitmentId].OrderBy(s => s.AllocationOrder).Select(s => new
            {
                s.PartyType, s.PartyId, s.ShareBps, s.ShareAmountMinor,
            }).ToArray(),
        }).ToArray();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            "frozen-terms-semantic-v1|" + authored + "|" + (currencyScale?.ToString(CultureInfo.InvariantCulture) ?? "-") + "|" + JsonSerializer.Serialize(rows)))).ToLowerInvariant();
    }
}
