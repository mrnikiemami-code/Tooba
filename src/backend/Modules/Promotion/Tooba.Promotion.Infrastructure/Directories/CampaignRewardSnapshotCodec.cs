using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Tooba.BuildingBlocks;
using Tooba.Promotion.Domain.Aggregates;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// A format-specific codec. The digest detects corruption; it is not a substitute for the S12
// authorization, final version fence or the trusted database/cache boundary.
internal static class CampaignRewardSnapshotCodec
{
    internal const int Format = 1;
    internal const int Algorithm = 1;
    internal const int MaxPayloadBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        MaxDepth = 32,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static CampaignRewardSnapshot Encode(CampaignRewardSnapshotTerms terms)
    {
        Validate(terms);
        var payload = JsonSerializer.Serialize(terms, Json);
        if (!WithinBudget(payload)) CampaignContractRules.Invalid();
        return new()
        {
            RevisionId = terms.RevisionId, CampaignId = terms.CampaignId,
            TermsFingerprint = terms.TermsFingerprint, Format = Format, Algorithm = Algorithm,
            Payload = payload, PayloadHash = Hash(payload)
        };
    }

    internal static CampaignRewardSnapshotTerms? Decode(CampaignRewardSnapshot row)
    {
        if (row.Format != Format || row.Algorithm != Algorithm || !WithinBudget(row.Payload)
            || !string.Equals(Hash(row.Payload), row.PayloadHash, StringComparison.Ordinal)) return null;
        try
        {
            using var parsed = JsonDocument.Parse(row.Payload, new JsonDocumentOptions { MaxDepth = Json.MaxDepth });
            if (!UniqueProperties(parsed.RootElement)) return null;
            var terms = parsed.RootElement.Deserialize<CampaignRewardSnapshotTerms>(Json);
            if (terms is null || terms.RevisionId != row.RevisionId || terms.CampaignId != row.CampaignId
                || terms.TermsFingerprint != row.TermsFingerprint) return null;
            Validate(terms);
            return terms;
        }
        catch (Exception ex) when (ex is JsonException or ContractOperationException or ArgumentException
            or OverflowException or NullReferenceException)
        {
            // Malformed old/corrupt payload is not a zero-cost or eligible reward.
            return null;
        }
    }

    // System.Text.Json on .NET 8 otherwise permits duplicate JSON properties
    // (last one wins). The format is bounded before walking the typed document.
    private static bool UniqueProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
                if (!names.Add(property.Name) || !UniqueProperties(property.Value)) return false;
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray())
                if (!UniqueProperties(item)) return false;
        return true;
    }

    private static bool WithinBudget(string payload) =>
        payload is not null && payload.Length <= MaxPayloadBytes && Encoding.UTF8.GetByteCount(payload) <= MaxPayloadBytes;
    private static string Hash(string payload) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload))).ToLowerInvariant();

    private static void Validate(CampaignRewardSnapshotTerms terms)
    {
        if (terms.Format != Format || terms.Algorithm != Algorithm || terms.CampaignId == Guid.Empty
            || terms.RevisionId == Guid.Empty || terms.SellerPartyId == Guid.Empty || terms.PromotionId == Guid.Empty
            || terms.PromotionVersionId == Guid.Empty || terms.RuleVersion < 1 || terms.CurrencyScale is < 0 or > 4
            || terms.TermsFingerprint is not { Length: 64 }
            || terms.TermsFingerprint.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
            || terms.Document is null || terms.Gifts is null || terms.Document.Limits is null
            || terms.Document.Limits.CouponCode is not null
            || terms.Document.Benefits is null || terms.Document.FundingPlans is null)
            CampaignContractRules.Invalid();
        var document = terms.Document;
        // Stored identities are used only to validate the shape, NOT to grant present partner authority.
        var partnerIds = document.FundingPlans.SelectMany(p => p.Allocations ?? [])
            .Where(a => a.PartyType == "partner" && a.PartyId.HasValue).Select(a => a.PartyId!.Value)
            .Concat(document.Limits!.FunderLimits.Where(f => f.FunderKind == "partner" && f.PartyId.HasValue)
                .Select(f => f.PartyId!.Value)).ToHashSet();
        CampaignContractRules.ValidateDocument(document, terms.SellerPartyId, partnerIds);
        var allIds = new HashSet<Guid>();
        void Take(Guid id)
        {
            if (id == Guid.Empty || !allIds.Add(id)) CampaignContractRules.Invalid();
        }
        var rows = new Dictionary<(Guid BenefitId, Guid? Direct, Guid? Tier), GiftRowInput>();
        for (var i = 0; i < document.Benefits.Count; i++)
        {
            var benefit = document.Benefits[i];
            // Reuse the exact authoring discriminator and value checks; no new family semantics.
            _ = CampaignBenefit.Create(terms.RevisionId, i, benefit, DateTimeOffset.UnixEpoch);
            Take(benefit.BenefitId);
            foreach (var gift in benefit.GiftItems)
            {
                Take(gift.RowId);
                rows.Add((benefit.BenefitId, gift.RowId, null), gift);
            }
            foreach (var target in benefit.SetPriceTargets)
            {
                Take(target.TargetId);
                if (target.Currency != document.Currency) CampaignContractRules.Invalid();
            }
            foreach (var combination in benefit.CombinationItems) Take(combination.CombinationItemId);
            foreach (var tier in benefit.Tiers)
            {
                Take(tier.TierId);
                foreach (var component in tier.Components) Take(component.ComponentId);
                foreach (var cap in tier.Caps) Take(cap.CapId);
                foreach (var gift in tier.Gifts)
                {
                    Take(gift.RowId);
                    rows.Add((benefit.BenefitId, null, gift.RowId), gift);
                }
            }
        }
        foreach (var plan in document.FundingPlans)
        {
            Take(plan.PlanId);
            foreach (var allocation in plan.Allocations) Take(allocation.AllocationId);
        }
        foreach (var limit in document.Limits!.FunderLimits) Take(limit.LimitId);
        var defaultPlan = document.FundingPlans.Single(p => p.PlanScope == "campaign_default");
        var overrides = document.FundingPlans.Where(p => p.PlanScope == "benefit_override")
            .ToDictionary(p => p.BenefitId!.Value);
        if (terms.Gifts.Count != rows.Count) CampaignContractRules.Invalid();
        var commitmentIds = new HashSet<Guid>();
        var shareIds = new HashSet<Guid>();
        foreach (var gift in terms.Gifts)
        {
            if (gift is null || !rows.Remove((gift.BenefitId, gift.GiftItemId, gift.TierGiftId), out var row)
                || gift.CommitmentId == Guid.Empty || !commitmentIds.Add(gift.CommitmentId)
                || gift.RowKind != row.RowKind || gift.ReferenceOfferId != row.OfferId
                || gift.BundleId != row.BundleId || gift.BundleRevision != row.BundleRevision
                || gift.Quantity != row.Quantity || gift.SupplierPartyId == Guid.Empty
                || gift.Currency != document.Currency || gift.CurrencyScale != terms.CurrencyScale
                || string.IsNullOrWhiteSpace(gift.Market) || gift.SalesChannel is < 0 or > 5
                || gift.PriceId == Guid.Empty || gift.CommittedAt == default
                || gift.TotalMinor != CampaignContractRules.ComputeAuthorizedGiftValueMinor(gift.UnitPriceMinor, row.Quantity, "per_unit"))
                CampaignContractRules.Invalid();
            var plan = overrides.GetValueOrDefault(gift.BenefitId) ?? defaultPlan;
            if (gift.PlanId != plan.PlanId || gift.Authority != CampaignContractRules.ExpectedGiftOfferAuthority(plan.Allocations)
                || gift.Shares is null || gift.Shares.Count != plan.Allocations.Count)
                CampaignContractRules.Invalid();
            var amounts = CampaignContractRules.AllocateShares(gift.TotalMinor,
                plan.Allocations.Select(a => (int?)(a.ShareBps ?? 10000)).ToArray());
            for (var i = 0; i < plan.Allocations.Count; i++)
            {
                var allocation = plan.Allocations[i];
                var share = gift.Shares[i];
                if (share is null || share.ShareId == Guid.Empty || !shareIds.Add(share.ShareId)
                    || share.AllocationOrder != i || share.AllocationId != allocation.AllocationId
                    || share.PartyType != allocation.PartyType || share.PartyId != allocation.PartyId
                    || share.ShareBps != (allocation.ShareBps ?? 10000) || share.ShareAmountMinor != amounts[i])
                    CampaignContractRules.Invalid();
            }
        }
    }
}
