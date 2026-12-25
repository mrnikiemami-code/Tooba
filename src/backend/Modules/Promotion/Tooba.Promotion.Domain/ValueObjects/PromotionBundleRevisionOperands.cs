using System.Globalization;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Contracts.Errors;

namespace Tooba.Promotion.Domain.ValueObjects;

/// <summary>Bounded typed paid-bundle references from the canonical direct Items union.</summary>
public sealed record PromotionBundleRevisionOperands(IReadOnlyList<ScopedBundleKey> Keys)
{
    /// <summary>Validates bounded exact identities without treating any Offer as a bundle.</summary>
    public void RequireValid()
    {
        if (Keys is not { Count: >= 1 and <= CampaignScopedPriceMatrix.MaximumOffers }
            || Keys.Any(key => key is null || key.BundleId == Guid.Empty || key.BundleRevision < 1)
            || Keys.Distinct().Count() != Keys.Count) throw Invalid();
    }

    /// <summary>Canonical exact keys in existing condition reference-code storage.</summary>
    public string[] ToCodes()
    {
        RequireValid();
        return Keys.OrderBy(x => x.BundleId).ThenBy(x => x.BundleRevision)
            .Select(x => x.BundleId.ToString("D") + "@" + x.BundleRevision.ToString(CultureInfo.InvariantCulture)).ToArray();
    }

    /// <summary>Read the exact canonical persisted identifiers; malformed or duplicate keys fail closed.</summary>
    public static PromotionBundleRevisionOperands FromCodes(IReadOnlyList<string>? codes)
    {
        if (codes is not { Count: >= 1 and <= CampaignScopedPriceMatrix.MaximumOffers }) throw Invalid();
        var keys = new List<ScopedBundleKey>(codes.Count);
        foreach (var code in codes)
        {
            var parts = code?.Split('@');
            if (parts is not { Length: 2 } || !Guid.TryParseExact(parts[0], "D", out var id)
                || id == Guid.Empty || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var revision)
                || revision < 1 || code != id.ToString("D") + "@" + revision.ToString(CultureInfo.InvariantCulture))
                throw Invalid();
            keys.Add(new(id, revision));
        }
        var operands = new PromotionBundleRevisionOperands(keys);
        operands.RequireValid();
        return operands;
    }

    private static ContractOperationException Invalid() => new(PromotionErrorCodes.CampaignValidation);
}
