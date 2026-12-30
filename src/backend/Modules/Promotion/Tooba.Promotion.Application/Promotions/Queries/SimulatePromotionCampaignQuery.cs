using System.Globalization;
using MediatR;
using Tooba.BuildingBlocks;
using Tooba.BuildingBlocks.Results;
using Tooba.BuildingBlocks.Security;
using Tooba.Promotion.Application.Composition;
using Tooba.Promotion.Application.Promotions.Ports;
using Tooba.Promotion.Contracts.Checkout.V2;
using Tooba.Promotion.Contracts.Errors;
using Tooba.Promotion.Domain.ValueObjects;
using Tooba.Promotion.Domain.Policies;

namespace Tooba.Promotion.Application.Promotions.Queries;

// HTTP simulator results deliberately contain no QuoteIdentity, proposal hash,
// accepted plan, intent ID, reserve token, or supplier-private owner proof.
public sealed record CampaignSimulatorRequest(string Mode, Guid RevisionId, long CampaignRevision,
    string TermsFingerprint, CheckoutAssessmentRequest? Cart = null);

public sealed record CampaignSimulatorAward(Guid BenefitId, string DiscountMinor);
public sealed record CampaignSimulatorLine(Guid LineId, Guid SellerId, decimal Quantity,
    int QuantityPrecision, string OriginalMinor, string RemainingMinor, IReadOnlyList<CampaignSimulatorAward> Awards);
public sealed record CampaignSimulatorShipping(Guid GroupId, Guid SellerId, IReadOnlyList<Guid> PaidLineIds,
    string OriginalMinor, string RemainingMinor, IReadOnlyList<CampaignSimulatorAward> Awards);
public sealed record CampaignSimulatorDeferred(Guid BenefitId, string? CreditMinor, string? LoyaltyPoints);
public sealed record CampaignSimulatorEconomics(string Currency, int CurrencyScale,
    string MerchandiseOriginalMinor, string MerchandiseNetMinor, string ShippingOriginalMinor, string ShippingNetMinor,
    IReadOnlyList<CampaignSimulatorLine> Lines, IReadOnlyList<CampaignSimulatorShipping> ShippingGroups,
    IReadOnlyList<PromotionQuoteGift> Gifts, IReadOnlyList<CampaignSimulatorDeferred> DeferredAwards);
public sealed record CampaignSimulatorShadow(string Status, string Reason, int Differences, bool FundingParityProved);
public sealed record CampaignSimulatorResult(string Mode, string Status, Guid CampaignId, Guid RevisionId,
    long CampaignRevision, string TermsFingerprint, CampaignSimulatorEconomics? Economics = null,
    IReadOnlyList<CheckoutGiftChoiceRequirement>? GiftChoices = null, CampaignSimulatorShadow? Shadow = null);

public sealed record SimulatePromotionCampaignQuery(CampaignCustomerEditScope Scope, CampaignSimulatorRequest Input)
    : IRequest<Result<CampaignSimulatorResult>>
{
    public override string ToString() => nameof(SimulatePromotionCampaignQuery);
}

/// <summary>Endpoint authorizes the platform or admin seller owner with promotion.view and order.view.
/// The application independently binds the actor and exact persisted campaign and runs the same
/// cart-wide evaluator. A draft or hypothetical scenario is never represented as an active quote.</summary>
public sealed class SimulatePromotionCampaignQueryHandler(ICampaignContractStore contracts,
    IEnumerable<IPromotionQuoteReader> readers, ICurrentAuthenticatedUser user)
    : IRequestHandler<SimulatePromotionCampaignQuery, Result<CampaignSimulatorResult>>
{
    public Task<Result<CampaignSimulatorResult>> Handle(SimulatePromotionCampaignQuery request, CancellationToken token) =>
        PromotionOperation.ExecuteAsync(async () =>
        {
            token.ThrowIfCancellationRequested();
            var input = request.Input;
            var scope = request.Scope;
            if (input is null || scope is null || !user.IsAuthenticated || user.UserId != scope.ActorUserId
                || scope.ActorUserId == Guid.Empty || input.RevisionId == Guid.Empty || input.CampaignRevision <= 0
                || input.TermsFingerprint is not { Length: 64 } || !input.TermsFingerprint.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f')
                || input.Mode is not ("actual-cart" or "hypothetical"))
                throw new ContractOperationException(PromotionErrorCodes.CheckoutV2Invalid);

            var snapshot = await contracts.GetAsync(scope.Campaign, token, input.RevisionId);
            CampaignSimulatorResult Empty(string status) => new(input.Mode, status, snapshot.CampaignId,
                input.RevisionId, input.CampaignRevision, input.TermsFingerprint);
            bool Exact(CampaignContractSnapshot s) => s.CampaignId == snapshot.CampaignId && s.RevisionId == input.RevisionId
                && s.CampaignRevision == input.CampaignRevision && s.RevisionNumber == snapshot.RevisionNumber
                && s.RevisionNumber > 0 && s.TermsFingerprint == input.TermsFingerprint && s.Document is not null;
            bool ActorCurrent() => user.IsAuthenticated && user.UserId == scope.ActorUserId
                && System.Transactions.Transaction.Current is null;
            if (!ActorCurrent() || !Exact(snapshot)) return Empty("reprice-required");

            // No synthetic Cart, prices, customer history, owner consent, policy,
            // publication, stock, funding or approval is manufactured. Hypothetical
            // mode remains explicitly unavailable until its independent scenario facts exist.
            if (input.Mode == "hypothetical") return Empty("scenario-unavailable");
            if (snapshot.Lifecycle is not (CampaignContractLifecycles.Published or CampaignContractLifecycles.Active))
                return Empty("scenario-unavailable");
            if (input.Cart is null || input.Cart.GuestSecret is not null)
                throw new ContractOperationException(PromotionErrorCodes.CheckoutV2Invalid);
            var providers = readers.Take(2).ToArray();
            if (providers.Length != 1) return Empty("incomplete-facts");

            PromotionQuoteReadResult read;
            try { read = await providers[0].QuoteWithShadowAsync(input.Cart, token); }
            catch (SemanticException) { return Empty("incomplete-facts"); }
            var quote = read.Outcome;
            var current = await contracts.GetAsync(scope.Campaign, token, input.RevisionId);
            if (!ActorCurrent() || !Exact(current) || current.Lifecycle != snapshot.Lifecycle)
                return Empty("reprice-required");
            if (quote.Status == PromotionQuoteStatus.Quoted && quote.Proposal is { } p)
            {
                if (p.CampaignId != snapshot.CampaignId || p.RevisionId != input.RevisionId) return Empty("not-selected");
                // CampaignRevision is the aggregate concurrency stamp. The economic
                // proposal binds the immutable contract RevisionNumber, not that stamp.
                if (p.CommercialRevision != snapshot.RevisionNumber || p.TermsFingerprint != input.TermsFingerprint)
                    return Empty("reprice-required");
                return Empty("evaluated") with { Economics = Project(p), Shadow = new(
                    read.Shadow.Status == PromotionShadowStatus.Compared ? "compared" : "not-comparable",
                    read.Shadow.Reason.ToString(), (int)read.Shadow.Differences, read.Shadow.FundingParityProved) };
            }
            if (quote.Status == PromotionQuoteStatus.ChoiceRequired)
            {
                var choices = (quote.GiftChoices ?? []).Where(c => c.Options.Count > 0 && c.Options.All(o =>
                    o.Selection.CampaignId == snapshot.CampaignId && o.Selection.RevisionId == input.RevisionId
                    && o.Selection.TermsFingerprint == input.TermsFingerprint)).ToArray();
                return choices.Length == 0 ? Empty("incomplete-facts")
                    : Empty("choice-required") with { GiftChoices = Array.AsReadOnly(choices) };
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

    private static CampaignSimulatorEconomics Project(PromotionQuoteProposal p)
    {
        static string Minor(long n) => n.ToString(CultureInfo.InvariantCulture);
        return new(p.Identity.Currency, p.Identity.CurrencyScale, Minor(p.MerchandiseOriginalMinor),
            Minor(p.MerchandiseNetMinor), Minor(p.ShippingOriginalMinor), Minor(p.ShippingNetMinor),
            Array.AsReadOnly(p.Lines.Select(l => new CampaignSimulatorLine(l.LineId, l.SellerId, l.Quantity, l.QuantityPrecision,
                Minor(l.OriginalMinor), Minor(l.RemainingMinor), Array.AsReadOnly(l.Awards.Select(a =>
                    new CampaignSimulatorAward(a.BenefitId, Minor(a.DiscountMinor))).ToArray()))).ToArray()),
            Array.AsReadOnly(p.ShippingGroups.Select(g => new CampaignSimulatorShipping(g.GroupId, g.SellerId, g.PaidLineIds,
                Minor(g.OriginalMinor), Minor(g.RemainingMinor), Array.AsReadOnly(g.Awards.Select(a =>
                    new CampaignSimulatorAward(a.BenefitId, Minor(a.DiscountMinor))).ToArray()))).ToArray()),
            p.Gifts, Array.AsReadOnly(p.DeferredAwards.Select(a => new CampaignSimulatorDeferred(a.BenefitId,
                a.CreditMinor.HasValue ? Minor(a.CreditMinor.Value) : null,
                a.LoyaltyPoints.HasValue ? Minor(a.LoyaltyPoints.Value) : null)).ToArray()));
    }
}
