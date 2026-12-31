using System.Globalization;
using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Application.Validation;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Application.Promotions.Queries;

// HTTP simulator results deliberately contain no QuoteIdentity, proposal hash,
// accepted plan, intent ID, reserve token, or supplier-private owner proof.
public sealed record CampaignSimulatorRequest(string Mode, Guid RevisionId, long CampaignRevision,
    string TermsFingerprint, CheckoutAssessmentRequest? Cart = null, CampaignHypotheticalScenarioInput? Scenario = null);

/// <summary>Reference to an independent owner scenario, never a live Cart or an accepted plan.</summary>
public sealed record CampaignHypotheticalScenarioInput(Guid ScenarioId, DateTimeOffset EvaluatedAt);

public sealed record CampaignSimulatorAward(Guid BenefitId, string DiscountMinor);
public sealed record CampaignSimulatorLine(Guid LineId, Guid SellerId, decimal Quantity,
    int QuantityPrecision, string OriginalMinor, string RemainingMinor, IReadOnlyList<CampaignSimulatorAward> Awards,
    Guid? ReferenceOfferId, Guid? BundleId, long? BundleRevision);
public sealed record CampaignSimulatorShipping(Guid GroupId, Guid SellerId, IReadOnlyList<Guid> PaidLineIds,
    string OriginalMinor, string RemainingMinor, IReadOnlyList<CampaignSimulatorAward> Awards);
public sealed record CampaignSimulatorDeferred(Guid BenefitId, string? CreditMinor, string? LoyaltyPoints);
// A calculated simulator gift is informational. Only an actual-cart choice-required
// response may carry a selectable commitment; hypothetical results expose none.
public sealed record CampaignSimulatorGift(Guid BenefitId, Guid RowId, Guid ReferenceOfferId,
    Guid? BundleId, long? BundleRevision, decimal Quantity, int QuantityPrecision);
public sealed record CampaignSimulatorEconomics(string Currency, int CurrencyScale,
    string MerchandiseOriginalMinor, string MerchandiseNetMinor, string ShippingOriginalMinor, string ShippingNetMinor,
    IReadOnlyList<CampaignSimulatorLine> Lines, IReadOnlyList<CampaignSimulatorShipping> ShippingGroups,
    IReadOnlyList<CampaignSimulatorGift> Gifts, IReadOnlyList<CampaignSimulatorDeferred> DeferredAwards);
public sealed record CampaignSimulatorShadow(string Status, string Reason, int Differences, bool FundingParityProved);
public sealed record CampaignSimulatorResult(string Mode, string Status, Guid CampaignId, Guid RevisionId,
    long CampaignRevision, string TermsFingerprint, CampaignSimulatorEconomics? Economics = null,
    IReadOnlyList<CheckoutGiftChoiceRequirement>? GiftChoices = null, CampaignSimulatorShadow? Shadow = null,
    Guid? ScenarioId = null, DateTimeOffset? ScenarioEvaluatedAt = null);

public sealed record SimulatePromotionCampaignQuery(CampaignCustomerEditScope Scope, CampaignSimulatorRequest Input)
    : IRequest<Result<CampaignSimulatorResult>>
{
    public override string ToString() => nameof(SimulatePromotionCampaignQuery);
}

/// <summary>Endpoint authorizes the platform or admin seller owner with promotion.view and order.view.
/// The application independently binds the actor and exact persisted campaign and runs the same
/// cart-wide evaluator. A draft or hypothetical scenario is never represented as an active quote.</summary>
public sealed class SimulatePromotionCampaignQueryHandler(ICampaignContractStore contracts,
    IEnumerable<IPromotionQuoteReader> readers, ICurrentAuthenticatedUser user,
    IEnumerable<ICampaignHypotheticalScenarioReader> scenarios, ICurrentCommerceContext commerce, IClock clock)
    : IRequestHandler<SimulatePromotionCampaignQuery, Result<CampaignSimulatorResult>>
{
    public Task<Result<CampaignSimulatorResult>> Handle(SimulatePromotionCampaignQuery request, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            token.ThrowIfCancellationRequested();
            var input = request.Input;
            var scope = request.Scope;
            if (input is null || scope is null || !user.IsAuthenticated || user.UserId != scope.ActorUserId
                || scope.ActorUserId == Guid.Empty || !SimulatePromotionCampaignQueryValidator.ValidInput(input))
                throw new ContractOperationException(PromotionErrorCodes.CheckoutV2Invalid);

            var context = commerce.Current;
            var snapshot = await contracts.GetAsync(scope.Campaign, token, input.RevisionId);
            CampaignSimulatorResult Empty(string status) => new(input.Mode, status, snapshot.CampaignId,
                input.RevisionId, input.CampaignRevision, input.TermsFingerprint,
                ScenarioId: input.Scenario?.ScenarioId, ScenarioEvaluatedAt: input.Scenario?.EvaluatedAt);
            bool Exact(CampaignContractSnapshot s) => s.CampaignId == snapshot.CampaignId && s.RevisionId == input.RevisionId
                && s.CampaignRevision == input.CampaignRevision && s.RevisionNumber == snapshot.RevisionNumber
                && s.RevisionNumber > 0 && s.TermsFingerprint == input.TermsFingerprint && s.Document is not null;
            bool ActorCurrent() => user.IsAuthenticated && user.UserId == scope.ActorUserId
                && context is not null && ReferenceEquals(context, commerce.Current)
                && System.Transactions.Transaction.Current is null;
            if (!ActorCurrent() || !Exact(snapshot)) return Empty("reprice-required");

            if (input.Mode == "hypothetical")
            {
                var sources = scenarios.Take(2).ToArray();
                if (sources.Length != 1) return Empty("scenario-unavailable");
                CampaignHypotheticalScenarioRead? scenario;
                try { scenario = await sources[0].ReadAsync(snapshot, input.Scenario!, scope.ActorUserId, token); }
                catch (SemanticException) { return Empty("incomplete-facts"); }
                var refreshed = await contracts.GetAsync(scope.Campaign, token, input.RevisionId);
                if (!ActorCurrent() || !Exact(refreshed) || refreshed.Lifecycle != snapshot.Lifecycle)
                    return Empty("reprice-required");
                if (scenario is null) return Empty("scenario-unavailable");
                if ((scenario.Status is CampaignCompositionStatus.Evaluated or CampaignCompositionStatus.NoEligible)
                    && !scenario.IsCurrent(clock.UtcNow)) return Empty("reprice-required");
                return scenario.Status switch
                {
                    CampaignCompositionStatus.Evaluated when scenario.Economics is not null =>
                        Empty("evaluated") with { Economics = scenario.Economics },
                    CampaignCompositionStatus.NoEligible => Empty("no-eligible"),
                    CampaignCompositionStatus.PolicyBlocked => Empty("policy-blocked"),
                    CampaignCompositionStatus.ResourceLimit => Empty("resource-limit"),
                    _ => Empty("incomplete-facts")
                };
            }
            if (snapshot.Lifecycle is not (CampaignContractLifecycles.Published or CampaignContractLifecycles.Active))
                return Empty("scenario-unavailable");
            var providers = readers.Take(2).ToArray();
            if (providers.Length != 1) return Empty("incomplete-facts");

            PromotionQuoteReadResult read;
            try { read = await providers[0].QuoteWithShadowAsync(input.Cart!, token); }
            catch (SemanticException) { return Empty("incomplete-facts"); }
            var quote = read.Outcome;
            var current = await contracts.GetAsync(scope.Campaign, token, input.RevisionId);
            if (!ActorCurrent() || !Exact(current) || current.Lifecycle != snapshot.Lifecycle)
                return Empty("reprice-required");
            // The contract re-read is asynchronous. Never display a completed quote
            // outside its owner window or against another cart/selection/currency.
            if (quote.Status is PromotionQuoteStatus.Quoted or PromotionQuoteStatus.NoEligible)
            {
                var identity = quote.Identity;
                var cart = input.Cart!;
                var now = clock.UtcNow;
                if (identity is null || identity.CartId != cart.CartId || identity.CartVersion != cart.ExpectedCartVersion
                    || identity.Currency != current.Currency || identity.ShippingSelectionRevision != cart.ShippingSelectionRevision
                    || identity.PaymentMethodId != cart.Payment?.MethodId
                    || (cart.Payment is not null && identity.Currency != cart.Payment.Currency)
                    || now < identity.ValidFrom || now >= identity.ValidUntil) return Empty("reprice-required");
            }
            if (quote.Status == PromotionQuoteStatus.Quoted && quote.Proposal is { } p)
            {
                if (p.CampaignId != snapshot.CampaignId || p.RevisionId != input.RevisionId) return Empty("not-selected");
                // CampaignRevision is the aggregate concurrency stamp. The economic
                // proposal binds the immutable contract RevisionNumber, not that stamp.
                if (p.CommercialRevision != snapshot.RevisionNumber || p.TermsFingerprint != input.TermsFingerprint)
                    return Empty("reprice-required");
                if (read.SimulatorEconomics is not { } economics || economics.Currency != p.Identity.Currency
                    || economics.CurrencyScale != p.Identity.CurrencyScale) return Empty("incomplete-facts");
                return Empty("evaluated") with { Economics = economics, Shadow = new(
                    read.Shadow.Status == PromotionShadowStatus.Compared ? "compared" : "not-comparable",
                    read.Shadow.Reason.ToString(), (int)read.Shadow.Differences, read.Shadow.FundingParityProved) };
            }
            if (quote.Status == PromotionQuoteStatus.ChoiceRequired)
            {
                var choices = quote.GiftChoices ?? [];
                var cart = input.Cart!;
                // Never turn a cart-wide choice requirement into a partial instruction.
                // All requirements must belong to this exact campaign and cart partition.
                if (choices.Count == 0 || choices.Any(c => c.CartId != cart.CartId
                    || c.CartVersion != cart.ExpectedCartVersion || c.Currency != current.Currency
                    || (cart.Payment is not null && c.Currency != cart.Payment.Currency)
                    || c.Options.Count == 0 || c.Options.Any(o => o.Selection.CampaignId != snapshot.CampaignId
                        || o.Selection.RevisionId != input.RevisionId || o.Selection.TermsFingerprint != input.TermsFingerprint)))
                    return Empty("incomplete-facts");
                return Empty("choice-required") with { GiftChoices = choices };
            }
            return Empty(quote.Status switch
            {
                PromotionQuoteStatus.NoEligible => "no-eligible",
                PromotionQuoteStatus.RepriceRequired => "reprice-required",
                PromotionQuoteStatus.ResourceLimit => "resource-limit",
                PromotionQuoteStatus.PolicyBlocked => "policy-blocked",
                _ => "incomplete-facts"
            });
        });

}

/// <summary>Presentation-only conversion shared by actual-cart and isolated hypothetical reads.</summary>
public static class CampaignSimulatorProjection
{
    public static CampaignSimulatorEconomics Project(string currency, int scale, long merchandiseOriginal,
        long merchandiseNet, long shippingOriginal, long shippingNet, IReadOnlyList<PromotionQuoteLine> lines,
        IReadOnlyList<PromotionQuoteShippingGroup> shipping, IReadOnlyList<PromotionQuoteGift> gifts,
        IReadOnlyList<PromotionQuoteDeferredAward> deferred, CampaignSelectedMerchandiseBasis basis,
        ICampaignCompositionWorkBudget budget, CancellationToken token)
    {
        // Presentation references come only from the already reconciled paid basis.
        // Keep the H0 financial quote unchanged and avoid per-line provider reads.
        var rows = (long)lines.Count + shipping.Count + gifts.Count + deferred.Count;
        budget.ChargeWork(rows);
        budget.ChargePayload(128L * rows);
        foreach (var line in lines)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork(line.Awards.Count);
            budget.ChargePayload(64L * line.Awards.Count);
        }
        foreach (var group in shipping)
        {
            token.ThrowIfCancellationRequested();
            budget.ChargeWork((long)group.Awards.Count + group.PaidLineIds.Count);
            budget.ChargePayload(64L * group.Awards.Count + 16L * group.PaidLineIds.Count);
        }
        var references = new Dictionary<Guid, CampaignRewardPaidGroupKey>(lines.Count);
        foreach (var group in basis.Money.Groups)
        foreach (var line in group.Lines)
        {
            token.ThrowIfCancellationRequested();
            references.Add(line.LineId, group.Key);
        }
        static string Minor(long n) => n.ToString(CultureInfo.InvariantCulture);
        return new(currency, scale, Minor(merchandiseOriginal),
            Minor(merchandiseNet), Minor(shippingOriginal), Minor(shippingNet),
            Array.AsReadOnly(lines.Select(l =>
            {
                var reference = references[l.LineId];
                return new CampaignSimulatorLine(l.LineId, l.SellerId, l.Quantity, l.QuantityPrecision,
                    Minor(l.OriginalMinor), Minor(l.RemainingMinor), Array.AsReadOnly(l.Awards.Select(a =>
                        new CampaignSimulatorAward(a.BenefitId, Minor(a.DiscountMinor))).ToArray()),
                    reference.OfferId, reference.Bundle?.BundleId, reference.Bundle?.BundleRevision);
            }).ToArray()),
            Array.AsReadOnly(shipping.Select(g => new CampaignSimulatorShipping(g.GroupId, g.SellerId, g.PaidLineIds,
                Minor(g.OriginalMinor), Minor(g.RemainingMinor), Array.AsReadOnly(g.Awards.Select(a =>
                    new CampaignSimulatorAward(a.BenefitId, Minor(a.DiscountMinor))).ToArray()))).ToArray()),
            Array.AsReadOnly(gifts.Select(g => new CampaignSimulatorGift(g.Selection.BenefitId, g.Selection.RowId,
                g.ReferenceOfferId, g.BundleId, g.BundleRevision, g.Quantity, g.QuantityPrecision)).ToArray()),
            Array.AsReadOnly(deferred.Select(a => new CampaignSimulatorDeferred(a.BenefitId,
                a.CreditMinor.HasValue ? Minor(a.CreditMinor.Value) : null,
                a.LoyaltyPoints.HasValue ? Minor(a.LoyaltyPoints.Value) : null)).ToArray()));
    }
}
