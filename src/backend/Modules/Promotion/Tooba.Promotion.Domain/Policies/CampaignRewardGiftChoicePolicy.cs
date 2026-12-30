using Tooba.Promotion.Domain.ValueObjects;

namespace Tooba.Promotion.Domain.Policies;

/// <summary>Choice-specific adapter over the same gift commitment, supply, demand and value
/// policy. Each alternative is checked independently; only a specified row is valued.</summary>
public static partial class CampaignRewardGiftPolicy
{
    private static readonly IReadOnlyList<string> ChoiceGates = Array.AsReadOnly(new[]
    { "GATE-COMPOSITION-CONFLICT", "GATE-GIFT-CHOICE-SCOPE", "GATE-GIFT-SUPPLY-VALUATION-CONTRACT" });

    /// <summary>پشتیبانی شکل مزیت انتخاب هدیه را بررسی می‌کند.</summary>
    public static bool SupportsChoice(BenefitInput b) => b.Form == "single" && b.Family == "gift_choice";

    /// <summary>هویت درخواست انتخاب را با مزیت و نسخه معتبر تطبیق می‌دهد.</summary>
    public static bool MatchesChoiceTarget(CampaignRewardSnapshotTerms terms, CampaignRewardGiftChoiceRequest request) =>
        request.CampaignId != Guid.Empty && request.RevisionId != Guid.Empty && request.BenefitId != Guid.Empty
        && request.CampaignId == terms.CampaignId && request.RevisionId == terms.RevisionId
        && request.TermsFingerprint == terms.TermsFingerprint
        && terms.Document.Benefits.Count(b => b.BenefitId == request.BenefitId && SupportsChoice(b)) == 1;

    /// <summary>گزینه‌های مجاز انتخاب هدیه را از داده معتبر محاسبه می‌کند.</summary>
    public static IReadOnlyList<CampaignRewardGiftChoiceProposal> CalculateChoices(CampaignRewardSnapshotTerms terms,
        CampaignRewardCandidateFacts facts, IReadOnlyCollection<Guid> matchedIds, bool marketplace, string market,
        int channel, CampaignRewardGiftChoiceRequest? request = null)
    {
        return CalculateChoicesCore(terms, facts, matchedIds, marketplace, market, channel, request, null);
    }

    /// <summary>Full batch calculation: a selection narrows only its own benefit, never other benefits.</summary>
    public static IReadOnlyList<CampaignRewardGiftChoiceProposal> CalculateFullChoices(CampaignRewardSnapshotTerms terms,
        CampaignRewardCandidateFacts facts, IReadOnlyCollection<Guid> matchedIds, bool marketplace, string market,
        int channel, IReadOnlyDictionary<Guid, CampaignRewardGiftChoiceRequest> requests) =>
        CalculateChoicesCore(terms, facts, matchedIds, marketplace, market, channel, null, requests);

    private static IReadOnlyList<CampaignRewardGiftChoiceProposal> CalculateChoicesCore(CampaignRewardSnapshotTerms terms,
        CampaignRewardCandidateFacts facts, IReadOnlyCollection<Guid> matchedIds, bool marketplace, string market,
        int channel, CampaignRewardGiftChoiceRequest? request,
        IReadOnlyDictionary<Guid, CampaignRewardGiftChoiceRequest>? fullRequests)
    {
        var benefits = terms.Document.Benefits.Where(SupportsChoice).OrderBy(b => b.BenefitId).ToArray();
        // Explicit foreign/stale target may never select an otherwise eligible row.
        if (request is not null && !MatchesChoiceTarget(terms, request))
            return [ChoiceResult(terms, request.BenefitId, matchedIds, CampaignRewardGiftChoiceStatus.InvalidChoice, "INVALID_CHOICE")];
        if (request is not null) benefits = benefits.Where(b => b.BenefitId == request.BenefitId).ToArray();
        if (benefits.Length == 0) return [];
        CampaignRewardGoodsScope? scope = null;
        if (facts.PaidMoneyBasis is { } basis)
            CampaignRewardGoodsScope.TryCreate(basis, matchedIds, terms.SellerPartyId, null, out scope);
        bool scopeProved = scope is not null && scope.Currency.Code == terms.Document.Currency
            && scope.Currency.Scale == terms.CurrencyScale && facts.CurrencyScale == terms.CurrencyScale
            && facts.RoundingMode.HasValue && facts.PaidOfferDemand is not null;
        var originals = terms.Gifts.ToLookup(g => (g.BenefitId, g.GiftItemId, g.TierGiftId));
        var bindings = (facts.Gifts ?? []).ToLookup(g => (g.Original.BenefitId, g.Original.GiftItemId, g.Original.TierGiftId));
        var supplies = (facts.GiftSupply ?? []).ToLookup(s => s.EffectiveCommitmentId);
        var plans = terms.Document.FundingPlans.ToLookup(p => (p.PlanScope, p.BenefitId));
        var partners = (facts.EligiblePartnerIds ?? []).ToHashSet();
        var defaults = plans[("campaign_default", null)].ToArray();
        var results = new List<CampaignRewardGiftChoiceProposal>(benefits.Length);
        foreach (var b in benefits)
        {
            var targeted = fullRequests?.GetValueOrDefault(b.BenefitId) ?? (request?.BenefitId == b.BenefitId ? request : null);
            CampaignRewardGiftChoiceProposal Result(CampaignRewardGiftChoiceStatus status, string reason,
                IReadOnlyList<CampaignRewardGiftChoiceOption>? options = null, CampaignRewardGiftCalculation? calculation = null) =>
                ChoiceResult(terms, b.BenefitId, matchedIds, status, reason, options, calculation);
            if (!ValidChoiceShape(b))
            { results.Add(Result(CampaignRewardGiftChoiceStatus.Blocked, "CHOICE_TERMS_INVALID")); continue; }
            if (targeted is not null && (targeted.CampaignId != terms.CampaignId || targeted.RevisionId != terms.RevisionId
                || targeted.TermsFingerprint != terms.TermsFingerprint || targeted.BenefitId != b.BenefitId
                || targeted.Selections is null || targeted.Selections.Count > 1
                || fullRequests is not null && targeted.Selections.Count != 1
                || targeted.Selections.Any(s => s is null || s.RowId == Guid.Empty || s.EffectiveCommitmentId == Guid.Empty
                    || s.CompositionFingerprint is string fp && !IsFingerprint(fp))))
            { results.Add(Result(CampaignRewardGiftChoiceStatus.InvalidChoice, "INVALID_CHOICE")); continue; }
            var selection = targeted?.Selections.SingleOrDefault();
            var chosenRow = selection is null ? null : b.GiftItems.SingleOrDefault(r => r.RowId == selection.RowId);
            if (selection is not null && chosenRow is null)
            { results.Add(Result(CampaignRewardGiftChoiceStatus.InvalidChoice, "INVALID_CHOICE")); continue; }
            if (!scopeProved)
            { results.Add(Result(CampaignRewardGiftChoiceStatus.Blocked, "CHOICE_CONTEXT_UNPROVED")); continue; }
            long? cap = b.Caps.SingleOrDefault()?.CapAmount;
            if (cap == 0)
            { results.Add(Result(CampaignRewardGiftChoiceStatus.GiftUnavailable, "GIFT_UNAVAILABLE")); continue; }
            var overrides = plans[("benefit_override", b.BenefitId)].ToArray();
            FundingPlanInput? plan = defaults.Length == 1 && overrides.Length <= 1
                ? overrides.SingleOrDefault() ?? defaults[0] : null;
            if (plan is null)
            { results.Add(Result(CampaignRewardGiftChoiceStatus.Blocked, "CHOICE_CONTEXT_UNPROVED")); continue; }

            // Preview only the 1..20 frozen rows; a selected request verifies just that row.
            // Never merge alternative demand, select a cheaper row, or reveal why another row failed.
            var rows = chosenRow is null ? b.GiftItems.OrderBy(r => r.RowId).ToArray() : new[] { chosenRow! };
            var options = new List<CampaignRewardGiftChoiceOption>();
            CampaignRewardGiftCalculation? selected = null;
            foreach (var row in rows)
            {
                if (!TryVerifyRow(b, terms, new(row, null, cap), facts, originals, bindings, supplies, plan,
                        partners, marketplace, market, channel, out var verified, out _)
                    || !TryPrepareIntent([verified!], 1, facts.PaidOfferDemand, out var prepared, out _))
                    continue;
                var v = verified!;
                var e = v.Effective;
                if (e.Quantity != 1m) continue;
                var identity = new CampaignRewardGiftChoiceSelection(row.RowId, e.CommitmentId, v.Supply.CompositionFingerprint);
                if (selection is null)
                {
                    options.Add(new(identity, v.Binding.Original.CommitmentId, e.RowKind,
                        e.RowKind == "offer" ? (Guid?)e.ReferenceOfferId : null, e.BundleId, e.BundleRevision,
                        e.SupplierPartyId, v.Binding.AgreementId, v.Binding.AgreementFingerprint));
                    continue;
                }
                // A replacement/definition change invalidates the old displayed option; it
                // is unavailable, not implicit acceptance of a different effective gift.
                if (identity != selection || !TryValueIntent(prepared!, out var cost, out var award)
                    || award.Count != 1 || award[0].RowId != selection.RowId) continue;
                selected = new(terms.RevisionId, terms.TermsFingerprint, terms.Document.Currency, terms.CurrencyScale,
                    Array.AsReadOnly(matchedIds.Order().ToArray()), 1, cap, cost, award, prepared!.Demand);
            }
            if (selection is not null)
            {
                results.Add(selected is null
                    ? Result(CampaignRewardGiftChoiceStatus.GiftUnavailable, "GIFT_UNAVAILABLE")
                    : Result(CampaignRewardGiftChoiceStatus.Selected, "GIFT_CHOICE_PROPOSAL", calculation: selected));
            }
            else results.Add(options.Count == 0
                ? Result(CampaignRewardGiftChoiceStatus.GiftUnavailable, "GIFT_UNAVAILABLE")
                : Result(CampaignRewardGiftChoiceStatus.ChoiceRequired, "CHOICE_REQUIRED", options.AsReadOnly()));
        }
        return results.AsReadOnly();
    }

    /// <summary>Exact live proof for the requested benefit/row; no unchosen valuation.</summary>
    public static IReadOnlySet<Guid> RequiredChoiceCommitments(CampaignRewardSnapshotTerms terms,
        CampaignRewardGiftChoiceRequest? request)
    {
        var selectedRow = request?.Selections.SingleOrDefault()?.RowId;
        var benefits = terms.Document.Benefits.Where(b => ValidChoiceShape(b)
            && b.Caps.SingleOrDefault()?.CapAmount != 0
            && (request is null || MatchesChoiceTarget(terms, request) && b.BenefitId == request.BenefitId))
            .Select(b => b.BenefitId).ToHashSet();
        return terms.Gifts.Where(g => benefits.Contains(g.BenefitId)
            && (selectedRow is null || g.GiftItemId == selectedRow)).Select(g => g.CommitmentId).ToHashSet();
    }

    /// <summary>Request all unselected alternatives, but only the frozen row for a selected benefit.</summary>
    public static IReadOnlySet<Guid> RequiredFullChoiceCommitments(CampaignRewardSnapshotTerms terms,
        IReadOnlyDictionary<Guid, CampaignRewardGiftChoiceRequest> requests)
    {
        var rows = new Dictionary<Guid, Guid?>();
        foreach (var b in terms.Document.Benefits.Where(b => ValidChoiceShape(b) && b.Caps.SingleOrDefault()?.CapAmount != 0))
        {
            if (!requests.TryGetValue(b.BenefitId, out var request))
                rows.Add(b.BenefitId, null);
            else if (request.CampaignId == terms.CampaignId && request.RevisionId == terms.RevisionId
                && request.TermsFingerprint == terms.TermsFingerprint && request.BenefitId == b.BenefitId
                && request.Selections is { Count: 1 } && request.Selections[0] is { } selected)
                rows.Add(b.BenefitId, selected.RowId);
        }
        return terms.Gifts.Where(g => rows.TryGetValue(g.BenefitId, out var row)
            && (row is null || g.GiftItemId == row)).Select(g => g.CommitmentId).ToHashSet();
    }

    private static bool IsFingerprint(string fp) =>
        fp.Length == 64 && fp.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static bool ValidChoiceShape(BenefitInput b) =>
        b.BenefitId != Guid.Empty && SupportsChoice(b) && b.ReceiptMode == "once" && b.ChooseCount == 1
        && b.RepeatStep is null && b.RepeatCap is null
        && b.GiftItems is { Count: >= 1 and <= 20 }
        && b.GiftItems.All(r => r is not null && r.RowId != Guid.Empty && r.Quantity == 1m
            && r.OfferId is Guid offer && offer != Guid.Empty
            && (r.RowKind == "offer" && r.BundleId is null && r.BundleRevision is null
                || r.RowKind == "bundle" && r.BundleId is Guid bundle && bundle != Guid.Empty && r.BundleRevision is > 0))
        && b.GiftItems.Select(r => r.RowId).Distinct().Count() == b.GiftItems.Count
        && b.GiftItems.Select(r => (r.RowKind, r.RowKind == "offer" ? r.OfferId : r.BundleId, r.BundleRevision))
            .Distinct().Count() == b.GiftItems.Count
        && b.SetPriceTargets is { Count: 0 } && b.CombinationItems is { Count: 0 }
        && b.ShippingMethods is { Count: 0 } && b.Tiers is { Count: 0 }
        && b.Caps is { Count: <= 1 }
        && b.Caps.All(c => c is not null && c.BenefitId == b.BenefitId && c.Unit == "count"
            && CampaignContractRules.IsValidBenefitCapShape(c));

    private static CampaignRewardGiftChoiceProposal ChoiceResult(CampaignRewardSnapshotTerms terms, Guid benefit,
        IReadOnlyCollection<Guid> matchedIds, CampaignRewardGiftChoiceStatus status, string reason,
        IReadOnlyList<CampaignRewardGiftChoiceOption>? options = null, CampaignRewardGiftCalculation? calculation = null)
    {
        var gates = new SortedSet<string>(ChoiceGates, StringComparer.Ordinal);
        if (options?.Any(o => o.RowKind == "bundle") == true || calculation?.Rows.Any(r => r.RowKind == "bundle") == true)
            gates.Add("GATE-BUNDLE-CATALOG-CONTRACT");
        return new(terms.CampaignId, terms.RevisionId, terms.TermsFingerprint, benefit,
            terms.Document.Currency, terms.CurrencyScale, Array.AsReadOnly(matchedIds.Order().ToArray()),
            status, reason, options ?? [], calculation, Array.AsReadOnly(gates.ToArray()));
    }
}
