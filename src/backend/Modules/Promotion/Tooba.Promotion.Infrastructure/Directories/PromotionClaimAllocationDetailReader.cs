using System.Text.Json;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Domain.Policies;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Infrastructure.Persistence;

namespace Tooba.Promotion.Infrastructure.Directories;

// Strict typed conversion of the original immutable H1 evidence only. No owner
// authentication, live query, repricing, tax, stock reservation, DI or approval.
// The eventual owner port MUST independently authorize the exact primary read.
internal static partial class PromotionClaimAllocationDetailReader
{
    internal static PromotionClaimAllocationsSnapshot? ProjectVerified(PromotionClaimAllocationManifest? manifest,
        PromotionClaimRow claim, PromotionClaimCampaignRow campaign, PromotionClaimReceipt originalReserve,
        IReadOnlyList<PromotionClaimAllocationRow> rows, DateTimeOffset observedAt,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var recovered = PromotionClaimRecoveryReader.Project(claim, originalReserve, claim.ExpiresAt);
        var current = recovered.Value?.Claim;
        if (current is null || current.Status is not (PromotionClaimStatus.Reserved or PromotionClaimStatus.Consumed)
            || observedAt < claim.CreatedAt || claim.TerminalReason is not null
            || current.Status == PromotionClaimStatus.Reserved && observedAt >= current.ExpiresAt
            || current.Status == PromotionClaimStatus.Consumed && (claim.ConsumedOrderId is not Guid order
                || order == Guid.Empty || claim.TerminalAt is not DateTimeOffset terminal
                || terminal < claim.CreatedAt || terminal >= claim.ExpiresAt || terminal > observedAt
                || campaign.OrderId != order)
            || current.Status == PromotionClaimStatus.Reserved && (claim.ConsumedOrderId is not null || claim.TerminalAt is not null || campaign.OrderId is not null))
            return null;

        var envelopes = PromotionClaimAllocationEnvelopeReader.ReadVerified(manifest, claim, campaign,
            originalReserve, rows, budget, token);
        if (manifest is null || envelopes is not { Count: > 0 }) return null;
        try
        {
            budget.ChargeWork(rows.Count);
            var byOrdinal = new PromotionClaimAllocationRow[rows.Count];
            foreach (var row in rows) { token.ThrowIfCancellationRequested(); byOrdinal[row.Ordinal] = row; }
            var awards = new List<PromotionClaimAwardAllocation>(envelopes.Count);
            var giftBenefits = new HashSet<Guid>();
            foreach (var e in envelopes)
            {
                token.ThrowIfCancellationRequested();
                var row = byOrdinal[e.AwardOrdinal];
                awards.Add(e.Dimension switch
                {
                    PromotionClaimAllocationDimension.Merchandise => Merchandise(e, row, budget, token),
                    PromotionClaimAllocationDimension.Shipping => Shipping(e, row, claim, budget, token),
                    PromotionClaimAllocationDimension.GiftCost => Gift(e, row, giftBenefits.Add(e.BenefitId), budget, token),
                    _ => throw new InvalidOperationException("promotion.claim_allocation_unproved")
                });
            }
            return new(1, current, originalReserve, claim.CartId, claim.CartVersion, claim.OrderIntentId,
                claim.ScopeFingerprint, claim.AcceptedFingerprint, claim.PolicyFingerprint, claim.PolicyVersion,
                claim.Generation, claim.Currency, claim.CurrencyScale,
                new(campaign.CampaignId, campaign.RevisionId, campaign.CommercialRevision,
                    campaign.PublicationVersion, campaign.Epoch, campaign.TermsFingerprint, campaign.PayloadHash,
                    campaign.EvidenceHash), manifest.Fingerprint, awards.AsReadOnly());
        }
        catch (CampaignCompositionBudgetExceededException) { throw; }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException
            or FormatException or OverflowException or ArgumentException)
        {
            return null; // never return a surviving subset
        }
    }

    private static PromotionClaimAwardAllocation Make(PromotionClaimAllocationEnvelope e,
        IReadOnlyList<PromotionClaimPaidLineAllocation>? lines = null,
        IReadOnlyList<PromotionClaimShipmentAllocation>? groups = null, PromotionClaimGiftAllocation? gift = null,
        PromotionClaimEconomicBundleAllocation? bundle = null, IReadOnlyList<PromotionClaimSetPriceGroup>? prices = null,
        IReadOnlyList<PromotionClaimQuantitySlice>? slices = null) =>
        new(e.AwardOrdinal, e.BenefitId, e.Dimension, e.AmountMinor, e.AwardSnapshotHash,
            e.Portions, lines ?? [], groups ?? [], gift, bundle, prices ?? [], slices ?? [],
            e.FundingRounding, e.FundingShares);

    private sealed record ResourceKey(CampaignCompositionResourceKind Kind, Guid Seller, Guid Subject,
        PromotionClaimBundleIdentity? Bundle, Guid? Component, CampaignPlanDimension? Dimension);

    private static ResourceKey Key(JsonElement e)
    {
        var kind = (CampaignCompositionResourceKind)Integer(e, "kind");
        var bundle = Bundle(MaybeId(e, "bundleId"), MaybeLong(e, "bundleRevision"));
        var component = MaybeId(e, "componentOfferId");
        var dim = MaybeInt(e, "dimension") is int d ? (CampaignPlanDimension?)(CampaignPlanDimension)d : null;
        Need(kind switch
        {
            CampaignCompositionResourceKind.PaidLine => component is null && dim is null,
            CampaignCompositionResourceKind.PaidBundleComponent => bundle is not null && component.HasValue && dim is null,
            CampaignCompositionResourceKind.ShipmentGroup => bundle is null && component is null && dim is null,
            CampaignCompositionResourceKind.GrantDimension => bundle is null && component is null
                && dim is CampaignPlanDimension dimension && Enum.IsDefined(dimension),
            _ => false
        });
        return new(kind, Id(e, "sellerId"), Id(e, "subjectId"), bundle, component, dim);
    }

    private static IReadOnlyList<PromotionClaimQuantitySlice> Slices(JsonElement elements, string role,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var output = new List<PromotionClaimQuantitySlice>();
        var seen = new HashSet<(ResourceKey Key, long Offset, long Quantity)>();
        var ranges = new Dictionary<ResourceKey, List<PromotionClaimQuantitySlice>>();
        foreach (var entry in Items(elements, budget, token))
        {
            var slice = entry.GetProperty("slice"); var authority = entry.GetProperty("authority");
            var key = Key(slice.GetProperty("key"));
            Need(key == Key(authority.GetProperty("key")));
            var scale = Scale(slice, "scale"); var ownerScale = Scale(authority, "scale");
            var offset = Minor(slice, "offsetScaled"); var quantity = Positive(slice, "quantityScaled");
            var ownerQuantity = Positive(authority, "quantityScaled");
            var members = Ids(authority.GetProperty("shipmentLineIds"), budget, token);
            bool physical = key.Kind is CampaignCompositionResourceKind.PaidLine or CampaignCompositionResourceKind.PaidBundleComponent;
            Need(role switch
            {
                "merchandise" or "gift-paid" => physical,
                "gift-grant" => key.Kind == CampaignCompositionResourceKind.GrantDimension && key.Dimension == CampaignPlanDimension.GiftCost,
                "shipment" => key.Kind == CampaignCompositionResourceKind.ShipmentGroup,
                _ => false
            });
            Need(scale == ownerScale && quantity <= ownerQuantity && offset <= ownerQuantity - quantity
                && seen.Add((key, offset, quantity))
                && (key.Kind == CampaignCompositionResourceKind.ShipmentGroup ? members.Count > 0 : members.Count == 0)
                && (key.Bundle is null || scale == 0)
                && (physical || scale == 0 && ownerQuantity == 1));
            // The contract names are the explicit existing domain enum names; no
            // arbitrary numeric-to-wire cast or inferred resource/quantity authority.
            var value = new PromotionClaimQuantitySlice(key.Kind.ToString(), role, key.Seller, key.Subject, key.Bundle, key.Component,
                key.Dimension?.ToString(), scale, offset, quantity, ownerQuantity,
                Text(authority, "proofReference"), members);
            if (!ranges.TryGetValue(key, out var list)) ranges.Add(key, list = []);
            list.Add(value); output.Add(value);
        }
        foreach (var list in ranges.Values)
        {
            token.ThrowIfCancellationRequested();
            // Charge an upper bound for comparison sorting before allocating/sorting.
            long levels = 1; for (var n = list.Count; n > 1; n /= 2) levels++;
            budget.ChargeWork(checked(2L * list.Count * levels));
            list.Sort((a, b) => a.OffsetScaled.CompareTo(b.OffsetScaled));
            for (var i = 1; i < list.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var a = list[i - 1]; var b = list[i];
                Need(a.QuantityScale == b.QuantityScale && a.OwnerQuantityScaled == b.OwnerQuantityScaled
                    && a.ProofReference == b.ProofReference && a.OffsetScaled + a.QuantityScaled <= b.OffsetScaled);
            }
        }
        return output.AsReadOnly();
    }

    private static PromotionClaimBundleIdentity? Bundle(Guid? id, long? revision)
    {
        Need(id.HasValue == revision.HasValue && (!id.HasValue || id != Guid.Empty && revision is > 0));
        return id.HasValue ? new(id.Value, revision!.Value) : null;
    }

    private static PromotionClaimBundleIdentity? Bundle(JsonElement e) =>
        e.ValueKind == JsonValueKind.Null ? null : Bundle(Id(e, "bundleId"), Positive(e, "bundleRevision"));

    private static IEnumerable<JsonElement> Items(JsonElement e, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        foreach (var item in e.EnumerateArray())
        {
            token.ThrowIfCancellationRequested(); budget.ChargeWork(1); yield return item;
        }
    }

    private static IReadOnlyList<Guid> Ids(JsonElement e, ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        var result = new List<Guid>(); var unique = new HashSet<Guid>();
        foreach (var item in Items(e, budget, token))
        {
            var value = item.GetGuid(); Need(value != Guid.Empty && unique.Add(value)); result.Add(value);
        }
        return result.AsReadOnly();
    }

    private static int Integer(JsonElement e, string n) => e.GetProperty(n).GetInt32();
    private static int Scale(JsonElement e, string n)
    {
        var scale = Integer(e, n); Need(scale is >= 0 and <= CampaignQuantity.MaximumPrecision); return scale;
    }
    private static long Minor(JsonElement e, string n)
    {
        var value = e.GetProperty(n).GetInt64(); Need(value >= 0); return value;
    }
    private static long Positive(JsonElement e, string n)
    {
        var value = Minor(e, n); Need(value > 0); return value;
    }
    private static Guid Id(JsonElement e, string n)
    {
        var value = e.GetProperty(n).GetGuid(); Need(value != Guid.Empty); return value;
    }
    private static Guid? MaybeId(JsonElement e, string n) => e.GetProperty(n).ValueKind == JsonValueKind.Null ? null : Id(e, n);
    private static int? MaybeInt(JsonElement e, string n) => e.GetProperty(n).ValueKind == JsonValueKind.Null ? null : Integer(e, n);
    private static long? MaybeLong(JsonElement e, string n) => e.GetProperty(n).ValueKind == JsonValueKind.Null ? null : Minor(e, n);
    private static string Text(JsonElement e, string n)
    {
        var value = e.GetProperty(n).GetString(); Need(!string.IsNullOrWhiteSpace(value)); return value!;
    }
    private static string? MaybeText(JsonElement e, string n) => e.GetProperty(n).ValueKind == JsonValueKind.Null ? null : Text(e, n);
    private static string Fingerprint(JsonElement e, string n)
    {
        var value = Text(e, n); Need(CampaignCanonicalWriter.IsFingerprint(value)); return value;
    }
    private static void Need([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition)
    {
        if (!condition) throw new InvalidOperationException("promotion.claim_allocation_unproved");
    }
}
